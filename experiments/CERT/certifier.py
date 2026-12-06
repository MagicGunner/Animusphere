"""
Animusphere CERT: Blind Online Certification Engine for Generalized Eigenvalue Pencils
K * phi = lambda * G * phi  (equivalently beta * K * phi = alpha * G * phi, G * phi = mu * K * phi).

Design invariants (per ADR-0007 and docs/agents/CERT.md):
- Strictly blind: accepts ONLY raw (K, G, request, budget). Never reads any reference
  answer, case name, G2 cert/*.npz, scored/*.npz, or inventory.csv.
- Never overwrites counts of a near-symmetric or asymmetric pencil with an averaged copy.
- Never applies symmetric inertia to prove reality of a non-strictly-symmetric pencil.
- Never publishes partial or uncertified results: full spectrum (positive, negative, floor,
  tail, nullity/infinity, and complete prefix boundary cluster) must be certified, or the
  pencil is explicitly refused with a diagnostic reason chain.
"""
from __future__ import annotations

import ctypes as ct
import hashlib
import math
import threading
import time
from dataclasses import dataclass, field
from typing import Any, Optional

import numpy as np
import psutil
import scipy.linalg as la
import threadpoolctl
from scipy.sparse.csgraph import connected_components

# Optional FLINT for Tier 2 exact small-block nullity & Tier 3 high-precision escalation
from flint import acb_mat, arb, arb_mat, ctx as flint_ctx, fmpq, fmpq_mat

# Global numerical thresholds (aligned with docs/06-validation.md & docs/research/p2-route.md)
FLOOR = 1e-12
CLUSTER_GAP = 1e-6
REL_TOL = 1e-3
RES_TOL = 1e-8
RANK_RATIO_TOL = 1e-12
SYM_TOL = 1e-12
SMALL_PIVOT_TOL = 1e-12

U_FP64 = float(np.finfo(np.float64).eps) / 2.0   # 2^-53
ETA_FP64 = float(np.nextafter(0.0, 1.0))         # 2^-1074


# ---------------------------------------------------------------------------
# LP64 LAPACKE DGGEVX binding (isolated, private work arrays)
# ---------------------------------------------------------------------------
def _load_lapacke_dggevx():
    libs = threadpoolctl.threadpool_info()
    candidates = [x for x in libs if "scipy.libs" in x.get("filepath", "")]
    if not candidates:
        raise RuntimeError("SciPy OpenBLAS/LAPACK library not found via threadpoolctl.")
    # Verify LP64 (32-bit integer pivot array)
    assert la.lapack.dgetrf(np.eye(1))[1].dtype.itemsize == 4, "Expected LP64 LAPACK"
    dll = ct.CDLL(candidates[0]["filepath"])
    fn = dll.scipy_LAPACKE_dggevx
    I, C, P = ct.c_int, ct.c_char, ct.c_void_p
    fn.argtypes = [I, C, C, C, C, I, P, I, P, I, P, P, P, P, I, P, I] + [P] * 8
    fn.restype = I
    return fn, candidates[0]


_DGGEVX_FN, _LAPACK_LIB_INFO = _load_lapacke_dggevx()


def lapack_info() -> dict[str, Any]:
    return dict(_LAPACK_LIB_INFO)


# ---------------------------------------------------------------------------
# Budget, Attempt, Interval & Result Data Structures
# ---------------------------------------------------------------------------
@dataclass(frozen=True)
class CertBudget:
    max_order: int = 240
    max_memory_bytes: int = 1024 * 1024 * 1024  # 1 GiB process ceiling
    timeout_s: float = 60.0
    allow_tier3: bool = True
    max_exact_block_order: int = 32
    max_ball_order: int = 240
    allow_asymmetric: bool = False  # False enforces FSM symmetry guard <= 1e-12
    verify_ldl_inertia: bool = True
    cancel_event: Optional[threading.Event] = None


@dataclass
class AttemptRecord:
    block_id: int
    block_order: int
    tier: str
    method: str
    outcome: str  # "Certified", "Escalated", "Refused"
    reason: str
    elapsed_ms: float
    details: dict[str, Any] = field(default_factory=dict)


@dataclass
class CertifiedComponent:
    """Certified real eigenvalue enclosure (single root or strictly-symmetric cluster)."""
    block_id: int
    multiplicity: int
    kind: str  # "pos", "neg", "floor", "inf"
    mu_lo: float
    mu_hi: float
    lam_lo: float
    lam_hi: float
    lam_mid: float
    rel_bound: float
    mu_str: str = ""
    lam_str: str = ""


@dataclass
class CertResult:
    status: str  # "Certified", "InsufficientRoots", or explicit refusal code
    reason: str
    order: int
    request: int
    k_sha256: str
    g_sha256: str
    symmetry_class: str  # "StrictSymmetric", "NearSymmetric", "Asymmetric"
    k_asym_rel: float
    g_asym_rel: float
    k_positive_definite: bool
    block_orders: list[int]
    route_summary: str
    highest_tier: str
    pos_count: int = 0
    neg_count: int = 0
    inf_count: int = 0
    floor_count: int = 0
    published_count: int = 0
    published_lambdas: Optional[np.ndarray] = None
    published_vectors: Optional[np.ndarray] = None
    full_lambdas: Optional[np.ndarray] = None
    full_right_vectors: Optional[np.ndarray] = None
    full_left_vectors: Optional[np.ndarray] = None
    components: list[CertifiedComponent] = field(default_factory=list)
    max_right_residual: float = float("nan")
    max_left_residual: float = float("nan")
    max_published_residual: float = float("nan")
    min_cluster_svd_ratio: float = float("nan")
    max_dk_sin_theta: float = float("nan")
    schur_min_sep: float = float("nan")
    ldl_inertia_checks: list[dict[str, Any]] = field(default_factory=list)
    attempts: list[AttemptRecord] = field(default_factory=list)
    elapsed_ms: float = 0.0
    peak_wset_bytes: int = 0


# ---------------------------------------------------------------------------
# Utility helpers: hashing, timing, cancellation, residuals
# ---------------------------------------------------------------------------
def matrix_sha256(a: np.ndarray) -> str:
    c = np.ascontiguousarray(a, dtype="<f8")
    return hashlib.sha256(c.tobytes()).hexdigest()


def _check_abort(budget: CertBudget, deadline: float) -> Optional[str]:
    if budget.cancel_event is not None and budget.cancel_event.is_set():
        return "Cancelled"
    if time.perf_counter() > deadline:
        return "Timeout"
    return None


def _peak_wset() -> int:
    mem = psutil.Process().memory_info()
    return int(getattr(mem, "peak_wset", mem.rss))


def _estimate_dense_bytes(n: int) -> int:
    # Two inputs + scaled/balanced copies + left/right vectors + workspaces (~12 * 8 * n^2)
    return 12 * 8 * n * n


def homogeneous_residual(K: np.ndarray, G: np.ndarray, q: np.ndarray, V: np.ndarray) -> np.ndarray:
    """Original-coordinate normalized homogeneous residual ||b*K*v - a*G*v|| / ((b||K||_F + |a|||G||_F)||v||_2)."""
    scale = max(float(np.abs(K).max()), float(np.abs(G).max())) or 1.0
    Ks = K / scale
    Gs = G / scale
    kn = float(np.linalg.norm(Ks, "fro"))
    gn = float(np.linalg.norm(Gs, "fro"))
    with np.errstate(all="ignore"):
        b = 1.0 / np.maximum(1.0, np.abs(q))
        a = np.where(np.isinf(q), 1.0, q * b)
        vnorm = np.linalg.norm(V, axis=0)
        den = (kn * b + np.abs(a) * gn) * vnorm
        num = np.linalg.norm((Ks @ V) * b[None, :] - (Gs @ V) * a[None, :], axis=0)
        res = np.where(den > 0, num / den, np.nan)
    return res


def _gamma(n: int) -> float:
    nu = n * U_FP64
    return nu / (1.0 - nu)


def matmul_bound(A: np.ndarray, B: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """
    Compute C_hat = fl(A @ B) and a mathematically rigorous entrywise upper bound E
    such that |(A @ B)_ij - C_hat_ij| <= E_ij under IEEE-754 binary64 round-to-nearest.
    """
    k = A.shape[1]
    g = _gamma(k)
    C_hat = A @ B
    P_abs = np.abs(A) @ np.abs(B)
    # |A||B| <= P_abs / (1 - g) + k * ETA; roundoff <= g * |A||B| + k * ETA
    E = (1.0 + 16.0 * U_FP64) * (g / (1.0 - g)) * P_abs + (2.0 * k + 2.0) * ETA_FP64
    return C_hat, E


def triple_bound(Ut: np.ndarray, M: np.ndarray, V: np.ndarray) -> tuple[np.ndarray, np.ndarray]:
    """
    Compute H_hat = fl(Ut @ (M @ V)) and rigorous entrywise upper bound E >= |Ut @ M @ V - H_hat|.
    """
    n = M.shape[0]
    g = _gamma(n)
    P_hat, E_P = matmul_bound(M, V)
    H_hat, E_H1 = matmul_bound(Ut, P_hat)
    E_H2 = (1.0 + 16.0 * U_FP64) * (np.abs(Ut) @ E_P) / (1.0 - g) + (2.0 * n + 2.0) * ETA_FP64
    E = (1.0 + 16.0 * U_FP64) * (E_H1 + E_H2) + 4.0 * U_FP64 * np.abs(H_hat)
    return H_hat, E


# ---------------------------------------------------------------------------
# Stage 1: Rigorous Positive-Definiteness Proof (Rump/Higham + arb_mat fallback)
# ---------------------------------------------------------------------------
def verify_positive_definite(K_sym: np.ndarray, asym_fro: float = 0.0) -> tuple[bool, str]:
    """
    Prove K_sym is strictly positive definite (and K_sym + K_asym has positive definite symmetric part).
    First attempts fast O(n^3/3) Rump/Higham shifted Cholesky on exact power-of-2 equilibrated H = D K_sym D;
    falls back to FLINT arb_mat congruence diagonal dominance if borderline.
    """
    n = K_sym.shape[0]
    diag = np.diag(K_sym)
    if np.any(diag <= 0.0) or not np.all(np.isfinite(diag)):
        return False, "NonPositiveDiag"

    # Exact power-of-two diagonal congruence: zero rounding error
    exps = -(np.frexp(diag)[1] // 2)
    scale = np.exp2(exps)
    H = K_sym * scale[:, None] * scale[None, :]
    if not np.all(np.isfinite(H)):
        return False, "EquilibrationOverflow"

    # Higham Thm 10.5: ||Delta B||_2 <= (n+1)u / (1 - 2(n+1)u) * tr(B)
    # Plus shift rounding <= 2*u*(max_diag + alpha)
    g = (n + 1) * U_FP64
    factor = (2.0 * g) / (1.0 - 4.0 * g)
    tr_H = float(np.trace(H))
    max_d = float(np.max(np.diag(H)))
    alpha = factor * tr_H + 4.0 * U_FP64 * max_d + 2.0 * asym_fro * float(np.max(scale) ** 2)
    B = H.copy()
    B[np.diag_indices(n)] -= alpha
    try:
        L = la.cholesky(B, lower=True, check_finite=False)
        min_piv = float(np.min(np.diag(L)))
        if np.isfinite(min_piv) and min_piv > 1e-150:
            return True, f"RumpCholesky(alpha={alpha:.2e},minPiv={min_piv:.2e})"
    except la.LinAlgError:
        pass

    # Fallback: FLINT arb_mat congruence diagonal dominance (Sylvester's law)
    try:
        R = la.cholesky(K_sym, lower=False, check_finite=False)
        U_inv = la.solve_triangular(R, np.eye(n), lower=False, check_finite=False)
        flint_ctx.prec = 160
        V_arb = arb_mat(U_inv.tolist())
        H_arb = V_arb.transpose() * arb_mat(K_sym.tolist()) * V_arb
        ok = all(
            H_arb[i, i] > sum(abs(H_arb[i, j]) for j in range(n) if j != i)
            for i in range(n)
        )
        if ok:
            return True, "ArbCongruenceDiagDom160"
    except Exception:
        pass

    return False, "CholeskyFailed"


# ---------------------------------------------------------------------------
# Independent Error-Bounded Bunch-Kaufman LDL^T Congruence-Inertia Counter
# ---------------------------------------------------------------------------
def verified_ldl_inertia(
    K: np.ndarray,
    G: np.ndarray,
    shift: float,
) -> tuple[bool, int, int, float, str]:
    """
    Independently certify the exact inertia (n_neg, n_pos) of M(t) = G - t * K for strictly
    symmetric K, G using Bunch-Kaufman LDL^T + Congruence-Inertia Theorem:
        If ||W (G - t K) W^T - J||_F < 1 where J = diag(+-1), then BOTH W and M(t) are
        mathematically proven nonsingular and M(t) has exact inertia equal to J's signs!
    Returns (verified, n_neg, n_pos, bound_norm, message).
    """
    n = K.shape[0]
    # Exact binary power scaling of M = G - shift * K is avoided by keeping G and K separate
    # in the final rigorous triple products W G W^T - shift * W K W^T!
    M_approx = G - shift * K
    M_approx = 0.5 * (M_approx + M_approx.T)
    if not np.all(np.isfinite(M_approx)):
        return False, 0, 0, float("inf"), "NonFiniteShiftedMatrix"

    try:
        lu, d_blk, perm = la.ldl(M_approx, lower=True, check_finite=False)
    except Exception as ex:
        return False, 0, 0, float("inf"), f"LDLFailed({ex})"

    # Undo permutation: P M P^T = L D L^T where L = lu[perm, :] is unit lower triangular!
    L = lu[perm, :]
    if not (np.all(np.isfinite(L)) and np.all(np.isfinite(d_blk))):
        return False, 0, 0, float("inf"), "NonFiniteLDLFactors"

    # Eigen-decompose 1x1 and 2x2 diagonal blocks of D_blk to get J and S = |D|^{-1/2} Q^T
    signs = np.zeros(n, dtype=np.float64)
    S_mat = np.zeros((n, n), dtype=np.float64)
    i = 0
    while i < n:
        if i + 1 < n and d_blk[i + 1, i] != 0.0:
            sub = d_blk[i : i + 2, i : i + 2]
            evals, evecs = la.eigh(sub)
            if np.any(np.abs(evals) <= 0.0) or not np.all(np.isfinite(evals)):
                return False, 0, 0, float("inf"), "Zero2x2Pivot"
            signs[i : i + 2] = np.sign(evals)
            S_mat[i : i + 2, i : i + 2] = (evecs / np.sqrt(np.abs(evals))[None, :]).T
            i += 2
        else:
            val = d_blk[i, i]
            if val == 0.0 or not np.isfinite(val):
                return False, 0, 0, float("inf"), "Zero1x1Pivot"
            signs[i] = 1.0 if val > 0.0 else -1.0
            S_mat[i, i] = 1.0 / math.sqrt(abs(val))
            i += 1

    # Solve L^T X^T = S^T => X = S L^{-1}, then apply permutation P: W = S L^{-1} P
    try:
        L_inv = la.solve_triangular(L, np.eye(n), lower=True, unit_diagonal=True, check_finite=False)
    except Exception as ex:
        return False, 0, 0, float("inf"), f"TriSolveFailed({ex})"

    W_perm = S_mat @ L_inv
    W = np.empty_like(W_perm)
    W[:, perm] = W_perm
    if not np.all(np.isfinite(W)):
        return False, 0, 0, float("inf"), "NonFiniteCongruenceW"

    # Rigorous bound on C = W (G - shift K) W^T = (W G W^T) - shift * (W K W^T)
    CG_hat, EG = triple_bound(W, G, W.T)
    if shift != 0.0:
        CK_hat, EK = triple_bound(W, K, W.T)
        C_hat = CG_hat - shift * CK_hat
        E_C = (
            EG
            + abs(shift) * EK
            + 3.0 * U_FP64 * (np.abs(CG_hat) + abs(shift) * np.abs(CK_hat) + np.abs(C_hat))
        )
    else:
        C_hat = CG_hat
        E_C = EG

    J = np.diag(signs)
    Diff_abs = np.abs(C_hat - J) + E_C + 2.0 * U_FP64 * (np.abs(C_hat) + np.abs(J))
    # ||C - J||_2 <= min(||Diff_abs||_F, ||Diff_abs||_inf)
    bound_fro = (1.0 + 16.0 * n * U_FP64) * float(np.linalg.norm(Diff_abs, "fro"))
    bound_inf = (1.0 + 16.0 * n * U_FP64) * float(np.max(np.sum(Diff_abs, axis=1)))
    bound = min(bound_fro, bound_inf)

    if not np.isfinite(bound) or bound >= 1.0:
        return False, 0, 0, bound, f"InertiaBoundTooLarge({bound:.3e})"

    n_neg = int(np.sum(signs < 0.0))
    n_pos = int(np.sum(signs > 0.0))
    return True, n_neg, n_pos, bound, f"VerifiedLDL(bound={bound:.2e})"


# ---------------------------------------------------------------------------
# Rigorous Gershgorin / Diagonal-Similarity Enclosure + Exact-Rank Deflation
# ---------------------------------------------------------------------------
def certify_gershgorin_block(
    K: np.ndarray,
    G: np.ndarray,
    U_mat: np.ndarray,
    V_mat: np.ndarray,
    strict_sym: bool,
    proven_nullity: int = 0,
    exp_shift: int = 0,
) -> tuple[bool, str, list[CertifiedComponent], dict[str, Any]]:
    """
    Certify all eigenvalues of block (K, G) (scaled by 2^{exp_shift} so true lambda = 2^{exp_shift} / mu)
    using rigorous equivalence-matrix Gershgorin disks on M = (U^T K V)^{-1} (U^T G V).

    Handles:
    - Strictly symmetric blocks: allows overlapping real clusters (all eigenvalues proven real
      by symmetry + K > 0), checks cluster width <= REL_TOL and Davis-Kahan sin(Theta).
    - Near-symmetric / asymmetric blocks: requires every finite component to be a singleton
      (size 1), which mathematically proves reality via complex-conjugate pairing!
    - Exact-Rank + Gershgorin Deflation when proven_nullity > 0: verifies the connected disk
      component containing 0 has EXACT cardinality == proven_nullity, proving all remaining
      n - proven_nullity eigenvalues are strictly nonzero and enclosed!
    """
    n = K.shape[0]
    Ut = U_mat.T
    A_hat, E_A = triple_bound(Ut, K, V_mat)
    B_hat, E_B = triple_bound(Ut, G, V_mat)
    if not (np.all(np.isfinite(A_hat)) and np.all(np.isfinite(E_A)) and
            np.all(np.isfinite(B_hat)) and np.all(np.isfinite(E_B))):
        return False, "NonFiniteTripleProduct", [], {}

    # Invertibility proof for A = U^T K V: ||A - I||_F <= theta_A < 0.5
    Delta_A_abs = np.abs(A_hat - np.eye(n)) + E_A + 2.0 * U_FP64 * (np.abs(A_hat) + np.eye(n))
    theta_A = (1.0 + 16.0 * n * U_FP64) * float(np.linalg.norm(Delta_A_abs, "fro"))
    if not np.isfinite(theta_A) or theta_A >= 0.5:
        return False, f"ANotInvertible(theta={theta_A:.3e})", [], {"theta_A": theta_A}

    diag_A = np.diag(A_hat)
    if np.any(np.abs(diag_A) <= 0.5):
        return False, "BadDiagA", [], {"theta_A": theta_A}

    mu_hat = np.diag(B_hat) / diag_A
    # If proven_nullity > 0, pin the proven_nullity smallest-|mu_hat| centers to exact 0.0
    # (valid because Gershgorin center can be ANY chosen diagonal matrix M_hat!)
    null_mask = np.zeros(n, dtype=bool)
    if proven_nullity > 0:
        null_idx = np.argsort(np.abs(mu_hat))[:proven_nullity]
        null_mask[null_idx] = True
        mu_hat = mu_hat.copy()
        mu_hat[null_idx] = 0.0

    # Exact R = B - A @ diag(mu_hat)
    AM = A_hat * mu_hat[None, :]
    R_bar = (
        np.abs(B_hat - AM)
        + E_B
        + E_A * np.abs(mu_hat)[None, :]
        + 4.0 * U_FP64 * (np.abs(B_hat) + np.abs(AM))
    )

    row_da = (1.0 + 16.0 * n * U_FP64) * np.linalg.norm(Delta_A_abs, axis=1)
    col_r = (1.0 + 16.0 * n * U_FP64) * np.linalg.norm(R_bar, axis=0)
    inv_factor = (1.0 + 16.0 * U_FP64) / (1.0 - theta_A)
    E_M = (1.0 + 16.0 * U_FP64) * (R_bar + inv_factor * np.outer(row_da, col_r))

    # Candidate valid global diagonal similarities S^{-1} M S (row & column Gershgorin)
    scale_floor = max(float(np.max(np.abs(mu_hat))) * 1e-12, 1e-300)
    s_wt = np.maximum(np.abs(mu_hat), scale_floor)
    candidates = [
        ("row", (1.0 + 16.0 * n * U_FP64) * E_M.sum(axis=1)),
        ("col", (1.0 + 16.0 * n * U_FP64) * E_M.sum(axis=0)),
        ("row_scaled", (1.0 + 16.0 * n * U_FP64) * ((E_M * s_wt[None, :]).sum(axis=1) / s_wt)),
        ("col_scaled", (1.0 + 16.0 * n * U_FP64) * ((E_M / s_wt[:, None]).sum(axis=0) * s_wt)),
    ]

    best_attempt = None
    best_fail_reason = "NoValidSimilarity"
    for tag, rad in candidates:
        if not np.all(np.isfinite(rad)):
            continue
        # Build exact connected components by sorting intervals [mu_hat - rad, mu_hat + rad] by left endpoint lo!
        lo_arr = mu_hat - rad
        hi_arr = mu_hat + rad
        # Pad lo/hi by 2 ULPs outward to guarantee conservative enclosure
        lo_arr = lo_arr - 2.0 * U_FP64 * (np.abs(mu_hat) + rad) - ETA_FP64
        hi_arr = hi_arr + 2.0 * U_FP64 * (np.abs(mu_hat) + rad) + ETA_FP64

        order = np.argsort(lo_arr, kind="mergesort")
        raw_comps: list[tuple[list[int], float, float]] = []
        cur_indices = [int(order[0])]
        cur_lo = float(lo_arr[order[0]])
        cur_hi = float(hi_arr[order[0]])
        for k in range(1, n):
            idx = int(order[k])
            if float(lo_arr[idx]) <= cur_hi:
                cur_indices.append(idx)
                cur_hi = max(cur_hi, float(hi_arr[idx]))
            else:
                raw_comps.append((cur_indices, cur_lo, cur_hi))
                cur_indices = [idx]
                cur_lo = float(lo_arr[idx])
                cur_hi = float(hi_arr[idx])
        raw_comps.append((cur_indices, cur_lo, cur_hi))

        # Validate zero component vs proven_nullity
        zero_comps = [c for c in raw_comps if c[1] <= 0.0 <= c[2]]
        if proven_nullity == 0:
            if zero_comps:
                best_fail_reason = f"DiskContainsZero(count={sum(len(c[0]) for c in zero_comps)})"
                continue
        else:
            if len(zero_comps) != 1 or len(zero_comps[0][0]) != proven_nullity:
                z_sz = sum(len(c[0]) for c in zero_comps)
                best_fail_reason = f"ZeroCompMismatch(compSize={z_sz},provenNullity={proven_nullity})"
                continue

        # Validate reality & accuracy on all finite components
        comp_ok = True
        worst_rel = 0.0
        built: list[CertifiedComponent] = []
        for idxs, clo, chi in raw_comps:
            m = len(idxs)
            if clo <= 0.0 <= chi:
                # Proven exact mu = 0 (lambda = inf)
                built.append(CertifiedComponent(
                    block_id=-1, multiplicity=m, kind="inf",
                    mu_lo=0.0, mu_hi=0.0,
                    lam_lo=float("inf"), lam_hi=float("inf"), lam_mid=float("inf"),
                    rel_bound=0.0, mu_str="0", lam_str="infinite",
                ))
                continue

            if not strict_sym and m > 1:
                comp_ok = False
                best_fail_reason = f"NearSymOverlappingCluster(mult={m})"
                break

            # Convert scaled mu in [clo, chi] to true lambda = 2^{exp_shift} / mu
            if clo > 0.0:
                lam_lo = math.ldexp(1.0 / chi, exp_shift) * (1.0 - 4.0 * U_FP64)
                lam_hi = math.ldexp(1.0 / clo, exp_shift) * (1.0 + 4.0 * U_FP64)
            else:
                # clo <= chi < 0 => 1/chi <= 1/clo < 0
                lam_lo = math.ldexp(1.0 / chi, exp_shift) * (1.0 + 4.0 * U_FP64)
                lam_hi = math.ldexp(1.0 / clo, exp_shift) * (1.0 - 4.0 * U_FP64)

            if not (math.isfinite(lam_lo) and math.isfinite(lam_hi)) or lam_lo == 0.0 or lam_hi == 0.0:
                comp_ok = False
                best_fail_reason = "LambdaOverflowOrUnderflow"
                break

            lam_mid = 0.5 * (lam_lo + lam_hi)
            # Worst possible relative error from any point in [lam_lo, lam_hi] to lam_mid
            rel = 0.5 * abs(lam_hi - lam_lo) / min(abs(lam_lo), abs(lam_hi))
            if rel > REL_TOL:
                comp_ok = False
                best_fail_reason = f"RelBoundTooWide({rel:.3e})"
                break

            # Floor straddle check: cannot have lam_lo <= FLOOR < lam_hi
            if lam_lo <= FLOOR < lam_hi:
                comp_ok = False
                best_fail_reason = "FloorStraddle"
                break

            kind = "neg" if lam_hi < 0.0 else ("floor" if lam_hi <= FLOOR else "pos")
            worst_rel = max(worst_rel, rel)
            built.append(CertifiedComponent(
                block_id=-1, multiplicity=m, kind=kind,
                mu_lo=clo, mu_hi=chi,
                lam_lo=lam_lo, lam_hi=lam_hi, lam_mid=lam_mid,
                rel_bound=rel,
                mu_str=f"[{clo:.17e}, {chi:.17e}]",
                lam_str=f"[{lam_lo:.17e}, {lam_hi:.17e}]",
            ))

        if comp_ok:
            if best_attempt is None or worst_rel < best_attempt[0]:
                # Compute Davis-Kahan sin(Theta) bound across separated components (for symmetric case)
                max_sin_theta = 0.0
                if strict_sym and len(raw_comps) > 1:
                    for ci, (idxs_i, lo_i, hi_i) in enumerate(raw_comps):
                        # Certified gap to nearest neighboring component
                        gaps = []
                        for cj, (_, lo_j, hi_j) in enumerate(raw_comps):
                            if ci == cj:
                                continue
                            g = (lo_j - hi_i) if lo_j > hi_i else (lo_i - hi_j)
                            gaps.append(g)
                        min_gap = min(gaps)
                        if min_gap > 0.0:
                            mask_i = np.zeros(n, dtype=bool)
                            mask_i[idxs_i] = True
                            off_block_norm = float(np.linalg.norm(E_M[np.ix_(~mask_i, mask_i)], "fro"))
                            max_sin_theta = max(max_sin_theta, min(1.0, off_block_norm / min_gap))
                best_attempt = (
                    worst_rel,
                    tag,
                    built,
                    {
                        "similarity": tag,
                        "theta_A": theta_A,
                        "worst_rel_bound": worst_rel,
                        "max_comp_mult": max(c.multiplicity for c in built),
                        "max_dk_sin_theta": max_sin_theta,
                    },
                )

    if best_attempt is not None:
        _, tag, built, meta = best_attempt
        return True, f"CertifiedGershgorin({tag},worstRel={meta['worst_rel_bound']:.2e})", built, meta

    return False, best_fail_reason, [], {"theta_A": theta_A}


# ---------------------------------------------------------------------------
# DGGEVX-N Driver & Generalized Schur (ordqz) Separation Diagnostic
# ---------------------------------------------------------------------------
def run_dggevx_n(K: np.ndarray, G: np.ndarray) -> dict[str, Any]:
    n = K.shape[0]
    a = np.array(K, dtype=np.float64, order="F", copy=True)
    b = np.array(G, dtype=np.float64, order="F", copy=True)
    vl = np.empty((n, n), dtype=np.float64, order="F")
    vr = np.empty((n, n), dtype=np.float64, order="F")
    ar = np.zeros(n, dtype=np.float64)
    ai = np.zeros(n, dtype=np.float64)
    beta = np.zeros(n, dtype=np.float64)
    lscale = np.zeros(n, dtype=np.float64)
    rscale = np.zeros(n, dtype=np.float64)
    rconde = np.zeros(n, dtype=np.float64)
    rcondv = np.zeros(n, dtype=np.float64)
    abnrm = ct.c_double(0.0)
    bbnrm = ct.c_double(0.0)
    ilo = ct.c_int(0)
    ihi = ct.c_int(0)

    info = _DGGEVX_FN(
        102,  # LAPACK_COL_MAJOR
        b"N", b"V", b"V", b"B",
        n,
        a.ctypes.data, n,
        b.ctypes.data, n,
        ar.ctypes.data, ai.ctypes.data, beta.ctypes.data,
        vl.ctypes.data, n,
        vr.ctypes.data, n,
        ct.byref(ilo), ct.byref(ihi),
        lscale.ctypes.data, rscale.ctypes.data,
        ct.byref(abnrm), ct.byref(bbnrm),
        rconde.ctypes.data, rcondv.ctypes.data,
    )
    if info != 0:
        raise ArithmeticError(f"DGGEVX_INFO={info}")

    def _unpack(v: np.ndarray) -> np.ndarray:
        if not np.any(ai != 0.0):
            return v
        u = v.astype(np.complex128)
        for j in np.flatnonzero(ai > 0.0):
            u[:, j] = v[:, j] + 1j * v[:, j + 1]
            u[:, j + 1] = u[:, j].conj()
        return u

    return {
        "alpha": ar + 1j * ai,
        "beta": beta,
        "left": _unpack(vl),
        "right": _unpack(vr),
        "rconde": rconde,
        "rcondv": rcondv,
        "abnrm": abnrm.value,
        "bbnrm": bbnrm.value,
    }


def generalized_schur_sep(K: np.ndarray, G: np.ndarray, target_count: int) -> float:
    """
    Compute a Generalized Schur (ordqz) Sylvester-operator separation estimate (dif_l proxy)
    for the lowest target_count positive eigenvalues of (K, G).
    Returns minimum singular value of the 2x2-block generalized Sylvester operator separating
    the leading cluster from the trailing spectrum, or NaN if not applicable.
    """
    n = K.shape[0]
    if target_count <= 0 or target_count >= n:
        return float("nan")
    try:
        AA, BB, alpha, beta, Q, Z = la.ordqz(K, G, sort="rhp", output="real")
        # Identify finite positive roots sorted ascending
        with np.errstate(all="ignore"):
            q = np.where((beta != 0.0) & (np.abs(alpha.imag) == 0.0), alpha.real / beta, np.inf)
        pos_vals = np.sort(q[np.isfinite(q) & (q > FLOOR)])
        if len(pos_vals) <= target_count:
            return float("nan")
        cutoff = 0.5 * (pos_vals[target_count - 1] + pos_vals[target_count])

        def _sel(ar, ai, b):
            out = np.zeros(len(b), dtype=bool)
            for i in range(len(b)):
                if ai[i] == 0.0 and b[i] != 0.0:
                    val = ar[i] / b[i]
                    if FLOOR < val < cutoff:
                        out[i] = True
            return out

        AA, BB, _, _, _, _ = la.ordqz(K, G, sort=_sel, output="real")
        k = target_count
        A11, A22 = AA[:k, :k], AA[k:, k:]
        B11, B22 = BB[:k, :k], BB[k:, k:]
        # Minimum chordal distance between spectra of (A11,B11) and (A22,B22) as fast dif upper/proxy
        # (Exact Kronecker Sylvester SVD only for small n <= 24 to stay O(n^3))
        if n <= 24:
            I1, I2 = np.eye(k), np.eye(n - k)
            M1 = np.kron(I1, A22) - np.kron(A11.T, I2)
            M2 = np.kron(I1, B22) - np.kron(B11.T, I2)
            # Generalized Sylvester: (A11*R - L*A22, B11*R - L*B22)
            Z11 = np.kron(I1, A11)
            Z12 = -np.kron(A22.T, I1)
            Z21 = np.kron(I1, B11)
            Z22 = -np.kron(B22.T, I1)
            # Wait: dimensions of L, R are k x (n-k) -> total 2*k*(n-k)
            S_syl = np.block([
                [np.kron(np.eye(n - k), A11), -np.kron(A22.T, np.eye(k))],
                [np.kron(np.eye(n - k), B11), -np.kron(B22.T, np.eye(k))],
            ])
            svals = la.svdvals(S_syl)
            return float(svals[-1])
        # For larger n, estimate min pairwise chordal separation between (A11,B11) and (A22,B22)
        a1, b1 = la.eig(A11, B11, homogeneous_eigvals=True)[0]
        a2, b2 = la.eig(A22, B22, homogeneous_eigvals=True)[0]
        n1 = np.hypot(np.abs(a1), np.abs(b1))
        n2 = np.hypot(np.abs(a2), np.abs(b2))
        chord = np.abs(a1[:, None] * b2[None, :] - b1[:, None] * a2[None, :]) / (n1[:, None] * n2[None, :])
        return float(np.min(chord))
    except Exception:
        return float("nan")


# ---------------------------------------------------------------------------
# Exact Rational Nullspace & Tier 3 High-Precision Escalation (FLINT)
# ---------------------------------------------------------------------------
def _to_fmpq_mat(a: np.ndarray) -> fmpq_mat:
    return fmpq_mat([[fmpq(*float(v).as_integer_ratio()) for v in row] for row in a])


def _rational_nullspace_float(m_q: fmpq_mat, expected_dim: int) -> np.ndarray:
    u, r = m_q.numer_denom()[0].nullspace()
    if r != expected_dim:
        raise ArithmeticError(f"NullspaceDimMismatch(got={r},expected={expected_dim})")
    rows = m_q.nrows()
    out = np.zeros((rows, expected_dim), dtype=np.float64)
    for j in range(expected_dim):
        mx = max(abs(u[i, j]) for i in range(rows))
        for i in range(rows):
            out[i, j] = float(arb(u[i, j]) / arb(mx))
    return out


def exact_nullity_and_basis(K: np.ndarray, G: np.ndarray, strict_sym: bool) -> tuple[int, bool, Optional[np.ndarray], Optional[np.ndarray]]:
    """
    Compute exact rational nullity of G (and verify chain matrix H = [[G,K],[0,G]] has no
    defective infinite Jordan chain if not strictly symmetric).
    Returns (nullity, no_defective_chain, right_null_basis, left_null_basis).
    """
    n = G.shape[0]
    gq = _to_fmpq_mat(G)
    rg = gq.rank()
    nullity = n - rg
    if nullity == 0:
        return 0, True, None, None
    if not strict_sym:
        # Check chain matrix H = [[G, K], [0, G]] has rank == n + rank(G)
        H = np.block([[G, K], [np.zeros_like(G), G]])
        rh = _to_fmpq_mat(H).rank()
        if rh != n + rg:
            return nullity, False, None, None
    Vr = _rational_nullspace_float(gq, nullity)
    Vl = Vr.copy() if strict_sym else _rational_nullspace_float(gq.transpose(), nullity)
    return nullity, True, Vr, Vl


def _arb_minor_vector(a: arb_mat, b: arb_mat, x: arb) -> np.ndarray:
    n = a.nrows()
    if n == 1:
        return np.ones((1, 1), dtype=np.float64)
    z = b - a * (x.mid() * (1 + arb(2) ** -70))
    y = z.solve(arb_mat(n, 1, [2 ** i for i in range(n)]))
    j = max(range(n), key=lambda i: abs(float(y[i, 0])))
    z = b - a * x
    cols = [i for i in range(n) if i != j]
    for omit in [j] + cols:
        rows = [i for i in range(n) if i != omit]
        try:
            h = arb_mat([[z[r, c] for c in cols] for r in rows]).solve(
                arb_mat([[-z[r, j]] for r in rows])
            )
        except ZeroDivisionError:
            continue
        if all(v.is_finite() and v.rad() < arb("1e-20") for v in h.entries()):
            v = np.ones((n, 1), dtype=np.float64)
            v[cols, 0] = [float(val) for val in h.entries()]
            return v
    raise ArithmeticError("UncertifiedMinor")


def tier3a_rational_block(
    K: np.ndarray, G: np.ndarray, exp_shift: int, strict_sym: bool, budget: CertBudget, deadline: float
) -> tuple[np.ndarray, np.ndarray, np.ndarray, list[CertifiedComponent]]:
    """Exact rational characteristic polynomial certification on exact block (n <= 32)."""
    abort = _check_abort(budget, deadline)
    if abort:
        raise TimeoutError(abort)

    flint_ctx.prec = 384
    n = K.shape[0]
    a, b = _to_fmpq_mat(K), _to_fmpq_mat(G)
    poly = a.solve(b).charpoly()
    roots = poly.complex_roots()
    if sum(m for _, m in roots) != n:
        raise ArithmeticError("CharpolyDegreeMismatch")

    left = np.zeros((n, n), dtype=np.float64)
    right = np.zeros((n, n), dtype=np.float64)
    values: list[float] = []
    comps: list[CertifiedComponent] = []
    null_count = 0

    for z, m in roots:
        abort = _check_abort(budget, deadline)
        if abort:
            raise TimeoutError(abort)
        if not z.imag.contains(0) or z.imag != 0:
            raise ValueError("ComplexSpectrum")
        x = z.real
        c_idx = len(values)
        if x == 0:
            null_count += m
            lam = float("inf")
            for u_q, v_q, dst in [(a, b, right), (a.transpose(), b.transpose(), left)]:
                w = _rational_nullspace_float(v_q, m)
                dst[:, c_idx : c_idx + m] = w
            values.extend([lam] * m)
            comps.append(CertifiedComponent(
                block_id=-1, multiplicity=m, kind="inf",
                mu_lo=0.0, mu_hi=0.0,
                lam_lo=float("inf"), lam_hi=float("inf"), lam_mid=float("inf"),
                rel_bound=0.0, mu_str="0", lam_str="infinite",
            ))
        else:
            if not (x > 0 or x < 0):
                raise ArithmeticError("RootOverlapsZero")
            inv_x = (arb(1) / x) * (arb(2) ** exp_shift)
            if inv_x.rel_accuracy_bits() <= 80:
                raise ArithmeticError("LowAccuracyReciprocal")
            lam = float(inv_x)
            if not (math.isfinite(lam) and lam != 0.0):
                raise ArithmeticError("NonNormalLambda")
            lam_lo = float(inv_x.lower())
            lam_hi = float(inv_x.upper())
            # Exact classification against FLOOR using 384-bit arb
            floor_arb = arb(fmpq(1, 10**12))
            if inv_x < 0:
                kind = "neg"
            elif inv_x <= floor_arb:
                kind = "floor"
            elif inv_x > floor_arb:
                kind = "pos"
            else:
                raise ArithmeticError("FloorStraddleExact")
            for u_q, v_q, dst in [(a, b, right), (a.transpose(), b.transpose(), left)]:
                if m > 1:
                    t = fmpq(*float(x).as_integer_ratio())
                    if poly(t) != 0:
                        raise ArithmeticError("NonRationalMultipleRoot")
                    w = _rational_nullspace_float(v_q - u_q * t, m)
                else:
                    w = _arb_minor_vector(arb_mat(u_q), arb_mat(v_q), x)
                dst[:, c_idx : c_idx + m] = w
            values.extend([lam] * m)
            rel = 0.5 * abs(lam_hi - lam_lo) / min(abs(lam_lo), abs(lam_hi)) if lam_hi != lam_lo else 0.0
            comps.append(CertifiedComponent(
                block_id=-1, multiplicity=m, kind=kind,
                mu_lo=float(x.lower()), mu_hi=float(x.upper()),
                lam_lo=lam_lo, lam_hi=lam_hi, lam_mid=lam,
                rel_bound=rel, mu_str=x.str(34), lam_str=inv_x.str(34),
            ))

    if null_count != n - b.rank():
        raise ArithmeticError("DefectiveInfiniteChain")
    return np.array(values, dtype=np.float64), left, right, comps


def tier3b_ball_block(
    K: np.ndarray, G: np.ndarray, exp_shift: int, bits: int, budget: CertBudget, deadline: float
) -> tuple[np.ndarray, np.ndarray, np.ndarray, list[CertifiedComponent]]:
    """FLINT acb_mat rigorous ball enclosure (160 or 288 bit) for simple real spectrum."""
    abort = _check_abort(budget, deadline)
    if abort:
        raise TimeoutError(abort)

    flint_ctx.prec = bits
    n = K.shape[0]
    a = arb_mat(K.tolist())
    h = arb_mat(G.tolist())
    e, l_raw, r_raw = acb_mat(a.solve(h)).eig(left=True, right=True)
    abort = _check_abort(budget, deadline)
    if abort:
        raise TimeoutError(abort)

    if any(not v.imag.contains(0) for v in e):
        raise ValueError("ComplexSpectrum")

    xs = sorted([v.real for v in e], key=lambda v: v.mid())
    if not all(x < y for x, y in zip(xs, xs[1:])):
        raise ArithmeticError("OverlappingBalls")

    l_mat = acb_mat(a.transpose()).solve(l_raw.transpose())
    left = np.zeros((n, n), dtype=np.float64)
    right = np.zeros((n, n), dtype=np.float64)
    values = np.zeros(n, dtype=np.float64)
    comps: list[CertifiedComponent] = []
    floor_arb = arb(fmpq(1, 10**12))

    for j, z in enumerate(e):
        x = z.real
        if x.contains(0):
            raise ArithmeticError("BallContainsZero")
        inv_x = (arb(1) / x) * (arb(2) ** exp_shift)
        if inv_x.rel_accuracy_bits() <= 55:
            raise ArithmeticError("LowAccuracyBall")
        lam = float(inv_x)
        if not (math.isfinite(lam) and lam != 0.0):
            raise ArithmeticError("NonNormalLambda")
        if inv_x < 0:
            kind = "neg"
        elif inv_x <= floor_arb:
            kind = "floor"
        elif inv_x > floor_arb:
            kind = "pos"
        else:
            raise ArithmeticError("FloorStraddleBall")

        for src, dst in [(r_raw, right), (l_mat, left)]:
            col = [src[i, j] for i in range(n)]
            pivot = max(col, key=lambda v: float(abs(v)))
            col = [v / pivot for v in col]
            if not all(v.imag.contains(0) and v.real.rad() < arb("1e-12") for v in col):
                raise ArithmeticError("VectorBallTooWide")
            dst[:, j] = [float(v.real) for v in col]

        values[j] = lam
        lam_lo = float(inv_x.lower())
        lam_hi = float(inv_x.upper())
        rel = 0.5 * abs(lam_hi - lam_lo) / min(abs(lam_lo), abs(lam_hi)) if lam_hi != lam_lo else 0.0
        comps.append(CertifiedComponent(
            block_id=-1, multiplicity=1, kind=kind,
            mu_lo=float(x.lower()), mu_hi=float(x.upper()),
            lam_lo=lam_lo, lam_hi=lam_hi, lam_mid=lam,
            rel_bound=rel, mu_str=x.str(34), lam_str=inv_x.str(34),
        ))

    return values, left, right, comps


def tier3c_sym_cluster_block(
    K: np.ndarray, G: np.ndarray, exp_shift: int, budget: CertBudget, deadline: float
) -> tuple[np.ndarray, np.ndarray, np.ndarray, list[CertifiedComponent]]:
    """
    Strictly-symmetric-only 288-bit multiple-eigenvalue cluster enclosure.
    NEVER invoked on non-strictly-symmetric pencils.
    """
    if not (np.array_equal(K, K.T) and np.array_equal(G, G.T)):
        raise ValueError("ClusterPathRequiresStrictSymmetry")
    abort = _check_abort(budget, deadline)
    if abort:
        raise TimeoutError(abort)

    # Confirm PD via arb_mat congruence
    ok_pd, why_pd = verify_positive_definite(K)
    if not ok_pd:
        raise ArithmeticError(f"NonPositiveK({why_pd})")

    flint_ctx.prec = 288
    n = K.shape[0]
    a, h = arb_mat(K.tolist()), arb_mat(G.tolist())
    e = acb_mat(a.solve(h)).eig(multiple=True)
    if len(e) != n:
        raise ArithmeticError("ClusterCountMismatch")
    if any((not v.imag.contains(0)) or v.real.contains(0) or v.real.rel_accuracy_bits() <= 55 for v in e):
        raise ArithmeticError("ClusterBallUncertified")

    # Sort by mu descending (or ascending), compute direct vectors via DSYGVD on scaled copy
    e_sorted = sorted(e, key=lambda v: float(v.real.mid()))
    inv_list = [(arb(1) / v.real) * (arb(2) ** exp_shift) for v in e_sorted]
    vals_ball = np.array([float(iv) for iv in inv_list], dtype=np.float64)

    # Compute eigenvectors via DSYGVD in reciprocal order (matches mu ascending)
    diag = np.diag(K)
    sc = np.exp2(-(np.frexp(diag)[1] // 2))
    mu_d, Y = la.eigh(G * sc[:, None] * sc[None, :], K * sc[:, None] * sc[None, :], driver="gvd")
    V = sc[:, None] * Y
    vals_d = np.array([math.ldexp(1.0 / m, exp_shift) for m in mu_d], dtype=np.float64)

    # Verify close agreement with certified balls
    if np.max(np.abs(vals_d / vals_ball - 1.0)) > REL_TOL:
        raise ArithmeticError("ClusterVectorMismatch")

    floor_arb = arb(fmpq(1, 10**12))
    comps: list[CertifiedComponent] = []
    # Merge overlapping intervals into certified clusters
    idx = 0
    while idx < n:
        lo_iv = inv_list[idx]
        hi_iv = inv_list[idx]
        mu_lo = float(e_sorted[idx].real.lower())
        mu_hi = float(e_sorted[idx].real.upper())
        m = 1
        while idx + m < n and float(e_sorted[idx + m].real.lower()) <= mu_hi:
            mu_hi = max(mu_hi, float(e_sorted[idx + m].real.upper()))
            if float(inv_list[idx + m].lower()) < float(lo_iv.lower()):
                lo_iv = inv_list[idx + m]
            if float(inv_list[idx + m].upper()) > float(hi_iv.upper()):
                hi_iv = inv_list[idx + m]
            m += 1
        lam_lo = float(lo_iv.lower())
        lam_hi = float(hi_iv.upper())
        if lam_lo <= FLOOR < lam_hi:
            raise ArithmeticError("FloorStraddleCluster")
        kind = "neg" if lam_hi < 0.0 else ("floor" if lam_hi <= FLOOR else "pos")
        lam_mid = 0.5 * (lam_lo + lam_hi)
        rel = 0.5 * abs(lam_hi - lam_lo) / min(abs(lam_lo), abs(lam_hi)) if lam_hi != lam_lo else 0.0
        comps.append(CertifiedComponent(
            block_id=-1, multiplicity=m, kind=kind,
            mu_lo=mu_lo, mu_hi=mu_hi,
            lam_lo=lam_lo, lam_hi=lam_hi, lam_mid=lam_mid,
            rel_bound=rel,
            mu_str=f"[{mu_lo:.17e}, {mu_hi:.17e}]",
            lam_str=f"[{lam_lo:.17e}, {lam_hi:.17e}]",
        ))
        idx += m

    return vals_ball, V, V, comps


# ---------------------------------------------------------------------------
# Cluster Grouping, Boundary Uncertainty & SVD Rank Verification
# ---------------------------------------------------------------------------
def _cluster_slices(sorted_pos: np.ndarray) -> list[slice]:
    slices: list[slice] = []
    if len(sorted_pos) == 0:
        return slices
    j = 0
    for i in range(1, len(sorted_pos)):
        if sorted_pos[i] == sorted_pos[i - 1]:
            continue
        if abs(sorted_pos[i] - sorted_pos[i - 1]) > CLUSTER_GAP * max(abs(sorted_pos[i]), abs(sorted_pos[i - 1])):
            slices.append(slice(j, i))
            j = i
    slices.append(slice(j, len(sorted_pos)))
    return slices


def _check_cluster_svd_rank(V_pub: np.ndarray, pos_vals: np.ndarray) -> tuple[bool, float]:
    """Verify every cluster in published prefix has full numerical column rank (sigma_min/sigma_max > 1e-12)."""
    min_ratio = 1.0
    V_norm = V_pub / np.linalg.norm(V_pub, axis=0, keepdims=True)
    for sl in _cluster_slices(pos_vals):
        if sl.stop - sl.start <= 1:
            continue
        s = la.svdvals(V_norm[:, sl])
        if s[0] == 0.0 or not np.all(np.isfinite(s)):
            return False, 0.0
        ratio = float(s[-1] / s[0])
        min_ratio = min(min_ratio, ratio)
        if ratio <= RANK_RATIO_TOL:
            return False, ratio
    return True, min_ratio


def _check_boundary_certification(
    pos_comps: list[CertifiedComponent],
    request: int,
) -> tuple[str, int, set[int]]:
    """
    Given all certified positive components (across all blocks), determine whether the
    prefix boundary at `request` is mathematically UNAMBIGUOUS under the certified intervals.

    Returns (status, prefix_count, ambiguous_block_ids):
    - status == "Insufficient": total positive multiplicity < request
    - status == "Certified": exact prefix_count >= request with proven separation from next root
    - status == "AmbiguousBoundary": interval uncertainty straddles the 1e-6 cluster threshold;
      returns the set of block_ids involved at the boundary so they can be escalated!
    """
    # Expand components sorted by lam_mid (and check interval overlap)
    total_pos = sum(c.multiplicity for c in pos_comps)
    if total_pos < request:
        return "Insufficient", total_pos, set()

    # Sort components by lam_lo
    ordered = sorted(pos_comps, key=lambda c: (c.lam_lo, c.lam_hi))

    # Merge any overlapping certified components into super-groups
    groups: list[list[CertifiedComponent]] = []
    cur = [ordered[0]]
    cur_hi = ordered[0].lam_hi
    for comp in ordered[1:]:
        if comp.lam_lo <= cur_hi:
            cur.append(comp)
            cur_hi = max(cur_hi, comp.lam_hi)
        else:
            groups.append(cur)
            cur = [comp]
            cur_hi = comp.lam_hi
    groups.append(cur)

    # Walk groups until cumulative count >= request, then check gap to next group!
    cum = 0
    g_idx = 0
    while g_idx < len(groups):
        cum += sum(c.multiplicity for c in groups[g_idx])
        if cum >= request:
            # Now check if next group could be in the same cluster (within CLUSTER_GAP)
            while g_idx + 1 < len(groups):
                g_cur = groups[g_idx]
                g_nxt = groups[g_idx + 1]
                cur_lo_min = min(c.lam_lo for c in g_cur)
                cur_hi_max = max(c.lam_hi for c in g_cur)
                nxt_lo_min = min(c.lam_lo for c in g_nxt)
                nxt_hi_max = max(c.lam_hi for c in g_nxt)

                # Definitely separated: even closest endpoints exceed CLUSTER_GAP * largest
                definitely_sep = (nxt_lo_min - cur_hi_max) > CLUSTER_GAP * nxt_hi_max
                # Definitely clustered: even farthest endpoints are within CLUSTER_GAP * smallest
                definitely_same = (nxt_hi_max - cur_lo_min) <= CLUSTER_GAP * nxt_lo_min

                if definitely_sep:
                    return "Certified", cum, set()
                if definitely_same:
                    g_idx += 1
                    cum += sum(c.multiplicity for c in groups[g_idx])
                    continue
                # Ambiguous! Interval width straddles 1e-6 cluster threshold
                involved = {c.block_id for c in g_cur} | {c.block_id for c in g_nxt}
                return "AmbiguousBoundary", cum, involved
            return "Certified", cum, set()
        g_idx += 1

    return "Certified", cum, set()


# ---------------------------------------------------------------------------
# Per-Block Tiered Blind Certification
# ---------------------------------------------------------------------------
@dataclass
class _BlockCert:
    block_id: int
    indices: np.ndarray
    tier: str
    method: str
    lambdas: np.ndarray
    left: np.ndarray
    right: np.ndarray
    components: list[CertifiedComponent]
    max_right_res: float
    max_left_res: float
    max_dk_sin_theta: float
    schur_sep: float
    ldl_checks: list[dict[str, Any]]


def _certify_single_block(
    block_id: int,
    indices: np.ndarray,
    K_blk: np.ndarray,
    G_blk: np.ndarray,
    exp_shift: int,
    strict_sym: bool,
    near_sym: bool,
    request_hint: int,
    budget: CertBudget,
    deadline: float,
    attempts: list[AttemptRecord],
    force_tier3: bool = False,
) -> tuple[Optional[_BlockCert], Optional[str]]:
    """
    Certify a single exact connected block through Tier 1 -> Tier 2 -> Tier 3A/3B/3C.
    Returns (_BlockCert, None) on success or (None, refusal_code) on failure/refusal.
    """
    n = K_blk.shape[0]
    abort = _check_abort(budget, deadline)
    if abort:
        return None, abort

    # Exact zero-G block (K already proven PD globally): all n roots are exact infinity!
    if not np.any(G_blk != 0.0):
        t0 = time.perf_counter()
        eye = np.eye(n, dtype=np.float64)
        vals = np.full(n, float("inf"), dtype=np.float64)
        comp = CertifiedComponent(
            block_id=block_id, multiplicity=n, kind="inf",
            mu_lo=0.0, mu_hi=0.0,
            lam_lo=float("inf"), lam_hi=float("inf"), lam_mid=float("inf"),
            rel_bound=0.0, mu_str="0", lam_str="infinite",
        )
        attempts.append(AttemptRecord(
            block_id=block_id, block_order=n, tier="Tier0", method="ExactZeroG",
            outcome="Certified", reason="ZeroGeometricBlock",
            elapsed_ms=(time.perf_counter() - t0) * 1000.0,
        ))
        return _BlockCert(
            block_id=block_id, indices=indices, tier="Tier0", method="ExactZeroG",
            lambdas=vals, left=eye, right=eye, components=[comp],
            max_right_res=0.0, max_left_res=0.0, max_dk_sin_theta=0.0,
            schur_sep=float("nan"), ldl_checks=[],
        ), None

    # Exact 1x1 block: exact closed-form ratio!
    if n == 1 and not force_tier3:
        t0 = time.perf_counter()
        k00 = float(K_blk[0, 0])
        g00 = float(G_blk[0, 0])
        flint_ctx.prec = 256
        lam_q = fmpq(*k00.as_integer_ratio()) / fmpq(*g00.as_integer_ratio())
        if exp_shift > 0:
            lam_q *= fmpq(1 << exp_shift, 1)
        elif exp_shift < 0:
            lam_q /= fmpq(1 << (-exp_shift), 1)
        lam_arb = arb(lam_q)
        lam = float(lam_arb)
        if not (math.isfinite(lam) and lam != 0.0):
            return None, "UnsafeRoot"
        floor_q = fmpq(1, 10**12)
        kind = "neg" if lam_q < 0 else ("floor" if lam_q <= floor_q else "pos")
        comp = CertifiedComponent(
            block_id=block_id, multiplicity=1, kind=kind,
            mu_lo=float((arb(1) / lam_arb * (arb(2) ** exp_shift)).lower()),
            mu_hi=float((arb(1) / lam_arb * (arb(2) ** exp_shift)).upper()),
            lam_lo=float(lam_arb.lower()), lam_hi=float(lam_arb.upper()),
            lam_mid=lam, rel_bound=0.0,
            lam_str=lam_arb.str(34),
        )
        one = np.ones((1, 1), dtype=np.float64)
        attempts.append(AttemptRecord(
            block_id=block_id, block_order=1, tier="Tier1", method="ExactScalar1x1",
            outcome="Certified", reason="ExactScalar",
            elapsed_ms=(time.perf_counter() - t0) * 1000.0,
        ))
        return _BlockCert(
            block_id=block_id, indices=indices, tier="Tier1", method="ExactScalar1x1",
            lambdas=np.array([lam]), left=one, right=one, components=[comp],
            max_right_res=0.0, max_left_res=0.0, max_dk_sin_theta=0.0,
            schur_sep=float("nan"), ldl_checks=[],
        ), None

    # Original-scale block matrices for exact residual verification
    K_orig = np.ldexp(K_blk, exp_shift) if exp_shift != 0 else K_blk
    G_orig = G_blk  # Note: K_orig * phi = lambda * G_orig * phi has same ratio 2^{exp_shift} * K_blk / G_blk!

    # ------------------------------------------------------------------
    # TIER 1: DSYGVD + Online Gershgorin + Independent Verified LDL^T Inertia
    # ------------------------------------------------------------------
    if not force_tier3 and (strict_sym or near_sym):
        t0 = time.perf_counter()
        kbs = 0.5 * (K_blk + K_blk.T)
        gbs = 0.5 * (G_blk + G_blk.T)
        diag = np.diag(kbs)
        try:
            scale = np.exp2(-(np.frexp(diag)[1] // 2))
            ka = kbs * scale[:, None] * scale[None, :]
            ga = gbs * scale[:, None] * scale[None, :]
            mu, Y = la.eigh(ga, ka, driver="gvd")
            V = scale[:, None] * Y
            with np.errstate(all="ignore"):
                lam_cand = np.where(mu != 0.0, np.ldexp(1.0 / mu, exp_shift), np.inf)
            r_right = homogeneous_residual(K_orig, G_orig, lam_cand, V)
            r_left = r_right if strict_sym else homogeneous_residual(K_orig.T, G_orig.T, lam_cand, V)
            max_rr = float(np.nanmax(r_right)) if np.all(np.isfinite(r_right)) else float("inf")
            max_rl = float(np.nanmax(r_left)) if np.all(np.isfinite(r_left)) else float("inf")
            if max_rr > RES_TOL or max_rl > RES_TOL:
                attempts.append(AttemptRecord(
                    block_id=block_id, block_order=n, tier="Tier1", method="DSYGVD",
                    outcome="Escalated", reason=f"ResidualExceeded(r={max_rr:.2e},l={max_rl:.2e})",
                    elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                ))
            else:
                ok_g, why_g, comps, meta = certify_gershgorin_block(
                    K_blk, G_blk, V, V, strict_sym=strict_sym, proven_nullity=0, exp_shift=exp_shift
                )
                if not ok_g:
                    attempts.append(AttemptRecord(
                        block_id=block_id, block_order=n, tier="Tier1", method="DSYGVD+Gershgorin",
                        outcome="Escalated", reason=why_g,
                        elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                        details=meta,
                    ))
                else:
                    # Independent Verified LDL^T Inertia cross-check for strictly symmetric blocks!
                    ldl_ok = True
                    ldl_checks: list[dict[str, Any]] = []
                    if strict_sym and budget.verify_ldl_inertia:
                        # Check shift t = 0 (exact pos/neg inertia) and tail bounds
                        v_ok, n_neg0, n_pos0, bnd0, msg0 = verified_ldl_inertia(K_blk, G_blk, 0.0)
                        exp_neg = sum(c.multiplicity for c in comps if c.kind == "neg")
                        exp_pos = sum(c.multiplicity for c in comps if c.kind in ("pos", "floor"))
                        ldl_checks.append({
                            "block_id": block_id, "shift": 0.0, "label": "zero",
                            "verified": v_ok, "n_neg": n_neg0, "n_pos": n_pos0,
                            "expected_neg": exp_neg, "expected_pos": exp_pos,
                            "bound": bnd0, "msg": msg0,
                        })
                        if (not v_ok) or (n_neg0 != exp_neg) or (n_pos0 != exp_pos):
                            ldl_ok = False
                        else:
                            # Also verify tail bounds t_min < min(mu_lo), t_max > max(mu_hi)
                            mu_min_lo = min(c.mu_lo for c in comps)
                            mu_max_hi = max(c.mu_hi for c in comps)
                            t_lo = mu_min_lo - max(abs(mu_min_lo), 1.0) * 0.5
                            t_hi = mu_max_hi + max(abs(mu_max_hi), 1.0) * 0.5
                            for lbl, sh, exp_n, exp_p in [("tail_lo", t_lo, 0, n), ("tail_hi", t_hi, n, 0)]:
                                ok_t, nn_t, np_t, bnd_t, msg_t = verified_ldl_inertia(K_blk, G_blk, sh)
                                ldl_checks.append({
                                    "block_id": block_id, "shift": sh, "label": lbl,
                                    "verified": ok_t, "n_neg": nn_t, "n_pos": np_t,
                                    "expected_neg": exp_n, "expected_pos": exp_p,
                                    "bound": bnd_t, "msg": msg_t,
                                })
                                if (not ok_t) or (nn_t != exp_n) or (np_t != exp_p):
                                    ldl_ok = False
                    if not ldl_ok:
                        attempts.append(AttemptRecord(
                            block_id=block_id, block_order=n, tier="Tier1", method="DSYGVD+VerifiedLDL",
                            outcome="Escalated", reason="LDLInertiaUnverifiedOrMismatch",
                            elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                        ))
                    else:
                        for c in comps:
                            c.block_id = block_id
                        method_tag = "DSYGVD+Gershgorin+VerifiedLDL" if ldl_checks else "DSYGVD+Gershgorin"
                        attempts.append(AttemptRecord(
                            block_id=block_id, block_order=n, tier="Tier1", method=method_tag,
                            outcome="Certified", reason=why_g,
                            elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                            details=meta,
                        ))
                        return _BlockCert(
                            block_id=block_id, indices=indices, tier="Tier1", method=method_tag,
                            lambdas=lam_cand, left=V, right=V, components=comps,
                            max_right_res=max_rr, max_left_res=max_rl,
                            max_dk_sin_theta=float(meta.get("max_dk_sin_theta", 0.0)),
                            schur_sep=float("nan"), ldl_checks=ldl_checks,
                        ), None
        except Exception as ex:
            attempts.append(AttemptRecord(
                block_id=block_id, block_order=n, tier="Tier1", method="DSYGVD",
                outcome="Escalated", reason=f"Exception({type(ex).__name__}:{ex})",
                elapsed_ms=(time.perf_counter() - t0) * 1000.0,
            ))

    abort = _check_abort(budget, deadline)
    if abort:
        return None, abort

    # ------------------------------------------------------------------
    # TIER 2: DGGEVX-N + Generalized Schur Separation + Exact Nullity + Gershgorin
    # ------------------------------------------------------------------
    if not force_tier3:
        t0 = time.perf_counter()
        try:
            vx = run_dggevx_n(K_blk, G_blk)
            alpha, beta = vx["alpha"], vx["beta"]
            vl, vr = vx["left"], vx["right"]
            if np.any(alpha.imag != 0.0):
                # Do NOT reject immediately as ComplexSpectrum in binary64 without Tier 3 confirmation,
                # because ill-conditioned real pencils can produce spurious complex roundoff!
                attempts.append(AttemptRecord(
                    block_id=block_id, block_order=n, tier="Tier2", method="DGGEVX-N",
                    outcome="Escalated", reason="NonRealCandidatesInDGGEVX",
                    elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                ))
            else:
                ar = alpha.real
                vr_r = vr.real
                vl_r = vl.real
                with np.errstate(all="ignore"):
                    q_blk = np.where((beta == 0.0) & (ar != 0.0), np.inf, ar / beta)
                    lam_cand = np.where(np.isinf(q_blk), np.inf, np.ldexp(q_blk, exp_shift))
                # Check 0/0 or NaN
                if np.any(np.isnan(q_blk)):
                    attempts.append(AttemptRecord(
                        block_id=block_id, block_order=n, tier="Tier2", method="DGGEVX-N",
                        outcome="Escalated", reason="Indeterminate0over0",
                        elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                    ))
                else:
                    # Check if any beta is zero or tiny -> verify exact nullity if n <= max_exact_block_order
                    proven_null = 0
                    null_ok = True
                    has_zero_or_tiny_beta = bool(
                        np.any(beta == 0.0) or np.any(np.abs(beta) <= 1e-12 * np.abs(ar))
                    )
                    if has_zero_or_tiny_beta:
                        if n <= budget.max_exact_block_order:
                            m0, no_chain, v_null, u_null = exact_nullity_and_basis(K_blk, G_blk, strict_sym)
                            if not no_chain:
                                attempts.append(AttemptRecord(
                                    block_id=block_id, block_order=n, tier="Tier2", method="DGGEVX-N+ExactNullity",
                                    outcome="Refused", reason="DefectiveInfiniteChain",
                                    elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                                ))
                                return None, "DefectiveInfiniteChain"
                            proven_null = m0
                            if m0 > 0 and v_null is not None and u_null is not None:
                                # Replace the m0 smallest |beta/alpha| columns with exact rational nullspace basis
                                ratios = np.where(ar != 0.0, np.abs(beta / ar), np.inf)
                                null_cols = np.argsort(ratios)[:m0]
                                vr_r = vr_r.copy()
                                vl_r = vl_r.copy()
                                vr_r[:, null_cols] = v_null
                                vl_r[:, null_cols] = u_null
                                lam_cand = lam_cand.copy()
                                lam_cand[null_cols] = float("inf")
                        else:
                            null_ok = False

                    if not null_ok:
                        attempts.append(AttemptRecord(
                            block_id=block_id, block_order=n, tier="Tier2", method="DGGEVX-N",
                            outcome="Escalated", reason="LargeBlockNearZeroBeta",
                            elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                        ))
                    else:
                        r_right = homogeneous_residual(K_orig, G_orig, lam_cand, vr_r)
                        r_left = homogeneous_residual(K_orig.T, G_orig.T, lam_cand, vl_r)
                        max_rr = float(np.nanmax(r_right)) if np.all(np.isfinite(r_right)) else float("inf")
                        max_rl = float(np.nanmax(r_left)) if np.all(np.isfinite(r_left)) else float("inf")
                        if max_rr > RES_TOL or max_rl > RES_TOL:
                            attempts.append(AttemptRecord(
                                block_id=block_id, block_order=n, tier="Tier2", method="DGGEVX-N",
                                outcome="Escalated", reason=f"ResidualExceeded(r={max_rr:.2e},l={max_rl:.2e})",
                                elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                            ))
                        else:
                            # Biorthonormalize U, V against K_blk so U^T K_blk V ~ I
                            # If proven_null > 1, K-biorthonormalize the null block cleanly too
                            dots = np.sum(vl_r * (K_blk @ vr_r), axis=0)
                            if np.any(np.abs(dots) <= 1e-300) or not np.all(np.isfinite(dots)):
                                attempts.append(AttemptRecord(
                                    block_id=block_id, block_order=n, tier="Tier2", method="DGGEVX-N",
                                    outcome="Escalated", reason="DegenerateBiorthogonalNorm",
                                    elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                                ))
                            else:
                                sc_v = np.sqrt(np.abs(dots))
                                V_bio = vr_r / sc_v[None, :]
                                U_bio = vl_r / (np.sign(dots) * sc_v)[None, :]
                                if proven_null > 1:
                                    # Gram-Schmidt / LU biorthonormalize the nullspace columns
                                    null_cols = np.flatnonzero(np.isinf(lam_cand))
                                    M_null = U_bio[:, null_cols].T @ (K_blk @ V_bio[:, null_cols])
                                    U_bio[:, null_cols] = U_bio[:, null_cols] @ la.inv(M_null).T

                                ok_g, why_g, comps, meta = certify_gershgorin_block(
                                    K_blk, G_blk, U_bio, V_bio,
                                    strict_sym=strict_sym,
                                    proven_nullity=proven_null,
                                    exp_shift=exp_shift,
                                )
                                if ok_g:
                                    # Verify DGGEVX-N candidate counts & values agree with certified Gershgorin intervals!
                                    n_inf_cand = int(np.sum(np.isinf(lam_cand)))
                                    n_inf_cert = sum(c.multiplicity for c in comps if c.kind == "inf")
                                    n_pos_cand = int(np.sum(np.isfinite(lam_cand) & (lam_cand > FLOOR)))
                                    n_pos_cert = sum(c.multiplicity for c in comps if c.kind == "pos")
                                    if n_inf_cand != n_inf_cert or n_pos_cand != n_pos_cert:
                                        ok_g = False
                                        why_g = (
                                            f"CandidateCertCountMismatch("
                                            f"inf:{n_inf_cand}!={n_inf_cert},pos:{n_pos_cand}!={n_pos_cert})"
                                        )
                                if ok_g:
                                    schur_sep = generalized_schur_sep(K_blk, G_blk, min(request_hint, n - 1))
                                    for c in comps:
                                        c.block_id = block_id
                                    mtag = "DGGEVX-N+ExactNullity+Gershgorin" if proven_null > 0 else "DGGEVX-N+Gershgorin"
                                    meta["schur_sep"] = schur_sep
                                    meta["proven_nullity"] = proven_null
                                    attempts.append(AttemptRecord(
                                        block_id=block_id, block_order=n, tier="Tier2", method=mtag,
                                        outcome="Certified", reason=why_g,
                                        elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                                        details=meta,
                                    ))
                                    return _BlockCert(
                                        block_id=block_id, indices=indices, tier="Tier2", method=mtag,
                                        lambdas=lam_cand, left=U_bio, right=V_bio, components=comps,
                                        max_right_res=max_rr, max_left_res=max_rl,
                                        max_dk_sin_theta=float(meta.get("max_dk_sin_theta", 0.0)),
                                        schur_sep=schur_sep, ldl_checks=[],
                                    ), None
                                else:
                                    attempts.append(AttemptRecord(
                                        block_id=block_id, block_order=n, tier="Tier2", method="DGGEVX-N+Gershgorin",
                                        outcome="Escalated", reason=why_g,
                                        elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                                        details=meta,
                                    ))
        except Exception as ex:
            attempts.append(AttemptRecord(
                block_id=block_id, block_order=n, tier="Tier2", method="DGGEVX-N",
                outcome="Escalated", reason=f"Exception({type(ex).__name__}:{ex})",
                elapsed_ms=(time.perf_counter() - t0) * 1000.0,
            ))

    # ------------------------------------------------------------------
    # TIER 3: Budgeted & Timed High-Precision / Exact Escalation
    # ------------------------------------------------------------------
    abort = _check_abort(budget, deadline)
    if abort:
        return None, abort

    if not budget.allow_tier3:
        attempts.append(AttemptRecord(
            block_id=block_id, block_order=n, tier="Tier3", method="Disabled",
            outcome="Refused", reason="Tier3EscalationDisabledByBudget",
            elapsed_ms=0.0,
        ))
        return None, "EscalationBudgetRefused"

    if n > budget.max_ball_order:
        attempts.append(AttemptRecord(
            block_id=block_id, block_order=n, tier="Tier3", method="BudgetCheck",
            outcome="Refused", reason=f"BlockOrderExceedsTier3Budget({n}>{budget.max_ball_order})",
            elapsed_ms=0.0,
        ))
        return None, "BudgetExceeded"

    # Tier 3A: Exact Rational Characteristic Polynomial (n <= max_exact_block_order)
    if n <= budget.max_exact_block_order:
        t0 = time.perf_counter()
        try:
            vals, l_mat, r_mat, comps = tier3a_rational_block(K_blk, G_blk, exp_shift, strict_sym, budget, deadline)
            r_right = homogeneous_residual(K_orig, G_orig, vals, r_mat)
            r_left = homogeneous_residual(K_orig.T, G_orig.T, vals, l_mat)
            max_rr = float(np.nanmax(r_right)) if np.all(np.isfinite(r_right)) else float("inf")
            max_rl = float(np.nanmax(r_left)) if np.all(np.isfinite(r_left)) else float("inf")
            if max_rr > RES_TOL or max_rl > RES_TOL:
                raise ArithmeticError(f"RationalResidualTooHigh(r={max_rr:.2e},l={max_rl:.2e})")
            for c in comps:
                c.block_id = block_id
            attempts.append(AttemptRecord(
                block_id=block_id, block_order=n, tier="Tier3A", method="Rational384",
                outcome="Certified", reason="ExactCharpolyAndNullspace",
                elapsed_ms=(time.perf_counter() - t0) * 1000.0,
            ))
            return _BlockCert(
                block_id=block_id, indices=indices, tier="Tier3A", method="Rational384",
                lambdas=vals, left=l_mat, right=r_mat, components=comps,
                max_right_res=max_rr, max_left_res=max_rl, max_dk_sin_theta=0.0,
                schur_sep=float("nan"), ldl_checks=[],
            ), None
        except TimeoutError as ex:
            attempts.append(AttemptRecord(
                block_id=block_id, block_order=n, tier="Tier3A", method="Rational384",
                outcome="Refused", reason=str(ex),
                elapsed_ms=(time.perf_counter() - t0) * 1000.0,
            ))
            return None, str(ex)
        except ValueError as ex:
            if str(ex) == "ComplexSpectrum":
                attempts.append(AttemptRecord(
                    block_id=block_id, block_order=n, tier="Tier3A", method="Rational384",
                    outcome="Refused", reason="ComplexSpectrum",
                    elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                ))
                return None, "ComplexSpectrum"
            attempts.append(AttemptRecord(
                block_id=block_id, block_order=n, tier="Tier3A", method="Rational384",
                outcome="Escalated", reason=str(ex),
                elapsed_ms=(time.perf_counter() - t0) * 1000.0,
            ))
        except Exception as ex:
            if "DefectiveInfiniteChain" in str(ex):
                attempts.append(AttemptRecord(
                    block_id=block_id, block_order=n, tier="Tier3A", method="Rational384",
                    outcome="Refused", reason="DefectiveInfiniteChain",
                    elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                ))
                return None, "DefectiveInfiniteChain"
            attempts.append(AttemptRecord(
                block_id=block_id, block_order=n, tier="Tier3A", method="Rational384",
                outcome="Escalated", reason=f"{type(ex).__name__}:{ex}",
                elapsed_ms=(time.perf_counter() - t0) * 1000.0,
            ))

    # Tier 3B: FLINT acb_mat Ball Enclosure (160 bit -> 288 bit)
    for bits in (160, 288):
        abort = _check_abort(budget, deadline)
        if abort:
            return None, abort
        t0 = time.perf_counter()
        try:
            vals, l_mat, r_mat, comps = tier3b_ball_block(K_blk, G_blk, exp_shift, bits, budget, deadline)
            r_right = homogeneous_residual(K_orig, G_orig, vals, r_mat)
            r_left = homogeneous_residual(K_orig.T, G_orig.T, vals, l_mat)
            max_rr = float(np.nanmax(r_right)) if np.all(np.isfinite(r_right)) else float("inf")
            max_rl = float(np.nanmax(r_left)) if np.all(np.isfinite(r_left)) else float("inf")
            if max_rr > RES_TOL or max_rl > RES_TOL:
                raise ArithmeticError(f"BallResidualTooHigh(r={max_rr:.2e},l={max_rl:.2e})")
            for c in comps:
                c.block_id = block_id
            attempts.append(AttemptRecord(
                block_id=block_id, block_order=n, tier="Tier3B", method=f"Ball{bits}",
                outcome="Certified", reason=f"CertifiedBall{bits}",
                elapsed_ms=(time.perf_counter() - t0) * 1000.0,
            ))
            return _BlockCert(
                block_id=block_id, indices=indices, tier="Tier3B", method=f"Ball{bits}",
                lambdas=vals, left=l_mat, right=r_mat, components=comps,
                max_right_res=max_rr, max_left_res=max_rl, max_dk_sin_theta=0.0,
                schur_sep=float("nan"), ldl_checks=[],
            ), None
        except TimeoutError as ex:
            attempts.append(AttemptRecord(
                block_id=block_id, block_order=n, tier="Tier3B", method=f"Ball{bits}",
                outcome="Refused", reason=str(ex),
                elapsed_ms=(time.perf_counter() - t0) * 1000.0,
            ))
            return None, str(ex)
        except ValueError as ex:
            if str(ex) == "ComplexSpectrum":
                attempts.append(AttemptRecord(
                    block_id=block_id, block_order=n, tier="Tier3B", method=f"Ball{bits}",
                    outcome="Refused", reason="ComplexSpectrum",
                    elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                ))
                return None, "ComplexSpectrum"
            attempts.append(AttemptRecord(
                block_id=block_id, block_order=n, tier="Tier3B", method=f"Ball{bits}",
                outcome="Escalated", reason=str(ex),
                elapsed_ms=(time.perf_counter() - t0) * 1000.0,
            ))
        except Exception as ex:
            attempts.append(AttemptRecord(
                block_id=block_id, block_order=n, tier="Tier3B", method=f"Ball{bits}",
                outcome="Escalated", reason=f"{type(ex).__name__}:{ex}",
                elapsed_ms=(time.perf_counter() - t0) * 1000.0,
            ))

    # Tier 3C: Strictly-Symmetric-Only 288-bit Multiple Cluster Enclosure
    if strict_sym:
        abort = _check_abort(budget, deadline)
        if abort:
            return None, abort
        t0 = time.perf_counter()
        try:
            vals, l_mat, r_mat, comps = tier3c_sym_cluster_block(K_blk, G_blk, exp_shift, budget, deadline)
            r_right = homogeneous_residual(K_orig, G_orig, vals, r_mat)
            max_rr = float(np.nanmax(r_right)) if np.all(np.isfinite(r_right)) else float("inf")
            if max_rr > RES_TOL:
                raise ArithmeticError(f"ClusterResidualTooHigh({max_rr:.2e})")
            for c in comps:
                c.block_id = block_id
            attempts.append(AttemptRecord(
                block_id=block_id, block_order=n, tier="Tier3C", method="SymCluster288",
                outcome="Certified", reason="CertifiedStrictSymCluster288",
                elapsed_ms=(time.perf_counter() - t0) * 1000.0,
            ))
            return _BlockCert(
                block_id=block_id, indices=indices, tier="Tier3C", method="SymCluster288",
                lambdas=vals, left=l_mat, right=r_mat, components=comps,
                max_right_res=max_rr, max_left_res=max_rr, max_dk_sin_theta=0.0,
                schur_sep=float("nan"), ldl_checks=[],
            ), None
        except TimeoutError as ex:
            return None, str(ex)
        except Exception as ex:
            attempts.append(AttemptRecord(
                block_id=block_id, block_order=n, tier="Tier3C", method="SymCluster288",
                outcome="Refused", reason=f"{type(ex).__name__}:{ex}",
                elapsed_ms=(time.perf_counter() - t0) * 1000.0,
            ))

    return None, "UncertifiedSpectrum"


# ---------------------------------------------------------------------------
# Public Blind Entry Point: certify_pencil(K, G, request, budget)
# ---------------------------------------------------------------------------
def certify_pencil(
    K: np.ndarray,
    G: np.ndarray,
    request: int,
    budget: Optional[CertBudget] = None,
) -> CertResult:
    """
    Blind online certification of dense binary64 pencil K * phi = lambda * G * phi.
    Accepts ONLY (K, G, request, budget). No case names, no reference lookups.
    """
    t_start = time.perf_counter()
    budget = budget or CertBudget()
    deadline = t_start + budget.timeout_s
    attempts: list[AttemptRecord] = []

    def _refuse(
        status: str,
        reason: str,
        order: int = 0,
        k_sha: str = "",
        g_sha: str = "",
        sym_cls: str = "Unknown",
        k_asym: float = 0.0,
        g_asym: float = 0.0,
        k_pd: bool = False,
        blk_orders: Optional[list[int]] = None,
    ) -> CertResult:
        return CertResult(
            status=status,
            reason=reason,
            order=order,
            request=request,
            k_sha256=k_sha,
            g_sha256=g_sha,
            symmetry_class=sym_cls,
            k_asym_rel=k_asym,
            g_asym_rel=g_asym,
            k_positive_definite=k_pd,
            block_orders=blk_orders or [],
            route_summary=f"Refused:{status}",
            highest_tier="Tier0" if not attempts else max(a.tier for a in attempts),
            attempts=attempts,
            elapsed_ms=(time.perf_counter() - t_start) * 1000.0,
            peak_wset_bytes=_peak_wset(),
        )

    # 0A: Pre-cancellation / timeout
    abort = _check_abort(budget, deadline)
    if abort:
        return _refuse(abort, f"PreCheck{abort}")

    # 0B: Shape, dtype & request validation
    K = np.asarray(K, dtype=np.float64)
    G = np.asarray(G, dtype=np.float64)
    if K.ndim != 2 or G.ndim != 2 or K.shape != G.shape or K.shape[0] != K.shape[1] or K.shape[0] < 1:
        return _refuse("InvalidInput", f"InvalidShapes(K={K.shape},G={G.shape})")
    n = K.shape[0]
    if request < 1:
        return _refuse("InvalidInput", f"InvalidRequest({request})", order=n)

    k_sha = matrix_sha256(K)
    g_sha = matrix_sha256(G)

    # 0C: Order & Memory Budget Guards
    if n > budget.max_order:
        return _refuse("BudgetExceeded", f"OrderExceedsBudget({n}>{budget.max_order})", order=n, k_sha=k_sha, g_sha=g_sha)
    est_bytes = _estimate_dense_bytes(n)
    if est_bytes > budget.max_memory_bytes:
        return _refuse(
            "BudgetExceeded", f"MemoryEstimateExceedsBudget({est_bytes}>{budget.max_memory_bytes})",
            order=n, k_sha=k_sha, g_sha=g_sha,
        )

    # 0D: Finiteness Guard
    if not (np.all(np.isfinite(K)) and np.all(np.isfinite(G))):
        return _refuse("NonFinite", "NonFiniteEntryInKOrG", order=n, k_sha=k_sha, g_sha=g_sha)

    # 0E: Symmetry Audit (NEVER overwrite original counts with averaged copy)
    k_strict = bool(np.array_equal(K, K.T))
    g_strict = bool(np.array_equal(G, G.T))
    k_max = float(np.max(np.abs(K)))
    g_max = float(np.max(np.abs(G)))
    k_asym_max = 0.0 if k_strict else float(np.max(np.abs(K - K.T)))
    g_asym_max = 0.0 if g_strict else float(np.max(np.abs(G - G.T)))
    if k_strict or k_max == 0.0:
        k_asym_rel = 0.0
    else:
        ek_tmp = int(np.frexp(k_max)[1])
        Kt = np.ldexp(K, -ek_tmp)
        k_asym_rel = float(np.linalg.norm(Kt - Kt.T, "fro") / np.linalg.norm(Kt, "fro"))
    if g_strict or g_max == 0.0:
        g_asym_rel = 0.0
    else:
        eg_tmp = int(np.frexp(g_max)[1])
        Gt = np.ldexp(G, -eg_tmp)
        g_asym_rel = float(np.linalg.norm(Gt - Gt.T, "fro") / np.linalg.norm(Gt, "fro"))

    if k_strict and g_strict:
        sym_cls = "StrictSymmetric"
    elif (k_asym_max <= SYM_TOL * max(k_max, 1.0)) and (g_asym_max <= SYM_TOL * max(g_max, 1.0)):
        sym_cls = "NearSymmetric"
    else:
        sym_cls = "Asymmetric"

    if sym_cls == "Asymmetric" and not budget.allow_asymmetric:
        return _refuse(
            "Asymmetry", f"AsymmetryExceedsTol(k={k_asym_rel:.2e},g={g_asym_rel:.2e})",
            order=n, k_sha=k_sha, g_sha=g_sha, sym_cls=sym_cls, k_asym=k_asym_rel, g_asym=g_asym_rel,
        )

    # 0F: Lossless Binary Power Scaling
    if k_max == 0.0:
        # Check common nullspace: K == 0 => if G singular -> SingularPencil, else NonPositiveK
        if n <= budget.max_exact_block_order and _to_fmpq_mat(G).rank() < n:
            return _refuse("SingularPencil", "ZeroKAndSingularG", order=n, k_sha=k_sha, g_sha=g_sha, sym_cls=sym_cls)
        return _refuse("NonPositiveK", "ZeroElasticStiffnessK", order=n, k_sha=k_sha, g_sha=g_sha, sym_cls=sym_cls)

    ek = int(np.frexp(k_max)[1])
    eg = int(np.frexp(g_max)[1]) if g_max > 0.0 else 0
    Ks = np.ldexp(K, -ek)
    Gs = np.ldexp(G, -eg) if g_max > 0.0 else np.zeros_like(G)
    if not (np.array_equal(np.ldexp(Ks, ek), K) and (g_max == 0.0 or np.array_equal(np.ldexp(Gs, eg), G))):
        return _refuse(
            "ScaleLoss", "BinaryScalingUnderflowLoss",
            order=n, k_sha=k_sha, g_sha=g_sha, sym_cls=sym_cls, k_asym=k_asym_rel, g_asym=g_asym_rel,
        )
    exp_shift = ek - eg

    # 0G: Global K Positive Definiteness & SmallPivot Safety Guard (MUST run BEFORE block splitting!)
    Ks_sym = Ks if k_strict else 0.5 * (Ks + Ks.T)
    Ks_asym_fro = 0.0 if k_strict else float(np.linalg.norm(Ks - Ks_sym, "fro"))

    if sym_cls != "Asymmetric":
        ok_pd, why_pd = verify_positive_definite(Ks_sym, asym_fro=Ks_asym_fro)
        if not ok_pd:
            # Distinguish SingularPencil (common nullspace ker(K) cap ker(G) != 0) from NonPositiveK
            if n <= budget.max_exact_block_order:
                stacked_rank = _to_fmpq_mat(np.vstack((Ks, Gs))).rank()
                if stacked_rank < n:
                    return _refuse(
                        "SingularPencil", f"CommonNullspace(rank={stacked_rank}<{n})",
                        order=n, k_sha=k_sha, g_sha=g_sha, sym_cls=sym_cls, k_asym=k_asym_rel, g_asym=g_asym_rel,
                    )
            else:
                # Numerical SVD probe for common nullspace on large matrices
                s_st = la.svdvals(np.vstack((Ks, Gs)))
                if s_st[-1] <= 1e-14 * s_st[0]:
                    return _refuse(
                        "SingularPencil", f"SuspectedCommonNullspace(svRatio={s_st[-1]/s_st[0]:.2e})",
                        order=n, k_sha=k_sha, g_sha=g_sha, sym_cls=sym_cls, k_asym=k_asym_rel, g_asym=g_asym_rel,
                    )
            return _refuse(
                "NonPositiveK", f"KNotPositiveDefinite({why_pd})",
                order=n, k_sha=k_sha, g_sha=g_sha, sym_cls=sym_cls, k_asym=k_asym_rel, g_asym=g_asym_rel,
            )

        # Global SmallPivot / near-mechanism guard: lambda_min(Ks_sym) > 1e-12 * ||Ks_sym||_inf
        k_inf = float(np.linalg.norm(Ks_sym, np.inf))
        shifted = Ks_sym.copy()
        shifted[np.diag_indices(n)] -= SMALL_PIVOT_TOL * k_inf
        try:
            la.cholesky(shifted, lower=True, check_finite=False)
        except la.LinAlgError:
            return _refuse(
                "SmallPivot", f"UnsafeElasticSpectralLowerBound(tol={SMALL_PIVOT_TOL:.0e})",
                order=n, k_sha=k_sha, g_sha=g_sha, sym_cls=sym_cls, k_asym=k_asym_rel, g_asym=g_asym_rel, k_pd=True,
            )
    else:
        # General asymmetric mode: verify K is nonsingular (else check SingularPencil vs NonPositiveK)
        if n <= budget.max_exact_block_order:
            rk = _to_fmpq_mat(Ks).rank()
            if rk < n:
                r_st = _to_fmpq_mat(np.vstack((Ks, Gs))).rank()
                code = "SingularPencil" if r_st < n else "NonPositiveK"
                return _refuse(
                    code, f"AsymmetricSingularK(rankK={rk},rankStack={r_st})",
                    order=n, k_sha=k_sha, g_sha=g_sha, sym_cls=sym_cls, k_asym=k_asym_rel, g_asym=g_asym_rel,
                )

    # 0H: Exact Nonzero Structural Connected-Component Decomposition (ZERO threshold dropping!)
    adj = (Ks != 0.0) | (Ks.T != 0.0) | (Gs != 0.0) | (Gs.T != 0.0)
    nb, labels = connected_components(adj, directed=False)
    block_indices = [np.flatnonzero(labels == b) for b in range(nb)]
    block_orders = [int(len(ix)) for ix in block_indices]

    # Certify each exact block independently
    block_certs: list[_BlockCert] = []
    for b_id, ix in enumerate(block_indices):
        kb = Ks[np.ix_(ix, ix)]
        gb = Gs[np.ix_(ix, ix)]
        b_strict = bool(np.array_equal(kb, kb.T) and np.array_equal(gb, gb.T))
        b_near = (not b_strict) and (sym_cls == "NearSymmetric")
        bc, err = _certify_single_block(
            block_id=b_id, indices=ix, K_blk=kb, G_blk=gb,
            exp_shift=exp_shift, strict_sym=b_strict, near_sym=b_near,
            request_hint=request, budget=budget, deadline=deadline, attempts=attempts,
        )
        if err is not None or bc is None:
            return _refuse(
                err or "UncertifiedSpectrum", f"Block{b_id}Failed({err})",
                order=n, k_sha=k_sha, g_sha=g_sha, sym_cls=sym_cls,
                k_asym=k_asym_rel, g_asym=g_asym_rel, k_pd=(sym_cls != "Asymmetric"),
                blk_orders=block_orders,
            )
        block_certs.append(bc)

    # ------------------------------------------------------------------
    # Global Cross-Block Assembly & Prefix Boundary Certification
    # ------------------------------------------------------------------
    for _pass in range(2):
        all_comps = [c for bc in block_certs for c in bc.components]
        pos_comps = [c for c in all_comps if c.kind == "pos"]
        bnd_status, prefix_count, ambig_blocks = _check_boundary_certification(pos_comps, request)
        if bnd_status != "AmbiguousBoundary":
            break
        # Escalate only the blocks straddling the cross-block cluster boundary to Tier 3!
        for b_id in sorted(ambig_blocks):
            ix = block_indices[b_id]
            kb = Ks[np.ix_(ix, ix)]
            gb = Gs[np.ix_(ix, ix)]
            b_strict = bool(np.array_equal(kb, kb.T) and np.array_equal(gb, gb.T))
            b_near = (not b_strict) and (sym_cls == "NearSymmetric")
            bc, err = _certify_single_block(
                block_id=b_id, indices=ix, K_blk=kb, G_blk=gb,
                exp_shift=exp_shift, strict_sym=b_strict, near_sym=b_near,
                request_hint=request, budget=budget, deadline=deadline,
                attempts=attempts, force_tier3=True,
            )
            if err is not None or bc is None:
                return _refuse(
                    err or "AmbiguousClusterBoundary", f"BoundaryEscalationFailed(block={b_id},{err})",
                    order=n, k_sha=k_sha, g_sha=g_sha, sym_cls=sym_cls,
                    k_asym=k_asym_rel, g_asym=g_asym_rel, k_pd=(sym_cls != "Asymmetric"),
                    blk_orders=block_orders,
                )
            block_certs[b_id] = bc
    else:
        return _refuse(
            "AmbiguousClusterBoundary", "PrefixClusterBoundaryRemainsAmbiguousAfterEscalation",
            order=n, k_sha=k_sha, g_sha=g_sha, sym_cls=sym_cls,
            k_asym=k_asym_rel, g_asym=g_asym_rel, k_pd=(sym_cls != "Asymmetric"),
            blk_orders=block_orders,
        )

    # Assemble global vectors and eigenvalues
    full_lambdas = np.zeros(n, dtype=np.float64)
    full_right = np.zeros((n, n), dtype=np.float64)
    full_left = np.zeros((n, n), dtype=np.float64)
    col = 0
    for bc in block_certs:
        m = len(bc.indices)
        full_lambdas[col : col + m] = bc.lambdas
        full_right[bc.indices, col : col + m] = bc.right
        full_left[bc.indices, col : col + m] = bc.left
        col += m

    all_comps = [c for bc in block_certs for c in bc.components]
    pos_count = sum(c.multiplicity for c in all_comps if c.kind == "pos")
    neg_count = sum(c.multiplicity for c in all_comps if c.kind == "neg")
    inf_count = sum(c.multiplicity for c in all_comps if c.kind == "inf")
    floor_count = sum(c.multiplicity for c in all_comps if c.kind == "floor")
    assert pos_count + neg_count + inf_count + floor_count == n, "Spectrum count conservation violated!"

    max_rr = max(bc.max_right_res for bc in block_certs)
    max_rl = max(bc.max_left_res for bc in block_certs)
    max_dk = max(bc.max_dk_sin_theta for bc in block_certs)
    schur_vals = [bc.schur_sep for bc in block_certs if math.isfinite(bc.schur_sep)]
    min_schur = min(schur_vals) if schur_vals else float("nan")
    ldl_all = [chk for bc in block_certs for chk in bc.ldl_checks]

    tiers_used = sorted({bc.tier for bc in block_certs})
    methods_used = sorted({bc.method for bc in block_certs})
    highest_tier = tiers_used[-1]
    route_summary = "+".join(methods_used)

    # Check InsufficientRoots
    if bnd_status == "Insufficient":
        return CertResult(
            status="InsufficientRoots",
            reason=f"CertifiedFullSpectrumHasOnly{pos_count}PositiveRoots(request={request})",
            order=n, request=request, k_sha256=k_sha, g_sha256=g_sha,
            symmetry_class=sym_cls, k_asym_rel=k_asym_rel, g_asym_rel=g_asym_rel,
            k_positive_definite=(sym_cls != "Asymmetric"), block_orders=block_orders,
            route_summary=route_summary, highest_tier=highest_tier,
            pos_count=pos_count, neg_count=neg_count, inf_count=inf_count, floor_count=floor_count,
            published_count=0,
            full_lambdas=full_lambdas, full_right_vectors=full_right, full_left_vectors=full_left,
            components=all_comps,
            max_right_residual=max_rr, max_left_residual=max_rl,
            max_dk_sin_theta=max_dk, schur_min_sep=min_schur,
            ldl_inertia_checks=ldl_all, attempts=attempts,
            elapsed_ms=(time.perf_counter() - t_start) * 1000.0,
            peak_wset_bytes=_peak_wset(),
        )

    # Extract exact certified prefix (with complete boundary cluster)
    pos_idx = np.flatnonzero(np.isfinite(full_lambdas) & (full_lambdas > FLOOR))
    pos_idx = pos_idx[np.argsort(full_lambdas[pos_idx], kind="mergesort")]
    if len(pos_idx) != pos_count:
        return _refuse(
            "ClassificationMismatch", f"FloatPosCount({len(pos_idx)})!=CertifiedPosCount({pos_count})",
            order=n, k_sha=k_sha, g_sha=g_sha, sym_cls=sym_cls,
            k_asym=k_asym_rel, g_asym=g_asym_rel, k_pd=(sym_cls != "Asymmetric"),
            blk_orders=block_orders,
        )

    pub_idx = pos_idx[:prefix_count]
    pub_lambdas = full_lambdas[pub_idx]
    pub_vectors = full_right[:, pub_idx]
    # Normalize published eigenvectors to unit Euclidean norm
    pub_norms = np.linalg.norm(pub_vectors, axis=0, keepdims=True)
    if np.any(pub_norms == 0.0) or not np.all(np.isfinite(pub_norms)):
        return _refuse("InvalidVector", "ZeroOrNonFinitePublishedVector", order=n, k_sha=k_sha, g_sha=g_sha)
    pub_vectors = pub_vectors / pub_norms

    # Global original-coordinate residual verification on published prefix
    pub_res = homogeneous_residual(K, G, pub_lambdas, pub_vectors)
    max_pub_res = float(np.nanmax(pub_res)) if np.all(np.isfinite(pub_res)) else float("inf")
    if max_pub_res > RES_TOL:
        return _refuse(
            "ResidualFailure", f"PublishedPrefixResidualExceeded({max_pub_res:.2e})",
            order=n, k_sha=k_sha, g_sha=g_sha, sym_cls=sym_cls,
            k_asym=k_asym_rel, g_asym=g_asym_rel, k_pd=(sym_cls != "Asymmetric"),
            blk_orders=block_orders,
        )

    # Global SVD rank check on every cluster in published prefix
    rank_ok, min_svd_ratio = _check_cluster_svd_rank(pub_vectors, pub_lambdas)
    if not rank_ok:
        return _refuse(
            "ClusterRankDeficient", f"PublishedClusterRankFailed(minSvdRatio={min_svd_ratio:.2e})",
            order=n, k_sha=k_sha, g_sha=g_sha, sym_cls=sym_cls,
            k_asym=k_asym_rel, g_asym=g_asym_rel, k_pd=(sym_cls != "Asymmetric"),
            blk_orders=block_orders,
        )

    # Independent Verified LDL^T Inertia check at global prefix cut (for strictly symmetric pencils with remaining pos roots!)
    if sym_cls == "StrictSymmetric" and budget.verify_ldl_inertia and prefix_count < pos_count:
        lam_last = float(pub_lambdas[-1])
        lam_next = float(full_lambdas[pos_idx[prefix_count]])
        # Shift in scaled reciprocal coordinates: mu_cut = 2^{exp_shift} / lam_cut
        lam_cut = 0.5 * (lam_last + lam_next)
        mu_cut = math.ldexp(1.0 / lam_cut, exp_shift)
        # Count across blocks: mu > mu_cut <=> 0 < lambda < lam_cut => exact count == prefix_count!
        total_above = 0
        cut_ok = True
        for b_id, ix in enumerate(block_indices):
            kb = Ks[np.ix_(ix, ix)]
            gb = Gs[np.ix_(ix, ix)]
            ok_c, nn_c, np_c, bnd_c, msg_c = verified_ldl_inertia(kb, gb, mu_cut)
            ldl_all.append({
                "block_id": b_id, "shift": mu_cut, "label": "prefix_cut",
                "verified": ok_c, "n_neg": nn_c, "n_pos": np_c,
                "bound": bnd_c, "msg": msg_c,
            })
            if not ok_c:
                cut_ok = False
                break
            total_above += np_c
        # Only strictly enforce when no floor roots exist above mu_cut (floor roots have mu >= 2^{exp_shift}/1e-12 > mu_cut)
        expected_above = prefix_count + floor_count
        if cut_ok and total_above != expected_above:
            return _refuse(
                "InertiaPrefixMismatch", f"LDLPrefixCutCount({total_above})!=Expected({expected_above})",
                order=n, k_sha=k_sha, g_sha=g_sha, sym_cls=sym_cls,
                k_asym=k_asym_rel, g_asym=g_asym_rel, k_pd=True, blk_orders=block_orders,
            )

    return CertResult(
        status="Certified",
        reason=f"FullSpectrumAndCompletePrefixCertified({route_summary})",
        order=n, request=request, k_sha256=k_sha, g_sha256=g_sha,
        symmetry_class=sym_cls, k_asym_rel=k_asym_rel, g_asym_rel=g_asym_rel,
        k_positive_definite=(sym_cls != "Asymmetric"), block_orders=block_orders,
        route_summary=route_summary, highest_tier=highest_tier,
        pos_count=pos_count, neg_count=neg_count, inf_count=inf_count, floor_count=floor_count,
        published_count=len(pub_lambdas),
        published_lambdas=pub_lambdas, published_vectors=pub_vectors,
        full_lambdas=full_lambdas, full_right_vectors=full_right, full_left_vectors=full_left,
        components=all_comps,
        max_right_residual=max_rr, max_left_residual=max_rl,
        max_published_residual=max_pub_res, min_cluster_svd_ratio=min_svd_ratio,
        max_dk_sin_theta=max_dk, schur_min_sep=min_schur,
        ldl_inertia_checks=ldl_all, attempts=attempts,
        elapsed_ms=(time.perf_counter() - t_start) * 1000.0,
        peak_wset_bytes=_peak_wset(),
    )
