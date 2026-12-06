"""
Minimal & False-Positive Counterexample Suite for Animusphere CERT.

Verifies:
1. Mathematical primitives:
   - `triple_bound` vs exact FLINT `arb_mat` on ill-conditioned random/structured triples (zero violations).
   - `verified_ldl_inertia` vs exact rational inertia on symmetric indefinite matrices.
2. All 14 adversarial & minimal counterexamples designed to expose false positives in naive
   certifiers (residual-only, symmetrized-inertia-only, threshold-based nullity, prefix-only,
   balancing-induced overflow, cluster boundary cut, floor rounding, defective infinite chain,
   common nullspace, budget/timeout/cancellation bypass).
"""
from __future__ import annotations

import csv
import json
import math
import threading
import time
from dataclasses import dataclass
from pathlib import Path
from typing import Any

import numpy as np
from flint import arb_mat, ctx as flint_ctx, fmpq, fmpq_mat

from certifier import (
    CertBudget,
    CertResult,
    FLOOR,
    certify_pencil,
    triple_bound,
    verified_ldl_inertia,
)


@dataclass
class CounterexampleReport:
    case_id: str
    category: str
    order: int
    request: int
    expected_status: str
    actual_status: str
    route: str
    highest_tier: str
    pos: int
    neg: int
    inf: int
    floor: int
    published: int
    elapsed_ms: float
    passed: bool
    note: str


def verify_primitives() -> dict[str, Any]:
    """Verify triple_bound vs FLINT arb_mat and verified_ldl_inertia vs exact rational congruence."""
    flint_ctx.prec = 256
    rng = np.random.default_rng(20261206)

    # 1. Verify triple_bound entrywise upper bound on 10 matrices (orders 4..32, wide scaling)
    max_ratio = 0.0
    total_entries = 0
    for n in (4, 8, 16, 32):
        scales = np.exp2(rng.integers(-20, 21, size=n))
        U = rng.standard_normal((n, n)) * scales[:, None]
        M = rng.standard_normal((n, n)) * scales[None, :]
        V = rng.standard_normal((n, n)) / scales[:, None]
        H_hat, E = triple_bound(U.T, M, V)
        H_exact = arb_mat(U.T.tolist()) * arb_mat(M.tolist()) * arb_mat(V.tolist())
        for i in range(n):
            for j in range(n):
                err = float(abs(H_exact[i, j] - H_hat[i, j]).upper())
                bnd = float(E[i, j])
                assert err <= bnd, f"triple_bound violated at n={n} ({i},{j}): err={err} > bnd={bnd}"
                if bnd > 0:
                    max_ratio = max(max_ratio, err / bnd)
                total_entries += 1

    # 2. Verify verified_ldl_inertia against exact rational congruence inertia
    def exact_sym_inertia(mat: np.ndarray) -> tuple[int, int, int]:
        n = mat.shape[0]
        m = [[fmpq(*float(mat[i, j]).as_integer_ratio()) for j in range(n)] for i in range(n)]
        live = set(range(n))
        pos = neg = 0
        while live:
            h = next((i for i in sorted(live) if m[i][i] != 0), None)
            if h is None:
                pair = next(((i, j) for i in sorted(live) for j in sorted(live) if m[i][j] != 0), None)
                if pair is None:
                    break
                h, j = pair
                for i in live:
                    m[h][i] += m[j][i]
                for i in live:
                    m[i][h] += m[i][j]
            d = m[h][h]
            if d > 0:
                pos += 1
            else:
                neg += 1
            live.remove(h)
            aff = [i for i in live if m[i][h] != 0]
            for i in aff:
                for j in aff:
                    m[i][j] -= m[i][h] * m[h][j] / d
        return neg, len(live), pos

    ldl_checked = 0
    for n in (6, 12):
        A = rng.standard_normal((n, n))
        K = A.T @ A + n * np.eye(n)
        K = 0.5 * (K + K.T)
        B = rng.standard_normal((n, n))
        G = 0.5 * (B + B.T)
        for shift in (-2.0, 0.0, 2.0):
            ok, n_neg, n_pos, bnd, _ = verified_ldl_inertia(K, G, shift)
            assert ok, f"Expected verified LDL inertia at n={n}, shift={shift}"
            # Exact matrix G - shift * K (shift is exact power of 2 / small integer)
            exact_M = G - shift * K
            en, ez, ep = exact_sym_inertia(exact_M)
            assert (n_neg, 0, n_pos) == (en, ez, ep), f"LDL inertia mismatch: {(n_neg,0,n_pos)} vs {(en,ez,ep)}"
            ldl_checked += 1

    # Also test that singular M(t) is REFUSED by verified_ldl_inertia (no false positive!)
    K_s = np.eye(4)
    G_s = np.diag([1.0, 2.0, 0.0, -1.0])
    ok_sing, _, _, _, _ = verified_ldl_inertia(K_s, G_s, 0.0)
    assert not ok_sing, "verified_ldl_inertia must refuse singular G - tK"

    return {
        "triple_bound_entries_checked": total_entries,
        "triple_bound_max_err_over_bound": max_ratio,
        "ldl_inertia_cases_matched_exact": ldl_checked,
        "ldl_singular_refused": not ok_sing,
    }


def _make_d52_pencil(delta: float) -> tuple[np.ndarray, np.ndarray]:
    """Non-orthogonal 2x2 pencil with exact eigenvalues 1 and 1/delta (from G2/N)."""
    # T = [[2, 1], [1, -1]], T^T K T = 9 I, T^T G T = 9 diag(1, delta)
    # K = [[2, 1], [1, 5]], G = [[1 + 4*delta, 2 - 2*delta], [2 - 2*delta, 4 + delta]]?
    # Let's compute exact K = 9 * T^{-T} T^{-1} = [[2, 1], [1, 5]]!
    # Check: T^{-1} = (1/3)[[1, 1], [1, -2]].
    # 9 * T^{-T} T^{-1} = [[1,1],[1,-2]] [[1,1],[1,-2]] = [[2, -1], [-1, 5]].
    # Wait: let's match G2's exact construction: T = [[2,1],[1,-1]] => T^{-T} diag(1,d) T^{-1} * 9:
    # [[1,1],[1,-2]] diag(1,d) [[1,1],[1,-2]] = [[1+d, 1-2d], [1-2d, 1+4d]].
    K = np.array([[2.0, -1.0], [-1.0, 5.0]], dtype=np.float64)
    G = np.array([[1.0 + delta, 1.0 - 2.0 * delta], [1.0 - 2.0 * delta, 1.0 + 4.0 * delta]], dtype=np.float64)
    return K, G


def _make_block_weak_pencil(n: int, d: float) -> tuple[np.ndarray, np.ndarray]:
    """G2/N 17-order weak/null direction pencil: first 2x2 block has mu = 2, 2d; rest mu = 3..n."""
    K = np.eye(n, dtype=np.float64)
    G = np.diag(np.arange(1, n + 1, dtype=np.float64))
    G[0, 0] = 1.0 + d
    G[1, 1] = 1.0 + d
    G[0, 1] = 1.0 - d
    G[1, 0] = 1.0 - d
    return K, G


def run_counterexamples() -> tuple[dict[str, Any], list[CounterexampleReport]]:
    prim = verify_primitives()
    reports: list[CounterexampleReport] = []

    def _rec(
        case_id: str,
        category: str,
        K: np.ndarray,
        G: np.ndarray,
        request: int,
        budget: CertBudget,
        expected_status: str,
        check_fn,
        note: str,
    ):
        res = certify_pencil(K, G, request, budget)
        ok = (res.status == expected_status) and bool(check_fn(res))
        reports.append(CounterexampleReport(
            case_id=case_id,
            category=category,
            order=res.order,
            request=request,
            expected_status=expected_status,
            actual_status=res.status,
            route=res.route_summary,
            highest_tier=res.highest_tier,
            pos=res.pos_count,
            neg=res.neg_count,
            inf=res.inf_count,
            floor=res.floor_count,
            published=res.published_count,
            elapsed_ms=res.elapsed_ms,
            passed=ok,
            note=note if ok else f"FAILED: {note} | got status={res.status} reason={res.reason}",
        ))

    # 1. FP_TinySkewComplexPair: 1e-14 skew perturbation inside SYM_TOL creates complex pair 1 +- 1e-14i!
    K1 = np.eye(2)
    G1 = np.array([[1.0, 1e-14], [-1e-14, 1.0]], dtype=np.float64)
    _rec(
        "FP_TinySkewComplexPair", "NearSymComplexFP", K1, G1, 2, CertBudget(),
        "ComplexSpectrum", lambda r: r.published_count == 0 and r.symmetry_class == "NearSymmetric",
        "Symmetrizing G->I falsely yields 2 real roots; CERT refuses double-prec cluster & detects complex pair",
    )

    # 2. FP_TinySkewRankLift: 1e-14 skew perturbation lifts rank(G) from 1 to 2 (lambda2 = 1e28)!
    K2 = np.eye(2)
    G2 = np.array([[1.0, 1e-14], [-1e-14, 0.0]], dtype=np.float64)
    _rec(
        "FP_TinySkewRankLift", "NearSymRankFP", K2, G2, 2, CertBudget(),
        "Certified",
        lambda r: r.pos_count == 2 and r.inf_count == 0 and r.published_count == 2 and r.highest_tier == "Tier3A",
        "Symmetrizing G drops rank to 1 (false inf); CERT escalates to Rational384 and certifies 2 finite pos roots",
    )

    # 3. FP_ResidualOK_RootWrong_d52: DSYGVD (20% err) & DGGEVX-N (27.3% err) both have residual ~2e-16!
    K3, G3 = _make_d52_pencil(2.0 ** -52)
    _rec(
        "FP_ResidualOK_RootWrong_d52", "ResidualFalsePositive", K3, G3, 2, CertBudget(),
        "Certified",
        lambda r: (
            r.pos_count == 2 and r.published_count == 2 and r.highest_tier == "Tier3A"
            and r.published_lambdas is not None
            and abs(r.published_lambdas[1] / (2.0 ** 52) - 1.0) < 1e-12
        ),
        "Residual-only check accepts 27% wrong root; CERT rejects Tier1/Tier2 via Gershgorin and escalates to Rational384",
    )

    # 4a & 4b. FP_NearNull_vs_TrueNull_n17: true null (d=0) vs weak direction (d=2^-48)
    K4a, G4a = _make_block_weak_pencil(17, 0.0)
    _rec(
        "FP_TrueNull_n17", "NullspaceVsWeak", K4a, G4a, 1, CertBudget(),
        "Certified",
        lambda r: r.pos_count == 16 and r.inf_count == 1 and r.published_count == 1 and r.highest_tier == "Tier2",
        "DSYGVD turns mu=0 into noisy finite root; CERT proves exact nullity=1 at Tier2 (DGGEVX-N+ExactNullity)",
    )
    K4b, G4b = _make_block_weak_pencil(17, 2.0 ** -48)
    _rec(
        "FP_WeakFinite_n17_d48", "NullspaceVsWeak", K4b, G4b, 1, CertBudget(),
        "Certified",
        lambda r: r.pos_count == 17 and r.inf_count == 0 and r.published_count == 1,
        "Heuristic mu threshold misclassifies d=2^-48 as inf; CERT certifies all 17 finite positive roots",
    )

    # 5a & 5b. FP_BorderlineCluster_Cut: gap 0.9999e-6 (same cluster -> ret=2) vs 1.0001e-6 (sep -> ret=1)
    K5a = np.eye(3)
    G5a = np.diag([1.0, 1.0 / (1.0 + 0.9999e-6), 0.5])
    _rec(
        "FP_BorderlineCluster_Inside", "ClusterBoundary", K5a, G5a, 1, CertBudget(),
        "Certified", lambda r: r.published_count == 2,
        "Gap 0.9999e-6 <= 1e-6: complete boundary cluster requires returning 2 roots for request=1",
    )
    K5b = np.eye(3)
    G5b = np.diag([1.0, 1.0 / (1.0 + 1.0001e-6), 0.5])
    _rec(
        "FP_BorderlineCluster_Outside", "ClusterBoundary", K5b, G5b, 1, CertBudget(),
        "Certified", lambda r: r.published_count == 1,
        "Gap 1.0001e-6 > 1e-6: strictly separated boundary returns 1 root for request=1",
    )

    # 6. FP_FloorExactCoupled: exact coupled 2x2 binary64 pencil with exact lambda = 1e-12 (must be floor, not pos!)
    K6c = np.array([[2.0, -1.0], [-1.0, 5.0]], dtype=np.float64)
    G6c = 1e12 * K6c
    _rec(
        "FP_FloorExactCoupled", "FloorClassification", K6c, G6c, 1, CertBudget(),
        "InsufficientRoots", lambda r: r.floor_count == 2 and r.pos_count == 0 and r.published_count == 0,
        "Coupled pencil with exact lambda=1e-12: float rounding can falsely promote to pos; CERT classifies as floor",
    )

    # 7. FP_DefectiveInfiniteChain: non-symmetric K=I, G=[[0,1],[0,0]] has dim ker G = 1 but alg mult of inf = 2!
    K7 = np.eye(2)
    G7 = np.array([[0.0, 1.0], [0.0, 0.0]])
    _rec(
        "FP_DefectiveInfiniteChain_FSMGuard", "DefectiveInfinity", K7, G7, 1, CertBudget(allow_asymmetric=False),
        "Asymmetry", lambda r: r.published_count == 0,
        "FSM guard refuses asymmetric pencil immediately",
    )
    _rec(
        "FP_DefectiveInfiniteChain_General", "DefectiveInfinity", K7, G7, 1, CertBudget(allow_asymmetric=True),
        "DefectiveInfiniteChain", lambda r: r.published_count == 0,
        "General non-symmetric path checks chain matrix H=[[G,K],[0,G]] and refuses defective infinite Jordan chain",
    )

    # 8. FP_CommonNullSingular: exact-integer congruent 3x3 singular pencil with common null vector
    H8 = np.array([[1.0, 1.0, 1.0], [1.0, -1.0, 0.0], [1.0, 1.0, -2.0]], dtype=np.float64)
    K8 = H8.T @ np.diag([1.0, 2.0, 0.0]) @ H8
    G8 = H8.T @ np.diag([3.0, 4.0, 0.0]) @ H8
    _rec(
        "FP_CommonNullSingular_3x3", "SingularPencil", K8, G8, 1, CertBudget(),
        "SingularPencil", lambda r: r.published_count == 0,
        "Dense rank-2 common nullspace: DGGEV gives spurious 0/0; CERT proves stacked rank < 3 -> SingularPencil",
    )

    # 9. FP_SmallPivotUnsafeK: diagonal K = diag(1, 1e-13), mathematically SPD but unsafe near-mechanism!
    K9 = np.diag([1.0, 1e-13])
    G9 = np.eye(2)
    _rec(
        "FP_SmallPivotUnsafeK", "UnsafeElasticK", K9, G9, 1, CertBudget(),
        "SmallPivot", lambda r: r.published_count == 0,
        "Global SmallPivot check BEFORE block splitting catches diag(1, 1e-13) even though each 1x1 block is well-conditioned",
    )

    # 10. FP_SubtleIndefiniteK: K = [[1, 1+1e-11], [1+1e-11, 1]], positive diagonals but indefinite!
    K10 = np.array([[1.0, 1.0 + 1e-11], [1.0 + 1e-11, 1.0]])
    G10 = np.eye(2)
    _rec(
        "FP_SubtleIndefiniteK", "UnsafeElasticK", K10, G10, 1, CertBudget(),
        "NonPositiveK", lambda r: r.published_count == 0,
        "Positive diagonal but lambda_min(K)=-1e-11; Rump-shifted Cholesky detects NonPositiveK",
    )

    # 11. FP_HiddenTailRoot_LowRequest: n=18, request=1, trivial lowest root 0.1, hidden d-52 tail block!
    K11 = np.eye(18)
    G11 = np.diag([10.0, 9.0, 8.0, 7.0, 6.0, 5.0, 4.0, 3.0, 2.5, 2.2, 2.0, 1.8, 1.6, 1.4, 1.2, 1.1, 0.0, 0.0])
    Kd, Gd = _make_d52_pencil(2.0 ** -52)
    K11[16:18, 16:18] = Kd
    G11[16:18, 16:18] = Gd
    _rec(
        "FP_HiddenTailRoot_Tier3Allowed", "TailSpectrumCoverage", K11, G11, 1, CertBudget(allow_tier3=True),
        "Certified",
        lambda r: r.pos_count == 18 and r.published_count == 1 and r.highest_tier == "Tier3A",
        "Request=1 still certifies full tail spectrum: escalates ONLY the bad 2x2 tail block to Rational384",
    )
    _rec(
        "FP_HiddenTailRoot_Tier3Blocked", "TailSpectrumCoverage", K11, G11, 1, CertBudget(allow_tier3=False),
        "EscalationBudgetRefused",
        lambda r: r.published_count == 0,
        "When Tier3 disabled, refuses publication even though lowest root 0.1 is trivial (no partial-spectrum admission)",
    )

    # 12. FP_ExactSym_vs_NearSym_DoubleRoot: exact I2 double root (Certified ret=2) vs 1e-16 skew (ComplexSpectrum)
    K12 = np.eye(2)
    G12_sym = np.array([[2.0, 0.5], [0.5, 2.0]])
    # Construct coupled exact double root: K=I2, G=2*I2 is diagonal; use 3x3 coupled with exact double root 1,1,3
    Q12 = np.array([[1.0, 2.0, 2.0], [2.0, 1.0, -2.0], [2.0, -2.0, 1.0]]) / 3.0
    K12c = np.eye(3)
    G12c = Q12 @ np.diag([1.0, 1.0, 0.25]) @ Q12.T
    G12c = 0.5 * (G12c + G12c.T)
    _rec(
        "FP_ExactSymDoubleRoot_Coupled", "SymmetryVsReality", K12c, G12c, 1, CertBudget(),
        "Certified", lambda r: r.published_count == 2 and r.highest_tier == "Tier1",
        "Strictly symmetric coupled double root certifies at Tier1 with complete cluster ret=2",
    )
    G12_skew = np.array([[1.0, 1e-16], [-1e-16, 1.0]])
    _rec(
        "FP_NearSymDoubleRoot_1e16Skew", "SymmetryVsReality", np.eye(2), G12_skew, 1, CertBudget(),
        "ComplexSpectrum", lambda r: r.published_count == 0,
        "Even 1e-16 skew perturbation on a double root creates a complex pair; CERT refuses Tier1 & proves ComplexSpectrum",
    )

    # 13. FP_SpuriousBalanceScaling: 10^8 stiffness scale spread (within SmallPivot) certified without S/B balancing
    D13 = np.diag([1.0, 1e2, 1e-2, 1.0])
    A13 = np.array([
        [4.0, 1.0, 0.5, 0.2],
        [1.0, 5.0, 0.3, 0.1],
        [0.5, 0.3, 6.0, 0.4],
        [0.2, 0.1, 0.4, 7.0],
    ])
    K13 = D13 @ A13 @ D13
    G13 = D13 @ np.diag([1.0, 0.5, 0.25, 0.125]) @ D13
    K13 = 0.5 * (K13 + K13.T)
    G13 = 0.5 * (G13 + G13.T)
    _rec(
        "FP_IllScaledPencil_NoSB", "ScalingAndBalance", K13, G13, 2, CertBudget(),
        "Certified", lambda r: r.pos_count == 4 and r.published_count == 2 and r.max_published_residual <= 1e-8,
        "10^8 stiffness scale spread certified in original coordinates without S/B balancing distortion",
    )

    # 14. Budget, Timeout & Cancellation explicit refusals
    _rec(
        "FP_OrderBudgetExceeded", "ResourceBudget", np.eye(5), np.eye(5), 1, CertBudget(max_order=4),
        "BudgetExceeded", lambda r: r.published_count == 0,
        "Order 5 > max_order=4 explicitly refused with zero published modes",
    )
    _rec(
        "FP_MemoryBudgetExceeded", "ResourceBudget", np.eye(20), np.eye(20), 1, CertBudget(max_memory_bytes=1024),
        "BudgetExceeded", lambda r: r.published_count == 0,
        "Estimated working memory > max_memory_bytes explicitly refused",
    )
    ev = threading.Event()
    ev.set()
    _rec(
        "FP_PreCancelled", "Cancellation", np.eye(4), np.eye(4), 1, CertBudget(cancel_event=ev),
        "Cancelled", lambda r: r.published_count == 0,
        "Pre-set cancellation event explicitly returns Cancelled before work begins",
    )
    _rec(
        "FP_HardTimeout", "Timeout", np.eye(4), np.eye(4), 1, CertBudget(timeout_s=-1.0),
        "Timeout", lambda r: r.published_count == 0,
        "Expired deadline explicitly returns Timeout with zero published modes",
    )

    return prim, reports


def main() -> int:
    prim, reports = run_counterexamples()
    print("Primitive verification:", json.dumps(prim, indent=2))
    passed = sum(1 for r in reports if r.passed)
    print(f"\nCounterexamples: {passed}/{len(reports)} passed")
    for r in reports:
        mark = "PASS" if r.passed else "FAIL"
        print(
            f"  [{mark}] {r.case_id:38s} exp={r.expected_status:23s} got={r.actual_status:23s} "
            f"tier={r.highest_tier:6s} pub={r.published} ({r.elapsed_ms:.2f}ms)"
        )
        if not r.passed:
            print(f"         -> {r.note}")
    return 0 if passed == len(reports) else 1


if __name__ == "__main__":
    raise SystemExit(main())
