"""
Replayable CERT-R Adapter Layer for G3 Integration (Isolated Worker / C ABI v1 Companion).

Provides:
  1. Direct blind certification from raw little-endian float64 buffers (row-major or
     LAPACK column-major per `docs/tasks/B2/abi.md`), preserving exact byte hashes without
     mutating caller buffers.
  2. Structured, JSON-serializable G3 diagnostic payload matching B2/ADR-0007 companion fields
     (inputs/hashes, symmetry classification, attempts chain, exact/outward-rounded intervals,
     published clusters with SVD ranks and projector hashes, original residuals, resource usage).
  3. Standalone boundary-cluster validator (`validate_external_enclosures`) so G3's native
     DSYGVD/DGGEVX-N stage can replay CERT-R's exact interval boundary logic directly on
     (center, radius) pairs or exact rational enclosures.

Strictly blind: zero file I/O, zero case names, zero reference lookups.
"""
from __future__ import annotations

from dataclasses import asdict
import math
from typing import Any, Optional, Sequence

import numpy as np

from certifier_r import (
    CertBudget,
    CertResult,
    CertifiedComponent,
    certify_pencil,
    lapack_info,
)
from intervals import (
    CLUSTER_GAP_Q,
    ExactInterval,
    FLOOR_Q,
    certify_boundary_exact,
    float_to_fmpq,
    pow2_fmpq,
)


def certify_from_raw_bytes(
    k_bytes: bytes,
    g_bytes: bytes,
    order: int,
    request: int,
    storage_order: str = "row_major",
    budget: Optional[CertBudget] = None,
) -> CertResult:
    """
    Certify a generalized pencil directly from raw little-endian IEEE-754 binary64 bytes.
    `storage_order`: "row_major" (C/JExporter) or "col_major" (Fortran/LAPACK/G3 ABI v1).
    """
    if order < 1:
        return certify_pencil(np.empty((0, 0)), np.empty((0, 0)), request, budget)
    expected_len = order * order * 8
    if len(k_bytes) != expected_len or len(g_bytes) != expected_len:
        raise ValueError(
            f"BufferLengthMismatch(k={len(k_bytes)},g={len(g_bytes)},expected={expected_len})"
        )
    if storage_order == "row_major":
        K = np.frombuffer(k_bytes, dtype="<f8").reshape((order, order), order="C").copy()
        G = np.frombuffer(g_bytes, dtype="<f8").reshape((order, order), order="C").copy()
    elif storage_order == "col_major":
        K = np.frombuffer(k_bytes, dtype="<f8").reshape((order, order), order="F").copy()
        G = np.frombuffer(g_bytes, dtype="<f8").reshape((order, order), order="F").copy()
    else:
        raise ValueError(f"UnsupportedStorageOrder({storage_order})")
    return certify_pencil(K, G, request, budget)


def validate_external_mu_disks(
    disks: Sequence[tuple[int, int, float, float]],
    exp_shift: int,
    request: int,
) -> dict[str, Any]:
    """
    Replayable exact-interval boundary & floor validator for G3 external Gershgorin enclosures.

    Each entry in `disks` is `(block_id, multiplicity, mu_center, mu_radius_upper_bound)`
    for a positive or finite certified real component in scaled reciprocal coordinates.
    Applies exact rational scaling 2**exp_shift, exact reciprocal, exact floor 10^-12 check,
    exact overlap merge, and exact 10^-6 cluster boundary certification.
    """
    pos_comps: list[CertifiedComponent] = []
    floor_count = 0
    neg_count = 0
    for idx, (blk_id, mult, mu_c, mu_r) in enumerate(disks):
        mu_iv = ExactInterval.from_float_disk(mu_c, mu_r)
        if mu_iv.contains_zero():
            return {"status": "Refused", "reason": "DiskContainsZero", "published_count": 0}
        lam_iv = mu_iv.reciprocal().scale_pow2(exp_shift)
        cls = lam_iv.classify_against_floor(FLOOR_Q)
        if cls in ("zero_straddle", "floor_straddle"):
            return {"status": "Refused", "reason": cls, "published_count": 0}
        if cls == "neg":
            neg_count += mult
            continue
        if cls == "floor":
            floor_count += mult
            continue
        pos_comps.append(
            CertifiedComponent(
                block_id=blk_id,
                multiplicity=mult,
                kind="pos",
                mu_lo=mu_iv.lo_float_down(),
                mu_hi=mu_iv.hi_float_up(),
                lam_lo=lam_iv.lo_float_down(),
                lam_hi=lam_iv.hi_float_up(),
                lam_mid=lam_iv.midpoint_float(),
                rel_bound=lam_iv.rel_half_width_float_up(),
                mu_iv=mu_iv,
                lam_iv=lam_iv,
                block_cols=(idx,),
            )
        )

    status, prefix_count, ambig_blocks, pub_groups = certify_boundary_exact(
        pos_comps, request, CLUSTER_GAP_Q
    )
    return {
        "status": status,
        "pos_count": sum(c.multiplicity for c in pos_comps),
        "floor_count": floor_count,
        "neg_count": neg_count,
        "published_count": prefix_count if status == "Certified" else 0,
        "ambiguous_blocks": sorted(ambig_blocks),
        "published_intervals": [
            c.lam_iv.to_wire_dict()
            for grp in pub_groups
            for c in grp
            if c.lam_iv is not None
        ],
    }


def _json_safe_float(v: float) -> Optional[float]:
    if not math.isfinite(v):
        return None
    return float(v)


def _sanitize_for_strict_json(obj: Any) -> Any:
    if isinstance(obj, float):
        return _json_safe_float(obj)
    if isinstance(obj, dict):
        return {k: _sanitize_for_strict_json(v) for k, v in obj.items()}
    if isinstance(obj, list):
        return [_sanitize_for_strict_json(v) for v in obj]
    return obj


def format_g3_diagnostic_record(res: CertResult) -> dict[str, Any]:
    """Serialize CertResult into a strict RFC-8259 JSON-compatible B2/G3 diagnostic dictionary."""
    raw = {
        "schema": "animusphere.cert_r.diagnostic.v1",
        "backend_lapack": lapack_info(),
        "status": res.status,
        "reason": res.reason,
        "order": res.order,
        "request": res.request,
        "k_sha256": res.k_sha256,
        "g_sha256": res.g_sha256,
        "symmetry_class": res.symmetry_class,
        "k_asym_rel": res.k_asym_rel,
        "g_asym_rel": res.g_asym_rel,
        "k_positive_definite": res.k_positive_definite,
        "block_orders": res.block_orders,
        "route_summary": res.route_summary,
        "highest_tier": res.highest_tier,
        "counts": {
            "pos": res.pos_count,
            "neg": res.neg_count,
            "inf": res.inf_count,
            "floor": res.floor_count,
            "published": res.published_count,
        },
        "residuals": {
            "max_right_residual": res.max_right_residual,
            "max_left_residual": res.max_left_residual,
            "max_published_right_residual": res.max_published_residual,
            "max_published_left_residual": res.max_published_left_residual,
        },
        "subspace_and_stability": {
            "min_cluster_svd_ratio": res.min_cluster_svd_ratio,
            "max_dk_sin_theta": res.max_dk_sin_theta,
            "schur_min_sep": res.schur_min_sep,
            "ldl_inertia_checks_verified": sum(1 for c in res.ldl_inertia_checks if c.get("verified")),
            "published_clusters": [asdict(c) for c in res.published_clusters],
        },
        "components": [c.to_summary_dict() for c in res.components],
        "attempts": [asdict(a) for a in res.attempts],
        "resources": {
            "elapsed_ms": round(res.elapsed_ms, 3),
            "peak_wset_bytes": res.peak_wset_bytes,
            "rss_bytes": res.rss_bytes,
        },
    }
    return _sanitize_for_strict_json(raw)
