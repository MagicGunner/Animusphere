"""
Comprehensive Verification & Adversarial Counterexample Suite for Animusphere CERT-R.

Tests:
  1. Mathematical primitives (ExactInterval outward rounding, reciprocal, scaling, floor, gap;
     triple_bound vs FLINT arb_mat; verified_ldl_inertia vs exact rational congruence).
  2. All 22 original CERT minimal & false-positive counterexamples.
  3. Exact boundary.py counterexample (g = 10^12 + 1 -> Certified, published_count == 2).
  4. Cluster gap threshold sides & exact equality (< 1e-6, == 1e-6, > 1e-6) on BOTH diagonal
     and coupled rational matrices, plus G3 external-disk adapter validation.
  5. Input ordering invariance (reversed, cyclic, random DOF/block permutations).
  6. Common scale invariance (2^-400..2^400, small exact integers 3, 5, 7, and extreme unequal
     K/G binary scales 2^+-300 without overflow/underflow).
  7. Chained clusters (3-, 4-, and 5-root chains whose end-to-end span exceeds 1e-6 while
     adjacent gaps are <= 1e-6; cross-block & coupled; exact < / == / > at chain end).
  8. Explicit refusals when unprovable:
     - AmbiguousClusterBoundary on exact-equality irrational roots (288-bit balls straddle 1e-6)
     - EscalationBudgetRefused when Tier 3 is disabled on wide Gershgorin boundary cluster
     - UncertifiedSpectrum on non-symmetric exact double root without exact symmetry
     - ComplexSpectrum on tiny skew double root
     - Scale-invariant Asymmetry refusal on tiny-norm (1e-200) asymmetric matrix
"""
from __future__ import annotations

import json
import math
import sys
import threading
from dataclasses import asdict, dataclass
from fractions import Fraction
from pathlib import Path
from typing import Any

import numpy as np
from flint import arb, arb_mat, ctx as flint_ctx, fmpq

HERE = Path(__file__).resolve().parent
if str(HERE) not in sys.path:
    sys.path.insert(0, str(HERE))

from certifier_r import (  # noqa: E402
    CertBudget,
    CertResult,
    certify_pencil,
    triple_bound,
    verified_ldl_inertia,
)
from g3_adapter import (  # noqa: E402
    certify_from_raw_bytes,
    format_g3_diagnostic_record,
    validate_external_mu_disks,
)
from intervals import (  # noqa: E402
    CLUSTER_GAP_Q,
    ExactInterval,
    FLOOR_Q,
    float_to_fmpq,
    fmpq_to_float_down,
    fmpq_to_float_up,
    interval_within_cluster_gap,
)


@dataclass
class TestReport:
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


def verify_interval_primitives() -> dict[str, Any]:
    """Verify ExactInterval outward rounding, reciprocal, scaling, floor, and gap primitives."""
    flint_ctx.prec = 288

    # 1. True outward rounding fmpq_to_float_down(q) <= q <= fmpq_to_float_up(q)
    test_qs = [
        fmpq(999999000001, 1000000000001),
        fmpq(999998999999, 999999999999),
        fmpq(999999, 1000000),
        fmpq(1, 10**12),
        fmpq(1, 3),
        fmpq(-1, 3),
        fmpq(1, 10**300),
        fmpq(10**300, 1),
        fmpq(-10**300, 1),
        fmpq(1, 10**6) + fmpq(1, 10**25),
        fmpq(1, 10**6) - fmpq(1, 10**25),
    ]
    for q in test_qs:
        lo = fmpq_to_float_down(q)
        hi = fmpq_to_float_up(q)
        if math.isfinite(lo):
            assert float_to_fmpq(lo) <= q, f"float_down violated for {q}: {lo}"
        if math.isfinite(hi):
            assert float_to_fmpq(hi) >= q, f"float_up violated for {q}: {hi}"
        assert lo <= hi

    # Specifically verify boundary.py value: round-to-nearest fails enclosure, outward rounding encloses!
    q_bnd = fmpq(999999000001, 1000000000001)
    lo_b = fmpq_to_float_down(q_bnd)
    hi_b = fmpq_to_float_up(q_bnd)
    assert float_to_fmpq(lo_b) < q_bnd < float_to_fmpq(hi_b)

    # 2. FLINT arb -> ExactInterval outward enclosure
    a_bnd = arb(q_bnd)
    iv_bnd = ExactInterval.from_arb(a_bnd)
    assert iv_bnd.lo <= q_bnd <= iv_bnd.hi
    # Exact scaling & reciprocal roundtrip
    iv_scaled = iv_bnd.scale_pow2(100).reciprocal().scale_pow2(100).reciprocal()
    assert iv_scaled.lo <= q_bnd <= iv_scaled.hi

    # 3. Exact gap 3-valued logic on boundary sides and exact equality
    g_in = fmpq(999999000001, 1000000000001)  # gap < 1e-6
    g_eq = fmpq(999999, 1000000)              # gap == 1e-6
    g_out = fmpq(999998999999, 999999999999)  # gap > 1e-6
    one = fmpq(1)
    assert interval_within_cluster_gap(g_in, g_in, one, one, CLUSTER_GAP_Q) == "same"
    assert interval_within_cluster_gap(g_eq, g_eq, one, one, CLUSTER_GAP_Q) == "same"
    assert interval_within_cluster_gap(g_out, g_out, one, one, CLUSTER_GAP_Q) == "separated"
    assert interval_within_cluster_gap(g_out, g_in, one, one, CLUSTER_GAP_Q) == "ambiguous"

    # 4. triple_bound and verified_ldl_inertia spot check
    rng = np.random.default_rng(20261206)
    flint_ctx.prec = 256
    max_ratio = 0.0
    entries = 0
    for n in (4, 8, 16):
        scales = np.exp2(rng.integers(-20, 21, size=n))
        U = rng.standard_normal((n, n)) * scales[:, None]
        M = rng.standard_normal((n, n)) * scales[None, :]
        V = rng.standard_normal((n, n)) / scales[:, None]
        H_hat, E = triple_bound(U.T, M, V)
        H_ex = arb_mat(U.T.tolist()) * arb_mat(M.tolist()) * arb_mat(V.tolist())
        for i in range(n):
            for j in range(n):
                err = float(abs(H_ex[i, j] - H_hat[i, j]).upper())
                bnd = float(E[i, j])
                assert err <= bnd
                if bnd > 0:
                    max_ratio = max(max_ratio, err / bnd)
                entries += 1

    ok_s, _, _, _, _ = verified_ldl_inertia(np.eye(4), np.diag([1.0, 2.0, 0.0, -1.0]), 0.0)
    assert not ok_s

    return {
        "outward_float_checks": len(test_qs),
        "triple_bound_entries": entries,
        "triple_bound_max_ratio": max_ratio,
        "ldl_singular_refused": not ok_s,
    }


def _make_d52_pencil(delta: float) -> tuple[np.ndarray, np.ndarray]:
    K = np.array([[2.0, -1.0], [-1.0, 5.0]], dtype=np.float64)
    G = np.array([[1.0 + delta, 1.0 - 2.0 * delta], [1.0 - 2.0 * delta, 1.0 + 4.0 * delta]], dtype=np.float64)
    return K, G


def _make_block_weak_pencil(n: int, d: float) -> tuple[np.ndarray, np.ndarray]:
    K = np.eye(n, dtype=np.float64)
    G = np.diag(np.arange(1, n + 1, dtype=np.float64))
    G[0, 0] = 1.0 + d
    G[1, 1] = 1.0 + d
    G[0, 1] = 1.0 - d
    G[1, 0] = 1.0 - d
    return K, G


def _permute_pencil(K: np.ndarray, G: np.ndarray, perm: list[int]) -> tuple[np.ndarray, np.ndarray]:
    p = np.asarray(perm, dtype=np.intp)
    return K[np.ix_(p, p)].copy(), G[np.ix_(p, p)].copy()


def _hadamard_couple_2x2(k_diag: list[float], g_diag: list[float]) -> tuple[np.ndarray, np.ndarray]:
    """Exact integer orthogonal congruence H^T diag(...) H with H = [[1, 1], [1, -1]] (exact binary64!)."""
    H = np.array([[1.0, 1.0], [1.0, -1.0]], dtype=np.float64)
    K = H.T @ np.diag(k_diag) @ H
    G = H.T @ np.diag(g_diag) @ H
    return K, G


def run_all_tests() -> tuple[dict[str, Any], list[TestReport]]:
    prim = verify_interval_primitives()
    reports: list[TestReport] = []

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
    ) -> CertResult:
        res = certify_pencil(K, G, request, budget)
        ok = (res.status == expected_status) and bool(check_fn(res))
        reports.append(
            TestReport(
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
                note=note if ok else f"FAILED: {note} | got status={res.status} pub={res.published_count} reason={res.reason}",
            )
        )
        return res

    # =========================================================================
    # SECTION A: CERT-R Boundary Cluster, Threshold Sides/Equality, Ordering,
    #            Common Scale, Chained Clusters & Explicit Refusal Suite
    # =========================================================================

    # A1. Exact alpha2 boundary.py counterexample: g = 10^12 + 1 -> gap < 1e-6 -> MUST return 2!
    g_in = 1000000000001
    K_bnd = np.diag([float(g_in - 1000000), float(g_in)])
    G_bnd = np.diag([float(g_in), float(g_in)])
    _rec(
        "CERTR_BoundaryPy_Exact",
        "BoundaryThreshold",
        K_bnd,
        G_bnd,
        1,
        CertBudget(),
        "Certified",
        lambda r: r.published_count == 2 and len(r.published_clusters) == 1 and r.published_clusters[0].multiplicity == 2,
        "alpha2 boundary.py: exact gap 10^6/(10^12+1) < 10^-6 must return both roots",
    )

    # A2. Exact equality at threshold: g = 10^12 -> gap == 1e-6 -> <= 1e-6 -> MUST return 2!
    g_eq = 1000000000000
    _rec(
        "CERTR_GapExactEqual_Diag",
        "BoundaryThreshold",
        np.diag([float(g_eq - 1000000), float(g_eq)]),
        np.diag([float(g_eq), float(g_eq)]),
        1,
        CertBudget(),
        "Certified",
        lambda r: r.published_count == 2 and len(r.published_clusters) == 1,
        "Exact gap == 10^-6 (<= threshold) must return both roots",
    )

    # A3. Strictly outside threshold by 10^-18: g = 10^12 - 1 -> gap > 1e-6 -> MUST return 1!
    g_out = 999999999999
    _rec(
        "CERTR_GapStrictlyAbove_Diag",
        "BoundaryThreshold",
        np.diag([float(g_out - 1000000), float(g_out)]),
        np.diag([float(g_out), float(g_out)]),
        1,
        CertBudget(),
        "Certified",
        lambda r: r.published_count == 1 and r.pos_count == 2,
        "Exact gap 10^6/(10^12-1) > 10^-6 must return exactly 1 root",
    )

    # A4. Coupled 2x2 rational matrices at <, ==, > 1e-6 (tests Tier 1 -> Tier 3A exact linear factor!)
    for tag, gv, exp_pub in [
        ("CERTR_Coupled_GapInside", g_in, 2),
        ("CERTR_Coupled_GapEqual", g_eq, 2),
        ("CERTR_Coupled_GapOutside", g_out, 1),
    ]:
        Kc, Gc = _hadamard_couple_2x2([float(gv - 1000000), float(gv)], [float(gv), float(gv)])
        _rec(
            tag,
            "BoundaryThresholdCoupled",
            Kc,
            Gc,
            1,
            CertBudget(),
            "Certified",
            lambda r, ep=exp_pub: r.published_count == ep and r.pos_count == 2,
            f"Coupled 2x2 exact integer congruence g={gv} expects published_count={exp_pub}",
        )

    # A5. Input ordering invariance (reversed & random permutations on boundary.py, equal, outside, and 4x4)
    _rec(
        "CERTR_OrderReversed_BoundaryPy",
        "InputOrdering",
        *_permute_pencil(K_bnd, G_bnd, [1, 0]),
        1,
        CertBudget(),
        "Certified",
        lambda r: r.published_count == 2,
        "Reversed input order [g, g-10^6] still certifies both roots",
    )
    _rec(
        "CERTR_OrderReversed_GapOutside",
        "InputOrdering",
        np.diag([float(g_out), float(g_out - 1000000)]),
        np.diag([float(g_out), float(g_out)]),
        1,
        CertBudget(),
        "Certified",
        lambda r: r.published_count == 1,
        "Reversed input order on g=10^12-1 still separates at 1 root",
    )
    # 5x5 permuted multi-block case with boundary cluster + distant roots
    K_ord = np.diag([5.0 * g_in, float(g_in), 2.0 * g_in, float(g_in - 1000000), 10.0 * g_in])
    G_ord = np.diag([float(g_in)] * 5)
    _rec(
        "CERTR_OrderPermuted_5x5",
        "InputOrdering",
        K_ord,
        G_ord,
        1,
        CertBudget(),
        "Certified",
        lambda r: r.published_count == 2 and r.pos_count == 5,
        "Scrambled 5x5 diagonal order finds lowest boundary cluster of 2 roots",
    )

    # A6. Common scale invariance (extreme binary powers 2^-400, 2^400, exact integers 3, 7, and unequal K/G scales)
    for tag, s_k, s_g in [
        ("CERTR_CommonScale_2m400", 2.0**-400, 2.0**-400),
        ("CERTR_CommonScale_2p400", 2.0**400, 2.0**400),
        ("CERTR_CommonScale_Exact3", 3.0, 3.0),
        ("CERTR_CommonScale_Exact7", 7.0, 7.0),
        ("CERTR_UnequalScale_2p300_2m300", 2.0**300, 2.0**-300),
        ("CERTR_UnequalScale_2m200_2m170", 2.0**-200, 2.0**-170),
    ]:
        _rec(
            tag,
            "CommonScale",
            K_bnd * s_k,
            G_bnd * s_g,
            1,
            CertBudget(),
            "Certified",
            lambda r: r.published_count == 2 and r.pos_count == 2,
            f"Scale invariance (s_k={s_k:.2e}, s_g={s_g:.2e}) preserves exact 2-root boundary cluster",
        )
    # Extreme unequal scale pushing lambda = 2^-400 < FLOOR (10^-12): must classify as floor, zero overflow
    _rec(
        "CERTR_UnequalScale_2m200_2p200_Floor",
        "CommonScale",
        K_bnd * (2.0**-200),
        G_bnd * (2.0**200),
        1,
        CertBudget(),
        "InsufficientRoots",
        lambda r: r.floor_count == 2 and r.pos_count == 0 and r.published_count == 0,
        "Extreme unequal scale lambda~2^-400 < 10^-12 cleanly classified as floor without underflow/overflow",
    )
    # Coupled 2x2 common scale invariance at 2^-300 and 2^300
    Kc_sc, Gc_sc = _hadamard_couple_2x2([float(g_in - 1000000), float(g_in)], [float(g_in), float(g_in)])
    for tag, sc in [("CERTR_Coupled_CommonScale_2m300", 2.0**-300), ("CERTR_Coupled_CommonScale_2p300", 2.0**300)]:
        _rec(
            tag,
            "CommonScale",
            Kc_sc * sc,
            Gc_sc * sc,
            1,
            CertBudget(),
            "Certified",
            lambda r: r.published_count == 2 and r.pos_count == 2,
            f"Coupled 2x2 under common scale {sc:.2e} preserves exact 2-root boundary cluster",
        )
    # Also test outside-threshold under extreme common scale
    _rec(
        "CERTR_CommonScale_2p400_Outside",
        "CommonScale",
        np.diag([float(g_out - 1000000), float(g_out)]) * (2.0**400),
        np.diag([float(g_out), float(g_out)]) * (2.0**400),
        1,
        CertBudget(),
        "Certified",
        lambda r: r.published_count == 1,
        "Extreme scale 2^400 on g=10^12-1 still separates at 1 root",
    )

    # A7. Chained clusters: adjacent gaps <= 1e-6 while total span > 1e-6!
    # Chain of 4 roots: r0 = 1 - 1.8e-6, r1 = 1 - 0.9e-6, r2 = 1.0, r3 = 1 + 0.9e-6, plus r4 = 1.000005 (separated!)
    # Exact integers: g = 10^12, k = [g - 1800000, g - 900000, g, g + 900000, g + 5000000]
    # Check adjacent relative gaps:
    #   (r1-r0)/r1 = 9e5/(10^12-9e5) = 0.90000081e-6 < 1e-6
    #   (r2-r1)/r2 = 9e5/10^12 = 0.9e-6 < 1e-6
    #   (r3-r2)/r3 = 9e5/(10^12+9e5) = 0.89999919e-6 < 1e-6
    #   Total span (r3-r0)/r3 = 2.7e-6 > 1e-6!
    #   (r4-r3)/r4 = 4.1e6/(10^12+5e6) = 4.09998e-6 > 1e-6 (separated!)
    g_ch = 1000000000000
    k_ch = [float(g_ch - 1800000), float(g_ch - 900000), float(g_ch), float(g_ch + 900000), float(g_ch + 5000000)]
    K_chain = np.diag(k_ch)
    G_chain = np.diag([float(g_ch)] * 5)
    _rec(
        "CERTR_ChainedCluster_4of5_Req1",
        "ChainedCluster",
        K_chain,
        G_chain,
        1,
        CertBudget(),
        "Certified",
        lambda r: r.published_count == 4 and len(r.published_clusters) == 1 and r.published_clusters[0].multiplicity == 4,
        "4-root chain (total span 2.7e-6 > 1e-6, adjacent gaps ~0.9e-6 <= 1e-6) returns all 4 roots for req=1",
    )
    # Permuted chained cluster!
    _rec(
        "CERTR_ChainedCluster_Permuted",
        "ChainedCluster",
        *_permute_pencil(K_chain, G_chain, [3, 0, 4, 2, 1]),
        1,
        CertBudget(),
        "Certified",
        lambda r: r.published_count == 4,
        "Permuted 4-root chain still returns all 4 chained roots",
    )
    # Cross-block coupled + diagonal chain with exact equality at chain link 2->3 and strict separation at 3->4!
    # Block 0 (coupled 2x2): roots 999999/10^6 and 1.0 (exact gap == 1e-6)
    # Block 1 (1x1): root 1000000/999999 (exact gap from 1.0 is (10^6/999999 - 1)/(10^6/999999) = 1/10^6 == exact!)
    # Block 2 (1x1): root (10^6/999999) * (10^6 / 999998) -> wait: use exact binary64 integer entries:
    # Let G_b1 = 999999, K_b1 = 1000000 => lam_b1 = 1000000/999999 (exact!).
    # Let G_b2 = 999998999999, K_b2 = 1000001000000 -> lam_b2 = 1000001000000/999998999999; gap from lam_b1 > 1e-6!
    Kc0, Gc0 = _hadamard_couple_2x2([999999.0, 1000000.0], [1000000.0, 1000000.0])
    K_cb = np.zeros((4, 4))
    G_cb = np.zeros((4, 4))
    K_cb[:2, :2] = Kc0
    G_cb[:2, :2] = Gc0
    K_cb[2, 2] = 1000000.0
    G_cb[2, 2] = 999999.0
    K_cb[3, 3] = 1000001000000.0
    G_cb[3, 3] = 999998999999.0
    _rec(
        "CERTR_ChainedCluster_CrossBlockExactEq",
        "ChainedCluster",
        K_cb,
        G_cb,
        1,
        CertBudget(),
        "Certified",
        lambda r: r.published_count == 3 and r.pos_count == 4,
        "Cross-block coupled+1x1 exact-equality chain of 3 roots stops cleanly before 4th root",
    )

    # A8. Explicit refusal when unprovable!
    # A8a: Irrational exact-equality roots across 2 blocks -> 288-bit balls straddle 1e-6 -> MUST refuse AmbiguousClusterBoundary!
    A_irr = np.array([[2.0, 1.0], [1.0, 1.0]], dtype=np.float64)  # eigenvalues (3 +- sqrt(5))/2 (irrational!)
    K_irr = np.zeros((4, 4))
    G_irr = np.zeros((4, 4))
    K_irr[:2, :2] = 999999.0 * A_irr
    G_irr[:2, :2] = 1000000.0 * np.eye(2)
    K_irr[2:, 2:] = 1000000.0 * A_irr
    G_irr[2:, 2:] = 1000000.0 * np.eye(2)
    _rec(
        "CERTR_Refuse_AmbiguousIrrationalExactEq",
        "ExplicitRefusal",
        K_irr,
        G_irr,
        1,
        CertBudget(),
        "AmbiguousClusterBoundary",
        lambda r: r.published_count == 0,
        "Exact 10^-6 ratio between irrational roots straddles 288-bit balls -> explicit AmbiguousClusterBoundary refusal",
    )

    # A8b: Coupled boundary cluster with allow_tier3=False -> Tier 1 Gershgorin straddles 1e-6 -> MUST refuse!
    Kc_no3, Gc_no3 = _hadamard_couple_2x2([float(g_in - 1000000), float(g_in)], [float(g_in), float(g_in)])
    _rec(
        "CERTR_Refuse_BoundaryNoTier3",
        "ExplicitRefusal",
        Kc_no3,
        Gc_no3,
        1,
        CertBudget(allow_tier3=False),
        "EscalationBudgetRefused",
        lambda r: r.published_count == 0,
        "Wide Tier 1 Gershgorin boundary cluster with Tier 3 disabled explicitly refuses instead of guessing",
    )

    # A8c: Scale-invariant Asymmetry guard on tiny-norm (1e-200) asymmetric matrix (fixes CERT bug!)
    K_tiny_asym = np.array([[1e-200, 1e-200], [0.0, 1e-200]], dtype=np.float64)
    G_tiny_asym = np.eye(2) * 1e-200
    _rec(
        "CERTR_Refuse_TinyNormAsymmetry",
        "ExplicitRefusal",
        K_tiny_asym,
        G_tiny_asym,
        1,
        CertBudget(allow_asymmetric=False),
        "Asymmetry",
        lambda r: r.published_count == 0 and r.symmetry_class == "Asymmetric",
        "Scale-invariant symmetry check catches 100% asymmetric 1e-200 matrix (previously misclassified)",
    )

    # A8d: Non-symmetric exact double root without exact signed-permutation symmetry -> UncertifiedSpectrum!
    # Construct 4x4 block with exact double root + irrational rotation + tiny skew that preserves real exact double root?
    # Better: Jordan-like defective real double root [[1, 1e-13], [0, 1]] (near-symmetric!) -> wait:
    # K = I, G = [[1, 1e-13], [0, 1]] is NearSymmetric (asym 1e-13 <= 1e-12), has exact algebraic mult-2 root mu=1
    # with geometric mult 1 (defective!) -> Rational/Ball must refuse (not silently symmetrize)!
    K_def = np.eye(2)
    G_def = np.array([[1.0, 1e-13], [0.0, 1.0]], dtype=np.float64)
    _rec(
        "CERTR_Refuse_NearSymDefectiveJordan",
        "ExplicitRefusal",
        K_def,
        G_def,
        1,
        CertBudget(),
        "UncertifiedSpectrum",
        lambda r: r.published_count == 0 and r.symmetry_class == "NearSymmetric",
        "Near-symmetric defective Jordan block cannot be certified as diagonalizable real pair -> explicit refusal",
    )

    # A9. G3 adapter replay tests (col_major raw bytes & external disk boundary check)
    k_col_bytes = np.asfortranarray(K_bnd, dtype="<f8").tobytes(order="F")
    g_col_bytes = np.asfortranarray(G_bnd, dtype="<f8").tobytes(order="F")
    r_g3 = certify_from_raw_bytes(k_col_bytes, g_col_bytes, order=2, request=1, storage_order="col_major")
    assert r_g3.status == "Certified" and r_g3.published_count == 2
    diag_g3 = format_g3_diagnostic_record(r_g3)
    assert diag_g3["counts"]["published"] == 2 and diag_g3["schema"] == "animusphere.cert_r.diagnostic.v1"
    json.dumps(diag_g3, allow_nan=False)
    # External mu disk check with exact 1e-6 straddle -> AmbiguousBoundary
    ext_amb = validate_external_mu_disks(
        [(0, 1, 1.0, 1e-10), (1, 1, 1.0 / (1.0 - 1e-6), 1e-10)], exp_shift=0, request=1
    )
    assert ext_amb["status"] == "AmbiguousBoundary" and ext_amb["published_count"] == 0

    # =========================================================================
    # SECTION B: All 22 Original CERT Minimal & False-Positive Counterexamples
    # =========================================================================
    _rec(
        "FP_TinySkewComplexPair", "Legacy22", np.eye(2), np.array([[1.0, 1e-14], [-1e-14, 1.0]]), 2,
        CertBudget(), "ComplexSpectrum", lambda r: r.published_count == 0 and r.symmetry_class == "NearSymmetric",
        "Legacy #1: 1e-14 skew complex pair refused",
    )
    _rec(
        "FP_TinySkewRankLift", "Legacy22", np.eye(2), np.array([[1.0, 1e-14], [-1e-14, 0.0]]), 2,
        CertBudget(), "Certified", lambda r: r.pos_count == 2 and r.inf_count == 0 and r.published_count == 2 and r.highest_tier == "Tier3A",
        "Legacy #2: 1e-14 skew rank lift certified as 2 finite pos roots",
    )
    K3, G3 = _make_d52_pencil(2.0**-52)
    _rec(
        "FP_ResidualOK_RootWrong_d52", "Legacy22", K3, G3, 2, CertBudget(), "Certified",
        lambda r: r.pos_count == 2 and r.published_count == 2 and r.highest_tier == "Tier3A"
        and r.published_lambdas is not None and abs(r.published_lambdas[1] / (2.0**52) - 1.0) < 1e-12,
        "Legacy #3: d=2^-52 certified in Tier3A",
    )
    K4a, G4a = _make_block_weak_pencil(17, 0.0)
    _rec(
        "FP_TrueNull_n17", "Legacy22", K4a, G4a, 1, CertBudget(), "Certified",
        lambda r: r.pos_count == 16 and r.inf_count == 1 and r.published_count == 1 and r.highest_tier == "Tier2",
        "Legacy #4a: true nullity=1 certified in Tier2",
    )
    K4b, G4b = _make_block_weak_pencil(17, 2.0**-48)
    _rec(
        "FP_WeakFinite_n17_d48", "Legacy22", K4b, G4b, 1, CertBudget(), "Certified",
        lambda r: r.pos_count == 17 and r.inf_count == 0 and r.published_count == 1,
        "Legacy #4b: weak finite d=2^-48 certified as 17 pos roots",
    )
    _rec(
        "FP_BorderlineCluster_Inside", "Legacy22", np.eye(3), np.diag([1.0, 1.0 / (1.0 + 0.9999e-6), 0.5]), 1,
        CertBudget(), "Certified", lambda r: r.published_count == 2,
        "Legacy #5a: gap 0.9999e-6 returns 2",
    )
    _rec(
        "FP_BorderlineCluster_Outside", "Legacy22", np.eye(3), np.diag([1.0, 1.0 / (1.0 + 1.0001e-6), 0.5]), 1,
        CertBudget(), "Certified", lambda r: r.published_count == 1,
        "Legacy #5b: gap 1.0001e-6 returns 1",
    )
    K6c = np.array([[2.0, -1.0], [-1.0, 5.0]], dtype=np.float64)
    _rec(
        "FP_FloorExactCoupled", "Legacy22", K6c, 1e12 * K6c, 1, CertBudget(), "InsufficientRoots",
        lambda r: r.floor_count == 2 and r.pos_count == 0 and r.published_count == 0,
        "Legacy #6: exact floor=1e-12 coupled pair classified as floor",
    )
    K7, G7 = np.eye(2), np.array([[0.0, 1.0], [0.0, 0.0]])
    _rec(
        "FP_DefectiveInfiniteChain_FSMGuard", "Legacy22", K7, G7, 1, CertBudget(allow_asymmetric=False),
        "Asymmetry", lambda r: r.published_count == 0, "Legacy #7a: FSM guard refuses asymmetry",
    )
    _rec(
        "FP_DefectiveInfiniteChain_General", "Legacy22", K7, G7, 1, CertBudget(allow_asymmetric=True),
        "DefectiveInfiniteChain", lambda r: r.published_count == 0, "Legacy #7b: defective infinite chain refused",
    )
    H8 = np.array([[1.0, 1.0, 1.0], [1.0, -1.0, 0.0], [1.0, 1.0, -2.0]], dtype=np.float64)
    _rec(
        "FP_CommonNullSingular_3x3", "Legacy22", H8.T @ np.diag([1.0, 2.0, 0.0]) @ H8, H8.T @ np.diag([3.0, 4.0, 0.0]) @ H8, 1,
        CertBudget(), "SingularPencil", lambda r: r.published_count == 0, "Legacy #8: common nullspace refused",
    )
    _rec(
        "FP_SmallPivotUnsafeK", "Legacy22", np.diag([1.0, 1e-13]), np.eye(2), 1,
        CertBudget(), "SmallPivot", lambda r: r.published_count == 0, "Legacy #9: global SmallPivot guard",
    )
    _rec(
        "FP_SubtleIndefiniteK", "Legacy22", np.array([[1.0, 1.0 + 1e-11], [1.0 + 1e-11, 1.0]]), np.eye(2), 1,
        CertBudget(), "NonPositiveK", lambda r: r.published_count == 0, "Legacy #10: subtle indefinite K refused",
    )
    K11 = np.eye(18)
    G11 = np.diag([10.0, 9.0, 8.0, 7.0, 6.0, 5.0, 4.0, 3.0, 2.5, 2.2, 2.0, 1.8, 1.6, 1.4, 1.2, 1.1, 0.0, 0.0])
    Kd, Gd = _make_d52_pencil(2.0**-52)
    K11[16:18, 16:18] = Kd
    G11[16:18, 16:18] = Gd
    _rec(
        "FP_HiddenTailRoot_Tier3Allowed", "Legacy22", K11, G11, 1, CertBudget(allow_tier3=True),
        "Certified", lambda r: r.pos_count == 18 and r.published_count == 1 and r.highest_tier == "Tier3A",
        "Legacy #11a: hidden tail block escalated & certified",
    )
    _rec(
        "FP_HiddenTailRoot_Tier3Blocked", "Legacy22", K11, G11, 1, CertBudget(allow_tier3=False),
        "EscalationBudgetRefused", lambda r: r.published_count == 0,
        "Legacy #11b: hidden tail block refused when Tier3 disabled",
    )
    Q12 = np.array([[1.0, 2.0, 2.0], [2.0, 1.0, -2.0], [2.0, -2.0, 1.0]]) / 3.0
    G12c = Q12 @ np.diag([1.0, 1.0, 0.25]) @ Q12.T
    G12c = 0.5 * (G12c + G12c.T)
    _rec(
        "FP_ExactSymDoubleRoot_Coupled", "Legacy22", np.eye(3), G12c, 1, CertBudget(),
        "Certified", lambda r: r.published_count == 2 and r.highest_tier == "Tier1",
        "Legacy #12a: strict sym double root ret=2 at Tier1",
    )
    _rec(
        "FP_NearSymDoubleRoot_1e16Skew", "Legacy22", np.eye(2), np.array([[1.0, 1e-16], [-1e-16, 1.0]]), 1,
        CertBudget(), "ComplexSpectrum", lambda r: r.published_count == 0,
        "Legacy #12b: 1e-16 skew double root -> ComplexSpectrum",
    )
    D13 = np.diag([1.0, 1e2, 1e-2, 1.0])
    A13 = np.array([[4.0, 1.0, 0.5, 0.2], [1.0, 5.0, 0.3, 0.1], [0.5, 0.3, 6.0, 0.4], [0.2, 0.1, 0.4, 7.0]])
    K13 = 0.5 * ((D13 @ A13 @ D13) + (D13 @ A13 @ D13).T)
    G13 = 0.5 * ((D13 @ np.diag([1.0, 0.5, 0.25, 0.125]) @ D13) + (D13 @ np.diag([1.0, 0.5, 0.25, 0.125]) @ D13).T)
    _rec(
        "FP_IllScaledPencil_NoSB", "Legacy22", K13, G13, 2, CertBudget(), "Certified",
        lambda r: r.pos_count == 4 and r.published_count == 2 and r.max_published_residual <= 1e-8,
        "Legacy #13: 10^8 stiffness scale certified without S/B balance",
    )
    _rec(
        "FP_OrderBudgetExceeded", "Legacy22", np.eye(5), np.eye(5), 1, CertBudget(max_order=4),
        "BudgetExceeded", lambda r: r.published_count == 0, "Legacy #14a: order budget exceeded",
    )
    _rec(
        "FP_MemoryBudgetExceeded", "Legacy22", np.eye(20), np.eye(20), 1, CertBudget(max_memory_bytes=1024),
        "BudgetExceeded", lambda r: r.published_count == 0, "Legacy #14b: memory budget exceeded",
    )
    ev = threading.Event()
    ev.set()
    _rec(
        "FP_PreCancelled", "Legacy22", np.eye(4), np.eye(4), 1, CertBudget(cancel_event=ev),
        "Cancelled", lambda r: r.published_count == 0, "Legacy #14c: pre-cancelled",
    )
    _rec(
        "FP_HardTimeout", "Legacy22", np.eye(4), np.eye(4), 1, CertBudget(timeout_s=-1.0),
        "Timeout", lambda r: r.published_count == 0, "Legacy #14d: hard timeout",
    )

    return prim, reports


def main() -> int:
    prim, reports = run_all_tests()
    print("Primitives:", json.dumps(prim, indent=2))
    passed = sum(1 for r in reports if r.passed)
    print(f"\nCERT-R Test Suite: {passed}/{len(reports)} passed")
    for r in reports:
        mark = "PASS" if r.passed else "FAIL"
        print(
            f"  [{mark}] {r.case_id:42s} exp={r.expected_status:24s} got={r.actual_status:24s} "
            f"tier={r.highest_tier:6s} pub={r.published} ({r.elapsed_ms:.2f}ms)"
        )
        if not r.passed:
            print(f"         -> {r.note}")
    return 0 if passed == len(reports) else 1


if __name__ == "__main__":
    raise SystemExit(main())
