"""
Exact & Outward-Rounded Interval Arithmetic for Animusphere CERT-R.

Every interval is represented by exact rational endpoints [lo, hi] (FLINT `fmpq`) with lo <= hi.
All transformations — binary64 disk construction, FLINT `arb` ball conversion, exact power-of-2
scaling, reciprocal inversion, floor classification, relative-width checks, overlap merging,
and cross-block cluster boundary decisions — are mathematically outward-rounded or exact.

Strictly blind: zero file I/O, zero case names, zero reference lookups.
"""
from __future__ import annotations

import math
import sys
from dataclasses import dataclass
from fractions import Fraction
from typing import Any, Iterable, Sequence

from flint import arb, fmpq, fmpz

# Exact rational global numerical thresholds (aligned with docs/06-validation.md & CERT)
FLOOR_Q = fmpq(1, 10**12)
CLUSTER_GAP_Q = fmpq(1, 10**6)
ONE_MINUS_GAP_Q = fmpq(999999, 1000000)
REL_TOL_Q = fmpq(1, 10**3)

# Cap extreme negative radius exponents from tiny arb radii to prevent huge denominators
# while remaining strictly outward-rounded (widening rad upward to 2^-MAX_RAD_NEG_EXP).
_MAX_RAD_NEG_EXP = 4096


def float_to_fmpq(x: float) -> fmpq:
    """Convert a finite IEEE-754 binary64 float to its exact dyadic rational fmpq."""
    if not math.isfinite(x):
        raise ValueError(f"NonFiniteFloat({x})")
    num, den = float(x).as_integer_ratio()
    return fmpq(num, den)


def pow2_fmpq(exp: int) -> fmpq:
    """Return exact 2**exp as fmpq."""
    if exp >= 0:
        return fmpq(1 << exp, 1)
    return fmpq(1, 1 << (-exp))


def fmpq_to_fraction(q: fmpq) -> Fraction:
    """Convert FLINT fmpq to Python stdlib Fraction (exact)."""
    return Fraction(int(q.p), int(q.q))


def fmpq_to_float_nearest(q: fmpq) -> float:
    """Correctly rounded IEEE-754 binary64 nearest-even value of exact fmpq."""
    return float(fmpq_to_fraction(q))


def fmpq_to_float_down(q: fmpq) -> float:
    """True outward-rounded (floor toward -inf) binary64 lower bound <= q."""
    try:
        f = float(fmpq_to_fraction(q))
    except OverflowError:
        return sys.float_info.max if q > 0 else -math.inf
    if math.isinf(f):
        return sys.float_info.max if f > 0 else -math.inf
    if float_to_fmpq(f) > q:
        f = math.nextafter(f, -math.inf)
    return f


def fmpq_to_float_up(q: fmpq) -> float:
    """True outward-rounded (ceil toward +inf) binary64 upper bound >= q."""
    try:
        f = float(fmpq_to_fraction(q))
    except OverflowError:
        return math.inf if q > 0 else -sys.float_info.max
    if math.isinf(f):
        return math.inf if f > 0 else -sys.float_info.max
    if float_to_fmpq(f) < q:
        f = math.nextafter(f, math.inf)
    return f


def _exact_arb_to_fmpq_outward_nonneg(r: arb) -> fmpq:
    """Convert an exact non-negative arb (e.g. ball radius) to fmpq, rounding up if exponent < -4096."""
    if r == 0:
        return fmpq(0)
    if not r.is_finite():
        raise ValueError("NonFiniteArbRadius")
    man, exp = r.man_exp()
    m_int = int(man)
    e_int = int(exp)
    if m_int < 0:
        raise ValueError("NegativeArbRadius")
    if e_int < -_MAX_RAD_NEG_EXP:
        # Outward-round strictly upward: m * 2^e <= 2^{bit_length(m) + e}
        top_exp = m_int.bit_length() + e_int
        if top_exp <= -_MAX_RAD_NEG_EXP:
            return pow2_fmpq(-_MAX_RAD_NEG_EXP)
        shift = -_MAX_RAD_NEG_EXP - e_int
        ceil_m = (m_int + ((1 << shift) - 1)) >> shift
        return fmpq(ceil_m, 1) * pow2_fmpq(-_MAX_RAD_NEG_EXP)
    return r.fmpq()


@dataclass(frozen=True)
class ExactInterval:
    """Closed real interval [lo, hi] with exact rational endpoints lo <= hi."""

    lo: fmpq
    hi: fmpq

    def __post_init__(self) -> None:
        if self.lo > self.hi:
            raise ValueError(f"InvertedInterval({self.lo} > {self.hi})")

    @staticmethod
    def exact_point(q: fmpq) -> "ExactInterval":
        return ExactInterval(q, q)

    @staticmethod
    def from_float(x: float) -> "ExactInterval":
        q = float_to_fmpq(x)
        return ExactInterval(q, q)

    @staticmethod
    def from_float_disk(center: float, radius: float) -> "ExactInterval":
        if not (math.isfinite(center) and math.isfinite(radius)) or radius < 0.0:
            raise ValueError(f"InvalidFloatDisk(center={center}, radius={radius})")
        c_q = float_to_fmpq(center)
        r_q = float_to_fmpq(radius)
        return ExactInterval(c_q - r_q, c_q + r_q)

    @staticmethod
    def from_arb(x: arb) -> "ExactInterval":
        """Exact outward-rounded enclosure of a finite FLINT arb ball [mid - rad, mid + rad]."""
        if not x.is_finite():
            raise ValueError("NonFiniteArbBall")
        mid_a = x.mid()
        rad_a = x.rad()
        mid_q = fmpq(0) if mid_a == 0 else mid_a.fmpq()
        rad_q = _exact_arb_to_fmpq_outward_nonneg(rad_a)
        return ExactInterval(mid_q - rad_q, mid_q + rad_q)

    @property
    def is_exact_point(self) -> bool:
        return self.lo == self.hi

    def contains_zero(self) -> bool:
        return self.lo <= 0 <= self.hi

    def overlaps(self, other: "ExactInterval") -> bool:
        return not (self.hi < other.lo or other.hi < self.lo)

    def hull(self, other: "ExactInterval") -> "ExactInterval":
        return ExactInterval(
            self.lo if self.lo <= other.lo else other.lo,
            self.hi if self.hi >= other.hi else other.hi,
        )

    def scale_pow2(self, exp_shift: int) -> "ExactInterval":
        """Exact multiplication by 2**exp_shift (zero rounding error)."""
        if exp_shift == 0:
            return self
        factor = pow2_fmpq(exp_shift)
        return ExactInterval(self.lo * factor, self.hi * factor)

    def reciprocal(self) -> "ExactInterval":
        """Exact interval reciprocal 1/[lo, hi] = [1/hi, 1/lo]; refuses if 0 in [lo, hi]."""
        if self.contains_zero():
            raise ZeroDivisionError("ReciprocalOfIntervalContainingZero")
        return ExactInterval(fmpq(1) / self.hi, fmpq(1) / self.lo)

    def midpoint_q(self) -> fmpq:
        return (self.lo + self.hi) * fmpq(1, 2)

    def midpoint_float(self) -> float:
        return fmpq_to_float_nearest(self.midpoint_q())

    def lo_float_down(self) -> float:
        return fmpq_to_float_down(self.lo)

    def hi_float_up(self) -> float:
        return fmpq_to_float_up(self.hi)

    def rel_half_width_le(self, tol_q: fmpq = REL_TOL_Q) -> bool:
        """Exact check: (hi - lo) / (2 * min(|lo|, |hi|)) <= tol_q, with zero division."""
        if self.contains_zero():
            return self.lo == 0 and self.hi == 0
        abs_lo = -self.lo if self.lo < 0 else self.lo
        abs_hi = -self.hi if self.hi < 0 else self.hi
        min_abs = abs_lo if abs_lo <= abs_hi else abs_hi
        return (self.hi - self.lo) <= fmpq(2) * tol_q * min_abs

    def rel_half_width_float_up(self) -> float:
        """Outward-rounded (upper bound) float64 relative half-width."""
        if self.lo == self.hi:
            return 0.0
        if self.contains_zero():
            return math.inf
        abs_lo = -self.lo if self.lo < 0 else self.lo
        abs_hi = -self.hi if self.hi < 0 else self.hi
        min_abs = abs_lo if abs_lo <= abs_hi else abs_hi
        q = (self.hi - self.lo) / (fmpq(2) * min_abs)
        return fmpq_to_float_up(q)

    def classify_against_floor(self, floor_q: fmpq = FLOOR_Q) -> str:
        """
        Exact classification against 0 and exact decimal floor 10^-12:
        - "neg": hi < 0
        - "floor": lo > 0 and hi <= floor_q
        - "pos": lo > floor_q
        - "zero_straddle": lo <= 0 <= hi
        - "floor_straddle": lo <= floor_q < hi (with lo > 0)
        """
        if self.hi < 0:
            return "neg"
        if self.lo <= 0:
            return "zero_straddle"
        if self.hi <= floor_q:
            return "floor"
        if self.lo > floor_q:
            return "pos"
        return "floor_straddle"

    def to_compact_str(self, digits: int = 34) -> str:
        if self.lo == self.hi:
            if abs(self.lo.p) < 10**24 and abs(self.lo.q) < 10**24:
                return f"[{self.lo}, {self.hi}]"
            return f"[{arb(self.lo).str(digits)}, {arb(self.hi).str(digits)}]"
        return f"[{self.lo_float_down():.17e}, {self.hi_float_up():.17e}]"

    def to_wire_dict(self) -> dict[str, Any]:
        """G3-friendly outward-rounded binary64 + exact rational metadata."""
        return {
            "lo_f64_down": self.lo_float_down(),
            "hi_f64_up": self.hi_float_up(),
            "mid_f64": self.midpoint_float(),
            "is_exact_point": self.is_exact_point,
            "lo_exact": f"{self.lo.p}/{self.lo.q}" if self.lo.q != 1 else f"{self.lo.p}",
            "hi_exact": f"{self.hi.p}/{self.hi.q}" if self.hi.q != 1 else f"{self.hi.p}",
        }


def interval_within_cluster_gap(
    lo_left: fmpq,
    hi_left: fmpq,
    lo_right: fmpq,
    hi_right: fmpq,
    gap_q: fmpq = CLUSTER_GAP_Q,
) -> str:
    """
    Exact three-valued cluster gap decision for two positive eigenvalue enclosures
    lambda_L in [lo_left, hi_left] and lambda_R in [lo_right, hi_right] with
    0 < lo_left <= hi_left < lo_right <= hi_right.

    Cluster definition (exact):
        same cluster  <=>  lambda_R - lambda_L <= gap_q * lambda_R
                      <=>  (1 - gap_q) * lambda_R <= lambda_L
        separated     <=>  (1 - gap_q) * lambda_R > lambda_L

    Returns:
      - "separated": proven separated for ALL lambda_L, lambda_R in their intervals
      - "same":      proven same cluster for ALL lambda_L, lambda_R in their intervals
      - "ambiguous": intervals straddle the exact gap_q boundary (must escalate or refuse)
    """
    if not (0 < lo_left <= hi_left and 0 < lo_right <= hi_right):
        raise ValueError("ClusterGapRequiresPositiveIntervals")
    one_minus = fmpq(1) - gap_q
    if one_minus * lo_right > hi_left:
        return "separated"
    if one_minus * hi_right <= lo_left:
        return "same"
    return "ambiguous"


def group_internally_clustered(lo_min: fmpq, hi_max: fmpq, gap_q: fmpq = CLUSTER_GAP_Q) -> bool:
    """True iff EVERY pair of positive eigenvalues inside [lo_min, hi_max] has rel gap <= gap_q."""
    one_minus = fmpq(1) - gap_q
    return (one_minus * hi_max) <= lo_min


def merge_overlapping_intervals(
    items: Sequence[tuple[Any, ExactInterval]],
) -> list[tuple[list[Any], ExactInterval]]:
    """
    Exact overlap merge: sort items by exact (iv.lo, iv.hi) and merge touching/overlapping
    closed intervals into strictly disjoint, ascending super-groups.
    """
    if not items:
        return []
    ordered = sorted(items, key=lambda pair: (pair[1].lo, pair[1].hi))
    groups: list[tuple[list[Any], ExactInterval]] = []
    cur_objs = [ordered[0][0]]
    cur_iv = ordered[0][1]
    for obj, iv in ordered[1:]:
        if iv.lo <= cur_iv.hi:
            cur_objs.append(obj)
            cur_iv = cur_iv.hull(iv)
        else:
            groups.append((cur_objs, cur_iv))
            cur_objs = [obj]
            cur_iv = iv
    groups.append((cur_objs, cur_iv))
    return groups


def certify_boundary_exact(
    pos_comps: Sequence[Any],
    request: int,
    gap_q: fmpq = CLUSTER_GAP_Q,
) -> tuple[str, int, set[int], list[list[Any]]]:
    """
    Exact cross-block prefix & complete boundary-cluster certification.

    Each element `c` in `pos_comps` must expose:
      - `c.lam_iv: ExactInterval` (positive, lo > FLOOR_Q)
      - `c.multiplicity: int`
      - `c.block_id: int`

    Handles:
      - Arbitrary input ordering (sorts by exact rational interval endpoints)
      - Cross-block overlapping intervals (super-group merging)
      - Exact gap threshold sides (<, ==, >) without floating-point rounding
      - Chained clusters (arbitrarily long chains of adjacent gaps <= gap_q)
      - Internal width verification whenever `request` splits or chains into a multi-root group

    Returns (status, prefix_count, ambiguous_block_ids, published_groups):
      - "Insufficient": total_pos < request
      - "Certified": exact prefix_count >= request, proven complete boundary cluster & strict
        separation from the next positive eigenvalue (or end of positive spectrum)
      - "AmbiguousBoundary": interval uncertainty straddles `gap_q`; returns exact block_ids
        that must be escalated (or explicitly refused if unrefinable)
    """
    total_pos = sum(c.multiplicity for c in pos_comps)
    if total_pos < request:
        return "Insufficient", total_pos, set(), []

    # Sort deterministically by exact interval endpoints (invariant to input permutation)
    ordered = sorted(pos_comps, key=lambda c: (c.lam_iv.lo, c.lam_iv.hi, c.block_id))

    # Merge touching/overlapping components into strictly separated super-groups
    groups: list[list[Any]] = []
    cur = [ordered[0]]
    cur_hi = ordered[0].lam_iv.hi
    for comp in ordered[1:]:
        if comp.lam_iv.lo <= cur_hi:
            cur.append(comp)
            if comp.lam_iv.hi > cur_hi:
                cur_hi = comp.lam_iv.hi
        else:
            groups.append(cur)
            cur = [comp]
            cur_hi = comp.lam_iv.hi
    groups.append(cur)

    def _group_bounds(grp: list[Any]) -> tuple[int, fmpq, fmpq, fmpq, fmpq]:
        """
        For a super-group of overlapping components, return:
          (mult, lo_min, lo_max, hi_min, hi_max)
        where:
          min(eig in grp) in [lo_min, hi_min]
          max(eig in grp) in [lo_max, hi_max]
        Proof: every component c in grp contains at least one eigenvalue in [c.lo, c.hi],
        hence min(eig) <= min_c(c.hi) and max(eig) >= max_c(c.lo).
        """
        mult = sum(c.multiplicity for c in grp)
        lo_min = min(c.lam_iv.lo for c in grp)
        lo_max = max(c.lam_iv.lo for c in grp)
        hi_min = min(c.lam_iv.hi for c in grp)
        hi_max = max(c.lam_iv.hi for c in grp)
        return mult, lo_min, lo_max, hi_min, hi_max

    cum = 0
    g_idx = 0
    while g_idx < len(groups):
        mult_g, lo_min_g, lo_max_g, hi_min_g, hi_max_g = _group_bounds(groups[g_idx])
        prev_cum = cum
        cum += mult_g

        if cum >= request:
            # If request cuts STRICTLY INSIDE this multi-root group, prove all roots inside it
            # are guaranteed within gap_q of each other; otherwise it might contain a separation!
            if prev_cum < request < cum and mult_g > 1:
                if not group_internally_clustered(lo_min_g, hi_max_g, gap_q):
                    return "AmbiguousBoundary", cum, {c.block_id for c in groups[g_idx]}, []

            # Walk forward across chained clusters until a proven separation or end of spectrum
            while g_idx + 1 < len(groups):
                _, _, cur_lo_max, _, cur_hi_max = _group_bounds(groups[g_idx])
                nxt_mult, nxt_lo_min, _, nxt_hi_min, nxt_hi_max = _group_bounds(groups[g_idx + 1])

                verdict = interval_within_cluster_gap(
                    cur_lo_max, cur_hi_max, nxt_lo_min, nxt_hi_min, gap_q
                )
                if verdict == "separated":
                    return "Certified", cum, set(), groups[: g_idx + 1]
                if verdict == "same":
                    # If the newly absorbed group has >1 eigenvalue, ensure all of its eigenvalues
                    # belong to the same cluster (so we don't blindly absorb a separated tail inside it).
                    if nxt_mult > 1 and not group_internally_clustered(nxt_lo_min, nxt_hi_max, gap_q):
                        return "AmbiguousBoundary", cum, {c.block_id for c in groups[g_idx + 1]}, []
                    g_idx += 1
                    cum += nxt_mult
                    continue
                # Ambiguous boundary straddling exact gap_q
                involved = {c.block_id for c in groups[g_idx]} | {c.block_id for c in groups[g_idx + 1]}
                return "AmbiguousBoundary", cum, involved, []

            return "Certified", cum, set(), groups[: g_idx + 1]

        g_idx += 1

    return "Certified", cum, set(), groups


def partition_published_clusters_exact(
    published_groups: Sequence[Sequence[Any]],
    gap_q: fmpq = CLUSTER_GAP_Q,
) -> list[list[Any]]:
    """
    Partition the already-certified published super-groups into exact clusters for SVD rank
    and subspace auditing. Consecutive groups that are NOT proven strictly separated are
    conservatively grouped together (making the SVD rank check strictly stronger).
    """
    if not published_groups:
        return []
    clusters: list[list[Any]] = [list(published_groups[0])]
    prev_grp = published_groups[0]
    for grp in published_groups[1:]:
        cur_lo_max = max(c.lam_iv.lo for c in prev_grp)
        cur_hi_max = max(c.lam_iv.hi for c in prev_grp)
        nxt_lo_min = min(c.lam_iv.lo for c in grp)
        nxt_hi_min = min(c.lam_iv.hi for c in grp)
        verdict = interval_within_cluster_gap(cur_lo_max, cur_hi_max, nxt_lo_min, nxt_hi_min, gap_q)
        if verdict == "separated":
            clusters.append(list(grp))
        else:
            clusters[-1].extend(grp)
        prev_grp = grp
    return clusters
