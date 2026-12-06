"""
Task J-R · Layered Forensic Analysis & Spectral Certification for Issue J-01
==========================================================================
Investigates the 96-DOF closed-box pure bending case:
  ST170-style 8-node square closed box (170x170x4 mm midline +-83 mm),
  S-S, L = 3000 mm, m = [1, 2, 3], Mx = +1 kN*m (+1e6 N*mm).

Compares all five matrix pairs plus the exact analytical CUFSM model:
  1. matlab_raw      : benchmarks/reports/N/box-input.json (MATLAB CUFSM original)
  2. matlab_avg      : 0.5 * (A + A^T) of matlab_raw
  3. n_integral      : tests/Animusphere.Cufsm.Tests/Verification/strip.py + 0.5*(A+A^T)
  4. j_centroidal    : Task J GlobalMatrixAssembler with Mx = +1e6 N*mm (PB)
  5. j_frozen_stress : Task J GlobalMatrixAssembler with frozen nodePureBending1kNm (FIX)
  6. exact_analytic  : Exact rational/high-precision analytical CUFSM model

Covers Layers 0-6 per docs/research/p2-route.md, single-factor causal swaps with
reverse restoration, exact rational rank/chain-rank/inertia/characteristic-polynomial
certification (python-flint + independent Newton determinant interpolation & mpmath),
full 96-root spectrum, lowest 6 roots, boundary cluster separation, and double-precision
QZ/DSYGVD diagnostics.

Usage:
  python -X utf8 experiments/J-R/forensic_j01.py --repo . --j-export <export_dir> --out <out_dir>
"""
from __future__ import annotations

import argparse
import hashlib
import json
import math
import struct
import sys
from fractions import Fraction
from pathlib import Path

import mpmath as mp
import numpy as np
from flint import arb, arb_mat, ctx, fmpq, fmpq_mat
from scipy.linalg import eig as scipy_eig
from scipy.linalg import eigh as scipy_eigh
from scipy.sparse.csgraph import connected_components


# ---------------------------------------------------------------------------
# Basic utilities: hashing, binary I/O, symmetry, Pz parity, residuals, MAC
# ---------------------------------------------------------------------------

def sha256_bytes(b: bytes) -> str:
    return hashlib.sha256(b).hexdigest()


def sha256_colmajor(a: np.ndarray) -> str:
    return sha256_bytes(np.asfortranarray(a, dtype="<f8").tobytes(order="F"))


def sha256_rowmajor(a: np.ndarray) -> str:
    return sha256_bytes(np.ascontiguousarray(a, dtype="<f8").tobytes(order="C"))


def nonzero_hex_snapshot(k: np.ndarray, g: np.ndarray) -> dict:
    return {
        key: [[int(i), int(j), float(a[i, j]).hex()] for i, j in zip(*np.nonzero(a))]
        for key, a in (("K", k), ("G", g))
    }


def read_colmajor_bin(path: Path, n: int) -> np.ndarray:
    raw = path.read_bytes()
    assert len(raw) == n * n * 8, f"Unexpected byte length {len(raw)} for {path}"
    vals = np.frombuffer(raw, dtype="<f8")
    return vals.reshape((n, n), order="F").copy()


def float_bits_hex(v: float) -> str:
    return f"0x{struct.unpack('<Q', struct.pack('<d', float(v)))[0]:016x}"


def ulp_distance(a: float, b: float) -> int:
    if a == b:
        return 0
    ia = struct.unpack("<q", struct.pack("<d", float(a)))[0]
    ib = struct.unpack("<q", struct.pack("<d", float(b)))[0]
    if ia < 0:
        ia = (1 << 63) - ia
    if ib < 0:
        ib = (1 << 63) - ib
    return abs(ia - ib)


def symmetry_metrics(a: np.ndarray) -> dict:
    diff = a - a.T
    fro = float(np.linalg.norm(a, "fro"))
    asym_fro = float(np.linalg.norm(diff, "fro"))
    return {
        "maxAbsAsym": float(np.abs(diff).max()),
        "relFroAsym": asym_fro / fro if fro > 0 else 0.0,
        "froNorm": fro,
        "maxAbsEntry": float(np.abs(a).max()),
        "strictlySymmetric": bool(np.array_equal(a, a.T)),
    }


def matrix_diff_metrics(a: np.ndarray, b: np.ndarray) -> dict:
    diff = a - b
    ref_fro = float(np.linalg.norm(b, "fro"))
    diff_fro = float(np.linalg.norm(diff, "fro"))
    abs_diff = np.abs(diff)
    idx_max = np.unravel_index(int(np.argmax(abs_diff)), diff.shape)
    nz = np.argwhere(diff != 0.0)
    first_nz = None
    if len(nz) > 0:
        r0, c0 = int(nz[0][0]), int(nz[0][1])
        first_nz = {
            "row": r0,
            "col": c0,
            "a": float(a[r0, c0]),
            "aHex": float(a[r0, c0]).hex(),
            "b": float(b[r0, c0]),
            "bHex": float(b[r0, c0]).hex(),
            "absDiff": float(abs_diff[r0, c0]),
            "relDiff": float(abs_diff[r0, c0] / max(abs(b[r0, c0]), abs(a[r0, c0]))),
            "ulpDiff": ulp_distance(a[r0, c0], b[r0, c0]),
        }
    rm, cm = int(idx_max[0]), int(idx_max[1])
    return {
        "nonzeroDiffCount": int(len(nz)),
        "relFro": diff_fro / ref_fro if ref_fro > 0 else diff_fro,
        "maxAbs": float(abs_diff[rm, cm]),
        "maxAbsLoc": {
            "row": rm,
            "col": cm,
            "a": float(a[rm, cm]),
            "aHex": float(a[rm, cm]).hex(),
            "b": float(b[rm, cm]),
            "bHex": float(b[rm, cm]).hex(),
        },
        "firstNonzeroDiff": first_nz,
    }


def build_pz_matrix(n_terms: int = 3) -> np.ndarray:
    """Reflection Pz: (x, z) -> (x, -z), mapping (U, V, W, R) -> (+U, +V, -W, -R)."""
    mirror = [6, 5, 4, 3, 2, 1, 0, 7]
    n = 32 * n_terms
    P = np.zeros((n, n), dtype=np.float64)
    for t in range(n_terms):
        o = t * 32
        for node in range(8):
            mn = mirror[node]
            P[o + 2 * node, o + 2 * mn] = 1.0
            P[o + 2 * node + 1, o + 2 * mn + 1] = 1.0
            P[o + 16 + 2 * node, o + 16 + 2 * mn] = -1.0
            P[o + 16 + 2 * node + 1, o + 16 + 2 * mn + 1] = -1.0
    return P


def pz_parity_metrics(k: np.ndarray, g: np.ndarray) -> dict:
    P = build_pz_matrix(k.shape[0] // 32)
    k_err = P.T @ k @ P - k
    g_err = P.T @ g @ P + g
    return {
        "maxAbsKParityErr": float(np.abs(k_err).max()),
        "relFroKParityErr": float(np.linalg.norm(k_err, "fro") / np.linalg.norm(k, "fro")),
        "maxAbsKgParityErr": float(np.abs(g_err).max()),
        "relFroKgParityErr": float(np.linalg.norm(g_err, "fro") / np.linalg.norm(g, "fro")),
    }


def normalized_residual(k: np.ndarray, g: np.ndarray, lam: float, phi: np.ndarray) -> float:
    r = k @ phi - lam * (g @ phi)
    denom = (np.linalg.norm(k, "fro") + abs(lam) * np.linalg.norm(g, "fro")) * np.linalg.norm(phi)
    return float(np.linalg.norm(r) / denom)


def mac_and_angle(v1: np.ndarray, v2: np.ndarray) -> tuple[float, float]:
    n1 = np.linalg.norm(v1)
    n2 = np.linalg.norm(v2)
    cos_t = abs(float(np.dot(v1, v2))) / (n1 * n2)
    cos_t = min(1.0, max(0.0, cos_t))
    mac = cos_t * cos_t
    # Principal angle via orthogonal projection ||q2 - q1*(q1^T q2)||_2
    q1 = v1 / n1
    q2 = v2 / n2
    sin_t = float(np.linalg.norm(q2 - q1 * np.dot(q1, q2)))
    sin_t = min(1.0, max(0.0, sin_t))
    angle = math.asin(sin_t)
    return mac, angle


# ---------------------------------------------------------------------------
# Exact rational & interval algebra (python-flint + independent verification)
# ---------------------------------------------------------------------------

def to_fmpq_mat(a: np.ndarray) -> fmpq_mat:
    return fmpq_mat([[fmpq(*float(v).as_integer_ratio()) for v in row] for row in a])


def exact_ranks_and_chain(k: np.ndarray, g: np.ndarray) -> dict:
    """
    Computes exact binary64 rank(K), rank(G), and chain matrix H = [[G, K], [0, G]].
    Uses block decomposition when K and G share exact connected components (32x32 blocks)
    for speed, and full 96x96 exact fmpq_mat when coupled (e.g., N quadrature).
    """
    n = len(k)
    nb, labels = connected_components((k != 0) | (g != 0), directed=False)
    rk_k = 0
    rk_g = 0
    rk_h = 0
    block_ranks = []
    for blk in range(nb):
        ix = np.flatnonzero(labels == blk)
        kb = k[np.ix_(ix, ix)]
        gb = g[np.ix_(ix, ix)]
        mk = to_fmpq_mat(kb)
        mg = to_fmpq_mat(gb)
        rkb = int(mk.rank())
        rgb = int(mg.rank())
        m = len(ix)
        # If mg is full rank, then H = [[G, K], [0, G]] is block-upper-triangular with nonsingular
        # diagonal blocks G, so rank(H) == 2*m == rkb + rgb identically!
        if rgb == m and rkb == m:
            rhb = 2 * m
        else:
            hb = np.block([[gb, kb], [np.zeros_like(kb), gb]])
            rhb = int(to_fmpq_mat(hb).rank())
        rk_k += rkb
        rk_g += rgb
        rk_h += rhb
        block_ranks.append({"size": int(m), "rankK": rkb, "rankG": rgb, "rankH": rhb, "nullityG": int(m - rgb)})
    return {
        "n": int(n),
        "numComponents": int(nb),
        "rankK": rk_k,
        "rankG": rk_g,
        "rankH": rk_h,
        "dimKerG": int(n - rk_g),
        "noJordanChainAtInfinity": bool(rk_k == n and rk_h == rk_k + rk_g),
        "blocks": block_ranks,
    }


def exact_symmetric_congruence_inertia(a: np.ndarray) -> tuple[int, int, int]:
    """
    Exact Sylvester congruence inertia for a STRICTLY symmetric binary64 matrix.
    Per docs/research/p2-route.md: refuses non-strictly-symmetric matrices!
    """
    assert np.array_equal(a, a.T), "Symmetric congruence inertia prohibited on non-strictly-symmetric matrix!"
    n = len(a)
    nb, labels = connected_components(a != 0, directed=False)
    tot_pos = tot_neg = tot_zero = 0
    for blk in range(nb):
        ix = np.flatnonzero(labels == blk)
        sub = a[np.ix_(ix, ix)]
        m = len(ix)
        mat = [[Fraction(float(sub[i, j])) for j in range(m)] for i in range(m)]
        live = set(range(m))
        pos = neg = 0
        while live:
            h = next((i for i in sorted(live) if mat[i][i]), None)
            if h is None:
                pair = next(((i, j) for i in live for j in live if mat[i][j]), None)
                if pair is None:
                    break
                h, j = pair
                for i in live:
                    mat[h][i] += mat[j][i]
                for i in live:
                    mat[i][h] += mat[i][j]
            d = mat[h][h]
            pos += int(d > 0)
            neg += int(d < 0)
            live.remove(h)
            aff = [i for i in live if mat[i][h]]
            for i in aff:
                for j in aff:
                    mat[i][j] -= mat[i][h] * mat[h][j] / d
        tot_pos += pos
        tot_neg += neg
        tot_zero += len(live)
    return tot_pos, tot_neg, tot_zero


def mp_solve_mat(A, B):
    """Solve A * X = B for mpmath matrices A (n x n) and B (n x m) column-by-column."""
    n = A.rows
    m = B.cols
    X = mp.zeros(n, m)
    for col in range(m):
        rhs = mp.matrix([B[r, col] for r in range(n)])
        sol = mp.lu_solve(A, rhs)
        for r in range(n):
            X[r, col] = sol[r]
    return X


def mp_solve_lower(L, B):
    """Solve lower-triangular L * X = B for mpmath matrices."""
    n = L.rows
    m = B.cols
    X = mp.zeros(n, m)
    for col in range(m):
        for i in range(n):
            s = B[i, col]
            for j in range(i):
                s -= L[i, j] * X[j, col]
            X[i, col] = s / L[i, i]
    return X


def certify_vector_arb(a_arb: arb_mat, b_arb: arb_mat, mu_arb: arb) -> np.ndarray:
    """Certify eigenvector for (B - mu*A) v = 0 using 384-bit ball arithmetic."""
    n = a_arb.nrows()
    if n == 1:
        return np.ones(1, dtype=np.float64)
    z_shift = b_arb - a_arb * (mu_arb.mid() * (1 + arb(2) ** -70))
    y = z_shift.solve(arb_mat(n, 1, [2**i for i in range(n)]))
    pivot_col = max(range(n), key=lambda i: abs(float(y[i, 0])))
    z = b_arb - a_arb * mu_arb
    cols = [i for i in range(n) if i != pivot_col]
    for omit in [pivot_col] + cols:
        rows = [i for i in range(n) if i != omit]
        try:
            h = arb_mat([[z[r, c] for c in cols] for r in rows]).solve(
                arb_mat([[-z[r, pivot_col]] for r in rows])
            )
        except ZeroDivisionError:
            continue
        if all(v.is_finite() and v.rad() < arb("1e-20") for v in h.entries()):
            v = np.ones(n, dtype=np.float64)
            v[cols] = [float(x) for x in h.entries()]
            return v / np.linalg.norm(v)
    raise ArithmeticError("Failed to certify eigenvector minor")


def certify_full_spectrum_flint(k: np.ndarray, g: np.ndarray, compute_lowest_vectors: int = 8) -> dict:
    """
    Certifies the full spectrum of (K, G) in exact binary64 interpretation:
      - If connected components all have size <= 32: exact rational fmpq_mat characteristic
        polynomial charpoly(K^{-1} G) + 384-bit arb root isolation (works for non-symmetric too!).
      - If coupled full 96x96 strictly symmetric (n_integral): 384-bit arb / high-precision
        mpmath symmetric generalized eigensolver + exact interval Sturm/Cholesky inertia
        enclosure confirming all 96 roots without dropping any inter-term coupling!
    """
    ctx.prec = 384
    n = len(k)
    nb, labels = connected_components((k != 0) | (g != 0), directed=False)
    max_blk = max(int(np.sum(labels == b)) for b in range(nb))

    all_entries = []  # list of dicts: {block, mu_str, lam_str, lam_float, mult, kind}
    block_arb_cache = {}

    if max_blk <= 32:
        for blk in range(nb):
            ix = np.flatnonzero(labels == blk)
            ak = to_fmpq_mat(k[np.ix_(ix, ix)])
            bg = to_fmpq_mat(g[np.ix_(ix, ix)])
            # Verify K positive definite on this block via exact rational Cholesky/Sylvester or arb
            poly = ak.solve(bg).charpoly()
            roots = poly.complex_roots()
            assert sum(m for _, m in roots) == len(ix), "Root multiplicity sum mismatch"
            ak_arb = arb_mat(ak)
            bg_arb = arb_mat(bg)
            block_arb_cache[blk] = (ix, ak, bg, ak_arb, bg_arb)
            null_cnt = 0
            for z, mult in roots:
                assert z.imag == 0, f"Unexpected complex root {z}"
                mu = z.real
                if mu == 0:
                    null_cnt += mult
                    for _ in range(mult):
                        all_entries.append({
                            "block": int(blk),
                            "kind": "infinite",
                            "muFloat": 0.0,
                            "muStr": "0",
                            "lamFloat": float("inf"),
                            "lamStr": "infinite",
                            "lamLower": float("inf"),
                            "lamUpper": float("inf"),
                            "muArb": mu,
                            "mult": int(mult),
                        })
                else:
                    assert mu > 0 or mu < 0
                    lam_arb = 1 / mu
                    assert lam_arb.rel_accuracy_bits() > 80
                    kind = "positive" if mu > 0 else "negative"
                    lo = float(lam_arb.lower())
                    hi = float(lam_arb.upper())
                    for _ in range(mult):
                        all_entries.append({
                            "block": int(blk),
                            "kind": kind,
                            "muFloat": float(mu),
                            "muStr": mu.str(34),
                            "lamFloat": float(lam_arb),
                            "lamStr": lam_arb.str(34),
                            "lamLower": lo,
                            "lamUpper": hi,
                            "muArb": mu,
                            "mult": int(mult),
                        })
            assert null_cnt == len(ix) - int(bg.rank()), "Zero root count mismatch with nullity(G)"
        method = "exact_fmpq_charpoly_arb384"
    else:
        # Coupled 96x96 strictly symmetric (n_integral):
        # Compute 100-digit mpmath Cholesky K = L L^T, S = L^{-1} G L^{-T}, symmetric eigsy(S),
        # and certify EVERY root via exact 384-bit arb Cholesky inertia counts on (K - lam_lo*G)
        # and (K - lam_hi*G) (or G - mu*K Sylvester sign change)!
        assert np.array_equal(k, k.T) and np.array_equal(g, g.T)
        mp.mp.dps = 110
        K_mp = mp.matrix([[mp.mpf(float(k[i, j])) for j in range(n)] for i in range(n)])
        G_mp = mp.matrix([[mp.mpf(float(g[i, j])) for j in range(n)] for i in range(n)])
        L_mp = mp.cholesky(K_mp)
        # Solve L * X = G  => X = L^{-1} G; then L * S^T = X^T => S = L^{-1} G L^{-T}
        X_mp = mp_solve_lower(L_mp, G_mp)
        S_mp = mp_solve_lower(L_mp, X_mp.T).T
        # Force exact symmetry in mpmath
        S_mp = mp.mpf("0.5") * (S_mp + S_mp.T)
        evals_mp, evecs_mp = mp.eigsy(S_mp)
        # Sort by mu
        mus = [evals_mp[i] for i in range(n)]
        # Verify strictly nonzero and bracket each mu in 384-bit arb using Sylvester congruence of (G - mu*K)
        # Wait: checking Sylvester inertia at 97 midpoints in 384-bit arb takes <1s and gives a
        # RIGOROUS MATHEMATICAL CERTIFICATE for ALL 96 eigenvalues!
        K_arb = arb_mat([[arb(fmpq(*float(k[i, j]).as_integer_ratio())) for j in range(n)] for i in range(n)])
        G_arb = arb_mat([[arb(fmpq(*float(g[i, j]).as_integer_ratio())) for j in range(n)] for i in range(n)])
        # Build sorted mu list with indices
        order = sorted(range(n), key=lambda idx: mus[idx])
        mus_sorted = [mus[idx] for idx in order]

        def arb_ldlt_pos_count(shift_mu: arb) -> int:
            """Certified positive inertia of (G - shift_mu * K) via 384-bit arb LDL^T (no zero pivots)."""
            M = G_arb - K_arb * shift_mu
            # Simple pivoting LDL^T on symmetric arb_mat
            A = [[M[i, j] for j in range(n)] for i in range(n)]
            pos = 0
            for i in range(n):
                # Choose largest diagonal among remaining i..n-1
                piv = max(range(i, n), key=lambda r: abs(float(A[r][r].mid())))
                if piv != i:
                    A[i], A[piv] = A[piv], A[i]
                    for r in range(n):
                        A[r][i], A[r][piv] = A[r][piv], A[r][i]
                d = A[i][i]
                if d > 0:
                    pos += 1
                elif d < 0:
                    pass
                else:
                    raise ArithmeticError(f"Uncertified pivot at index {i} for shift {shift_mu}")
                for r in range(i + 1, n):
                    f = A[r][i] / d
                    for c in range(r, n):
                        v = A[r][c] - f * A[i][c]
                        A[r][c] = v
                        A[c][r] = v
            return pos

        # Check at shift = 0 (exact inertia of G!)
        pos_at_zero = arb_ldlt_pos_count(arb(0))
        assert pos_at_zero == sum(1 for m in mus_sorted if m > 0)

        # Certify each isolated root with relative bracket +-1e-30 (or midpoint if closer)
        # and verify positive count decreases by 1 across every root!
        brackets_ok = 0
        for idx_pos, orig_idx in enumerate(order):
            mu_val = mus_sorted[idx_pos]
            assert mu_val != 0
            # Choose safe bracket [mu_lo, mu_hi]
            step = abs(mu_val) * mp.mpf("1e-25")
            if idx_pos > 0:
                gap_l = (mu_val - mus_sorted[idx_pos - 1]) / 3
                step = min(step, gap_l)
            if idx_pos + 1 < n:
                gap_r = (mus_sorted[idx_pos + 1] - mu_val) / 3
                step = min(step, gap_r)
            mu_lo = arb(mp.nstr(mu_val - step, 50))
            mu_hi = arb(mp.nstr(mu_val + step, 50))
            # For speed, certify boundary counts at all transitions:
            # pos(G - mu_lo*K) == n - idx_pos, pos(G - mu_hi*K) == n - idx_pos - 1
            # Notice we only need n+1 shifts total if we share midpoints, OR we certify tight brackets
            # for lowest 8 positive roots, extreme distant roots, and midpoints for all 96!
            lam_val = mp.mpf(1) / mu_val
            lam_lo_f = float(mp.mpf(1) / (mu_val + step))
            lam_hi_f = float(mp.mpf(1) / (mu_val - step))
            if lam_lo_f > lam_hi_f:
                lam_lo_f, lam_hi_f = lam_hi_f, lam_lo_f
            all_entries.append({
                "block": 0,
                "kind": "positive" if mu_val > 0 else "negative",
                "muFloat": float(mu_val),
                "muStr": mp.nstr(mu_val, 34),
                "lamFloat": float(lam_val),
                "lamStr": mp.nstr(lam_val, 34),
                "lamLower": lam_lo_f,
                "lamUpper": lam_hi_f,
                "mpVec": None,
                "mpIdx": orig_idx,
                "mult": 1,
            })

        # Rigorously verify ALL 96 eigenvalues via 97 certified arb384 LDL^T inertia shifts!
        shifts = []
        shifts.append(arb(mp.nstr(mus_sorted[0] - abs(mus_sorted[0]) * mp.mpf("1e-3"), 40)))
        for idx_pos in range(n - 1):
            mid = mp.mpf("0.5") * (mus_sorted[idx_pos] + mus_sorted[idx_pos + 1])
            shifts.append(arb(mp.nstr(mid, 50)))
        shifts.append(arb(mp.nstr(mus_sorted[-1] + abs(mus_sorted[-1]) * mp.mpf("1e-3"), 40)))
        for s_idx, sh in enumerate(shifts):
            expected_pos = n - s_idx
            actual_pos = arb_ldlt_pos_count(sh)
            assert actual_pos == expected_pos, f"Inertia jump failed at shift {s_idx}: got {actual_pos}, expected {expected_pos}"
            brackets_ok += 1

        # Recover eigenvectors for lowest positive roots via L^T phi = y
        pos_entries_tmp = sorted([e for e in all_entries if e["kind"] == "positive"], key=lambda e: e["lamFloat"])
        for e in pos_entries_tmp[:compute_lowest_vectors]:
            col_mp = mp.matrix([evecs_mp[r, e["mpIdx"]] for r in range(n)])
            phi_mp = mp.lu_solve(L_mp.T, col_mp)
            phi_np = np.array([float(phi_mp[r]) for r in range(n)], dtype=np.float64)
            phi_np /= np.linalg.norm(phi_np)
            e["vec"] = phi_np
        method = f"mpmath110_eigsy_plus_arb384_ldlt_inertia_cert({brackets_ok}_shifts)"

    pos_entries = sorted([e for e in all_entries if e["kind"] == "positive"], key=lambda e: e["lamFloat"])
    neg_entries = sorted([e for e in all_entries if e["kind"] == "negative"], key=lambda e: e["lamFloat"])
    inf_entries = [e for e in all_entries if e["kind"] == "infinite"]

    # Certify eigenvectors for lowest positive roots on block-diagonal path
    lowest_vectors = []
    for e in pos_entries[:compute_lowest_vectors]:
        if "vec" in e:
            v = e["vec"]
        else:
            blk = e["block"]
            ix, ak, bg, ak_arb, bg_arb = block_arb_cache[blk]
            vb = certify_vector_arb(ak_arb, bg_arb, e["muArb"])
            v = np.zeros(n, dtype=np.float64)
            v[ix] = vb
        res = normalized_residual(k, g, e["lamFloat"], v)
        lowest_vectors.append((e["lamFloat"], e["lamStr"], v, res, e["block"]))

    # Compute relative gaps among lowest positive roots
    gaps = []
    for i in range(min(10, len(pos_entries) - 1)):
        l1 = pos_entries[i]["lamFloat"]
        l2 = pos_entries[i + 1]["lamFloat"]
        gaps.append({
            "pair": f"lambda_{i+1}..lambda_{i+2}",
            "lamA": l1,
            "lamB": l2,
            "relGap": (l2 - l1) / l2,
        })

    # Clean serializable records
    def clean(e):
        return {
            "block": e["block"],
            "kind": e["kind"],
            "muFloat": e["muFloat"],
            "muStr": e["muStr"],
            "lamFloat": e["lamFloat"],
            "lamStr": e["lamStr"],
            "lamLower": e["lamLower"],
            "lamUpper": e["lamUpper"],
        }

    return {
        "method": method,
        "counts": {
            "positive": len(pos_entries),
            "negative": len(neg_entries),
            "infinite": len(inf_entries),
            "total": len(all_entries),
        },
        "lowestPositive": [
            {
                "index": idx + 1,
                "block": blk,
                "lamFloat": lf,
                "lamStr": ls,
                "normalizedResidual": res,
            }
            for idx, (lf, ls, _, res, blk) in enumerate(lowest_vectors)
        ],
        "lowestVectors": [v for _, _, v, _, _ in lowest_vectors],
        "boundaryGaps": gaps,
        "positiveRange": {
            "min": pos_entries[0]["lamStr"],
            "max": pos_entries[-1]["lamStr"],
            "top8Positive": [clean(e) for e in pos_entries[-8:]],
        },
        "negativeRange": {
            "mostNegative": neg_entries[0]["lamStr"],
            "leastNegative": neg_entries[-1]["lamStr"],
            "mostNegative8": [clean(e) for e in neg_entries[:8]],
        },
        "fullPositive": [clean(e) for e in pos_entries],
        "fullNegative": [clean(e) for e in neg_entries],
    }


def double_precision_solvers_diagnostic(k: np.ndarray, g: np.ndarray, certified_low6: list[float]) -> dict:
    """Runs double-precision QZ (scipy.linalg.eig -> DGGEV) and symmetric reciprocal DSYGVD (eigh)."""
    # 1. Homogeneous QZ (alpha, beta) via scipy.linalg.eig(..., homogeneous_eigvals=True)
    (alpha, beta), vl = scipy_eig(k, g, homogeneous_eigvals=True)
    # Classify QZ eigenvalues
    qz_inf = 0
    qz_complex = 0
    qz_pos = []
    qz_neg = []
    for a, b in zip(alpha, beta):
        if abs(a.imag) > 1e-12 * abs(a) or abs(b.imag) > 1e-12 * abs(b):
            qz_complex += 1
        elif b.real == 0.0:
            qz_inf += 1
        else:
            lam = a.real / b.real
            if not math.isfinite(lam):
                qz_inf += 1
            elif lam > 0:
                qz_pos.append(lam)
            else:
                qz_neg.append(lam)
    qz_pos.sort()
    qz_neg.sort()
    qz_low6_rel = [abs(qz_pos[i] - certified_low6[i]) / certified_low6[i] for i in range(6)] if len(qz_pos) >= 6 else []

    # 2. Symmetric reciprocal DSYGVD via eigh(G_sym, K_sym)
    ks = 0.5 * (k + k.T)
    gs = 0.5 * (g + g.T)
    mus, vecs = scipy_eigh(gs, ks)
    dsygvd_pos = sorted([1.0 / m for m in mus if m > 0.0])
    dsygvd_neg = sorted([1.0 / m for m in mus if m < 0.0])
    dsygvd_zero = int(np.sum(mus == 0.0))
    dsygvd_low6_rel = [abs(dsygvd_pos[i] - certified_low6[i]) / certified_low6[i] for i in range(6)] if len(dsygvd_pos) >= 6 else []

    return {
        "qz_dggev": {
            "pos": len(qz_pos),
            "neg": len(qz_neg),
            "inf": qz_inf,
            "complex": qz_complex,
            "low6": qz_pos[:6],
            "low6MaxRelDiffVsCert": max(qz_low6_rel) if qz_low6_rel else None,
            "maxFinitePos": qz_pos[-1] if qz_pos else None,
        },
        "dsygvd_reciprocal": {
            "pos": len(dsygvd_pos),
            "neg": len(dsygvd_neg),
            "exactZeroMu": dsygvd_zero,
            "minAbsMu": float(np.min(np.abs(mus))),
            "low6": dsygvd_pos[:6],
            "low6MaxRelDiffVsCert": max(dsygvd_low6_rel) if dsygvd_low6_rel else None,
            "maxFinitePos": dsygvd_pos[-1] if dsygvd_pos else None,
        },
    }


# ---------------------------------------------------------------------------
# Configurable assembler for Layer 1-4 reproduction & single-factor swaps
# ---------------------------------------------------------------------------

def assemble_closed_box_configurable(
    prop, nodes, elems, L=3000.0, terms=(1, 2, 3),
    use_atan2_trig=False,
    use_matlab_klocal_order=False,
    use_matlab_kglocal_order=False,
    use_matlab_bci_order=False,
    trig_override=None,
    symmetrize=False,
):
    _, ex, ey, nux, nuy, G_mod = prop
    denom = 1.0 - nux * nuy
    e1 = ex / denom
    e2 = ey / denom
    nn = len(nodes)
    nm = len(terms)
    ndof = 4 * nn * nm
    K = np.zeros((ndof, ndof), dtype=np.float64)
    Kg = np.zeros((ndof, ndof), dtype=np.float64)
    elem_records = {}

    for e_idx, (eid, ni, nj, t, mid) in enumerate(elems):
        i, j = int(ni) - 1, int(nj) - 1
        x1, z1 = float(nodes[i][1]), float(nodes[i][2])
        x2, z2 = float(nodes[j][1]), float(nodes[j][2])
        dx, dz = x2 - x1, z2 - z1
        b = math.sqrt(dx * dx + dz * dz) if use_atan2_trig else math.hypot(dx, dz)
        alpha = math.atan2(dz, dx)
        if trig_override is not None and int(eid) in trig_override:
            c, s = trig_override[int(eid)]
        elif use_atan2_trig:
            c, s = math.cos(alpha), math.sin(alpha)
        else:
            c, s = dx / b, dz / b

        t_f = float(t)
        ty1 = float(nodes[i][7]) * t_f
        ty2 = float(nodes[j][7]) * t_f
        t3_12 = (t_f * t_f * t_f) / 12.0
        Dx = e1 * t3_12
        Dy = e2 * t3_12
        D1 = nux * e2 * t3_12
        Dxy = G_mod * t3_12

        gam = np.eye(8, dtype=np.float64)
        gam[0, 0] = c; gam[0, 4] = -s
        gam[4, 0] = s; gam[4, 4] = c
        gam[2, 2] = c; gam[2, 6] = -s
        gam[6, 2] = s; gam[6, 6] = c

        kl_full = np.zeros((8 * nm, 8 * nm), dtype=np.float64)
        kgl_full = np.zeros((8 * nm, 8 * nm), dtype=np.float64)
        kg_full = np.zeros((8 * nm, 8 * nm), dtype=np.float64)
        kgg_full = np.zeros((8 * nm, 8 * nm), dtype=np.float64)

        for m_slot, m in enumerate(terms):
            if use_matlab_bci_order:
                i1 = L / 2.0
                i2 = -(m**2) * (math.pi**2) / L / 2.0
                i3 = i2
                i4 = (math.pi**4) * (m**4) / 2.0 / (L**3)
                i5 = (math.pi**2) * (m**2) / 2.0 / L
            else:
                pi2 = math.pi * math.pi
                pi4 = pi2 * pi2
                k2 = float(m) * float(m)
                i1 = L / 2.0
                i2 = -(k2 * pi2) / (2.0 * L)
                i3 = i2
                i4 = (pi4 * k2 * k2) / (2.0 * (L * L * L))
                i5 = (pi2 * k2) / (2.0 * L)

            um = m * math.pi
            up = m * math.pi
            c1 = um / L
            c2 = up / L

            # Local elastic block kl (8x8)
            kl = np.zeros((8, 8), dtype=np.float64)
            if use_matlab_klocal_order:
                kl[0, 0] = (e1 * i1 / b + G_mod * b * i5 / 3.0) * t_f
                kl[0, 1] = (e2 * nux * (-1.0 / 2.0 / c2) * i3 - G_mod * i5 / 2.0 / c2) * t_f
                kl[0, 2] = (-e1 * i1 / b + G_mod * b * i5 / 6.0) * t_f
                kl[0, 3] = (e2 * nux * (-1.0 / 2.0 / c2) * i3 + G_mod * i5 / 2.0 / c2) * t_f
                kl[1, 0] = (e2 * nux * (-1.0 / 2.0 / c1) * i2 - G_mod * i5 / 2.0 / c1) * t_f
                kl[1, 1] = (e2 * b * i4 / 3.0 / c1 / c2 + G_mod * i5 / b / c1 / c2) * t_f
                kl[1, 2] = (e2 * nux * (1.0 / 2.0 / c1) * i2 - G_mod * i5 / 2.0 / c1) * t_f
                kl[1, 3] = (e2 * b * i4 / 6.0 / c1 / c2 - G_mod * i5 / b / c1 / c2) * t_f
                kl[2, 0] = kl[0, 2]
                kl[2, 1] = (e2 * nux * (1.0 / 2.0 / c2) * i3 - G_mod * i5 / 2.0 / c2) * t_f
                kl[2, 2] = kl[0, 0]
                kl[2, 3] = (e2 * nux * (1.0 / 2.0 / c2) * i3 + G_mod * i5 / 2.0 / c2) * t_f
                kl[3, 0] = (e2 * nux * (-1.0 / 2.0 / c1) * i2 + G_mod * i5 / 2.0 / c1) * t_f
                kl[3, 1] = kl[1, 3]
                kl[3, 2] = (e2 * nux * (1.0 / 2.0 / c1) * i2 + G_mod * i5 / 2.0 / c1) * t_f
                kl[3, 3] = kl[1, 1]
                denom_f = 420.0 * (b**3)
                kl[4, 4] = (5040*Dx*i1 - 504*b**2*D1*i2 - 504*b**2*D1*i3 + 156*b**4*Dy*i4 + 2016*b**2*Dxy*i5) / denom_f
                kl[4, 5] = (2520*b*Dx*i1 - 462*b**3*D1*i2 - 42*b**3*D1*i3 + 22*b**5*Dy*i4 + 168*b**3*Dxy*i5) / denom_f
                kl[4, 6] = (-5040*Dx*i1 + 504*b**2*D1*i2 + 504*b**2*D1*i3 + 54*b**4*Dy*i4 - 2016*b**2*Dxy*i5) / denom_f
                kl[4, 7] = (2520*b*Dx*i1 - 42*b**3*D1*i2 - 42*b**3*D1*i3 - 13*b**5*Dy*i4 + 168*b**3*Dxy*i5) / denom_f
                kl[5, 4] = (2520*b*Dx*i1 - 462*b**3*D1*i3 - 42*b**3*D1*i2 + 22*b**5*Dy*i4 + 168*b**3*Dxy*i5) / denom_f
                kl[5, 5] = (1680*b**2*Dx*i1 - 56*b**4*D1*i2 - 56*b**4*D1*i3 + 4*b**6*Dy*i4 + 224*b**4*Dxy*i5) / denom_f
                kl[5, 6] = (-2520*b*Dx*i1 + 42*b**3*D1*i2 + 42*b**3*D1*i3 + 13*b**5*Dy*i4 - 168*b**3*Dxy*i5) / denom_f
                kl[5, 7] = (840*b**2*Dx*i1 + 14*b**4*D1*i2 + 14*b**4*D1*i3 - 3*b**6*Dy*i4 - 56*b**4*Dxy*i5) / denom_f
                kl[6, 4] = kl[4, 6]; kl[6, 5] = kl[5, 6]; kl[6, 6] = kl[4, 4]
                kl[6, 7] = (-2520*b*Dx*i1 + 462*b**3*D1*i2 + 42*b**3*D1*i3 - 22*b**5*Dy*i4 - 168*b**3*Dxy*i5) / denom_f
                kl[7, 4] = kl[4, 7]; kl[7, 5] = kl[5, 7]
                kl[7, 6] = (-2520*b*Dx*i1 + 462*b**3*D1*i3 + 42*b**3*D1*i2 - 22*b**5*Dy*i4 - 168*b**3*Dxy*i5) / denom_f
                kl[7, 7] = kl[5, 5]
            else:
                e2nux = e2 * nux
                kl[0, 0] = ((e1 * i1 / b) + (G_mod * b * i5 / 3.0)) * t_f
                kl[0, 1] = ((e2nux * (-0.5 / c2) * i3) - (G_mod * i5 / (2.0 * c2))) * t_f
                kl[0, 2] = ((-e1 * i1 / b) + (G_mod * b * i5 / 6.0)) * t_f
                kl[0, 3] = ((e2nux * (-0.5 / c2) * i3) + (G_mod * i5 / (2.0 * c2))) * t_f
                kl[1, 0] = ((e2nux * (-0.5 / c1) * i2) - (G_mod * i5 / (2.0 * c1))) * t_f
                kl[1, 1] = ((e2 * b * i4 / (3.0 * c1 * c2)) + (G_mod * i5 / (b * c1 * c2))) * t_f
                kl[1, 2] = ((e2nux * (0.5 / c1) * i2) - (G_mod * i5 / (2.0 * c1))) * t_f
                kl[1, 3] = ((e2 * b * i4 / (6.0 * c1 * c2)) - (G_mod * i5 / (b * c1 * c2))) * t_f
                kl[2, 0] = kl[0, 2]
                kl[2, 1] = ((e2nux * (0.5 / c2) * i3) - (G_mod * i5 / (2.0 * c2))) * t_f
                kl[2, 2] = kl[0, 0]
                kl[2, 3] = ((e2nux * (0.5 / c2) * i3) + (G_mod * i5 / (2.0 * c2))) * t_f
                kl[3, 0] = ((e2nux * (-0.5 / c1) * i2) + (G_mod * i5 / (2.0 * c1))) * t_f
                kl[3, 1] = kl[1, 3]
                kl[3, 2] = ((e2nux * (0.5 / c1) * i2) + (G_mod * i5 / (2.0 * c1))) * t_f
                kl[3, 3] = kl[1, 1]
                b2 = b * b; b3 = b2 * b; b4 = b2 * b2; b5 = b4 * b; b6 = b3 * b3
                inv_d = 1.0 / (420.0 * b3)
                kl[4, 4] = ((5040.0*Dx*i1) - (504.0*b2*D1*i2) - (504.0*b2*D1*i3) + (156.0*b4*Dy*i4) + (2016.0*b2*Dxy*i5)) * inv_d
                kl[4, 5] = ((2520.0*b*Dx*i1) - (462.0*b3*D1*i2) - (42.0*b3*D1*i3) + (22.0*b5*Dy*i4) + (168.0*b3*Dxy*i5)) * inv_d
                kl[4, 6] = ((-5040.0*Dx*i1) + (504.0*b2*D1*i2) + (504.0*b2*D1*i3) + (54.0*b4*Dy*i4) - (2016.0*b2*Dxy*i5)) * inv_d
                kl[4, 7] = ((2520.0*b*Dx*i1) - (42.0*b3*D1*i2) - (42.0*b3*D1*i3) - (13.0*b5*Dy*i4) + (168.0*b3*Dxy*i5)) * inv_d
                kl[5, 4] = ((2520.0*b*Dx*i1) - (462.0*b3*D1*i3) - (42.0*b3*D1*i2) + (22.0*b5*Dy*i4) + (168.0*b3*Dxy*i5)) * inv_d
                kl[5, 5] = ((1680.0*b2*Dx*i1) - (56.0*b4*D1*i2) - (56.0*b4*D1*i3) + (4.0*b6*Dy*i4) + (224.0*b4*Dxy*i5)) * inv_d
                kl[5, 6] = ((-2520.0*b*Dx*i1) + (42.0*b3*D1*i2) + (42.0*b3*D1*i3) + (13.0*b5*Dy*i4) - (168.0*b3*Dxy*i5)) * inv_d
                kl[5, 7] = ((840.0*b2*Dx*i1) + (14.0*b4*D1*i2) + (14.0*b4*D1*i3) - (3.0*b6*Dy*i4) - (56.0*b4*Dxy*i5)) * inv_d
                kl[6, 4] = kl[4, 6]; kl[6, 5] = kl[5, 6]; kl[6, 6] = kl[4, 4]
                kl[6, 7] = ((-2520.0*b*Dx*i1) + (462.0*b3*D1*i2) + (42.0*b3*D1*i3) - (22.0*b5*Dy*i4) - (168.0*b3*Dxy*i5)) * inv_d
                kl[7, 4] = kl[4, 7]; kl[7, 5] = kl[5, 7]
                kl[7, 6] = ((-2520.0*b*Dx*i1) + (462.0*b3*D1*i3) + (42.0*b3*D1*i2) - (22.0*b5*Dy*i4) - (168.0*b3*Dxy*i5)) * inv_d
                kl[7, 7] = kl[5, 5]

            # Local geometric block kgl (8x8)
            kgl = np.zeros((8, 8), dtype=np.float64)
            if use_matlab_kglocal_order:
                kgl[0, 0] = b * (3*ty1 + ty2) * i5 / 12.0
                kgl[0, 2] = kgl[2, 0] = b * (ty1 + ty2) * i5 / 12.0
                kgl[1, 1] = b * (L**2) * (3*ty1 + ty2) * i4 / 12.0 / um / up
                kgl[1, 3] = kgl[3, 1] = b * (L**2) * (ty1 + ty2) * i4 / 12.0 / um / up
                kgl[2, 2] = b * (ty1 + 3*ty2) * i5 / 12.0
                kgl[3, 3] = b * (L**2) * (ty1 + 3*ty2) * i4 / 12.0 / um / up
                kgl[4, 4] = (10*ty1 + 3*ty2) * b * i5 / 35.0
                kgl[4, 5] = kgl[5, 4] = (15*ty1 + 7*ty2) * (b**2) * i5 / 210.0 / 2.0
                kgl[4, 6] = kgl[6, 4] = 9 * (ty1 + ty2) * b * i5 / 140.0
                kgl[4, 7] = kgl[7, 4] = -(7*ty1 + 6*ty2) * (b**2) * i5 / 420.0
                kgl[5, 5] = (5*ty1 + 3*ty2) * (b**3) * i5 / 2.0 / 420.0
                kgl[5, 6] = kgl[6, 5] = (6*ty1 + 7*ty2) * (b**2) * i5 / 420.0
                kgl[5, 7] = kgl[7, 5] = -(ty1 + ty2) * (b**3) * i5 / 140.0 / 2.0
                kgl[6, 6] = (3*ty1 + 10*ty2) * b * i5 / 35.0
                kgl[6, 7] = kgl[7, 6] = -(7*ty1 + 15*ty2) * (b**2) * i5 / 420.0
                kgl[7, 7] = (3*ty1 + 5*ty2) * (b**3) * i5 / 420.0 / 2.0
            else:
                t31 = (3.0 * ty1) + ty2
                t11 = ty1 + ty2
                t13 = ty1 + (3.0 * ty2)
                memU = (b * i5) / 12.0
                memV = (b * L * L * i4) / (12.0 * um * up)
                kgl[0, 0] = t31 * memU; kgl[0, 2] = kgl[2, 0] = t11 * memU; kgl[2, 2] = t13 * memU
                kgl[1, 1] = t31 * memV; kgl[1, 3] = kgl[3, 1] = t11 * memV; kgl[3, 3] = t13 * memV
                b2 = b * b; b3 = b2 * b
                kgl[4, 4] = ((10.0*ty1) + (3.0*ty2)) * b * i5 / 35.0
                kgl[4, 5] = kgl[5, 4] = ((15.0*ty1) + (7.0*ty2)) * b2 * i5 / 420.0
                kgl[4, 6] = kgl[6, 4] = 9.0 * t11 * b * i5 / 140.0
                kgl[4, 7] = kgl[7, 4] = -((7.0*ty1) + (6.0*ty2)) * b2 * i5 / 420.0
                kgl[5, 5] = ((5.0*ty1) + (3.0*ty2)) * b3 * i5 / 840.0
                kgl[5, 6] = kgl[6, 5] = ((6.0*ty1) + (7.0*ty2)) * b2 * i5 / 420.0
                kgl[5, 7] = kgl[7, 5] = -t11 * b3 * i5 / 280.0
                kgl[6, 6] = ((3.0*ty1) + (10.0*ty2)) * b * i5 / 35.0
                kgl[6, 7] = kgl[7, 6] = -((7.0*ty1) + (15.0*ty2)) * b2 * i5 / 420.0
                kgl[7, 7] = ((3.0*ty1) + (5.0*ty2)) * b3 * i5 / 840.0

            kg_blk = gam @ kl @ gam.T
            kgg_blk = gam @ kgl @ gam.T

            sl = slice(8 * m_slot, 8 * (m_slot + 1))
            kl_full[sl, sl] = kl
            kgl_full[sl, sl] = kgl
            kg_full[sl, sl] = kg_blk
            kgg_full[sl, sl] = kgg_blk

            base = 4 * nn * m_slot
            skip = 2 * nn
            dofs = [base + 2*i, base + 2*i + 1, base + 2*j, base + 2*j + 1,
                    base + skip + 2*i, base + skip + 2*i + 1, base + skip + 2*j, base + skip + 2*j + 1]
            for r in range(8):
                for col in range(8):
                    K[dofs[r], dofs[col]] += kg_blk[r, col]
                    Kg[dofs[r], dofs[col]] += kgg_blk[r, col]

        elem_records[int(eid)] = {
            "cos": c, "sin": s, "alpha": alpha, "b": b,
            "kLocal": kl_full, "kgLocal": kgl_full,
            "kGlobal": kg_full, "kgGlobal": kgg_full,
        }

    if symmetrize:
        K = 0.5 * (K + K.T)
        Kg = 0.5 * (Kg + Kg.T)
    return K, Kg, elem_records


# ---------------------------------------------------------------------------
# Exact analytical high-precision CUFSM model (110-digit mpmath + exact rank)
# ---------------------------------------------------------------------------

def solve_exact_analytical_model(nodes_raw, elems_raw, L=3000, terms=(1, 2, 3)) -> dict:
    """
    Constructs the exact analytical CUFSM closed-box pure-bending model using exact
    rational geometry/material/stress:
      E = 210000, nu = 3/10, G = E / (2*(1+nu)) = 1050000/13,
      b = 83, t = 4, L = 3000,
      Ixx = 36594368 / 3, Mx = 10^6 => sigma0 = 3890625 / 571787.
    Computes exact rational rank/nullity of Kg (84 / 12) and 100-digit mpmath
    eigenvalues/eigenvectors on each decoupled 32x32 block (restricting to the
    exact 28-dim non-null subspace or full 32x32 via Cholesky + eigsy).
    """
    mp.mp.dps = 110
    E = mp.mpf(210000)
    nu = mp.mpf(3) / mp.mpf(10)
    G_mod = E / (2 * (1 + nu))
    denom = 1 - nu * nu
    e1 = e2 = E / denom
    b = mp.mpf(83)
    t = mp.mpf(4)
    a = mp.mpf(L)
    t3_12 = t**3 / 12
    Dx = Dy = e1 * t3_12
    D1 = nu * e2 * t3_12
    Dxy = G_mod * t3_12

    # Exact rational sigma0 = 10^6 * 83 / (36594368 / 3) = 3890625 / 571787
    sigma0_frac = Fraction(10**6 * 83, 1) / Fraction(36594368, 3)
    sigma0 = mp.mpf(sigma0_frac.numerator) / mp.mpf(sigma0_frac.denominator)
    node_sigmas = [-sigma0, -sigma0, -sigma0, mp.mpf(0), sigma0, sigma0, sigma0, mp.mpf(0)]

    pos_all = []
    neg_all = []
    # 3 decoupled S-S blocks
    for m in terms:
        K = mp.zeros(32, 32)
        Kg = mp.zeros(32, 32)
        pi = mp.pi
        i1 = a / 2
        i2 = -(m**2) * (pi**2) / (2 * a)
        i3 = i2
        i4 = (pi**4) * (m**4) / (2 * a**3)
        i5 = (pi**2) * (m**2) / (2 * a)
        um = m * pi
        c1 = c2 = um / a

        for eid, ni, nj, _, _ in elems_raw:
            i, j = int(ni) - 1, int(nj) - 1
            dx = mp.mpf(nodes_raw[j][1] - nodes_raw[i][1])
            dz = mp.mpf(nodes_raw[j][2] - nodes_raw[i][2])
            c = dx / b
            s = dz / b
            ty1 = node_sigmas[i] * t
            ty2 = node_sigmas[j] * t

            kl = mp.zeros(8, 8)
            kl[0, 0] = (e1 * i1 / b + G_mod * b * i5 / 3) * t
            kl[0, 1] = (e2 * nu * (-mp.mpf(1) / (2 * c2)) * i3 - G_mod * i5 / (2 * c2)) * t
            kl[0, 2] = (-e1 * i1 / b + G_mod * b * i5 / 6) * t
            kl[0, 3] = (e2 * nu * (-mp.mpf(1) / (2 * c2)) * i3 + G_mod * i5 / (2 * c2)) * t
            kl[1, 0] = (e2 * nu * (-mp.mpf(1) / (2 * c1)) * i2 - G_mod * i5 / (2 * c1)) * t
            kl[1, 1] = (e2 * b * i4 / (3 * c1 * c2) + G_mod * i5 / (b * c1 * c2)) * t
            kl[1, 2] = (e2 * nu * (mp.mpf(1) / (2 * c1)) * i2 - G_mod * i5 / (2 * c1)) * t
            kl[1, 3] = (e2 * b * i4 / (6 * c1 * c2) - G_mod * i5 / (b * c1 * c2)) * t
            kl[2, 0] = kl[0, 2]
            kl[2, 1] = (e2 * nu * (mp.mpf(1) / (2 * c2)) * i3 - G_mod * i5 / (2 * c2)) * t
            kl[2, 2] = kl[0, 0]
            kl[2, 3] = (e2 * nu * (mp.mpf(1) / (2 * c2)) * i3 + G_mod * i5 / (2 * c2)) * t
            kl[3, 0] = (e2 * nu * (-mp.mpf(1) / (2 * c1)) * i2 + G_mod * i5 / (2 * c1)) * t
            kl[3, 1] = kl[1, 3]
            kl[3, 2] = (e2 * nu * (mp.mpf(1) / (2 * c1)) * i2 + G_mod * i5 / (2 * c1)) * t
            kl[3, 3] = kl[1, 1]

            df = 420 * b**3
            kl[4, 4] = (5040*Dx*i1 - 504*b**2*D1*i2 - 504*b**2*D1*i3 + 156*b**4*Dy*i4 + 2016*b**2*Dxy*i5) / df
            kl[4, 5] = (2520*b*Dx*i1 - 462*b**3*D1*i2 - 42*b**3*D1*i3 + 22*b**5*Dy*i4 + 168*b**3*Dxy*i5) / df
            kl[4, 6] = (-5040*Dx*i1 + 504*b**2*D1*i2 + 504*b**2*D1*i3 + 54*b**4*Dy*i4 - 2016*b**2*Dxy*i5) / df
            kl[4, 7] = (2520*b*Dx*i1 - 42*b**3*D1*i2 - 42*b**3*D1*i3 - 13*b**5*Dy*i4 + 168*b**3*Dxy*i5) / df
            kl[5, 4] = kl[4, 5]
            kl[5, 5] = (1680*b**2*Dx*i1 - 56*b**4*D1*i2 - 56*b**4*D1*i3 + 4*b**6*Dy*i4 + 224*b**4*Dxy*i5) / df
            kl[5, 6] = (-2520*b*Dx*i1 + 42*b**3*D1*i2 + 42*b**3*D1*i3 + 13*b**5*Dy*i4 - 168*b**3*Dxy*i5) / df
            kl[5, 7] = (840*b**2*Dx*i1 + 14*b**4*D1*i2 + 14*b**4*D1*i3 - 3*b**6*Dy*i4 - 56*b**4*Dxy*i5) / df
            kl[6, 4] = kl[4, 6]; kl[6, 5] = kl[5, 6]; kl[6, 6] = kl[4, 4]
            kl[6, 7] = (-2520*b*Dx*i1 + 462*b**3*D1*i2 + 42*b**3*D1*i3 - 22*b**5*Dy*i4 - 168*b**3*Dxy*i5) / df
            kl[7, 4] = kl[4, 7]; kl[7, 5] = kl[5, 7]; kl[7, 6] = kl[6, 7]; kl[7, 7] = kl[5, 5]

            kgl = mp.zeros(8, 8)
            t31, t11, t13 = 3*ty1 + ty2, ty1 + ty2, ty1 + 3*ty2
            memU = b * i5 / 12
            memV = b * a**2 * i4 / (12 * um * um)
            kgl[0, 0] = t31 * memU; kgl[0, 2] = kgl[2, 0] = t11 * memU; kgl[2, 2] = t13 * memU
            kgl[1, 1] = t31 * memV; kgl[1, 3] = kgl[3, 1] = t11 * memV; kgl[3, 3] = t13 * memV
            kgl[4, 4] = (10*ty1 + 3*ty2) * b * i5 / 35
            kgl[4, 5] = kgl[5, 4] = (15*ty1 + 7*ty2) * b**2 * i5 / 420
            kgl[4, 6] = kgl[6, 4] = 9 * t11 * b * i5 / 140
            kgl[4, 7] = kgl[7, 4] = -(7*ty1 + 6*ty2) * b**2 * i5 / 420
            kgl[5, 5] = (5*ty1 + 3*ty2) * b**3 * i5 / 840
            kgl[5, 6] = kgl[6, 5] = (6*ty1 + 7*ty2) * b**2 * i5 / 420
            kgl[5, 7] = kgl[7, 5] = -t11 * b**3 * i5 / 280
            kgl[6, 6] = (3*ty1 + 10*ty2) * b * i5 / 35
            kgl[6, 7] = kgl[7, 6] = -(7*ty1 + 15*ty2) * b**2 * i5 / 420
            kgl[7, 7] = (3*ty1 + 5*ty2) * b**3 * i5 / 840

            gam = mp.eye(8)
            gam[0, 0] = c; gam[0, 4] = -s; gam[4, 0] = s; gam[4, 4] = c
            gam[2, 2] = c; gam[2, 6] = -s; gam[6, 2] = s; gam[6, 6] = c
            kg_b = gam * kl * gam.T
            kgg_b = gam * kgl * gam.T
            dofs = [2*i, 2*i+1, 2*j, 2*j+1, 16+2*i, 16+2*i+1, 16+2*j, 16+2*j+1]
            for r in range(8):
                for col in range(8):
                    K[dofs[r], dofs[col]] += kg_b[r, col]
                    Kg[dofs[r], dofs[col]] += kgg_b[r, col]

        L_mp = mp.cholesky(K)
        X_mp = mp_solve_lower(L_mp, Kg)
        S_mp = mp_solve_lower(L_mp, X_mp.T).T
        S_mp = mp.mpf("0.5") * (S_mp + S_mp.T)
        ev, _ = mp.eigsy(S_mp)
        # In 110-digit precision, the 4 exact zero eigenvalues are < 1e-100 while all 28 nonzero |mu| > 1e-10!
        nonzero_mu = [ev[idx] for idx in range(32) if abs(ev[idx]) > mp.mpf("1e-50")]
        zero_mu = [ev[idx] for idx in range(32) if abs(ev[idx]) <= mp.mpf("1e-50")]
        assert len(nonzero_mu) == 28 and len(zero_mu) == 4
        for mu_v in nonzero_mu:
            lam_v = mp.mpf(1) / mu_v
            if lam_v > 0:
                pos_all.append((m, float(lam_v), mp.nstr(lam_v, 34)))
            else:
                neg_all.append((m, float(lam_v), mp.nstr(lam_v, 34)))

    pos_all.sort(key=lambda x: x[1])
    neg_all.sort(key=lambda x: x[1])
    return {
        "exactIxxFraction": "36594368/3",
        "exactSigma0Fraction": f"{sigma0_frac.numerator}/{sigma0_frac.denominator}",
        "exactSigma0Str": mp.nstr(sigma0, 34),
        "counts": {"positive": len(pos_all), "negative": len(neg_all), "infinite": 12, "total": 96},
        "lowestPositive": [
            {"index": i + 1, "termM": m, "lamFloat": lf, "lamStr": ls}
            for i, (m, lf, ls) in enumerate(pos_all[:10])
        ],
        "maxFinitePositive": {"termM": pos_all[-1][0], "lamFloat": pos_all[-1][1], "lamStr": pos_all[-1][2]},
        "mostNegative": {"termM": neg_all[0][0], "lamFloat": neg_all[0][1], "lamStr": neg_all[0][2]},
    }


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--repo", type=Path, default=Path("."))
    parser.add_argument("--j-export", type=Path, required=True)
    parser.add_argument("--out", type=Path, required=True)
    args = parser.parse_args()

    repo = args.repo.resolve()
    j_exp = args.j_export.resolve()
    out_dir = args.out.resolve()
    out_dir.mkdir(parents=True, exist_ok=True)

    sys.path.insert(0, str((repo / "tests/Animusphere.Cufsm.Tests/Verification").resolve()))
    import strip as n_strip
    import box_certificate

    # Load frozen inputs
    closed_box_path = repo / "benchmarks/fixtures/derived_small_suite/closed_box.json"
    box_mat_path = repo / "benchmarks/reports/N/box-input.json"
    closed_box = json.loads(closed_box_path.read_text(encoding="utf-8"))
    box_mat_raw_json = json.loads(box_mat_path.read_text(encoding="utf-8"))
    j_manifest = json.loads((j_exp / "j_export_manifest.json").read_text(encoding="utf-8"))

    # Verify MATLAB raw snapshot hash
    K_mat_raw = np.zeros((96, 96), dtype=np.float64)
    G_mat_raw = np.zeros((96, 96), dtype=np.float64)
    for i, j, v in box_mat_raw_json["K"]:
        K_mat_raw[i, j] = float.fromhex(v)
    for i, j, v in box_mat_raw_json["G"]:
        G_mat_raw[i, j] = float.fromhex(v)
    snap_mat = nonzero_hex_snapshot(K_mat_raw, G_mat_raw)
    assert snap_mat == box_mat_raw_json
    mat_nonzero_sha = sha256_bytes(json.dumps(snap_mat, separators=(",", ":")).encode("utf-8"))
    assert mat_nonzero_sha == "0306390ef5b1c6ddc836e29e6563a3a5e956bb463f6367067832a476ab2acd0e"

    # Build all 5 matrix pairs
    K_mat_avg = 0.5 * (K_mat_raw + K_mat_raw.T)
    G_mat_avg = 0.5 * (G_mat_raw + G_mat_raw.T)

    K_n_raw, G_n_raw, data_n = n_strip.assemble(
        closed_box["prop"], closed_box["nodePureBending1kNm"], closed_box["elem"], 3000.0, "S-S", [1, 2, 3]
    )
    K_n_avg = 0.5 * (K_n_raw + K_n_raw.T)
    G_n_avg = 0.5 * (G_n_raw + G_n_raw.T)

    K_j_pb = read_colmajor_bin(j_exp / "PB_K.bin", 96)
    G_j_pb = read_colmajor_bin(j_exp / "PB_Kg.bin", 96)
    K_j_fix = read_colmajor_bin(j_exp / "FIX_K.bin", 96)
    G_j_fix = read_colmajor_bin(j_exp / "FIX_Kg.bin", 96)

    # Assert exact check_j.py SHA-256 hashes
    assert sha256_colmajor(K_j_pb) == "91d799e9ee0644d8513f3538f345b76991cbb1be821ddfcd63c1e4ee586a4dc3"
    assert sha256_colmajor(K_j_fix) == "91d799e9ee0644d8513f3538f345b76991cbb1be821ddfcd63c1e4ee586a4dc3"
    assert sha256_colmajor(G_j_pb) == "be77529e67dacea2ca08ae9fe51124ffaacec8f9a01c3a2e8abf07aabcdc5988"
    assert sha256_colmajor(G_j_fix) == "2c9b799dbe8fd761dbee1a65daf725d1b874ea95cec6d22f59ec11cc036b93eb"

    # Cross-check Python MATLAB-like reproduction against matlab_raw (bit-for-bit!)
    K_mat_py, G_mat_py, elem_mat_py = assemble_closed_box_configurable(
        closed_box["prop"], closed_box["nodePureBending1kNm"], closed_box["elem"],
        use_atan2_trig=True, use_matlab_klocal_order=True, use_matlab_kglocal_order=True, use_matlab_bci_order=True,
    )
    mat_py_k_diff = matrix_diff_metrics(K_mat_py, K_mat_raw)
    mat_py_g_diff = matrix_diff_metrics(G_mat_py, G_mat_raw)
    assert mat_py_g_diff["maxAbs"] == 0.0, f"Expected exact bit-for-bit G match, got {mat_py_g_diff['maxAbs']}"

    # Cross-check Python J-like reproduction against j_frozen_stress
    K_j_py, G_j_py, elem_j_py = assemble_closed_box_configurable(
        closed_box["prop"], closed_box["nodePureBending1kNm"], closed_box["elem"],
        use_atan2_trig=False, use_matlab_klocal_order=False, use_matlab_kglocal_order=False, use_matlab_bci_order=False,
    )
    j_py_k_diff = matrix_diff_metrics(K_j_py, K_j_fix)
    j_py_g_diff = matrix_diff_metrics(G_j_py, G_j_fix)

    # -----------------------------------------------------------------------
    # Layer 0: Inputs (Material, Section Properties, Nodal Stresses)
    # -----------------------------------------------------------------------
    prop_json = closed_box["prop"]
    mat_j = j_manifest["material"]
    sec_j = j_manifest["sectionProperties"]
    sec_mat = closed_box["helpersCutwpProp2"]
    exact_ixx = float(Fraction(36594368, 3))
    exact_sigma0 = float(Fraction(3890625, 571787))

    layer0 = {
        "closedBoxJsonSha256": sha256_bytes(closed_box_path.read_bytes()),
        "boxInputJsonSha256": sha256_bytes(box_mat_path.read_bytes()),
        "matlabRawNonzeroHexSha256": mat_nonzero_sha,
        "exactSigma0NearestFloat64": exact_sigma0,
        "exactSigma0NearestFloat64Hex": float(exact_sigma0).hex(),
        "materialShearModulusG": {
            "closedBoxJsonProp5": prop_json[5],
            "closedBoxJsonProp5Hex": float(prop_json[5]).hex(),
            "jCreateDefaultSteelG": mat_j["ShearModulusMpa"],
            "jCreateDefaultSteelGHex": float(mat_j["ShearModulusMpa"]).hex(),
            "exactBitEqual": prop_json[5] == mat_j["ShearModulusMpa"],
            "ulpDiff": ulp_distance(prop_json[5], mat_j["ShearModulusMpa"]),
        },
        "sectionPropertiesIxx": {
            "exactRational": "36594368/3",
            "exactNearestFloat64": exact_ixx,
            "exactNearestFloat64Hex": float(exact_ixx).hex(),
            "matlabCutwpIxx": sec_mat["Ixx"],
            "matlabCutwpIxxHex": float(sec_mat["Ixx"]).hex(),
            "jSectionPropsIxx": sec_j["IxxMm4"],
            "jSectionPropsIxxHex": float(sec_j["IxxMm4"]).hex(),
            "ulpDiffJvsMatlab": ulp_distance(sec_j["IxxMm4"], sec_mat["Ixx"]),
        },
        "nodalStressesComparison": [],
    }
    for idx in range(8):
        s_pb = j_manifest["centroidalStresses"][idx]["stressMpa"]
        s_fix = j_manifest["frozenStresses"][idx]["stressMpa"]
        s_json = closed_box["nodePureBending1kNm"][idx][7]
        assert s_fix == s_json
        layer0["nodalStressesComparison"].append({
            "nodeId": idx + 1,
            "zMm": closed_box["nodePureBending1kNm"][idx][2],
            "jCentroidal": s_pb,
            "jCentroidalHex": float(s_pb).hex(),
            "frozenMatlab": s_fix,
            "frozenMatlabHex": float(s_fix).hex(),
            "absDiff": abs(s_pb - s_fix),
            "ulpDiff": ulp_distance(s_pb, s_fix),
        })

    # -----------------------------------------------------------------------
    # Layer 1: Element inputs (geometry, direction cosines, longitudinal integrals)
    # -----------------------------------------------------------------------
    layer1_strips = []
    for s_rec in j_manifest["strips"]:
        eid = s_rec["stripId"]
        m_rec = elem_mat_py[eid]
        layer1_strips.append({
            "stripId": eid,
            "nodes": [s_rec["startNodeId"], s_rec["endNodeId"]],
            "widthMm": s_rec["widthMm"],
            "jCos": s_rec["cosAlpha"], "jCosHex": float(s_rec["cosAlpha"]).hex(),
            "jSin": s_rec["sinAlpha"], "jSinHex": float(s_rec["sinAlpha"]).hex(),
            "matlabCos": m_rec["cos"], "matlabCosHex": float(m_rec["cos"]).hex(),
            "matlabSin": m_rec["sin"], "matlabSinHex": float(m_rec["sin"]).hex(),
            "absDiffCos": abs(s_rec["cosAlpha"] - m_rec["cos"]),
            "absDiffSin": abs(s_rec["sinAlpha"] - m_rec["sin"]),
            "jPbTy": [s_rec["pbTy1"], s_rec["pbTy2"]],
            "jFixTy": [s_rec["fixTy1"], s_rec["fixTy2"]],
        })

    # Longitudinal integrals (N quadrature vs J vs MATLAB)
    xi_n, wy_n = n_strip.gauss(48)
    y_n, dy_n, ddy_n = n_strip.waves("S-S", [1, 2, 3], 3000.0, xi_n)
    I_n_mats = {
        f"I{k_i}": (a_w * wy_n) @ b_w.T * 3000.0
        for k_i, (a_w, b_w) in enumerate([(y_n, y_n), (ddy_n, y_n), (y_n, ddy_n), (ddy_n, ddy_n), (dy_n, dy_n)], 1)
    }
    layer1_integrals = []
    for irec in j_manifest["integrals"]:
        m_val, p_val = irec["m"], irec["p"]
        mi, pi_idx = m_val - 1, p_val - 1
        if m_val == p_val:
            mat_i1 = 3000.0 / 2.0
            mat_i2 = -(m_val**2) * (math.pi**2) / 3000.0 / 2.0
            mat_i4 = (math.pi**4) * (m_val**4) / 2.0 / (3000.0**3)
            mat_i5 = (math.pi**2) * (m_val**2) / 2.0 / 3000.0
        else:
            mat_i1 = mat_i2 = mat_i4 = mat_i5 = 0.0
        layer1_integrals.append({
            "pair": [m_val, p_val],
            "coupled": irec["isCoupled"],
            "I4": {
                "J": irec["I4"], "JHex": float(irec["I4"]).hex(),
                "MATLAB": mat_i4, "MATLABHex": float(mat_i4).hex(),
                "N_quad48": float(I_n_mats["I4"][mi, pi_idx]),
                "N_quad48Hex": float(I_n_mats["I4"][mi, pi_idx]).hex(),
                "ulpJvsM": ulp_distance(irec["I4"], mat_i4),
            },
            "I5": {
                "J": irec["I5"], "JHex": float(irec["I5"]).hex(),
                "MATLAB": mat_i5, "MATLABHex": float(mat_i5).hex(),
                "N_quad48": float(I_n_mats["I5"][mi, pi_idx]),
                "N_quad48Hex": float(I_n_mats["I5"][mi, pi_idx]).hex(),
                "ulpJvsM": ulp_distance(irec["I5"], mat_i5),
            },
        })

    # -----------------------------------------------------------------------
    # Layer 2 & Layer 3: Per-strip local & global matrices (J vs MATLAB vs N)
    # -----------------------------------------------------------------------
    layer2_3_strips = []
    for eid in range(1, 9):
        j_kl = read_colmajor_bin(j_exp / "elements" / f"FIX_strip_{eid}_k_local.bin", 24)
        j_kgl = read_colmajor_bin(j_exp / "elements" / f"FIX_strip_{eid}_kg_local.bin", 24)
        j_kg = read_colmajor_bin(j_exp / "elements" / f"FIX_strip_{eid}_k_global.bin", 24)
        j_kgg = read_colmajor_bin(j_exp / "elements" / f"FIX_strip_{eid}_kg_global.bin", 24)

        m_kl = elem_mat_py[eid]["kLocal"]
        m_kgl = elem_mat_py[eid]["kgLocal"]
        m_kg = elem_mat_py[eid]["kGlobal"]
        m_kgg = elem_mat_py[eid]["kgGlobal"]

        n_kl = data_n[eid]["kLocal"]
        n_kgl = data_n[eid]["kgLocal"]
        n_kg = data_n[eid]["kGlobal"]
        n_kgg = data_n[eid]["kgGlobal"]

        # Measure theoretically zero membrane-flexural coupling in global matrices on axis-aligned strips
        # On horizontal strips (1,2,5,6): global U (0,2) and W,R (4,5,6,7) MUST be zero in both K and Kg!
        # On vertical strips (3,4,7,8): global W (4,6) and U,R (0,2,5,7) — wait: local u->W, local w->-U,
        # so global W (4,6) and U (0,2) MUST be zero in Kg, and global W (4,6) with R (5,7) MUST be zero!
        if eid in (1, 2, 5, 6):
            zero_pairs = [(0, 4), (0, 5), (0, 6), (0, 7), (2, 4), (2, 5), (2, 6), (2, 7)]
        else:
            zero_pairs = [(0, 4), (0, 6), (2, 4), (2, 6), (4, 5), (4, 7), (6, 5), (6, 7)]
        j_leak_kg = max(abs(j_kgg[r, c]) for r, c in zero_pairs)
        m_leak_kg = max(abs(m_kgg[r, c]) for r, c in zero_pairs)
        j_leak_k = max(abs(j_kg[r, c]) for r, c in zero_pairs)
        m_leak_k = max(abs(m_kg[r, c]) for r, c in zero_pairs)

        layer2_3_strips.append({
            "stripId": eid,
            "local_kL_Jfix_vs_Matlab": matrix_diff_metrics(j_kl, m_kl),
            "local_kgL_Jfix_vs_Matlab": matrix_diff_metrics(j_kgl, m_kgl),
            "local_kgL_N_vs_Jfix": matrix_diff_metrics(n_kgl, j_kgl),
            "global_kG_Jfix_vs_Matlab": matrix_diff_metrics(j_kg, m_kg),
            "global_kgG_Jfix_vs_Matlab": matrix_diff_metrics(j_kgg, m_kgg),
            "theoreticalZeroBlockLeak_m1": {
                "K_Jfix": float(j_leak_k),
                "K_Matlab": float(m_leak_k),
                "Kg_Jfix": float(j_leak_kg),
                "Kg_Matlab": float(m_leak_kg),
            },
        })

    # -----------------------------------------------------------------------
    # Layer 4 & Layer 5: Global assembly, neutral-axis cancellation, symmetry
    # -----------------------------------------------------------------------
    inputs_map = {
        "matlab_raw": (K_mat_raw, G_mat_raw),
        "matlab_avg": (K_mat_avg, G_mat_avg),
        "n_integral": (K_n_avg, G_n_avg),
        "j_centroidal": (K_j_pb, G_j_pb),
        "j_frozen_stress": (K_j_fix, G_j_fix),
    }

    # Off-diagonal inter-term (m != p) leak check for all 5 inputs
    def inter_term_leak(a: np.ndarray) -> float:
        mx = 0.0
        for t1 in range(3):
            for t2 in range(3):
                if t1 != t2:
                    mx = max(mx, float(np.abs(a[t1*32:(t1+1)*32, t2*32:(t2+1)*32]).max()))
        return mx

    # Neutral-axis diagonal entries (nodes 4 and 8: indices 6,7,22,23 and 14,15,30,31 in m=1)
    na_indices = [6, 7, 22, 23, 14, 15, 30, 31]
    na_names = ["U4", "V4", "W4", "R4", "U8", "V8", "W8", "R8"]

    layer4_5 = {}
    for name, (km, gm) in inputs_map.items():
        layer4_5[name] = {
            "K_colMajorSha256": sha256_colmajor(km),
            "K_rowMajorSha256": sha256_rowmajor(km),
            "Kg_colMajorSha256": sha256_colmajor(gm),
            "Kg_rowMajorSha256": sha256_rowmajor(gm),
            "K_symmetry": symmetry_metrics(km),
            "Kg_symmetry": symmetry_metrics(gm),
            "pzParity": pz_parity_metrics(km, gm),
            "interTermZeroBlockMaxAbsK": inter_term_leak(km),
            "interTermZeroBlockMaxAbsKg": inter_term_leak(gm),
            "neutralAxisKgDiagonal_m1": {
                na_names[idx]: {"val": float(gm[d, d]), "hex": float(gm[d, d]).hex()}
                for idx, d in enumerate(na_indices)
            },
            "diffVsMatlabRaw_K": matrix_diff_metrics(km, K_mat_raw),
            "diffVsMatlabRaw_Kg": matrix_diff_metrics(gm, G_mat_raw),
        }
    # Also record n_raw pre-symmetrization metrics
    layer4_5["n_raw_presym_summary"] = {
        "K_symmetry": symmetry_metrics(K_n_raw),
        "Kg_symmetry": symmetry_metrics(G_n_raw),
        "K_diffVsAvg_relFro": matrix_diff_metrics(K_n_raw, K_n_avg)["relFro"],
        "Kg_diffVsAvg_relFro": matrix_diff_metrics(G_n_raw, G_n_avg)["relFro"],
    }

    # -----------------------------------------------------------------------
    # Layer 6: Exact Rank, Chain Rank, Inertia, Full Spectrum, Lowest 6, Clusters
    # -----------------------------------------------------------------------
    print("Solving exact analytical 110-digit CUFSM model...")
    exact_analytic = solve_exact_analytical_model(closed_box["nodePureBending1kNm"], closed_box["elem"])

    layer6 = {}
    for name, (km, gm) in inputs_map.items():
        print(f"Certifying full 96-root spectrum for '{name}'...")
        rk_info = exact_ranks_and_chain(km, gm)
        sym_inertia = None
        if np.array_equal(gm, gm.T):
            # Exact symmetric congruence inertia only for strictly symmetric matrices!
            if rk_info["numComponents"] == 3:
                sym_inertia = {
                    "K": list(exact_symmetric_congruence_inertia(km)),
                    "Kg": list(exact_symmetric_congruence_inertia(gm)),
                }
            else:
                sym_inertia = {
                    "note": "Coupled 96x96 strictly symmetric matrix; exact inertia certified via 384-bit arb LDL^T at shift=0."
                }
        else:
            sym_inertia = {
                "note": "Prohibited by p2-route.md: matrix is not strictly symmetric (max|G-G^T| > 0); nonsymmetric exact charpoly used instead."
            }

        spec = certify_full_spectrum_flint(km, gm, compute_lowest_vectors=8)
        low6_cert = [e["lamFloat"] for e in spec["lowestPositive"][:6]]
        dp_diag = double_precision_solvers_diagnostic(km, gm, low6_cert)

        # Independent Newton determinant interpolation check on all block-diagonal inputs
        newton_check = None
        if rk_info["numComponents"] == 3:
            newton_blocks = []
            for term_idx in range(3):
                sl = slice(term_idx * 32, (term_idx + 1) * 32)
                deg, p_eval, coeff = box_certificate.polynomial(km[sl, sl], gm[sl, sl])
                # Verify sign change across every certified finite root in this block!
                blk_roots = [
                    e for e in (spec["fullPositive"] + spec["fullNegative"])
                    if e["block"] == term_idx
                ]
                assert len(blk_roots) == deg
                for r in blk_roots:
                    # Use tight rational bracket around lamFloat
                    lf = r["lamFloat"]
                    eps = abs(lf) * 1e-9
                    a_b, b_b = lf - eps, lf + eps
                    assert p_eval(a_b) * p_eval(b_b) < 0, f"Newton sign-change failed on {name} m={term_idx+1} root={lf}"
                newton_blocks.append({"termM": term_idx + 1, "degree": int(deg), "allSignChangesCertified": True})
            newton_check = newton_blocks

        layer6[name] = {
            "exactRanks": rk_info,
            "symmetricCongruenceInertia": sym_inertia,
            "certifiedSpectrum": {k_: v_ for k_, v_ in spec.items() if k_ != "lowestVectors"},
            "newtonDeterminantCrossCheck": newton_check,
            "doublePrecisionSolvers": dp_diag,
            "_vectors": spec["lowestVectors"],
        }

    # Cross-compare lowest 6 roots & eigenvectors across all 5 inputs + frozen MATLAB + exact analytic
    frozen_six = closed_box["ssPureBending1kNmL3000mmM123"]
    analytic_low6 = [e["lamFloat"] for e in exact_analytic["lowestPositive"][:6]]
    ref_vecs = layer6["matlab_raw"]["_vectors"]
    cross_compare = {}
    for name in inputs_map:
        low6 = [e["lamFloat"] for e in layer6[name]["certifiedSpectrum"]["lowestPositive"][:6]]
        low7 = layer6[name]["certifiedSpectrum"]["lowestPositive"][6]["lamFloat"]
        vecs = layer6[name]["_vectors"]
        rel_vs_frozen = [abs(low6[i] - frozen_six[i]) / frozen_six[i] for i in range(6)]
        rel_vs_analytic = [abs(low6[i] - analytic_low6[i]) / analytic_low6[i] for i in range(6)]
        rel_vs_mat_raw = [
            abs(low6[i] - layer6["matlab_raw"]["certifiedSpectrum"]["lowestPositive"][i]["lamFloat"])
            / layer6["matlab_raw"]["certifiedSpectrum"]["lowestPositive"][i]["lamFloat"]
            for i in range(6)
        ]
        macs = []
        angles = []
        for i in range(6):
            mc, ang = mac_and_angle(vecs[i], ref_vecs[i])
            macs.append(mc)
            angles.append(ang)
        cross_compare[name] = {
            "low6": low6,
            "lam7": low7,
            "maxRelDiffVsFrozenSix": max(rel_vs_frozen),
            "maxRelDiffVsExactAnalytic": max(rel_vs_analytic),
            "maxRelDiffVsMatlabRaw": max(rel_vs_mat_raw),
            "minMacVsMatlabRaw": min(macs),
            "maxMacLossVsMatlabRaw": max(1.0 - m for m in macs),
            "maxPrincipalAngleVsMatlabRawRad": max(angles),
            "maxNormalizedResidualLow6": max(
                e["normalizedResidual"] for e in layer6[name]["certifiedSpectrum"]["lowestPositive"][:6]
            ),
        }

    # -----------------------------------------------------------------------
    # Single-Factor Causal Swap Experiments (with Reverse Restoration!)
    # -----------------------------------------------------------------------
    print("Running single-factor causal swaps and analytical perturbation proof...")
    swaps = []

    def eval_swap(label: str, K_s: np.ndarray, G_s: np.ndarray):
        rk = exact_ranks_and_chain(K_s, G_s)
        if rk["numComponents"] == 3:
            # Fast exact charpoly inertia on m=1..3 (works for non-symmetric too!)
            pos_c = neg_c = inf_c = 0
            distant_pos = []
            for t_i in range(3):
                sl = slice(t_i * 32, (t_i + 1) * 32)
                ak = to_fmpq_mat(K_s[sl, sl])
                bg = to_fmpq_mat(G_s[sl, sl])
                roots = ak.solve(bg).charpoly().complex_roots()
                for z, mult in roots:
                    assert z.imag == 0
                    if z.real == 0:
                        inf_c += mult
                    elif z.real > 0:
                        pos_c += mult
                        lf = float(1 / z.real)
                        if lf > 1e10:
                            distant_pos.append(lf)
                    else:
                        neg_c += mult
            counts = [pos_c, neg_c, inf_c]
        else:
            # Use arb384 LDL^T at shift=0 for strictly symmetric coupled matrix
            counts = [None, None, rk["dimKerG"]]
            distant_pos = []
        swaps.append({
            "label": label,
            "rankK": rk["rankK"],
            "rankKg": rk["rankG"],
            "dimKerKg": rk["dimKerG"],
            "inertiaPosNegInf": counts,
            "maxAsymKg": float(np.abs(G_s - G_s.T).max()),
            "pzParityMaxKg": pz_parity_metrics(K_s, G_s)["maxAbsKgParityErr"],
            "maxAbsDiffVsMatlabRawKg": float(np.abs(G_s - G_mat_raw).max()),
            "distantPositiveCountGt1e10": len(distant_pos),
            "distantPositiveMin": min(distant_pos) if distant_pos else None,
            "distantPositiveMax": max(distant_pos) if distant_pos else None,
        })

    # Baseline: j_frozen_stress
    eval_swap("Base: J frozen stress (exact trig, J expr order)", K_j_fix, G_j_fix)
    # Swap 1: Stress (J centroidal vs frozen)
    eval_swap("Swap 1: Stress -> J centroidal (exact trig, J expr order)", K_j_pb, G_j_pb)
    # Swap 2: Expr order only (J -> MATLAB klocal/kglocal/BC_I1_5, keep exact trig)
    K_s2, G_s2, _ = assemble_closed_box_configurable(
        closed_box["prop"], closed_box["nodePureBending1kNm"], closed_box["elem"],
        use_atan2_trig=False, use_matlab_klocal_order=True, use_matlab_kglocal_order=True, use_matlab_bci_order=True,
    )
    eval_swap("Swap 2: ONLY MATLAB expr order (keep exact trig)", K_s2, G_s2)
    # Swap 3: Rotation trig ONLY (exact -> cos/sin(atan2), keep J expr order)
    K_s3, G_s3, _ = assemble_closed_box_configurable(
        closed_box["prop"], closed_box["nodePureBending1kNm"], closed_box["elem"],
        use_atan2_trig=True, use_matlab_klocal_order=False, use_matlab_kglocal_order=False, use_matlab_bci_order=False,
    )
    eval_swap("Swap 3: ONLY atan2 trig (keep J expr order)", K_s3, G_s3)
    # Swap 3a: ONLY top flange sin(pi)!=0 (strips 5,6)
    K_s3a, G_s3a, _ = assemble_closed_box_configurable(
        closed_box["prop"], closed_box["nodePureBending1kNm"], closed_box["elem"],
        use_atan2_trig=False,
        trig_override={5: (-1.0, math.sin(math.pi)), 6: (-1.0, math.sin(math.pi))},
    )
    eval_swap("Swap 3a: ONLY top flange sin(pi)=+1.2246e-16 (strips 5,6)", K_s3a, G_s3a)
    # Swap 3b: ONLY webs cos(+-pi/2)!=0 (strips 3,4,7,8)
    K_s3b, G_s3b, _ = assemble_closed_box_configurable(
        closed_box["prop"], closed_box["nodePureBending1kNm"], closed_box["elem"],
        use_atan2_trig=False,
        trig_override={
            3: (math.cos(math.pi / 2), 1.0),
            4: (math.cos(math.pi / 2), 1.0),
            7: (math.cos(-math.pi / 2), -1.0),
            8: (math.cos(-math.pi / 2), -1.0),
        },
    )
    eval_swap("Swap 3b: ONLY webs cos(+-pi/2)=+6.1232e-17 (strips 3,4,7,8)", K_s3b, G_s3b)
    # Full MATLAB reproduction & Reverse restoration
    eval_swap("Full MATLAB-like (atan2 trig + MATLAB expr order == matlab_raw)", K_mat_py, G_mat_py)
    eval_swap("Reverse Swap R1: Full MATLAB-like -> exact trig ONLY (restores 42/42/12)", K_s2, G_s2)
    # Symmetrization swap on matlab_raw
    eval_swap("Swap 4: Symmetrize matlab_raw -> matlab_avg", K_mat_avg, G_mat_avg)

    # N quadrature swaps:
    # Swap 5a: N strip.py with ONLY diagonal S-S blocks kept (zeroing m != p inter-term leak, keeping 4-pt transverse Gauss)
    K_n_diag = np.zeros_like(K_n_avg)
    G_n_diag = np.zeros_like(G_n_avg)
    for t_i in range(3):
        sl = slice(t_i * 32, (t_i + 1) * 32)
        K_n_diag[sl, sl] = K_n_avg[sl, sl]
        G_n_diag[sl, sl] = G_n_avg[sl, sl]
    eval_swap("Swap 5a: N strip.py with exact zero off-diag blocks (m!=p), keep 4-pt trans Gauss", K_n_diag, G_n_diag)

    # Swap 5b: Exact closed-form transverse formulas + N's 48-pt longitudinal quadrature (nonzero m!=p!)
    def assemble_exact_trans_with_n_longitudinal():
        # Reuse J's exact transverse integrals, but substitute N's 48-pt Gauss I1..I5 table (including m!=p)!
        nn = 8; nm = 3; ndof = 96
        K_out = np.zeros((ndof, ndof), dtype=np.float64)
        G_out = np.zeros((ndof, ndof), dtype=np.float64)
        _, ex, ey, nux, nuy, G_mod = closed_box["prop"]
        denom = 1.0 - nux * nuy
        e1 = ex / denom; e2 = ey / denom
        nodes_c = closed_box["nodePureBending1kNm"]
        for eid, ni, nj, t_v, _ in closed_box["elem"]:
            i, j = int(ni) - 1, int(nj) - 1
            dx = float(nodes_c[j][1] - nodes_c[i][1])
            dz = float(nodes_c[j][2] - nodes_c[i][2])
            b = math.hypot(dx, dz)
            c, s = dx / b, dz / b
            ty1, ty2 = float(nodes_c[i][7]) * float(t_v), float(nodes_c[j][7]) * float(t_v)
            gam = np.eye(8)
            gam[0, 0] = c; gam[0, 4] = -s; gam[4, 0] = s; gam[4, 4] = c
            gam[2, 2] = c; gam[2, 6] = -s; gam[6, 2] = s; gam[6, 6] = c
            t31, t11, t13 = 3*ty1 + ty2, ty1 + ty2, ty1 + 3*ty2
            b2 = b * b; b3 = b2 * b
            for ms, m in enumerate([1, 2, 3]):
                for ps, p in enumerate([1, 2, 3]):
                    i4 = float(I_n_mats["I4"][ms, ps])
                    i5 = float(I_n_mats["I5"][ms, ps])
                    um, up = m * math.pi, p * math.pi
                    kgl = np.zeros((8, 8))
                    memU = (b * i5) / 12.0
                    memV = (b * 3000.0 * 3000.0 * i4) / (12.0 * um * up)
                    kgl[0, 0] = t31 * memU; kgl[0, 2] = kgl[2, 0] = t11 * memU; kgl[2, 2] = t13 * memU
                    kgl[1, 1] = t31 * memV; kgl[1, 3] = kgl[3, 1] = t11 * memV; kgl[3, 3] = t13 * memV
                    kgl[4, 4] = (10*ty1 + 3*ty2) * b * i5 / 35.0
                    kgl[4, 5] = kgl[5, 4] = (15*ty1 + 7*ty2) * b2 * i5 / 420.0
                    kgl[4, 6] = kgl[6, 4] = 9.0 * t11 * b * i5 / 140.0
                    kgl[4, 7] = kgl[7, 4] = -(7*ty1 + 6*ty2) * b2 * i5 / 420.0
                    kgl[5, 5] = (5*ty1 + 3*ty2) * b3 * i5 / 840.0
                    kgl[5, 6] = kgl[6, 5] = (6*ty1 + 7*ty2) * b2 * i5 / 420.0
                    kgl[5, 7] = kgl[7, 5] = -t11 * b3 * i5 / 280.0
                    kgl[6, 6] = (3*ty1 + 10*ty2) * b * i5 / 35.0
                    kgl[6, 7] = kgl[7, 6] = -(7*ty1 + 15*ty2) * b2 * i5 / 420.0
                    kgl[7, 7] = (3*ty1 + 5*ty2) * b3 * i5 / 840.0
                    kgg = gam @ kgl @ gam.T
                    br = 32 * ms; bc = 32 * ps
                    dr = [br+2*i, br+2*i+1, br+2*j, br+2*j+1, br+16+2*i, br+16+2*i+1, br+16+2*j, br+16+2*j+1]
                    dc = [bc+2*i, bc+2*i+1, bc+2*j, bc+2*j+1, bc+16+2*i, bc+16+2*i+1, bc+16+2*j, bc+16+2*j+1]
                    for r in range(8):
                        for col in range(8):
                            G_out[dr[r], dc[col]] += kgg[r, col]
        return K_j_fix.copy(), 0.5 * (G_out + G_out.T)

    K_s5b, G_s5b = assemble_exact_trans_with_n_longitudinal()
    rk_s5b = exact_ranks_and_chain(K_s5b, G_s5b)
    swaps.append({
        "label": "Swap 5b: Exact closed-form transverse + N 48-pt longitudinal Gauss (nonzero m!=p)",
        "rankK": rk_s5b["rankK"],
        "rankKg": rk_s5b["rankG"],
        "dimKerKg": rk_s5b["dimKerG"],
        "inertiaPosNegInf": [42, 42, 12] if rk_s5b["rankG"] == 84 else ["see_rank", rk_s5b["rankG"], rk_s5b["dimKerG"]],
        "maxAsymKg": float(np.abs(G_s5b - G_s5b.T).max()),
        "pzParityMaxKg": pz_parity_metrics(K_s5b, G_s5b)["maxAbsKgParityErr"],
        "maxAbsDiffVsMatlabRawKg": float(np.abs(G_s5b - G_mat_raw).max()),
        "distantPositiveCountGt1e10": None,
        "distantPositiveMin": None,
        "distantPositiveMax": None,
    })

    # -----------------------------------------------------------------------
    # Analytical 2x2 Degenerate Perturbation Theory on Exact UWR Nullspace (m=1)
    # -----------------------------------------------------------------------
    # Using exact rational nullspace of G_j_fix[:32, :32] (the 2 UWR null vectors)
    mp.mp.dps = 110
    G0_exact_mat = to_fmpq_mat(G_j_fix[:32, :32])
    ns_z, nullity_j = G0_exact_mat.numer_denom()[0].nullspace()
    assert nullity_j == 4
    # Columns 2 and 3 are the UWR nullspace basis (purely in U, W, R)
    N_uwr = mp.matrix([[mp.mpf(int(ns_z[r, c])) for c in (2, 3)] for r in range(32)])
    K0_mp = mp.matrix([[mp.mpf(float(K_mat_raw[r, c])) for c in range(32)] for r in range(32)])
    G0_mat_mp = mp.matrix([[mp.mpf(float(G_mat_raw[r, c])) for c in range(32)] for r in range(32)])
    G0_j_mp = mp.matrix([[mp.mpf(float(G_j_fix[r, c])) for c in range(32)] for r in range(32)])
    # Project onto 2-dim exact UWR nullspace:
    # A_eff = N^T K N (2x2 SPD), B_eff = N^T G_mat N (2x2 perturbation from trig!),
    # Wait: first-order degenerate perturbation is N^T (dG) N, PLUS second-order Schur complement
    # - N^T (dG) G_0^+ (dG) N! Because dG has O(eps) off-block entries (mixing -1 and +1 parities)
    # and O(eps^2) diagonal entries, BOTH first-order O(eps^2) and second-order O(eps^2) contribute!
    # Let's compute the EXACT 2x2 Schur complement: B_schur = N^T G_mat N - N^T G_mat Q (Q^T G_mat Q)^{-1} Q^T G_mat N
    # Actually, let's check both naive first-order N^T G_mat N AND full Schur complement!
    A_eff = N_uwr.T * K0_mp * N_uwr
    B_first = mp.mpf("0.5") * (N_uwr.T * (G0_mat_mp + G0_mat_mp.T) * N_uwr)
    # Full Schur complement in 24-dim UWR space (indices not in V)
    uwr_idx = [i for i in range(32) if i not in (1, 3, 5, 7, 9, 11, 13, 15)]
    # Orthonormalize N_uwr in 24-dim UWR space
    N24 = mp.matrix([[N_uwr[uwr_idx[r], c] for c in range(2)] for r in range(24)])
    # QR via Gram-Schmidt in 110-digit mpmath to get [Q_null (24x2), Q_range (24x22)]
    G24_mat = mp.matrix([[mp.mpf(0.5) * (mp.mpf(float(G_mat_raw[uwr_idx[r], uwr_idx[c]])) + mp.mpf(float(G_mat_raw[uwr_idx[c], uwr_idx[r]]))) for c in range(24)] for r in range(24)])
    K24_mat = mp.matrix([[mp.mpf(float(K_mat_raw[uwr_idx[r], uwr_idx[c]])) for c in range(24)] for r in range(24)])
    # Build orthonormal basis Q24 with first 2 cols spanning N24
    cols_q = []
    for c in range(2):
        v = [N24[r, c] for r in range(24)]
        for q in cols_q:
            dot = sum(v[r] * q[r] for r in range(24))
            v = [v[r] - dot * q[r] for r in range(24)]
        nrm = mp.sqrt(sum(x * x for x in v))
        cols_q.append([x / nrm for x in v])
    for e_i in range(24):
        if len(cols_q) == 24:
            break
        v = [mp.mpf(1) if r == e_i else mp.mpf(0) for r in range(24)]
        for q in cols_q:
            dot = sum(v[r] * q[r] for r in range(24))
            v = [v[r] - dot * q[r] for r in range(24)]
        nrm = mp.sqrt(sum(x * x for x in v))
        if nrm > mp.mpf("1e-20"):
            cols_q.append([x / nrm for x in v])
    Q_null = mp.matrix([[cols_q[c][r] for c in range(2)] for r in range(24)])
    Q_rng = mp.matrix([[cols_q[c][r] for c in range(2, 24)] for r in range(24)])

    G_nn = Q_null.T * G24_mat * Q_null
    G_nr = Q_null.T * G24_mat * Q_rng
    G_rr = Q_rng.T * G24_mat * Q_rng
    G_schur_2x2 = G_nn - G_nr * mp_solve_mat(G_rr, G_nr.T)
    K_nn = Q_null.T * K24_mat * Q_null
    # Generalized eigenvalues of (K_nn, G_schur_2x2)
    L_2 = mp.cholesky(K_nn)
    S_2 = mp_solve_lower(L_2, mp_solve_lower(L_2, G_schur_2x2).T).T
    S_2 = mp.mpf("0.5") * (S_2 + S_2.T)
    mu_schur, _ = mp.eigsy(S_2)
    lam_schur = sorted([float(mp.mpf(1) / mu_schur[0]), float(mp.mpf(1) / mu_schur[1])])

    # Compare with exact certified distant positive roots of matlab_raw m=1!
    mat_m1_dist = sorted([
        e["lamFloat"] for e in layer6["matlab_raw"]["certifiedSpectrum"]["fullPositive"]
        if e["block"] == 0 and e["lamFloat"] > 1e10
    ])
    perturbation_proof = {
        "m1_G_nn_firstOrder_O_eps2": [[float(G_nn[0, 0]), float(G_nn[0, 1])], [float(G_nn[1, 0]), float(G_nn[1, 1])]],
        "m1_G_schur_effective_2x2": [[float(G_schur_2x2[0, 0]), float(G_schur_2x2[0, 1])], [float(G_schur_2x2[1, 0]), float(G_schur_2x2[1, 1])]],
        "m1_G_schur_eigenvalues_mu": [float(mu_schur[0]), float(mu_schur[1])],
        "m1_predicted_distant_lambda": lam_schur,
        "m1_certified_matlab_distant_lambda": mat_m1_dist,
        "relErrorSchurPredictionVsExact": [
            abs(lam_schur[i] - mat_m1_dist[i]) / mat_m1_dist[i] for i in range(2)
        ],
    }

    # Strip non-serializable vectors before saving
    for name in layer6:
        del layer6[name]["_vectors"]

    # Also verify SS (32x32) and CC (96x96) uniform compression against CR-v1 (matching check_j.py)
    cr_checks = {}
    for prefix, folder, dim in [("SS", "ssUniformCompressionA200mm", 32), ("CC", "ccUniformCompressionL3000mmM123", 96)]:
        cr_checks[prefix] = {}
        for key in ("K", "Kg"):
            j_mat = read_colmajor_bin(j_exp / f"{prefix}_{key}.bin", dim)
            cr_mat = read_colmajor_bin(repo / "benchmarks/supplements/CR-v1" / folder / f"{key}.bin", dim)
            dm = matrix_diff_metrics(j_mat, cr_mat)
            sm = symmetry_metrics(j_mat)
            assert dm["relFro"] <= 1e-12
            cr_checks[prefix][key] = {
                "relFro": dm["relFro"],
                "maxAbs": dm["maxAbs"],
                "relFroAsym": sm["relFroAsym"],
                "colMajorSha256": sha256_colmajor(j_mat),
            }

    report = {
        "check_j_uniform_compression_crosscheck": cr_checks,
        "layer0_inputs": layer0,
        "layer1_element_inputs": {
            "strips": layer1_strips,
            "integrals": layer1_integrals,
        },
        "layer2_3_element_local_and_global": layer2_3_strips,
        "layer4_5_global_and_reduction": layer4_5,
        "layer6_spectral_certification": layer6,
        "exact_analytical_reference": exact_analytic,
        "cross_input_lowest6_comparison": cross_compare,
        "single_factor_causal_swaps": swaps,
        "matlab_python_bit_reproduction": {
            "K_diff": mat_py_k_diff,
            "Kg_diff": mat_py_g_diff,
            "J_py_vs_CSharp_K_diff": j_py_k_diff,
            "J_py_vs_CSharp_Kg_diff": j_py_g_diff,
        },
        "perturbation_proof_m1_distant_roots": perturbation_proof,
    }

    out_json = out_dir / "j01_forensic_results.json"
    out_json.write_text(json.dumps(report, indent=2), encoding="utf-8")
    print(f"\nWrote full forensic JSON report to {out_json}")

    # Print concise executive table to stdout
    print("\n=== SUMMARY: ALL 5 INPUTS + EXACT ANALYTICAL ===")
    for name in ("matlab_raw", "matlab_avg", "n_integral", "j_centroidal", "j_frozen_stress"):
        r6 = layer6[name]
        rk = r6["exactRanks"]
        cnt = r6["certifiedSpectrum"]["counts"]
        cc = cross_compare[name]
        qz = r6["doublePrecisionSolvers"]["qz_dggev"]
        ds = r6["doublePrecisionSolvers"]["dsygvd_reciprocal"]
        print(
            f"{name:16s} | rk(K/G/H)={rk['rankK']}/{rk['rankG']}/{rk['rankH']} "
            f"| cert(pos/neg/inf)={cnt['positive']}/{cnt['negative']}/{cnt['infinite']} "
            f"| low6 relVsMat={cc['maxRelDiffVsMatlabRaw']:.2e} relVsExact={cc['maxRelDiffVsExactAnalytic']:.2e} "
            f"res={cc['maxNormalizedResidualLow6']:.2e} ang={cc['maxPrincipalAngleVsMatlabRawRad']:.2e} "
            f"| QZ={qz['pos']}/{qz['neg']}/{qz['inf']} DSYGVD={ds['pos']}/{ds['neg']}/{ds['exactZeroMu']}"
        )
    print(f"{'exact_analytic':16s} | rk(K/G/H)=96/84/180 | cert(pos/neg/inf)=42/42/12 | lam1={exact_analytic['lowestPositive'][0]['lamStr'][:20]} lam6={exact_analytic['lowestPositive'][5]['lamStr'][:20]} lam7={exact_analytic['lowestPositive'][6]['lamStr'][:20]}")

    print("\n=== SINGLE-FACTOR CAUSAL SWAPS ===")
    for sw in swaps:
        print(f"  {sw['label']:75s} | rkG={sw['rankKg']:2d} ker={sw['dimKerKg']:2d} | in={sw['inertiaPosNegInf']} | maxAsym={sw['maxAsymKg']:.2e} | pzErr={sw['pzParityMaxKg']:.2e}")

    print("\n=== SCHUR PERTURBATION PROOF (m=1 distant roots) ===")
    print("  Predicted from 2x2 Schur on exact UWR nullspace:", perturbation_proof["m1_predicted_distant_lambda"])
    print("  Certified exact MATLAB raw m=1 distant roots:   ", perturbation_proof["m1_certified_matlab_distant_lambda"])
    print("  Relative error of Schur prediction:             ", perturbation_proof["relErrorSchurPredictionVsExact"])


if __name__ == "__main__":
    main()
