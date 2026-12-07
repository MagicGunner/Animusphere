"""
Replayable boundary.py check against Animusphere CERT-R.

Executes the exact counterexample from `docs/reviews/alpha2/boundary.py` using
`experiments/CERT-R` without modifying `docs/reviews/alpha2/boundary.py` or `experiments/CERT/`.
"""
from __future__ import annotations

import sys
from fractions import Fraction
from pathlib import Path

import numpy as np

# Ensure experiments/CERT-R is first on sys.path (drop-in replay of `from certifier import certify_pencil`)
HERE = Path(__file__).resolve().parent
if str(HERE) not in sys.path:
    sys.path.insert(0, str(HERE))

from certifier import certify_pencil  # noqa: E402


def main() -> int:
    g = 1000000000001
    gap = Fraction(1000000, g)
    assert gap < Fraction(1, 1000000)
    r = certify_pencil(np.diag([float(g - 1000000), float(g)]), np.diag([float(g), float(g)]), 1)
    print(f"CERT-R replay: gap={gap} status={r.status} published_count={r.published_count} route={r.route_summary}")
    assert r.status == "Certified" and r.published_count == 2, "Truncated boundary cluster"
    assert r.published_lambdas is not None and len(r.published_lambdas) == 2
    assert r.published_vectors is not None and r.published_vectors.shape == (2, 2)
    assert len(r.published_clusters) == 1 and r.published_clusters[0].multiplicity == 2
    assert r.published_clusters[0].svd_rank_ratio > 0.999999
    print("PASS: boundary.py counterexample returns both roots in complete cluster.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
