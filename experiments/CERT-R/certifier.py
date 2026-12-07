"""
Drop-in replayable shim for Animusphere CERT-R.

Allows any caller (including `docs/reviews/alpha2/boundary.py` and G3 workers) to import
`certify_pencil`, `CertBudget`, `CertResult`, etc. from `experiments/CERT-R` without
modifying `experiments/CERT/certifier.py`.
"""
from __future__ import annotations

from certifier_r import (
    AttemptRecord,
    CLUSTER_GAP,
    CertBudget,
    CertResult,
    CertifiedComponent,
    ETA_FP64,
    FLOOR,
    PublishedClusterRecord,
    RANK_RATIO_TOL,
    REL_TOL,
    RES_TOL,
    SMALL_PIVOT_TOL,
    SYM_TOL,
    U_FP64,
    certify_gershgorin_block,
    certify_pencil,
    exact_nullity_and_basis,
    generalized_schur_sep,
    homogeneous_residual,
    homogeneous_residual_scaled,
    lapack_info,
    matmul_bound,
    matrix_sha256,
    run_dggevx_n,
    triple_bound,
    verified_ldl_inertia,
    verify_positive_definite,
)

__all__ = [
    "AttemptRecord",
    "CLUSTER_GAP",
    "CertBudget",
    "CertResult",
    "CertifiedComponent",
    "ETA_FP64",
    "FLOOR",
    "PublishedClusterRecord",
    "RANK_RATIO_TOL",
    "REL_TOL",
    "RES_TOL",
    "SMALL_PIVOT_TOL",
    "SYM_TOL",
    "U_FP64",
    "certify_gershgorin_block",
    "certify_pencil",
    "exact_nullity_and_basis",
    "generalized_schur_sep",
    "homogeneous_residual",
    "homogeneous_residual_scaled",
    "lapack_info",
    "matmul_bound",
    "matrix_sha256",
    "run_dggevx_n",
    "triple_bound",
    "verified_ldl_inertia",
    "verify_positive_definite",
]
