"""
Animusphere CERT-R: Corrected Blind Online Certification Engine (Exact/Outward-Rounded Intervals
& Blind Exact Involution Decomposition).

Fixes and extends `experiments/CERT/certifier.py` without modifying any historical CERT code,
benchmarks, or production sources:
  1. Exact / outward-rounded rational intervals (`ExactInterval`) carried end-to-end through
     binary scaling, reciprocal inversion, exact floor 10^-12, relative width 10^-3, intra-block
     merging, cross-block super-group merging, chained clusters, and exact cluster gap 10^-6.
  2. True outward-rounded binary64 lower/upper bounds (`to_float_down` / `to_float_up`) — never
     round-to-nearest `float(arb.lower())` / `float(arb.upper())`.
  3. Scale-invariant symmetry classification and overflow-free original-coordinate residuals.
  4. Exact rational linear-factor refinement in Tier 3A for exact threshold equality and multiple
     rational roots, plus explicit `AmbiguousClusterBoundary` refusal when unprovable.
  5. Blind exact signed-permutation involution decomposition (Tier 3I) on raw unmodified (K, G)
     matrices, enabling full-spectrum & subspace certification of exact-symmetry near-symmetric
     pencils (e.g. raw `J_Box_CC_UniformComp_L3000`) with zero symmetrization.
  6. B2 budget enforcement: max order 240, max ball precision 288 bit, 120 s timeout, 512 MiB
     process RSS ceiling, and bounded exact/involution caps.

Strictly blind: accepts ONLY raw (K, G, request, budget). Zero file I/O, zero case names.
"""
from __future__ import annotations

import hashlib
import importlib.util
import math
import sys
import threading
import time
from dataclasses import dataclass, field
from typing import Any, Optional

import numpy as np
import psutil
import scipy.linalg as la
from flint import acb_mat, arb, arb_mat, ctx as flint_ctx, fmpq, fmpq_mat
from scipy.sparse.csgraph import connected_components

from intervals import (
    CLUSTER_GAP_Q,
    ExactInterval,
    FLOOR_Q,
    REL_TOL_Q,
    certify_boundary_exact,
    float_to_fmpq,
    fmpq_to_float_down,
    fmpq_to_float_nearest,
    fmpq_to_float_up,
    partition_published_clusters_exact,
    pow2_fmpq,
)
from involution import ExactInvolutionDecomp, find_exact_involution_decomposition


# ---------------------------------------------------------------------------
# Reuse verified primitives directly from experiments/CERT/certifier.py
# (no modification to experiments/CERT, no os/pathlib imports)
# ---------------------------------------------------------------------------
def _load_base_cert_module():
    norm_here = __file__.replace("\\", "/")
    experiments_dir = norm_here.rsplit("/", 2)[0]
    base_path = experiments_dir + "/CERT/certifier.py"
    mod_name = "_animusphere_cert_base"
    if mod_name in sys.modules:
        return sys.modules[mod_name]
    spec = importlib.util.spec_from_file_location(mod_name, base_path)
    if spec is None or spec.loader is None:
        raise ImportError(f"Unable to load base CERT module from {base_path}")
    mod = importlib.util.module_from_spec(spec)
    sys.modules[mod_name] = mod
    spec.loader.exec_module(mod)
    return mod


_BASE = _load_base_cert_module()

# Re-exported verified constants & primitives from CERT
FLOOR = _BASE.FLOOR
CLUSTER_GAP = _BASE.CLUSTER_GAP
REL_TOL = _BASE.REL_TOL
RES_TOL = _BASE.RES_TOL
RANK_RATIO_TOL = _BASE.RANK_RATIO_TOL
SYM_TOL = _BASE.SYM_TOL
SMALL_PIVOT_TOL = _BASE.SMALL_PIVOT_TOL
U_FP64 = _BASE.U_FP64
ETA_FP64 = _BASE.ETA_FP64

AttemptRecord = _BASE.AttemptRecord
lapack_info = _BASE.lapack_info
matrix_sha256 = _BASE.matrix_sha256
matmul_bound = _BASE.matmul_bound
triple_bound = _BASE.triple_bound
verify_positive_definite = _BASE.verify_positive_definite
verified_ldl_inertia = _BASE.verified_ldl_inertia
run_dggevx_n = _BASE.run_dggevx_n
generalized_schur_sep = _BASE.generalized_schur_sep
exact_nullity_and_basis = _BASE.exact_nullity_and_basis
_to_fmpq_mat = _BASE._to_fmpq_mat
_rational_nullspace_float = _BASE._rational_nullspace_float
_arb_minor_vector = _BASE._arb_minor_vector


# ---------------------------------------------------------------------------
# Budget, Component, Cluster & Result Data Structures (B2-Aligned)
# ---------------------------------------------------------------------------
@dataclass(frozen=True)
class CertBudget:
    """B2-aligned certification budget (docs/tasks/B2/abi.md)."""

    max_order: int = 240
    max_memory_bytes: int = 512 * 1024 * 1024  # 512 MiB process ceiling (B2 budget v1)
    max_dense_stage_bytes: int = 32 * 1024 * 1024  # 32 MiB explicit double-precision stage buffers
    timeout_s: float = 120.0  # 120 s full pair incl. certification (B2 budget v1)
    allow_tier3: bool = True
    max_exact_block_order: int = 32
    max_ball_order: int = 240
    max_ball_prec_bits: int = 288  # B2 precision ceiling: 288 bit
    allow_involution_decomp: bool = True
    max_involution_generators: int = 4
    max_involution_nodes: int = 50000
    max_involution_search_s: float = 0.5
    allow_asymmetric: bool = False  # False enforces FSM symmetry guard <= 1e-12
    verify_ldl_inertia: bool = True
    cancel_event: Optional[threading.Event] = None


@dataclass
class CertifiedComponent:
    """Certified real eigenvalue enclosure with exact rational interval & outward-rounded float64."""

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
    mu_iv: Optional[ExactInterval] = None
    lam_iv: Optional[ExactInterval] = None
    block_cols: tuple[int, ...] = ()
    global_cols: tuple[int, ...] = ()

    def to_summary_dict(self) -> dict[str, Any]:
        return {
            "block_id": self.block_id,
            "multiplicity": self.multiplicity,
            "kind": self.kind,
            "mu_lo": self.mu_lo,
            "mu_hi": self.mu_hi,
            "lam_lo": self.lam_lo,
            "lam_hi": self.lam_hi,
            "lam_mid": self.lam_mid,
            "rel_bound": self.rel_bound,
            "mu_str": self.mu_str,
            "lam_str": self.lam_str,
            "lam_interval": self.lam_iv.to_wire_dict() if self.lam_iv is not None else None,
        }


@dataclass
class PublishedClusterRecord:
    """Certified cluster diagnostics (eigenvalues, exact bounds, residuals, SVD rank & subspace)."""

    cluster_index: int
    mode_indices_1based: list[int]
    multiplicity: int
    lam_lo_down: float
    lam_hi_up: float
    lam_mid_values: list[float]
    exact_interval_str: str
    max_right_residual: float
    max_left_residual: float
    svd_singular_values: list[float]
    svd_rank_ratio: float
    numeric_rank: int
    subspace_projector_sha256: str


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
    published_left_vectors: Optional[np.ndarray] = None
    full_lambdas: Optional[np.ndarray] = None
    full_right_vectors: Optional[np.ndarray] = None
    full_left_vectors: Optional[np.ndarray] = None
    components: list[CertifiedComponent] = field(default_factory=list)
    published_clusters: list[PublishedClusterRecord] = field(default_factory=list)
    max_right_residual: float = float("nan")
    max_left_residual: float = float("nan")
    max_published_residual: float = float("nan")
    max_published_left_residual: float = float("nan")
    min_cluster_svd_ratio: float = float("nan")
    max_dk_sin_theta: float = float("nan")
    schur_min_sep: float = float("nan")
    ldl_inertia_checks: list[dict[str, Any]] = field(default_factory=list)
    attempts: list[AttemptRecord] = field(default_factory=list)
    elapsed_ms: float = 0.0
    peak_wset_bytes: int = 0
    rss_bytes: int = 0


# ---------------------------------------------------------------------------
# Helpers: abort/budget checks, overflow-free residuals, exact fmpq helpers
# ---------------------------------------------------------------------------
def _check_abort(budget: CertBudget, deadline: float) -> Optional[str]:
    if budget.cancel_event is not None and budget.cancel_event.is_set():
        return "Cancelled"
    if time.perf_counter() > deadline:
        return "Timeout"
    rss = int(psutil.Process().memory_info().rss)
    if rss > budget.max_memory_bytes:
        return "BudgetExceeded"
    return None


def _mem_snapshot() -> tuple[int, int]:
    mem = psutil.Process().memory_info()
    return int(getattr(mem, "peak_wset", mem.rss)), int(mem.rss)


def _estimate_dense_bytes(n: int) -> int:
    # Two inputs + scaled/balanced copies + left/right vectors + workspaces (~12 * 8 * n^2)
    return 12 * 8 * n * n


def homogeneous_residual_scaled(
    Ks: np.ndarray, Gs: np.ndarray, lam_scaled: np.ndarray, V: np.ndarray
) -> np.ndarray:
    """
    Overflow-free original-coordinate homogeneous residual using normalized Ks = 2^{-ek} K,
    Gs = 2^{-eg} G, and scaled eigenvalues lam_scaled = lambda * 2^{eg - ek}.
    Mathematically identical to ||b*K*v - a*G*v||_2 / ((|b|||K||_F + |a|||G||_F)||v||_2).
    """
    kn = float(np.linalg.norm(Ks, "fro"))
    gn = float(np.linalg.norm(Gs, "fro"))
    q = np.asarray(lam_scaled, dtype=np.float64)
    with np.errstate(all="ignore"):
        is_inf = np.isinf(q)
        abs_q = np.abs(q)
        wk = np.where(is_inf, 0.0, 1.0 / (1.0 + abs_q))
        wg = np.where(is_inf, 1.0, q / (1.0 + abs_q))
        vnorm = np.linalg.norm(V, axis=0)
        den = (kn * np.abs(wk) + gn * np.abs(wg)) * vnorm
        num = np.linalg.norm((Ks @ V) * wk[None, :] - (Gs @ V) * wg[None, :], axis=0)
        res = np.where(den > 0.0, num / den, np.nan)
    return res


def homogeneous_residual(K: np.ndarray, G: np.ndarray, q: np.ndarray, V: np.ndarray) -> np.ndarray:
    """
    Original-coordinate normalized homogeneous residual ||b*K*v - a*G*v|| / ((b||K||_F + |a|||G||_F)||v||_2).
    Uses exact power-of-2 scaling to remain overflow/underflow-safe across extreme common or relative scales.
    """
    k_max = float(np.max(np.abs(K))) if K.size else 0.0
    g_max = float(np.max(np.abs(G))) if G.size else 0.0
    ek = int(np.frexp(k_max)[1]) if k_max > 0.0 else 0
    eg = int(np.frexp(g_max)[1]) if g_max > 0.0 else 0
    if k_max > 0.0 and g_max > 0.0 and abs(ek - eg) > 900:
        Ks = np.ldexp(K, -ek)
        Gs = np.ldexp(G, -eg)
        q_arr = np.asarray(q, dtype=np.float64)
        lam_s = np.where(np.isinf(q_arr), np.inf, np.ldexp(q_arr, eg - ek))
        return homogeneous_residual_scaled(Ks, Gs, lam_s, V)
    e_joint = max(ek, eg) if (k_max > 0.0 or g_max > 0.0) else 0
    Ks = np.ldexp(K, -e_joint) if e_joint != 0 else K
    Gs = np.ldexp(G, -e_joint) if e_joint != 0 else G
    kn = float(np.linalg.norm(Ks, "fro"))
    gn = float(np.linalg.norm(Gs, "fro"))
    q_arr = np.asarray(q, dtype=np.float64)
    with np.errstate(all="ignore"):
        b = 1.0 / np.maximum(1.0, np.abs(q_arr))
        a = np.where(np.isinf(q_arr), 1.0, q_arr * b)
        vnorm = np.linalg.norm(V, axis=0)
        den = (kn * b + np.abs(a) * gn) * vnorm
        num = np.linalg.norm((Ks @ V) * b[None, :] - (Gs @ V) * a[None, :], axis=0)
        res = np.where(den > 0.0, num / den, np.nan)
    return res


def _int_to_fmpq_mat(a: np.ndarray) -> fmpq_mat:
    return fmpq_mat([[fmpq(int(v)) for v in row] for row in a])


def _fmpq_mat_to_arb_mat(m_q: fmpq_mat, prec: int) -> arb_mat:
    flint_ctx.prec = prec
    return arb_mat(m_q)


def _component_from_exact_intervals(
    block_id: int,
    multiplicity: int,
    mu_iv: ExactInterval,
    exp_shift: int,
    block_cols: tuple[int, ...],
    check_rel_tol: bool = True,
) -> tuple[Optional[CertifiedComponent], Optional[str]]:
    """
    Build a CertifiedComponent from an exact rational mu_iv using exact scaling & reciprocal.
    Never uses round-to-nearest binary64 for interval endpoints or threshold classification!
    """
    if mu_iv.contains_zero():
        return None, "IntervalContainsZero"

    lam_iv = mu_iv.reciprocal().scale_pow2(exp_shift)
    cls = lam_iv.classify_against_floor(FLOOR_Q)
    if cls == "zero_straddle":
        return None, "ZeroStraddle"
    if cls == "floor_straddle":
        return None, "FloorStraddle"

    if check_rel_tol and not lam_iv.rel_half_width_le(REL_TOL_Q):
        return None, f"RelBoundTooWide({lam_iv.rel_half_width_float_up():.3e})"

    lam_lo = lam_iv.lo_float_down()
    lam_hi = lam_iv.hi_float_up()
    lam_mid = lam_iv.midpoint_float()
    if not (math.isfinite(lam_lo) and math.isfinite(lam_hi) and math.isfinite(lam_mid)) or lam_mid == 0.0:
        return None, "LambdaOverflowOrUnderflow"

    mu_lo = mu_iv.lo_float_down()
    mu_hi = mu_iv.hi_float_up()
    rel = lam_iv.rel_half_width_float_up()

    return (
        CertifiedComponent(
            block_id=block_id,
            multiplicity=multiplicity,
            kind=cls,
            mu_lo=mu_lo,
            mu_hi=mu_hi,
            lam_lo=lam_lo,
            lam_hi=lam_hi,
            lam_mid=lam_mid,
            rel_bound=rel,
            mu_str=mu_iv.to_compact_str(),
            lam_str=lam_iv.to_compact_str(),
            mu_iv=mu_iv,
            lam_iv=lam_iv,
            block_cols=block_cols,
        ),
        None,
    )


# ---------------------------------------------------------------------------
# Exact-Interval Gershgorin / Diagonal-Similarity Block Certification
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
    using rigorous equivalence-matrix Gershgorin disks on M = (U^T K V)^{-1} (U^T G V),
    upgraded to exact rational intervals (`ExactInterval`) from disk construction onward.
    """
    n = K.shape[0]
    Ut = U_mat.T
    A_hat, E_A = triple_bound(Ut, K, V_mat)
    B_hat, E_B = triple_bound(Ut, G, V_mat)
    if not (
        np.all(np.isfinite(A_hat))
        and np.all(np.isfinite(E_A))
        and np.all(np.isfinite(B_hat))
        and np.all(np.isfinite(E_B))
    ):
        return False, "NonFiniteTripleProduct", [], {}

    Delta_A_abs = np.abs(A_hat - np.eye(n)) + E_A + 2.0 * U_FP64 * (np.abs(A_hat) + np.eye(n))
    theta_A = (1.0 + 16.0 * n * U_FP64) * float(np.linalg.norm(Delta_A_abs, "fro"))
    if not np.isfinite(theta_A) or theta_A >= 0.5:
        return False, f"ANotInvertible(theta={theta_A:.3e})", [], {"theta_A": theta_A}

    diag_A = np.diag(A_hat)
    if np.any(np.abs(diag_A) <= 0.5):
        return False, "BadDiagA", [], {"theta_A": theta_A}

    mu_hat = np.diag(B_hat) / diag_A
    if proven_nullity > 0:
        null_idx = np.argsort(np.abs(mu_hat))[:proven_nullity]
        mu_hat = mu_hat.copy()
        mu_hat[null_idx] = 0.0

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
        # Outward-pad binary64 radius bound to account for any subnormal / final-sum rounding
        rad_safe = rad * (1.0 + 4.0 * U_FP64) + (2.0 * n + 4.0) * ETA_FP64
        if not np.all(np.isfinite(rad_safe)):
            continue

        # Construct EXACT rational intervals [mu_hat - rad_safe, mu_hat + rad_safe]
        disk_ivs: list[tuple[int, ExactInterval]] = [
            (i, ExactInterval.from_float_disk(float(mu_hat[i]), float(rad_safe[i])))
            for i in range(n)
        ]
        disk_ivs.sort(key=lambda pair: (pair[1].lo, pair[1].hi, pair[0]))

        # Exact overlap merge
        raw_comps: list[tuple[list[int], ExactInterval]] = []
        cur_idxs = [disk_ivs[0][0]]
        cur_iv = disk_ivs[0][1]
        for idx, iv in disk_ivs[1:]:
            if iv.lo <= cur_iv.hi:
                cur_idxs.append(idx)
                cur_iv = cur_iv.hull(iv)
            else:
                raw_comps.append((cur_idxs, cur_iv))
                cur_idxs = [idx]
                cur_iv = iv
        raw_comps.append((cur_idxs, cur_iv))

        zero_comps = [c for c in raw_comps if c[1].contains_zero()]
        if proven_nullity == 0:
            if zero_comps:
                best_fail_reason = f"DiskContainsZero(count={sum(len(c[0]) for c in zero_comps)})"
                continue
        else:
            if len(zero_comps) != 1 or len(zero_comps[0][0]) != proven_nullity:
                z_sz = sum(len(c[0]) for c in zero_comps)
                best_fail_reason = f"ZeroCompMismatch(compSize={z_sz},provenNullity={proven_nullity})"
                continue

        comp_ok = True
        worst_rel = 0.0
        built: list[CertifiedComponent] = []
        for idxs, mu_iv in raw_comps:
            m = len(idxs)
            col_tuple = tuple(sorted(idxs))
            if mu_iv.contains_zero():
                built.append(
                    CertifiedComponent(
                        block_id=-1,
                        multiplicity=m,
                        kind="inf",
                        mu_lo=0.0,
                        mu_hi=0.0,
                        lam_lo=float("inf"),
                        lam_hi=float("inf"),
                        lam_mid=float("inf"),
                        rel_bound=0.0,
                        mu_str="0",
                        lam_str="infinite",
                        mu_iv=ExactInterval.exact_point(fmpq(0)),
                        lam_iv=None,
                        block_cols=col_tuple,
                    )
                )
                continue

            if not strict_sym and m > 1:
                comp_ok = False
                best_fail_reason = f"NearSymOverlappingCluster(mult={m})"
                break

            comp, err = _component_from_exact_intervals(
                block_id=-1,
                multiplicity=m,
                mu_iv=mu_iv,
                exp_shift=exp_shift,
                block_cols=col_tuple,
                check_rel_tol=True,
            )
            if err is not None or comp is None:
                comp_ok = False
                best_fail_reason = err or "ComponentBuildFailed"
                break
            worst_rel = max(worst_rel, comp.rel_bound)
            built.append(comp)

        if comp_ok:
            if best_attempt is None or worst_rel < best_attempt[0]:
                max_sin_theta = 0.0
                if strict_sym and len(raw_comps) > 1:
                    for ci, (idxs_i, iv_i) in enumerate(raw_comps):
                        gaps_q = []
                        for cj, (_, iv_j) in enumerate(raw_comps):
                            if ci == cj:
                                continue
                            gq = (iv_j.lo - iv_i.hi) if iv_j.lo > iv_i.hi else (iv_i.lo - iv_j.hi)
                            gaps_q.append(gq)
                        min_gap_q = min(gaps_q)
                        if min_gap_q > 0:
                            min_gap_f = fmpq_to_float_down(min_gap_q)
                            if min_gap_f > 0.0:
                                mask_i = np.zeros(n, dtype=bool)
                                mask_i[idxs_i] = True
                                off_block_norm = float(np.linalg.norm(E_M[np.ix_(~mask_i, mask_i)], "fro"))
                                max_sin_theta = max(max_sin_theta, min(1.0, off_block_norm / min_gap_f))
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
# Tier 3A: Exact Rational Charpoly + Exact Linear-Factor Refinement (<= 288 bit)
# ---------------------------------------------------------------------------
def tier3a_rational_fmpq(
    a_q: fmpq_mat,
    b_q: fmpq_mat,
    exp_shift: int,
    budget: CertBudget,
    deadline: float,
    exact_rational_refine: bool = False,
) -> tuple[np.ndarray, np.ndarray, np.ndarray, list[CertifiedComponent]]:
    """
    Exact rational characteristic polynomial certification on an exact fmpq_mat pencil (a_q, b_q).
    Respects `budget.max_ball_prec_bits` (default 288 bit). Uses `poly.factor()` whenever
    exact_rational_refine is requested, n <= 16, or a multiple root / floor straddle appears,
    yielding ZERO-width ExactIntervals for all exact rational eigenvalues.
    """
    abort = _check_abort(budget, deadline)
    if abort:
        raise TimeoutError(abort)

    prec = budget.max_ball_prec_bits
    flint_ctx.prec = prec
    n = a_q.nrows()
    poly = a_q.solve(b_q).charpoly()

    abort = _check_abort(budget, deadline)
    if abort:
        raise TimeoutError(abort)

    # Decide whether to factor over Q immediately (always cheap for n <= 16 or on boundary refinement)
    use_factor = exact_rational_refine or (n <= 16)
    roots_spec: list[tuple[Optional[fmpq], Optional[arb], int]] = []

    if not use_factor:
        raw_roots = poly.complex_roots()
        if sum(m for _, m in raw_roots) != n:
            raise ArithmeticError("CharpolyDegreeMismatch")
        # Trigger exact factorization if any multiple nonzero root or floor straddle occurs
        need_factor = False
        for z, m in raw_roots:
            if not z.imag.contains(0) or z.imag != 0:
                raise ValueError("ComplexSpectrum")
            if z.real != 0:
                if m > 1:
                    need_factor = True
                    break
                if not (z.real > 0 or z.real < 0):
                    need_factor = True
                    break
                mu_iv = ExactInterval.from_arb(z.real)
                if not mu_iv.contains_zero():
                    cls = mu_iv.reciprocal().scale_pow2(exp_shift).classify_against_floor(FLOOR_Q)
                    if cls in ("zero_straddle", "floor_straddle"):
                        need_factor = True
                        break
        if need_factor:
            use_factor = True
        else:
            for z, m in raw_roots:
                if z.real == 0:
                    roots_spec.append((fmpq(0), None, m))
                else:
                    roots_spec.append((None, z.real, m))

    if use_factor:
        _, factors = poly.factor()
        total_deg = 0
        for fac, mult in factors:
            abort = _check_abort(budget, deadline)
            if abort:
                raise TimeoutError(abort)
            deg = fac.degree()
            total_deg += deg * mult
            if deg == 1:
                # Exact rational root: fac(mu) = c1 * mu + c0 = 0 => mu = -c0 / c1
                t_q = -fac[0] / fac[1]
                roots_spec.append((t_q, None, mult))
            else:
                fac_roots = fac.complex_roots()
                if sum(m_f for _, m_f in fac_roots) != deg:
                    raise ArithmeticError("FactorDegreeMismatch")
                for z, m_f in fac_roots:
                    if not z.imag.contains(0) or z.imag != 0:
                        raise ValueError("ComplexSpectrum")
                    if mult * m_f > 1:
                        raise ArithmeticError("NonRationalMultipleRoot")
                    roots_spec.append((None, z.real, 1))
        if total_deg != n:
            raise ArithmeticError("FactorTotalDegreeMismatch")

    left = np.zeros((n, n), dtype=np.float64)
    right = np.zeros((n, n), dtype=np.float64)
    values: list[float] = []
    comps: list[CertifiedComponent] = []
    null_count = 0

    a_arb = _fmpq_mat_to_arb_mat(a_q, prec)
    b_arb = _fmpq_mat_to_arb_mat(b_q, prec)
    at_arb = _fmpq_mat_to_arb_mat(a_q.transpose(), prec)
    bt_arb = _fmpq_mat_to_arb_mat(b_q.transpose(), prec)

    for exact_mu, ball_mu, m in roots_spec:
        abort = _check_abort(budget, deadline)
        if abort:
            raise TimeoutError(abort)
        c_idx = len(values)
        col_tuple = tuple(range(c_idx, c_idx + m))

        if exact_mu is not None and exact_mu == 0:
            null_count += m
            for _, v_q, dst in [(a_q, b_q, right), (a_q.transpose(), b_q.transpose(), left)]:
                w = _rational_nullspace_float(v_q, m)
                dst[:, c_idx : c_idx + m] = w
            values.extend([float("inf")] * m)
            comps.append(
                CertifiedComponent(
                    block_id=-1,
                    multiplicity=m,
                    kind="inf",
                    mu_lo=0.0,
                    mu_hi=0.0,
                    lam_lo=float("inf"),
                    lam_hi=float("inf"),
                    lam_mid=float("inf"),
                    rel_bound=0.0,
                    mu_str="0",
                    lam_str="infinite",
                    mu_iv=ExactInterval.exact_point(fmpq(0)),
                    lam_iv=None,
                    block_cols=col_tuple,
                )
            )
            continue

        if exact_mu is not None:
            mu_iv = ExactInterval.exact_point(exact_mu)
            comp, err = _component_from_exact_intervals(
                block_id=-1,
                multiplicity=m,
                mu_iv=mu_iv,
                exp_shift=exp_shift,
                block_cols=col_tuple,
                check_rel_tol=True,
            )
            if err is not None or comp is None:
                raise ArithmeticError(err or "ExactRationalComponentFailed")
            for u_q, v_q, dst in [(a_q, b_q, right), (a_q.transpose(), b_q.transpose(), left)]:
                w = _rational_nullspace_float(v_q - u_q * exact_mu, m)
                dst[:, c_idx : c_idx + m] = w
            values.extend([comp.lam_mid] * m)
            comps.append(comp)
        else:
            assert ball_mu is not None
            if not (ball_mu > 0 or ball_mu < 0):
                raise ArithmeticError("RootOverlapsZero")
            flint_ctx.prec = prec
            if ball_mu.rel_accuracy_bits() <= 55:
                raise ArithmeticError("LowAccuracyRootBall")
            mu_iv = ExactInterval.from_arb(ball_mu)
            comp, err = _component_from_exact_intervals(
                block_id=-1,
                multiplicity=m,
                mu_iv=mu_iv,
                exp_shift=exp_shift,
                block_cols=col_tuple,
                check_rel_tol=True,
            )
            if err is not None or comp is None:
                raise ArithmeticError(err or "BallRationalComponentFailed")
            right[:, c_idx : c_idx + 1] = _arb_minor_vector(a_arb, b_arb, ball_mu)
            left[:, c_idx : c_idx + 1] = _arb_minor_vector(at_arb, bt_arb, ball_mu)
            values.append(comp.lam_mid)
            comps.append(comp)

    if null_count != n - b_q.rank():
        raise ArithmeticError("DefectiveInfiniteChain")
    return np.array(values, dtype=np.float64), left, right, comps


# ---------------------------------------------------------------------------
# Tier 3B: FLINT acb_mat Ball Enclosure (160 -> max_ball_prec_bits <= 288)
# ---------------------------------------------------------------------------
def tier3b_ball_arb(
    a_arb: arb_mat,
    h_arb: arb_mat,
    exp_shift: int,
    bits: int,
    budget: CertBudget,
    deadline: float,
) -> tuple[np.ndarray, np.ndarray, np.ndarray, list[CertifiedComponent]]:
    """FLINT acb_mat rigorous ball enclosure with exact outward-rounded ExactInterval conversion."""
    if bits > budget.max_ball_prec_bits:
        raise ArithmeticError(f"PrecisionExceedsBudget({bits}>{budget.max_ball_prec_bits})")
    abort = _check_abort(budget, deadline)
    if abort:
        raise TimeoutError(abort)

    flint_ctx.prec = bits
    n = a_arb.nrows()
    e, l_raw, r_raw = acb_mat(a_arb.solve(h_arb)).eig(left=True, right=True)
    abort = _check_abort(budget, deadline)
    if abort:
        raise TimeoutError(abort)

    if any(not v.imag.contains(0) for v in e):
        raise ValueError("ComplexSpectrum")

    mu_ivs = [ExactInterval.from_arb(v.real) for v in e]
    sorted_ivs = sorted(mu_ivs, key=lambda iv: (iv.lo, iv.hi))
    if not all(x.hi < y.lo for x, y in zip(sorted_ivs, sorted_ivs[1:])):
        raise ArithmeticError("OverlappingBalls")

    l_mat = acb_mat(a_arb.transpose()).solve(l_raw.transpose())
    left = np.zeros((n, n), dtype=np.float64)
    right = np.zeros((n, n), dtype=np.float64)
    values = np.zeros(n, dtype=np.float64)
    comps: list[CertifiedComponent] = []

    for j, (z, mu_iv) in enumerate(zip(e, mu_ivs)):
        x = z.real
        if mu_iv.contains_zero() or x.contains(0):
            raise ArithmeticError("BallContainsZero")
        if x.rel_accuracy_bits() <= 55:
            raise ArithmeticError("LowAccuracyBall")

        comp, err = _component_from_exact_intervals(
            block_id=-1,
            multiplicity=1,
            mu_iv=mu_iv,
            exp_shift=exp_shift,
            block_cols=(j,),
            check_rel_tol=True,
        )
        if err is not None or comp is None:
            raise ArithmeticError(err or "BallComponentFailed")

        for src, dst in [(r_raw, right), (l_mat, left)]:
            col = [src[i, j] for i in range(n)]
            pivot = max(col, key=lambda v: float(abs(v)))
            col = [v / pivot for v in col]
            if not all(v.imag.contains(0) and v.real.rad() < arb("1e-12") for v in col):
                raise ArithmeticError("VectorBallTooWide")
            dst[:, j] = [float(v.real) for v in col]

        values[j] = comp.lam_mid
        comps.append(comp)

    return values, left, right, comps


# ---------------------------------------------------------------------------
# Tier 3C: Strictly-Symmetric-Only Multiple-Cluster Ball Enclosure (<= 288 bit)
# ---------------------------------------------------------------------------
def tier3c_sym_cluster_block(
    K: np.ndarray, G: np.ndarray, exp_shift: int, budget: CertBudget, deadline: float
) -> tuple[np.ndarray, np.ndarray, np.ndarray, list[CertifiedComponent]]:
    """
    Strictly-symmetric-only multiple-eigenvalue cluster enclosure at <= budget.max_ball_prec_bits.
    Uses exact outward-rounded ExactInterval merging & classification.
    NEVER invoked on non-strictly-symmetric pencils.
    """
    if not (np.array_equal(K, K.T) and np.array_equal(G, G.T)):
        raise ValueError("ClusterPathRequiresStrictSymmetry")
    abort = _check_abort(budget, deadline)
    if abort:
        raise TimeoutError(abort)

    ok_pd, why_pd = verify_positive_definite(K)
    if not ok_pd:
        raise ArithmeticError(f"NonPositiveK({why_pd})")

    prec = budget.max_ball_prec_bits
    flint_ctx.prec = prec
    n = K.shape[0]
    a, h = arb_mat(K.tolist()), arb_mat(G.tolist())
    e = acb_mat(a.solve(h)).eig(multiple=True)
    if len(e) != n:
        raise ArithmeticError("ClusterCountMismatch")
    if any((not v.imag.contains(0)) or v.real.contains(0) or v.real.rel_accuracy_bits() <= 55 for v in e):
        raise ArithmeticError("ClusterBallUncertified")

    mu_ivs = [ExactInterval.from_arb(v.real) for v in e]
    mu_ivs.sort(key=lambda iv: (iv.lo, iv.hi))
    lam_ivs = [iv.reciprocal().scale_pow2(exp_shift) for iv in mu_ivs]
    vals_ball = np.array([iv.midpoint_float() for iv in lam_ivs], dtype=np.float64)

    diag = np.diag(K)
    sc = np.exp2(-(np.frexp(diag)[1] // 2))
    mu_d, Y = la.eigh(G * sc[:, None] * sc[None, :], K * sc[:, None] * sc[None, :], driver="gvd")
    V = sc[:, None] * Y
    vals_d = np.array([math.ldexp(1.0 / m, exp_shift) for m in mu_d], dtype=np.float64)
    if np.max(np.abs(vals_d / vals_ball - 1.0)) > REL_TOL:
        raise ArithmeticError("ClusterVectorMismatch")

    comps: list[CertifiedComponent] = []
    idx = 0
    while idx < n:
        cur_mu_iv = mu_ivs[idx]
        m = 1
        while idx + m < n and mu_ivs[idx + m].lo <= cur_mu_iv.hi:
            cur_mu_iv = cur_mu_iv.hull(mu_ivs[idx + m])
            m += 1
        comp, err = _component_from_exact_intervals(
            block_id=-1,
            multiplicity=m,
            mu_iv=cur_mu_iv,
            exp_shift=exp_shift,
            block_cols=tuple(range(idx, idx + m)),
            check_rel_tol=True,
        )
        if err is not None or comp is None:
            raise ArithmeticError(err or "ClusterComponentFailed")
        comps.append(comp)
        idx += m

    return vals_ball, V, V, comps


# ---------------------------------------------------------------------------
# Tier 3I: Blind Exact Signed-Permutation Involution Decomposition
# ---------------------------------------------------------------------------
def tier3i_involution_block(
    K_blk: np.ndarray,
    G_blk: np.ndarray,
    exp_shift: int,
    budget: CertBudget,
    deadline: float,
    exact_rational_refine: bool = False,
) -> tuple[Optional[tuple[np.ndarray, np.ndarray, np.ndarray, list[CertifiedComponent], dict[str, Any]]], Optional[str]]:
    """
    Attempt blind exact signed-permutation involution decomposition on raw (K_blk, G_blk).
    Each reduced subspace (H_c^T K_q H_c, H_c^T G_q H_c) is formed EXACTLY over Q (`fmpq_mat`)
    and solved with exact rational charpoly (dim <= max_exact_block_order) or exact-input ball
    enclosure (<= max_ball_prec_bits). Eigenvectors are lifted via phi = H_c v_c, psi = H_c u_c
    and verified against the ORIGINAL raw (K_blk, G_blk).
    """
    abort = _check_abort(budget, deadline)
    if abort:
        return None, abort

    decomp = find_exact_involution_decomposition(
        K_blk,
        G_blk,
        max_generators=budget.max_involution_generators,
        max_nodes=budget.max_involution_nodes,
        max_search_s=min(budget.max_involution_search_s, max(0.01, deadline - time.perf_counter())),
    )
    if decomp is None:
        return None, "NoExactInvolution"

    n = K_blk.shape[0]
    K_q = _to_fmpq_mat(K_blk)
    G_q = _to_fmpq_mat(G_blk)

    vals_all = np.zeros(n, dtype=np.float64)
    right_all = np.zeros((n, n), dtype=np.float64)
    left_all = np.zeros((n, n), dtype=np.float64)
    comps_all: list[CertifiedComponent] = []
    sub_methods: list[str] = []
    col_offset = 0

    for H_c in decomp.subspace_bases:
        abort = _check_abort(budget, deadline)
        if abort:
            return None, abort
        d_c = H_c.shape[1]
        H_q = _int_to_fmpq_mat(H_c)
        K_sub = H_q.transpose() * K_q * H_q
        G_sub = H_q.transpose() * G_q * H_q

        sub_ok = False
        sub_vals = None
        sub_l = None
        sub_r = None
        sub_comps = None

        if d_c <= budget.max_exact_block_order:
            try:
                sub_vals, sub_l, sub_r, sub_comps = tier3a_rational_fmpq(
                    K_sub, G_sub, exp_shift, budget, deadline, exact_rational_refine=exact_rational_refine
                )
                sub_methods.append(f"Rational{budget.max_ball_prec_bits}({d_c})")
                sub_ok = True
            except TimeoutError as ex:
                return None, str(ex)
            except ValueError as ex:
                if str(ex) == "ComplexSpectrum":
                    return None, "ComplexSpectrum"
            except Exception as ex:
                if "DefectiveInfiniteChain" in str(ex):
                    return None, "DefectiveInfiniteChain"

        if not sub_ok:
            prec_ladder = [p for p in (160, budget.max_ball_prec_bits) if p <= budget.max_ball_prec_bits]
            prec_ladder = list(dict.fromkeys(prec_ladder))
            for bits in prec_ladder:
                try:
                    a_sub = _fmpq_mat_to_arb_mat(K_sub, bits)
                    g_sub = _fmpq_mat_to_arb_mat(G_sub, bits)
                    sub_vals, sub_l, sub_r, sub_comps = tier3b_ball_arb(
                        a_sub, g_sub, exp_shift, bits, budget, deadline
                    )
                    sub_methods.append(f"Ball{bits}({d_c})")
                    sub_ok = True
                    break
                except TimeoutError as ex:
                    return None, str(ex)
                except ValueError as ex:
                    if str(ex) == "ComplexSpectrum":
                        return None, "ComplexSpectrum"
                except Exception:
                    continue

        if not sub_ok or sub_vals is None or sub_l is None or sub_r is None or sub_comps is None:
            return None, "InvolutionSubspaceUncertified"

        # Lift eigenvectors back to original raw block coordinates: phi = H_c @ v, psi = H_c @ u
        H_f = H_c.astype(np.float64)
        Vr_lifted = H_f @ sub_r
        Vl_lifted = H_f @ sub_l
        rn = np.linalg.norm(Vr_lifted, axis=0, keepdims=True)
        ln = np.linalg.norm(Vl_lifted, axis=0, keepdims=True)
        if np.any(rn == 0.0) or np.any(ln == 0.0) or not (np.all(np.isfinite(rn)) and np.all(np.isfinite(ln))):
            return None, "LiftedVectorDegenerate"
        Vr_lifted = Vr_lifted / rn
        Vl_lifted = Vl_lifted / ln

        vals_all[col_offset : col_offset + d_c] = sub_vals
        right_all[:, col_offset : col_offset + d_c] = Vr_lifted
        left_all[:, col_offset : col_offset + d_c] = Vl_lifted
        for c in sub_comps:
            c.block_cols = tuple(col_offset + j for j in c.block_cols)
            comps_all.append(c)
        col_offset += d_c

    meta = {
        "num_generators": decomp.num_generators,
        "subspace_dims": [int(H.shape[1]) for H in decomp.subspace_bases],
        "diag_gram_unique": sorted(set(int(x) for x in decomp.diag_gram)),
        "search_nodes": decomp.search_nodes,
        "search_ms": round(decomp.elapsed_ms, 3),
        "sub_methods": sub_methods,
    }
    return (vals_all, left_all, right_all, comps_all, meta), None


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
    is_max_refined: bool = False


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
    exact_rational_refine: bool = False,
) -> tuple[Optional[_BlockCert], Optional[str]]:
    """
    Certify a single exact connected block through Tier 0 -> Tier 1 -> Tier 2 -> Tier 3A/3I/3B/3C.
    """
    n = K_blk.shape[0]
    abort = _check_abort(budget, deadline)
    if abort:
        return None, abort

    # Tier 0: Exact zero-G block (K already proven PD globally): all n roots exact infinity
    if not np.any(G_blk != 0.0):
        t0 = time.perf_counter()
        eye = np.eye(n, dtype=np.float64)
        vals = np.full(n, float("inf"), dtype=np.float64)
        comp = CertifiedComponent(
            block_id=block_id,
            multiplicity=n,
            kind="inf",
            mu_lo=0.0,
            mu_hi=0.0,
            lam_lo=float("inf"),
            lam_hi=float("inf"),
            lam_mid=float("inf"),
            rel_bound=0.0,
            mu_str="0",
            lam_str="infinite",
            mu_iv=ExactInterval.exact_point(fmpq(0)),
            lam_iv=None,
            block_cols=tuple(range(n)),
        )
        attempts.append(
            AttemptRecord(
                block_id=block_id,
                block_order=n,
                tier="Tier0",
                method="ExactZeroG",
                outcome="Certified",
                reason="ZeroGeometricBlock",
                elapsed_ms=(time.perf_counter() - t0) * 1000.0,
            )
        )
        return (
            _BlockCert(
                block_id=block_id,
                indices=indices,
                tier="Tier0",
                method="ExactZeroG",
                lambdas=vals,
                left=eye,
                right=eye,
                components=[comp],
                max_right_res=0.0,
                max_left_res=0.0,
                max_dk_sin_theta=0.0,
                schur_sep=float("nan"),
                ldl_checks=[],
                is_max_refined=True,
            ),
            None,
        )

    # Exact 1x1 block: exact zero-width fmpq interval (always exact, even on force_tier3!)
    if n == 1:
        t0 = time.perf_counter()
        k00_q = float_to_fmpq(float(K_blk[0, 0]))
        g00_q = float_to_fmpq(float(G_blk[0, 0]))
        mu_q = g00_q / k00_q
        mu_iv = ExactInterval.exact_point(mu_q)
        comp, err = _component_from_exact_intervals(
            block_id=block_id,
            multiplicity=1,
            mu_iv=mu_iv,
            exp_shift=exp_shift,
            block_cols=(0,),
            check_rel_tol=False,
        )
        if err is not None or comp is None:
            return None, "UnsafeRoot"
        one = np.ones((1, 1), dtype=np.float64)
        attempts.append(
            AttemptRecord(
                block_id=block_id,
                block_order=1,
                tier="Tier1",
                method="ExactScalar1x1",
                outcome="Certified",
                reason="ExactScalar",
                elapsed_ms=(time.perf_counter() - t0) * 1000.0,
            )
        )
        return (
            _BlockCert(
                block_id=block_id,
                indices=indices,
                tier="Tier1",
                method="ExactScalar1x1",
                lambdas=np.array([comp.lam_mid], dtype=np.float64),
                left=one,
                right=one,
                components=[comp],
                max_right_res=0.0,
                max_left_res=0.0,
                max_dk_sin_theta=0.0,
                schur_sep=float("nan"),
                ldl_checks=[],
                is_max_refined=True,
            ),
            None,
        )

    # ------------------------------------------------------------------
    # TIER 1: DSYGVD + Exact-Interval Gershgorin + Verified LDL^T Inertia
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
                lam_scaled = np.where(mu != 0.0, 1.0 / mu, np.inf)
                lam_cand = np.where(mu != 0.0, np.ldexp(1.0 / mu, exp_shift), np.inf)
            r_right = homogeneous_residual_scaled(K_blk, G_blk, lam_scaled, V)
            r_left = r_right if strict_sym else homogeneous_residual_scaled(K_blk.T, G_blk.T, lam_scaled, V)
            max_rr = float(np.nanmax(r_right)) if np.all(np.isfinite(r_right)) else float("inf")
            max_rl = float(np.nanmax(r_left)) if np.all(np.isfinite(r_left)) else float("inf")
            if max_rr > RES_TOL or max_rl > RES_TOL:
                attempts.append(
                    AttemptRecord(
                        block_id=block_id,
                        block_order=n,
                        tier="Tier1",
                        method="DSYGVD",
                        outcome="Escalated",
                        reason=f"ResidualExceeded(r={max_rr:.2e},l={max_rl:.2e})",
                        elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                    )
                )
            else:
                ok_g, why_g, comps, meta = certify_gershgorin_block(
                    K_blk, G_blk, V, V, strict_sym=strict_sym, proven_nullity=0, exp_shift=exp_shift
                )
                if not ok_g:
                    attempts.append(
                        AttemptRecord(
                            block_id=block_id,
                            block_order=n,
                            tier="Tier1",
                            method="DSYGVD+Gershgorin",
                            outcome="Escalated",
                            reason=why_g,
                            elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                            details=meta,
                        )
                    )
                else:
                    ldl_ok = True
                    ldl_checks: list[dict[str, Any]] = []
                    if strict_sym and budget.verify_ldl_inertia:
                        v_ok, n_neg0, n_pos0, bnd0, msg0 = verified_ldl_inertia(K_blk, G_blk, 0.0)
                        exp_neg = sum(c.multiplicity for c in comps if c.kind == "neg")
                        exp_pos = sum(c.multiplicity for c in comps if c.kind in ("pos", "floor"))
                        ldl_checks.append(
                            {
                                "block_id": block_id,
                                "shift": 0.0,
                                "label": "zero",
                                "verified": v_ok,
                                "n_neg": n_neg0,
                                "n_pos": n_pos0,
                                "expected_neg": exp_neg,
                                "expected_pos": exp_pos,
                                "bound": bnd0,
                                "msg": msg0,
                            }
                        )
                        if (not v_ok) or (n_neg0 != exp_neg) or (n_pos0 != exp_pos):
                            ldl_ok = False
                        else:
                            mu_min_lo = min(c.mu_lo for c in comps)
                            mu_max_hi = max(c.mu_hi for c in comps)
                            t_lo = mu_min_lo - max(abs(mu_min_lo), 1.0) * 0.5
                            t_hi = mu_max_hi + max(abs(mu_max_hi), 1.0) * 0.5
                            for lbl, sh, exp_n, exp_p in [("tail_lo", t_lo, 0, n), ("tail_hi", t_hi, n, 0)]:
                                ok_t, nn_t, np_t, bnd_t, msg_t = verified_ldl_inertia(K_blk, G_blk, sh)
                                ldl_checks.append(
                                    {
                                        "block_id": block_id,
                                        "shift": sh,
                                        "label": lbl,
                                        "verified": ok_t,
                                        "n_neg": nn_t,
                                        "n_pos": np_t,
                                        "expected_neg": exp_n,
                                        "expected_pos": exp_p,
                                        "bound": bnd_t,
                                        "msg": msg_t,
                                    }
                                )
                                if (not ok_t) or (nn_t != exp_n) or (np_t != exp_p):
                                    ldl_ok = False
                    if not ldl_ok:
                        attempts.append(
                            AttemptRecord(
                                block_id=block_id,
                                block_order=n,
                                tier="Tier1",
                                method="DSYGVD+VerifiedLDL",
                                outcome="Escalated",
                                reason="LDLInertiaUnverifiedOrMismatch",
                                elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                            )
                        )
                    else:
                        for c in comps:
                            c.block_id = block_id
                        method_tag = "DSYGVD+Gershgorin+VerifiedLDL" if ldl_checks else "DSYGVD+Gershgorin"
                        attempts.append(
                            AttemptRecord(
                                block_id=block_id,
                                block_order=n,
                                tier="Tier1",
                                method=method_tag,
                                outcome="Certified",
                                reason=why_g,
                                elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                                details=meta,
                            )
                        )
                        return (
                            _BlockCert(
                                block_id=block_id,
                                indices=indices,
                                tier="Tier1",
                                method=method_tag,
                                lambdas=lam_cand,
                                left=V,
                                right=V,
                                components=comps,
                                max_right_res=max_rr,
                                max_left_res=max_rl,
                                max_dk_sin_theta=float(meta.get("max_dk_sin_theta", 0.0)),
                                schur_sep=float("nan"),
                                ldl_checks=ldl_checks,
                                is_max_refined=False,
                            ),
                            None,
                        )
        except Exception as ex:
            attempts.append(
                AttemptRecord(
                    block_id=block_id,
                    block_order=n,
                    tier="Tier1",
                    method="DSYGVD",
                    outcome="Escalated",
                    reason=f"Exception({type(ex).__name__}:{ex})",
                    elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                )
            )

    abort = _check_abort(budget, deadline)
    if abort:
        return None, abort

    # ------------------------------------------------------------------
    # TIER 2: DGGEVX-N + Exact Nullity + Exact-Interval Gershgorin + ordqz
    # ------------------------------------------------------------------
    if not force_tier3:
        t0 = time.perf_counter()
        try:
            vx = run_dggevx_n(K_blk, G_blk)
            alpha, beta = vx["alpha"], vx["beta"]
            vl, vr = vx["left"], vx["right"]
            if np.any(alpha.imag != 0.0):
                attempts.append(
                    AttemptRecord(
                        block_id=block_id,
                        block_order=n,
                        tier="Tier2",
                        method="DGGEVX-N",
                        outcome="Escalated",
                        reason="NonRealCandidatesInDGGEVX",
                        elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                    )
                )
            else:
                ar = alpha.real
                vr_r = vr.real
                vl_r = vl.real
                with np.errstate(all="ignore"):
                    q_blk = np.where((beta == 0.0) & (ar != 0.0), np.inf, ar / beta)
                    lam_cand = np.where(np.isinf(q_blk), np.inf, np.ldexp(q_blk, exp_shift))
                if np.any(np.isnan(q_blk)):
                    attempts.append(
                        AttemptRecord(
                            block_id=block_id,
                            block_order=n,
                            tier="Tier2",
                            method="DGGEVX-N",
                            outcome="Escalated",
                            reason="Indeterminate0over0",
                            elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                        )
                    )
                else:
                    proven_null = 0
                    null_ok = True
                    has_zero_or_tiny_beta = bool(
                        np.any(beta == 0.0) or np.any(np.abs(beta) <= 1e-12 * np.abs(ar))
                    )
                    if has_zero_or_tiny_beta:
                        if n <= budget.max_exact_block_order:
                            m0, no_chain, v_null, u_null = exact_nullity_and_basis(K_blk, G_blk, strict_sym)
                            if not no_chain:
                                attempts.append(
                                    AttemptRecord(
                                        block_id=block_id,
                                        block_order=n,
                                        tier="Tier2",
                                        method="DGGEVX-N+ExactNullity",
                                        outcome="Refused",
                                        reason="DefectiveInfiniteChain",
                                        elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                                    )
                                )
                                return None, "DefectiveInfiniteChain"
                            proven_null = m0
                            if m0 > 0 and v_null is not None and u_null is not None:
                                ratios = np.where(ar != 0.0, np.abs(beta / ar), np.inf)
                                null_cols = np.argsort(ratios)[:m0]
                                vr_r = vr_r.copy()
                                vl_r = vl_r.copy()
                                vr_r[:, null_cols] = v_null
                                vl_r[:, null_cols] = u_null
                                q_blk = q_blk.copy()
                                q_blk[null_cols] = float("inf")
                                lam_cand = lam_cand.copy()
                                lam_cand[null_cols] = float("inf")
                        else:
                            null_ok = False

                    if not null_ok:
                        attempts.append(
                            AttemptRecord(
                                block_id=block_id,
                                block_order=n,
                                tier="Tier2",
                                method="DGGEVX-N",
                                outcome="Escalated",
                                reason="LargeBlockNearZeroBeta",
                                elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                            )
                        )
                    else:
                        r_right = homogeneous_residual_scaled(K_blk, G_blk, q_blk, vr_r)
                        r_left = homogeneous_residual_scaled(K_blk.T, G_blk.T, q_blk, vl_r)
                        max_rr = float(np.nanmax(r_right)) if np.all(np.isfinite(r_right)) else float("inf")
                        max_rl = float(np.nanmax(r_left)) if np.all(np.isfinite(r_left)) else float("inf")
                        if max_rr > RES_TOL or max_rl > RES_TOL:
                            attempts.append(
                                AttemptRecord(
                                    block_id=block_id,
                                    block_order=n,
                                    tier="Tier2",
                                    method="DGGEVX-N",
                                    outcome="Escalated",
                                    reason=f"ResidualExceeded(r={max_rr:.2e},l={max_rl:.2e})",
                                    elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                                )
                            )
                        else:
                            dots = np.sum(vl_r * (K_blk @ vr_r), axis=0)
                            if np.any(np.abs(dots) <= 1e-300) or not np.all(np.isfinite(dots)):
                                attempts.append(
                                    AttemptRecord(
                                        block_id=block_id,
                                        block_order=n,
                                        tier="Tier2",
                                        method="DGGEVX-N",
                                        outcome="Escalated",
                                        reason="DegenerateBiorthogonalNorm",
                                        elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                                    )
                                )
                            else:
                                sc_v = np.sqrt(np.abs(dots))
                                V_bio = vr_r / sc_v[None, :]
                                U_bio = vl_r / (np.sign(dots) * sc_v)[None, :]
                                if proven_null > 1:
                                    null_cols = np.flatnonzero(np.isinf(lam_cand))
                                    M_null = U_bio[:, null_cols].T @ (K_blk @ V_bio[:, null_cols])
                                    U_bio[:, null_cols] = U_bio[:, null_cols] @ la.inv(M_null).T

                                ok_g, why_g, comps, meta = certify_gershgorin_block(
                                    K_blk,
                                    G_blk,
                                    U_bio,
                                    V_bio,
                                    strict_sym=strict_sym,
                                    proven_nullity=proven_null,
                                    exp_shift=exp_shift,
                                )
                                if ok_g:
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
                                    attempts.append(
                                        AttemptRecord(
                                            block_id=block_id,
                                            block_order=n,
                                            tier="Tier2",
                                            method=mtag,
                                            outcome="Certified",
                                            reason=why_g,
                                            elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                                            details=meta,
                                        )
                                    )
                                    return (
                                        _BlockCert(
                                            block_id=block_id,
                                            indices=indices,
                                            tier="Tier2",
                                            method=mtag,
                                            lambdas=lam_cand,
                                            left=U_bio,
                                            right=V_bio,
                                            components=comps,
                                            max_right_res=max_rr,
                                            max_left_res=max_rl,
                                            max_dk_sin_theta=float(meta.get("max_dk_sin_theta", 0.0)),
                                            schur_sep=schur_sep,
                                            ldl_checks=[],
                                            is_max_refined=False,
                                        ),
                                        None,
                                    )
                                else:
                                    attempts.append(
                                        AttemptRecord(
                                            block_id=block_id,
                                            block_order=n,
                                            tier="Tier2",
                                            method="DGGEVX-N+Gershgorin",
                                            outcome="Escalated",
                                            reason=why_g,
                                            elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                                            details=meta,
                                        )
                                    )
        except Exception as ex:
            attempts.append(
                AttemptRecord(
                    block_id=block_id,
                    block_order=n,
                    tier="Tier2",
                    method="DGGEVX-N",
                    outcome="Escalated",
                    reason=f"Exception({type(ex).__name__}:{ex})",
                    elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                )
            )

    # ------------------------------------------------------------------
    # TIER 3: Budgeted & Timed High-Precision / Exact Escalation (<= 288 bit)
    # ------------------------------------------------------------------
    abort = _check_abort(budget, deadline)
    if abort:
        return None, abort

    if not budget.allow_tier3:
        attempts.append(
            AttemptRecord(
                block_id=block_id,
                block_order=n,
                tier="Tier3",
                method="Disabled",
                outcome="Refused",
                reason="Tier3EscalationDisabledByBudget",
                elapsed_ms=0.0,
            )
        )
        return None, "EscalationBudgetRefused"

    if n > budget.max_ball_order:
        attempts.append(
            AttemptRecord(
                block_id=block_id,
                block_order=n,
                tier="Tier3",
                method="BudgetCheck",
                outcome="Refused",
                reason=f"BlockOrderExceedsTier3Budget({n}>{budget.max_ball_order})",
                elapsed_ms=0.0,
            )
        )
        return None, "BudgetExceeded"

    # Tier 3A: Exact Rational Characteristic Polynomial (n <= max_exact_block_order)
    if n <= budget.max_exact_block_order:
        t0 = time.perf_counter()
        try:
            k_q, g_q = _to_fmpq_mat(K_blk), _to_fmpq_mat(G_blk)
            vals, l_mat, r_mat, comps = tier3a_rational_fmpq(
                k_q, g_q, exp_shift, budget, deadline, exact_rational_refine=exact_rational_refine
            )
            lam_scaled = np.where(np.isinf(vals), np.inf, np.ldexp(vals, -exp_shift))
            r_right = homogeneous_residual_scaled(K_blk, G_blk, lam_scaled, r_mat)
            r_left = homogeneous_residual_scaled(K_blk.T, G_blk.T, lam_scaled, l_mat)
            max_rr = float(np.nanmax(r_right)) if np.all(np.isfinite(r_right)) else float("inf")
            max_rl = float(np.nanmax(r_left)) if np.all(np.isfinite(r_left)) else float("inf")
            if max_rr > RES_TOL or max_rl > RES_TOL:
                raise ArithmeticError(f"RationalResidualTooHigh(r={max_rr:.2e},l={max_rl:.2e})")
            for c in comps:
                c.block_id = block_id
            mtag = f"Rational{budget.max_ball_prec_bits}"
            attempts.append(
                AttemptRecord(
                    block_id=block_id,
                    block_order=n,
                    tier="Tier3A",
                    method=mtag,
                    outcome="Certified",
                    reason="ExactCharpolyAndNullspace",
                    elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                )
            )
            return (
                _BlockCert(
                    block_id=block_id,
                    indices=indices,
                    tier="Tier3A",
                    method=mtag,
                    lambdas=vals,
                    left=l_mat,
                    right=r_mat,
                    components=comps,
                    max_right_res=max_rr,
                    max_left_res=max_rl,
                    max_dk_sin_theta=0.0,
                    schur_sep=float("nan"),
                    ldl_checks=[],
                    is_max_refined=exact_rational_refine or (n <= 16),
                ),
                None,
            )
        except TimeoutError as ex:
            attempts.append(
                AttemptRecord(
                    block_id=block_id,
                    block_order=n,
                    tier="Tier3A",
                    method=f"Rational{budget.max_ball_prec_bits}",
                    outcome="Refused",
                    reason=str(ex),
                    elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                )
            )
            return None, str(ex)
        except ValueError as ex:
            if str(ex) == "ComplexSpectrum":
                attempts.append(
                    AttemptRecord(
                        block_id=block_id,
                        block_order=n,
                        tier="Tier3A",
                        method=f"Rational{budget.max_ball_prec_bits}",
                        outcome="Refused",
                        reason="ComplexSpectrum",
                        elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                    )
                )
                return None, "ComplexSpectrum"
            attempts.append(
                AttemptRecord(
                    block_id=block_id,
                    block_order=n,
                    tier="Tier3A",
                    method=f"Rational{budget.max_ball_prec_bits}",
                    outcome="Escalated",
                    reason=str(ex),
                    elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                )
            )
        except Exception as ex:
            if "DefectiveInfiniteChain" in str(ex):
                attempts.append(
                    AttemptRecord(
                        block_id=block_id,
                        block_order=n,
                        tier="Tier3A",
                        method=f"Rational{budget.max_ball_prec_bits}",
                        outcome="Refused",
                        reason="DefectiveInfiniteChain",
                        elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                    )
                )
                return None, "DefectiveInfiniteChain"
            attempts.append(
                AttemptRecord(
                    block_id=block_id,
                    block_order=n,
                    tier="Tier3A",
                    method=f"Rational{budget.max_ball_prec_bits}",
                    outcome="Escalated",
                    reason=f"{type(ex).__name__}:{ex}",
                    elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                )
            )

    # Tier 3I: Blind Exact Signed-Permutation Involution Decomposition (exact algebraic splitting!)
    if budget.allow_involution_decomp and n >= 2:
        t0 = time.perf_counter()
        inv_res, inv_err = tier3i_involution_block(
            K_blk, G_blk, exp_shift, budget, deadline, exact_rational_refine=exact_rational_refine
        )
        if inv_err in ("Cancelled", "Timeout", "BudgetExceeded", "ComplexSpectrum", "DefectiveInfiniteChain"):
            attempts.append(
                AttemptRecord(
                    block_id=block_id,
                    block_order=n,
                    tier="Tier3I",
                    method="ExactInvolution",
                    outcome="Refused",
                    reason=inv_err,
                    elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                )
            )
            return None, inv_err
        if inv_res is not None:
            vals, l_mat, r_mat, comps, inv_meta = inv_res
            lam_scaled = np.where(np.isinf(vals), np.inf, np.ldexp(vals, -exp_shift))
            r_right = homogeneous_residual_scaled(K_blk, G_blk, lam_scaled, r_mat)
            r_left = homogeneous_residual_scaled(K_blk.T, G_blk.T, lam_scaled, l_mat)
            max_rr = float(np.nanmax(r_right)) if np.all(np.isfinite(r_right)) else float("inf")
            max_rl = float(np.nanmax(r_left)) if np.all(np.isfinite(r_left)) else float("inf")
            if max_rr <= RES_TOL and max_rl <= RES_TOL:
                for c in comps:
                    c.block_id = block_id
                mtag = f"ExactInvolution+Rational{budget.max_ball_prec_bits}"
                attempts.append(
                    AttemptRecord(
                        block_id=block_id,
                        block_order=n,
                        tier="Tier3I",
                        method=mtag,
                        outcome="Certified",
                        reason=f"ExactInvolutionSplit(dims={inv_meta['subspace_dims']})",
                        elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                        details=inv_meta,
                    )
                )
                return (
                    _BlockCert(
                        block_id=block_id,
                        indices=indices,
                        tier="Tier3I",
                        method=mtag,
                        lambdas=vals,
                        left=l_mat,
                        right=r_mat,
                        components=comps,
                        max_right_res=max_rr,
                        max_left_res=max_rl,
                        max_dk_sin_theta=0.0,
                        schur_sep=float("nan"),
                        ldl_checks=[],
                        is_max_refined=True,
                    ),
                    None,
                )
            attempts.append(
                AttemptRecord(
                    block_id=block_id,
                    block_order=n,
                    tier="Tier3I",
                    method="ExactInvolution",
                    outcome="Escalated",
                    reason=f"InvolutionResidualTooHigh(r={max_rr:.2e},l={max_rl:.2e})",
                    elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                    details=inv_meta,
                )
            )
        elif inv_err != "NoExactInvolution":
            attempts.append(
                AttemptRecord(
                    block_id=block_id,
                    block_order=n,
                    tier="Tier3I",
                    method="ExactInvolution",
                    outcome="Escalated",
                    reason=inv_err or "InvolutionFailed",
                    elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                )
            )

    # Tier 3B: FLINT acb_mat Ball Enclosure (160 bit -> max_ball_prec_bits <= 288)
    prec_ladder = [p for p in (160, budget.max_ball_prec_bits) if p <= budget.max_ball_prec_bits]
    prec_ladder = list(dict.fromkeys(prec_ladder))
    for bits in prec_ladder:
        abort = _check_abort(budget, deadline)
        if abort:
            return None, abort
        t0 = time.perf_counter()
        try:
            flint_ctx.prec = bits
            a_arb = arb_mat(K_blk.tolist())
            h_arb = arb_mat(G_blk.tolist())
            vals, l_mat, r_mat, comps = tier3b_ball_arb(a_arb, h_arb, exp_shift, bits, budget, deadline)
            lam_scaled = np.where(np.isinf(vals), np.inf, np.ldexp(vals, -exp_shift))
            r_right = homogeneous_residual_scaled(K_blk, G_blk, lam_scaled, r_mat)
            r_left = homogeneous_residual_scaled(K_blk.T, G_blk.T, lam_scaled, l_mat)
            max_rr = float(np.nanmax(r_right)) if np.all(np.isfinite(r_right)) else float("inf")
            max_rl = float(np.nanmax(r_left)) if np.all(np.isfinite(r_left)) else float("inf")
            if max_rr > RES_TOL or max_rl > RES_TOL:
                raise ArithmeticError(f"BallResidualTooHigh(r={max_rr:.2e},l={max_rl:.2e})")
            for c in comps:
                c.block_id = block_id
            attempts.append(
                AttemptRecord(
                    block_id=block_id,
                    block_order=n,
                    tier="Tier3B",
                    method=f"Ball{bits}",
                    outcome="Certified",
                    reason=f"CertifiedBall{bits}",
                    elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                )
            )
            return (
                _BlockCert(
                    block_id=block_id,
                    indices=indices,
                    tier="Tier3B",
                    method=f"Ball{bits}",
                    lambdas=vals,
                    left=l_mat,
                    right=r_mat,
                    components=comps,
                    max_right_res=max_rr,
                    max_left_res=max_rl,
                    max_dk_sin_theta=0.0,
                    schur_sep=float("nan"),
                    ldl_checks=[],
                    is_max_refined=(bits == budget.max_ball_prec_bits),
                ),
                None,
            )
        except TimeoutError as ex:
            attempts.append(
                AttemptRecord(
                    block_id=block_id,
                    block_order=n,
                    tier="Tier3B",
                    method=f"Ball{bits}",
                    outcome="Refused",
                    reason=str(ex),
                    elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                )
            )
            return None, str(ex)
        except ValueError as ex:
            if str(ex) == "ComplexSpectrum":
                attempts.append(
                    AttemptRecord(
                        block_id=block_id,
                        block_order=n,
                        tier="Tier3B",
                        method=f"Ball{bits}",
                        outcome="Refused",
                        reason="ComplexSpectrum",
                        elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                    )
                )
                return None, "ComplexSpectrum"
            attempts.append(
                AttemptRecord(
                    block_id=block_id,
                    block_order=n,
                    tier="Tier3B",
                    method=f"Ball{bits}",
                    outcome="Escalated",
                    reason=str(ex),
                    elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                )
            )
        except Exception as ex:
            attempts.append(
                AttemptRecord(
                    block_id=block_id,
                    block_order=n,
                    tier="Tier3B",
                    method=f"Ball{bits}",
                    outcome="Escalated",
                    reason=f"{type(ex).__name__}:{ex}",
                    elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                )
            )

    # Tier 3C: Strictly-Symmetric-Only Multiple Cluster Enclosure (<= 288 bit)
    if strict_sym:
        abort = _check_abort(budget, deadline)
        if abort:
            return None, abort
        t0 = time.perf_counter()
        try:
            vals, l_mat, r_mat, comps = tier3c_sym_cluster_block(K_blk, G_blk, exp_shift, budget, deadline)
            lam_scaled = np.where(np.isinf(vals), np.inf, np.ldexp(vals, -exp_shift))
            r_right = homogeneous_residual_scaled(K_blk, G_blk, lam_scaled, r_mat)
            max_rr = float(np.nanmax(r_right)) if np.all(np.isfinite(r_right)) else float("inf")
            if max_rr > RES_TOL:
                raise ArithmeticError(f"ClusterResidualTooHigh({max_rr:.2e})")
            for c in comps:
                c.block_id = block_id
            mtag = f"SymCluster{budget.max_ball_prec_bits}"
            attempts.append(
                AttemptRecord(
                    block_id=block_id,
                    block_order=n,
                    tier="Tier3C",
                    method=mtag,
                    outcome="Certified",
                    reason=f"CertifiedStrictSymCluster{budget.max_ball_prec_bits}",
                    elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                )
            )
            return (
                _BlockCert(
                    block_id=block_id,
                    indices=indices,
                    tier="Tier3C",
                    method=mtag,
                    lambdas=vals,
                    left=l_mat,
                    right=r_mat,
                    components=comps,
                    max_right_res=max_rr,
                    max_left_res=max_rr,
                    max_dk_sin_theta=0.0,
                    schur_sep=float("nan"),
                    ldl_checks=[],
                    is_max_refined=True,
                ),
                None,
            )
        except TimeoutError as ex:
            return None, str(ex)
        except Exception as ex:
            attempts.append(
                AttemptRecord(
                    block_id=block_id,
                    block_order=n,
                    tier="Tier3C",
                    method=f"SymCluster{budget.max_ball_prec_bits}",
                    outcome="Refused",
                    reason=f"{type(ex).__name__}:{ex}",
                    elapsed_ms=(time.perf_counter() - t0) * 1000.0,
                )
            )

    return None, "UncertifiedSpectrum"


# ---------------------------------------------------------------------------
# Subspace & Cluster Rank Verification on Certified Exact Clusters
# ---------------------------------------------------------------------------
def _audit_published_clusters(
    K: np.ndarray,
    G: np.ndarray,
    pub_lambdas: np.ndarray,
    pub_right: np.ndarray,
    pub_left: np.ndarray,
    pub_groups: list[list[CertifiedComponent]],
    col_to_pub_pos: dict[int, int],
) -> tuple[bool, float, list[PublishedClusterRecord]]:
    """
    Verify SVD full column rank and compute original-coordinate residuals & orthonormal
    subspace projector hashes for every certified cluster in the published prefix.
    """
    clusters = partition_published_clusters_exact(pub_groups, CLUSTER_GAP_Q)
    min_ratio = 1.0
    records: list[PublishedClusterRecord] = []

    pub_r_res = homogeneous_residual(K, G, pub_lambdas, pub_right)
    pub_l_res = homogeneous_residual(K.T, G.T, pub_lambdas, pub_left)

    for ci, cl_comps in enumerate(clusters):
        pos_idxs: list[int] = []
        for c in cl_comps:
            for gc in c.global_cols:
                pos_idxs.append(col_to_pub_pos[gc])
        pos_idxs.sort()
        V_cl = pub_right[:, pos_idxs]
        s = la.svdvals(V_cl)
        if len(s) == 0 or s[0] == 0.0 or not np.all(np.isfinite(s)):
            return False, 0.0, records
        ratio = float(s[-1] / s[0])
        num_rank = int(np.sum(s > RANK_RATIO_TOL * s[0]))
        if len(pos_idxs) > 1:
            min_ratio = min(min_ratio, ratio)

        # Canonical orthonormal projector P = Q Q^T (basis/sign/permutation invariant!)
        Q_cl, _, _ = la.svd(V_cl, full_matrices=False)
        proj = np.ascontiguousarray(Q_cl @ Q_cl.T, dtype="<f8")
        proj_sha = hashlib.sha256(proj.tobytes()).hexdigest()

        lo_q = min(c.lam_iv.lo for c in cl_comps if c.lam_iv is not None)
        hi_q = max(c.lam_iv.hi for c in cl_comps if c.lam_iv is not None)
        cl_iv = ExactInterval(lo_q, hi_q)

        rec = PublishedClusterRecord(
            cluster_index=ci,
            mode_indices_1based=[p + 1 for p in pos_idxs],
            multiplicity=len(pos_idxs),
            lam_lo_down=cl_iv.lo_float_down(),
            lam_hi_up=cl_iv.hi_float_up(),
            lam_mid_values=[float(pub_lambdas[p]) for p in pos_idxs],
            exact_interval_str=cl_iv.to_compact_str(),
            max_right_residual=float(np.max(pub_r_res[pos_idxs])),
            max_left_residual=float(np.max(pub_l_res[pos_idxs])),
            svd_singular_values=[float(x) for x in s],
            svd_rank_ratio=ratio,
            numeric_rank=num_rank,
            subspace_projector_sha256=proj_sha,
        )
        records.append(rec)
        if len(pos_idxs) > 1 and ratio <= RANK_RATIO_TOL:
            return False, ratio, records

    return True, min_ratio, records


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
    Accepts ONLY (K, G, request, budget). Never uses case names or reference lookups.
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
        peak_w, rss_b = _mem_snapshot()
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
            peak_wset_bytes=peak_w,
            rss_bytes=rss_b,
        )

    # 0A: Pre-cancellation / timeout / RSS ceiling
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

    # 0C: Order & Memory Budget Guards (aligned with B2)
    if n > budget.max_order:
        return _refuse(
            "BudgetExceeded", f"OrderExceedsBudget({n}>{budget.max_order})", order=n, k_sha=k_sha, g_sha=g_sha
        )
    est_bytes = _estimate_dense_bytes(n)
    if est_bytes > budget.max_memory_bytes or est_bytes > budget.max_dense_stage_bytes:
        return _refuse(
            "BudgetExceeded",
            f"MemoryEstimateExceedsBudget({est_bytes}>min({budget.max_memory_bytes},{budget.max_dense_stage_bytes}))",
            order=n,
            k_sha=k_sha,
            g_sha=g_sha,
        )

    # 0D: Finiteness Guard
    if not (np.all(np.isfinite(K)) and np.all(np.isfinite(G))):
        return _refuse("NonFinite", "NonFiniteEntryInKOrG", order=n, k_sha=k_sha, g_sha=g_sha)

    # 0E: Scale-Invariant Symmetry Audit (NEVER overwrite original counts with averaged copy)
    k_strict = bool(np.array_equal(K, K.T))
    g_strict = bool(np.array_equal(G, G.T))
    k_max = float(np.max(np.abs(K)))
    g_max = float(np.max(np.abs(G)))

    if k_strict or k_max == 0.0:
        k_asym_rel = 0.0
        k_asym_max_norm = 0.0
    else:
        ek_tmp = int(np.frexp(k_max)[1])
        Kt = np.ldexp(K, -ek_tmp)
        k_asym_rel = float(np.linalg.norm(Kt - Kt.T, "fro") / np.linalg.norm(Kt, "fro"))
        k_asym_max_norm = float(np.max(np.abs(Kt - Kt.T)) / np.max(np.abs(Kt)))

    if g_strict or g_max == 0.0:
        g_asym_rel = 0.0
        g_asym_max_norm = 0.0
    else:
        eg_tmp = int(np.frexp(g_max)[1])
        Gt = np.ldexp(G, -eg_tmp)
        g_asym_rel = float(np.linalg.norm(Gt - Gt.T, "fro") / np.linalg.norm(Gt, "fro"))
        g_asym_max_norm = float(np.max(np.abs(Gt - Gt.T)) / np.max(np.abs(Gt)))

    if k_strict and g_strict:
        sym_cls = "StrictSymmetric"
    elif (k_asym_max_norm <= SYM_TOL) and (g_asym_max_norm <= SYM_TOL):
        sym_cls = "NearSymmetric"
    else:
        sym_cls = "Asymmetric"

    if sym_cls == "Asymmetric" and not budget.allow_asymmetric:
        return _refuse(
            "Asymmetry",
            f"AsymmetryExceedsTol(k={k_asym_rel:.2e},g={g_asym_rel:.2e})",
            order=n,
            k_sha=k_sha,
            g_sha=g_sha,
            sym_cls=sym_cls,
            k_asym=k_asym_rel,
            g_asym=g_asym_rel,
        )

    # 0F: Lossless Binary Power Scaling
    if k_max == 0.0:
        if n <= budget.max_exact_block_order and _to_fmpq_mat(G).rank() < n:
            return _refuse("SingularPencil", "ZeroKAndSingularG", order=n, k_sha=k_sha, g_sha=g_sha, sym_cls=sym_cls)
        return _refuse("NonPositiveK", "ZeroElasticStiffnessK", order=n, k_sha=k_sha, g_sha=g_sha, sym_cls=sym_cls)

    ek = int(np.frexp(k_max)[1])
    eg = int(np.frexp(g_max)[1]) if g_max > 0.0 else 0
    Ks = np.ldexp(K, -ek)
    Gs = np.ldexp(G, -eg) if g_max > 0.0 else np.zeros_like(G)
    if not (np.array_equal(np.ldexp(Ks, ek), K) and (g_max == 0.0 or np.array_equal(np.ldexp(Gs, eg), G))):
        return _refuse(
            "ScaleLoss",
            "BinaryScalingUnderflowLoss",
            order=n,
            k_sha=k_sha,
            g_sha=g_sha,
            sym_cls=sym_cls,
            k_asym=k_asym_rel,
            g_asym=g_asym_rel,
        )
    exp_shift = ek - eg

    # 0G: Global K Positive Definiteness & SmallPivot Safety Guard (MUST run BEFORE block splitting)
    Ks_sym = Ks if k_strict else 0.5 * (Ks + Ks.T)
    Ks_asym_fro = 0.0 if k_strict else float(np.linalg.norm(Ks - Ks_sym, "fro"))

    if sym_cls != "Asymmetric":
        ok_pd, why_pd = verify_positive_definite(Ks_sym, asym_fro=Ks_asym_fro)
        if not ok_pd:
            if n <= budget.max_exact_block_order:
                stacked_rank = _to_fmpq_mat(np.vstack((Ks, Gs))).rank()
                if stacked_rank < n:
                    return _refuse(
                        "SingularPencil",
                        f"CommonNullspace(rank={stacked_rank}<{n})",
                        order=n,
                        k_sha=k_sha,
                        g_sha=g_sha,
                        sym_cls=sym_cls,
                        k_asym=k_asym_rel,
                        g_asym=g_asym_rel,
                    )
            else:
                s_st = la.svdvals(np.vstack((Ks, Gs)))
                if s_st[-1] <= 1e-14 * s_st[0]:
                    return _refuse(
                        "SingularPencil",
                        f"SuspectedCommonNullspace(svRatio={s_st[-1]/s_st[0]:.2e})",
                        order=n,
                        k_sha=k_sha,
                        g_sha=g_sha,
                        sym_cls=sym_cls,
                        k_asym=k_asym_rel,
                        g_asym=g_asym_rel,
                    )
            return _refuse(
                "NonPositiveK",
                f"KNotPositiveDefinite({why_pd})",
                order=n,
                k_sha=k_sha,
                g_sha=g_sha,
                sym_cls=sym_cls,
                k_asym=k_asym_rel,
                g_asym=g_asym_rel,
            )

        k_inf = float(np.linalg.norm(Ks_sym, np.inf))
        shifted = Ks_sym.copy()
        shifted[np.diag_indices(n)] -= SMALL_PIVOT_TOL * k_inf
        try:
            la.cholesky(shifted, lower=True, check_finite=False)
        except la.LinAlgError:
            return _refuse(
                "SmallPivot",
                f"UnsafeElasticSpectralLowerBound(tol={SMALL_PIVOT_TOL:.0e})",
                order=n,
                k_sha=k_sha,
                g_sha=g_sha,
                sym_cls=sym_cls,
                k_asym=k_asym_rel,
                g_asym=g_asym_rel,
                k_pd=True,
            )
    else:
        if n <= budget.max_exact_block_order:
            rk = _to_fmpq_mat(Ks).rank()
            if rk < n:
                r_st = _to_fmpq_mat(np.vstack((Ks, Gs))).rank()
                code = "SingularPencil" if r_st < n else "NonPositiveK"
                return _refuse(
                    code,
                    f"AsymmetricSingularK(rankK={rk},rankStack={r_st})",
                    order=n,
                    k_sha=k_sha,
                    g_sha=g_sha,
                    sym_cls=sym_cls,
                    k_asym=k_asym_rel,
                    g_asym=g_asym_rel,
                )

    # 0H: Exact Nonzero Structural Connected-Component Decomposition (ZERO threshold dropping)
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
            block_id=b_id,
            indices=ix,
            K_blk=kb,
            G_blk=gb,
            exp_shift=exp_shift,
            strict_sym=b_strict,
            near_sym=b_near,
            request_hint=request,
            budget=budget,
            deadline=deadline,
            attempts=attempts,
        )
        if err is not None or bc is None:
            return _refuse(
                err or "UncertifiedSpectrum",
                f"Block{b_id}Failed({err})",
                order=n,
                k_sha=k_sha,
                g_sha=g_sha,
                sym_cls=sym_cls,
                k_asym=k_asym_rel,
                g_asym=g_asym_rel,
                k_pd=(sym_cls != "Asymmetric"),
                blk_orders=block_orders,
            )
        block_certs.append(bc)

    # ------------------------------------------------------------------
    # Global Cross-Block Assembly & Exact Prefix Boundary Certification
    # ------------------------------------------------------------------
    max_bnd_passes = nb + 2
    bnd_status = "AmbiguousBoundary"
    prefix_count = 0
    pub_groups: list[list[CertifiedComponent]] = []

    for _pass in range(max_bnd_passes):
        all_comps = [c for bc in block_certs for c in bc.components]
        pos_comps = [c for c in all_comps if c.kind == "pos"]
        bnd_status, prefix_count, ambig_blocks, pub_groups = certify_boundary_exact(
            pos_comps, request, CLUSTER_GAP_Q
        )
        if bnd_status != "AmbiguousBoundary":
            break

        # Find blocks that have not yet reached max exact/288-bit refinement
        to_refine = [b_id for b_id in sorted(ambig_blocks) if not block_certs[b_id].is_max_refined]
        if not to_refine:
            return _refuse(
                "AmbiguousClusterBoundary",
                f"PrefixClusterBoundaryUnprovableAtMaxPrecision(blocks={sorted(ambig_blocks)})",
                order=n,
                k_sha=k_sha,
                g_sha=g_sha,
                sym_cls=sym_cls,
                k_asym=k_asym_rel,
                g_asym=g_asym_rel,
                k_pd=(sym_cls != "Asymmetric"),
                blk_orders=block_orders,
            )

        for b_id in to_refine:
            ix = block_indices[b_id]
            kb = Ks[np.ix_(ix, ix)]
            gb = Gs[np.ix_(ix, ix)]
            b_strict = bool(np.array_equal(kb, kb.T) and np.array_equal(gb, gb.T))
            b_near = (not b_strict) and (sym_cls == "NearSymmetric")
            bc, err = _certify_single_block(
                block_id=b_id,
                indices=ix,
                K_blk=kb,
                G_blk=gb,
                exp_shift=exp_shift,
                strict_sym=b_strict,
                near_sym=b_near,
                request_hint=request,
                budget=budget,
                deadline=deadline,
                attempts=attempts,
                force_tier3=True,
                exact_rational_refine=True,
            )
            if err is not None or bc is None:
                return _refuse(
                    err or "AmbiguousClusterBoundary",
                    f"BoundaryEscalationFailed(block={b_id},{err})",
                    order=n,
                    k_sha=k_sha,
                    g_sha=g_sha,
                    sym_cls=sym_cls,
                    k_asym=k_asym_rel,
                    g_asym=g_asym_rel,
                    k_pd=(sym_cls != "Asymmetric"),
                    blk_orders=block_orders,
                )
            block_certs[b_id] = bc
    else:
        return _refuse(
            "AmbiguousClusterBoundary",
            "PrefixClusterBoundaryRemainsAmbiguousAfterEscalation",
            order=n,
            k_sha=k_sha,
            g_sha=g_sha,
            sym_cls=sym_cls,
            k_asym=k_asym_rel,
            g_asym=g_asym_rel,
            k_pd=(sym_cls != "Asymmetric"),
            blk_orders=block_orders,
        )

    # Assemble global vectors and eigenvalues, recording exact global_cols on every component
    full_lambdas = np.zeros(n, dtype=np.float64)
    full_right = np.zeros((n, n), dtype=np.float64)
    full_left = np.zeros((n, n), dtype=np.float64)
    col = 0
    for bc in block_certs:
        m = len(bc.indices)
        full_lambdas[col : col + m] = bc.lambdas
        full_right[bc.indices, col : col + m] = bc.right
        full_left[bc.indices, col : col + m] = bc.left
        for c in bc.components:
            c.global_cols = tuple(col + j for j in c.block_cols)
        col += m

    all_comps = [c for bc in block_certs for c in bc.components]
    pos_count = sum(c.multiplicity for c in all_comps if c.kind == "pos")
    neg_count = sum(c.multiplicity for c in all_comps if c.kind == "neg")
    inf_count = sum(c.multiplicity for c in all_comps if c.kind == "inf")
    floor_count = sum(c.multiplicity for c in all_comps if c.kind == "floor")
    if pos_count + neg_count + inf_count + floor_count != n:
        return _refuse(
            "CountConservationError",
            f"CountSum({pos_count + neg_count + inf_count + floor_count})!=Order({n})",
            order=n,
            k_sha=k_sha,
            g_sha=g_sha,
            sym_cls=sym_cls,
            k_asym=k_asym_rel,
            g_asym=g_asym_rel,
            k_pd=(sym_cls != "Asymmetric"),
            blk_orders=block_orders,
        )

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

    if bnd_status == "Insufficient":
        peak_w, rss_b = _mem_snapshot()
        return CertResult(
            status="InsufficientRoots",
            reason=f"CertifiedFullSpectrumHasOnly{pos_count}PositiveRoots(request={request})",
            order=n,
            request=request,
            k_sha256=k_sha,
            g_sha256=g_sha,
            symmetry_class=sym_cls,
            k_asym_rel=k_asym_rel,
            g_asym_rel=g_asym_rel,
            k_positive_definite=(sym_cls != "Asymmetric"),
            block_orders=block_orders,
            route_summary=route_summary,
            highest_tier=highest_tier,
            pos_count=pos_count,
            neg_count=neg_count,
            inf_count=inf_count,
            floor_count=floor_count,
            published_count=0,
            full_lambdas=full_lambdas,
            full_right_vectors=full_right,
            full_left_vectors=full_left,
            components=all_comps,
            max_right_residual=max_rr,
            max_left_residual=max_rl,
            max_dk_sin_theta=max_dk,
            schur_min_sep=min_schur,
            ldl_inertia_checks=ldl_all,
            attempts=attempts,
            elapsed_ms=(time.perf_counter() - t_start) * 1000.0,
            peak_wset_bytes=peak_w,
            rss_bytes=rss_b,
        )

    # Extract exact certified prefix columns DIRECTLY from certified pub_groups (never float > FLOOR!)
    # Order super-groups strictly ascending; within each super-group sort by exact (lo, hi) then float lambda.
    pub_global_cols: list[int] = []
    for grp in pub_groups:
        grp_entries: list[tuple[fmpq, fmpq, float, int]] = []
        for c in grp:
            assert c.lam_iv is not None
            for gc in c.global_cols:
                grp_entries.append((c.lam_iv.lo, c.lam_iv.hi, float(full_lambdas[gc]), gc))
        grp_entries.sort(key=lambda t: (t[0], t[1], t[2]))
        pub_global_cols.extend(t[3] for t in grp_entries)

    if len(pub_global_cols) != prefix_count:
        return _refuse(
            "ClassificationMismatch",
            f"ComponentColCount({len(pub_global_cols)})!=CertifiedPrefixCount({prefix_count})",
            order=n,
            k_sha=k_sha,
            g_sha=g_sha,
            sym_cls=sym_cls,
            k_asym=k_asym_rel,
            g_asym=g_asym_rel,
            k_pd=(sym_cls != "Asymmetric"),
            blk_orders=block_orders,
        )

    pub_idx = np.array(pub_global_cols, dtype=np.intp)
    pub_lambdas = full_lambdas[pub_idx]
    pub_right = full_right[:, pub_idx]
    pub_left = full_left[:, pub_idx]

    r_norms = np.linalg.norm(pub_right, axis=0, keepdims=True)
    l_norms = np.linalg.norm(pub_left, axis=0, keepdims=True)
    if np.any(r_norms == 0.0) or not np.all(np.isfinite(r_norms)):
        return _refuse("InvalidVector", "ZeroOrNonFinitePublishedRightVector", order=n, k_sha=k_sha, g_sha=g_sha)
    if np.any(l_norms == 0.0) or not np.all(np.isfinite(l_norms)):
        return _refuse("InvalidVector", "ZeroOrNonFinitePublishedLeftVector", order=n, k_sha=k_sha, g_sha=g_sha)
    pub_right = pub_right / r_norms
    pub_left = pub_left / l_norms

    # Global original-coordinate residual verification on published prefix (both right and left!)
    pub_r_res = homogeneous_residual(K, G, pub_lambdas, pub_right)
    pub_l_res = homogeneous_residual(K.T, G.T, pub_lambdas, pub_left)
    max_pub_r_res = float(np.nanmax(pub_r_res)) if np.all(np.isfinite(pub_r_res)) else float("inf")
    max_pub_l_res = float(np.nanmax(pub_l_res)) if np.all(np.isfinite(pub_l_res)) else float("inf")
    if max_pub_r_res > RES_TOL or max_pub_l_res > RES_TOL:
        return _refuse(
            "ResidualFailure",
            f"PublishedPrefixResidualExceeded(r={max_pub_r_res:.2e},l={max_pub_l_res:.2e})",
            order=n,
            k_sha=k_sha,
            g_sha=g_sha,
            sym_cls=sym_cls,
            k_asym=k_asym_rel,
            g_asym=g_asym_rel,
            k_pd=(sym_cls != "Asymmetric"),
            blk_orders=block_orders,
        )

    # Global exact-cluster SVD rank & subspace verification on published prefix
    col_to_pub_pos = {gc: pos for pos, gc in enumerate(pub_global_cols)}
    rank_ok, min_svd_ratio, cluster_records = _audit_published_clusters(
        K, G, pub_lambdas, pub_right, pub_left, pub_groups, col_to_pub_pos
    )
    if not rank_ok:
        return _refuse(
            "ClusterRankDeficient",
            f"PublishedClusterRankFailed(minSvdRatio={min_svd_ratio:.2e})",
            order=n,
            k_sha=k_sha,
            g_sha=g_sha,
            sym_cls=sym_cls,
            k_asym=k_asym_rel,
            g_asym=g_asym_rel,
            k_pd=(sym_cls != "Asymmetric"),
            blk_orders=block_orders,
        )

    # Independent Verified LDL^T Inertia check at exact global prefix cut (strictly symmetric only)
    if sym_cls == "StrictSymmetric" and budget.verify_ldl_inertia and prefix_count < pos_count:
        pub_comp_ids = {id(c) for grp in pub_groups for c in grp}
        rem_pos_comps = [c for c in all_comps if c.kind == "pos" and id(c) not in pub_comp_ids]
        lam_last_hi = max(c.lam_iv.hi for c in pub_groups[-1] if c.lam_iv is not None)
        lam_next_lo = min(c.lam_iv.lo for c in rem_pos_comps if c.lam_iv is not None)
        if lam_last_hi < lam_next_lo:
            mu_last_lo_q = (fmpq(1) / lam_last_hi) * pow2_fmpq(exp_shift)
            mu_next_hi_q = (fmpq(1) / lam_next_lo) * pow2_fmpq(exp_shift)
            mu_cut_q = (mu_last_lo_q + mu_next_hi_q) * fmpq(1, 2)
            mu_cut = fmpq_to_float_nearest(mu_cut_q)
            if math.isfinite(mu_cut) and mu_next_hi_q < float_to_fmpq(mu_cut) < mu_last_lo_q:
                total_above = 0
                cut_ok = True
                for b_id, ix in enumerate(block_indices):
                    kb = Ks[np.ix_(ix, ix)]
                    gb = Gs[np.ix_(ix, ix)]
                    ok_c, nn_c, np_c, bnd_c, msg_c = verified_ldl_inertia(kb, gb, mu_cut)
                    ldl_all.append(
                        {
                            "block_id": b_id,
                            "shift": mu_cut,
                            "label": "prefix_cut",
                            "verified": ok_c,
                            "n_neg": nn_c,
                            "n_pos": np_c,
                            "bound": bnd_c,
                            "msg": msg_c,
                        }
                    )
                    if not ok_c:
                        cut_ok = False
                        break
                    total_above += np_c
                expected_above = prefix_count + floor_count
                if cut_ok and total_above != expected_above:
                    return _refuse(
                        "InertiaPrefixMismatch",
                        f"LDLPrefixCutCount({total_above})!=Expected({expected_above})",
                        order=n,
                        k_sha=k_sha,
                        g_sha=g_sha,
                        sym_cls=sym_cls,
                        k_asym=k_asym_rel,
                        g_asym=g_asym_rel,
                        k_pd=True,
                        blk_orders=block_orders,
                    )

    # Final cancellation/budget check before committing published result
    abort = _check_abort(budget, deadline)
    if abort:
        return _refuse(
            abort,
            f"FinalCheck{abort}",
            order=n,
            k_sha=k_sha,
            g_sha=g_sha,
            sym_cls=sym_cls,
            k_asym=k_asym_rel,
            g_asym=g_asym_rel,
            k_pd=(sym_cls != "Asymmetric"),
            blk_orders=block_orders,
        )

    peak_w, rss_b = _mem_snapshot()
    return CertResult(
        status="Certified",
        reason=f"FullSpectrumAndCompletePrefixCertified({route_summary})",
        order=n,
        request=request,
        k_sha256=k_sha,
        g_sha256=g_sha,
        symmetry_class=sym_cls,
        k_asym_rel=k_asym_rel,
        g_asym_rel=g_asym_rel,
        k_positive_definite=(sym_cls != "Asymmetric"),
        block_orders=block_orders,
        route_summary=route_summary,
        highest_tier=highest_tier,
        pos_count=pos_count,
        neg_count=neg_count,
        inf_count=inf_count,
        floor_count=floor_count,
        published_count=len(pub_lambdas),
        published_lambdas=pub_lambdas,
        published_vectors=pub_right,
        published_left_vectors=pub_left,
        full_lambdas=full_lambdas,
        full_right_vectors=full_right,
        full_left_vectors=full_left,
        components=all_comps,
        published_clusters=cluster_records,
        max_right_residual=max_rr,
        max_left_residual=max_rl,
        max_published_residual=max_pub_r_res,
        max_published_left_residual=max_pub_l_res,
        min_cluster_svd_ratio=min_svd_ratio,
        max_dk_sin_theta=max_dk,
        schur_min_sep=min_schur,
        ldl_inertia_checks=ldl_all,
        attempts=attempts,
        elapsed_ms=(time.perf_counter() - t_start) * 1000.0,
        peak_wset_bytes=peak_w,
        rss_bytes=rss_b,
    )
