"""
Blind Exact Signed-Permutation Involution Decomposition for Animusphere CERT-R.

Given ANY real binary64 matrix pencil (K, G) (strictly symmetric, near-symmetric, or general
asymmetric), searches purely algebraically for bit-exact signed-permutation involutions:
    S^2 = I,  S^T = S,  S K S^T == K,  S G S^T == G  (exact bit equality).

A maximal pairwise-commuting independent set {S_1, ..., S_k} generates an abelian 2-group G
of order 2^k and decomposes R^m into exact orthogonal invariant subspaces via integer basis
matrices H_c with:
    H_all^T H_all = exact positive diagonal,
    S_b H_c = chi_c(b) H_c   (machine-verified exact integer equality),
which mathematically proves H_c^T K H_{c'} = 0 and H_c^T G H_{c'} = 0 for all c != c' with
ZERO rounding error and ZERO symmetrization of (K, G).

Strictly blind: zero file I/O, zero case names, strict node/time budget caps.
"""
from __future__ import annotations

import math
import time
from collections import defaultdict
from dataclasses import dataclass
from typing import Optional

import numpy as np


@dataclass(frozen=True)
class ExactInvolutionDecomp:
    """Machine-verified exact integer orthogonal block-diagonalization of a raw pencil block."""

    order: int
    num_generators: int
    subspace_bases: list[np.ndarray]  # Each H_c is int64 of shape (m, d_c)
    subspace_chars: list[int]         # Character bitmask chi_c in 0..(2^k - 1)
    diag_gram: np.ndarray             # Positive integer diagonal of H_all^T H_all
    search_nodes: int
    elapsed_ms: float


def _row_signature(K: np.ndarray, G: np.ndarray, i: int) -> tuple:
    return (
        float(K[i, i]),
        float(G[i, i]),
        tuple(sorted(abs(float(x)) for x in K[i] if x != 0.0)),
        tuple(sorted(abs(float(x)) for x in K[:, i] if x != 0.0)),
        tuple(sorted(abs(float(x)) for x in G[i] if x != 0.0)),
        tuple(sorted(abs(float(x)) for x in G[:, i] if x != 0.0)),
    )


def find_exact_involution_decomposition(
    K: np.ndarray,
    G: np.ndarray,
    max_generators: int = 4,
    max_found: int = 32,
    max_nodes: int = 50000,
    max_search_s: float = 0.5,
) -> Optional[ExactInvolutionDecomp]:
    """
    Blindly search for exact signed-permutation involutions commuting with raw (K, G),
    select a maximal commuting independent set, construct exact integer orthogonal subspace
    bases, and machine-verify the exact algebraic invariance theorem before returning.

    Returns None immediately if no non-trivial exact involution exists or budget expires.
    """
    t0 = time.perf_counter()
    deadline = t0 + max_search_s
    m = K.shape[0]
    if m < 2:
        return None

    sigs = [_row_signature(K, G, i) for i in range(m)]
    classes: dict[tuple, list[int]] = defaultdict(list)
    for i, sig in enumerate(sigs):
        classes[sig].append(i)

    # On a single connected component, p == id forces s == +-I (trivial).
    # Hence at least one signature equivalence class must have size >= 2!
    if all(len(v) <= 1 for v in classes.values()):
        return None

    nbrs = [
        [
            int(j)
            for j in np.flatnonzero((K[i] != 0.0) | (K[:, i] != 0.0) | (G[i] != 0.0) | (G[:, i] != 0.0))
            if j != i
        ]
        for i in range(m)
    ]

    found: list[np.ndarray] = []
    p = [-1] * m
    s = [0] * m
    nodes_visited = 0
    aborted = False

    def check_partial(i: int) -> bool:
        pi, si = p[i], s[i]
        for j in nbrs[i]:
            pj = p[j]
            if pj != -1:
                ss = si * s[j]
                if (
                    K[pi, pj] != ss * K[i, j]
                    or K[pj, pi] != ss * K[j, i]
                    or G[pi, pj] != ss * G[i, j]
                    or G[pj, pi] != ss * G[j, i]
                ):
                    return False
        for pj in nbrs[pi]:
            j = p[pj]
            if j != -1:
                ss = si * s[pj]
                if (
                    K[pi, pj] != ss * K[i, j]
                    or K[pj, pi] != ss * K[j, i]
                    or G[pi, pj] != ss * G[i, j]
                    or G[pj, pi] != ss * G[j, i]
                ):
                    return False
        return True

    def assign(i: int, pi: int, si: int) -> bool:
        if p[i] != -1:
            return p[i] == pi and s[i] == si
        if p[pi] != -1:
            return p[pi] == i and s[pi] == si
        if sigs[i] != sigs[pi]:
            return False
        p[i] = pi
        s[i] = si
        p[pi] = i
        s[pi] = si
        if not check_partial(i) or (pi != i and not check_partial(pi)):
            p[i] = -1
            s[i] = 0
            p[pi] = -1
            s[pi] = 0
            return False
        return True

    def backtrack() -> None:
        nonlocal nodes_visited, aborted
        if aborted or len(found) >= max_found:
            return
        nodes_visited += 1
        if nodes_visited > max_nodes or ((nodes_visited & 255) == 0 and time.perf_counter() > deadline):
            aborted = True
            return

        best_i = -1
        best_cands: Optional[list[tuple[int, int]]] = None
        for i in range(m):
            if p[i] != -1:
                continue
            assigned_nbrs = [j for j in nbrs[i] if p[j] != -1]
            cands: list[tuple[int, int]] = []
            for pi in classes[sigs[i]]:
                if p[pi] != -1:
                    continue
                for si in (1, -1):
                    ok = True
                    for j in assigned_nbrs:
                        pj = p[j]
                        ss = si * s[j]
                        if (
                            K[pi, pj] != ss * K[i, j]
                            or K[pj, pi] != ss * K[j, i]
                            or G[pi, pj] != ss * G[i, j]
                            or G[pj, pi] != ss * G[j, i]
                        ):
                            ok = False
                            break
                    if ok:
                        cands.append((pi, si))
            if not cands:
                return
            if best_cands is None or len(cands) < len(best_cands):
                best_i = i
                best_cands = cands
                if len(cands) == 1:
                    break

        if best_i == -1:
            # Skip trivial +I and -I
            if all(p[i] == i and s[i] == 1 for i in range(m)):
                return
            if all(p[i] == i and s[i] == -1 for i in range(m)):
                return
            S = np.zeros((m, m), dtype=np.int64)
            for i in range(m):
                S[i, p[i]] = s[i]
            # Exact bit-for-bit verification of S^2 == I, S^T == S, S K S^T == K, S G S^T == G
            Sf = S.astype(np.float64)
            if (
                np.array_equal(S, S.T)
                and np.array_equal(S @ S, np.eye(m, dtype=np.int64))
                and np.array_equal(Sf @ K @ Sf.T, K)
                and np.array_equal(Sf @ G @ Sf.T, G)
            ):
                found.append(S)
            return

        assert best_cands is not None
        for pi, si in best_cands:
            if assign(best_i, pi, si):
                backtrack()
                p[best_i] = -1
                s[best_i] = 0
                p[pi] = -1
                s[pi] = 0
                if aborted or len(found) >= max_found:
                    return

    backtrack()
    if not found:
        return None

    # Prefer balanced involutions (smallest |trace|) to maximize block size reduction
    found.sort(key=lambda S: abs(int(np.trace(S))))

    # Greedily select a maximal pairwise-commuting independent subset of involutions
    chosen: list[np.ndarray] = []
    group_mats: list[np.ndarray] = [np.eye(m, dtype=np.int64)]
    group_keys: set[bytes] = {group_mats[0].tobytes()}

    for S in found:
        if len(chosen) >= max_generators:
            break
        key = S.tobytes()
        if key in group_keys:
            continue
        if all(np.array_equal(S @ C, C @ S) for C in chosen):
            chosen.append(S)
            new_mats = [S @ M for M in group_mats]
            for nm in new_mats:
                group_keys.add(nm.tobytes())
            group_mats.extend(new_mats)

    if not chosen:
        return None

    # Build exact integer orthogonal bases H_c for each joint eigenspace character c in 0..2^k-1
    k = len(chosen)
    subspace_bases: list[np.ndarray] = []
    subspace_chars: list[int] = []

    for c in range(1 << k):
        P_scaled = np.zeros((m, m), dtype=np.int64)
        for g_idx, Gmat in enumerate(group_mats):
            sign = -1 if (bin(c & g_idx).count("1") & 1) else 1
            P_scaled += sign * Gmat
        cols: list[np.ndarray] = []
        seen_support: set[int] = set()
        for j in range(m):
            col = P_scaled[:, j]
            nz = np.flatnonzero(col)
            if len(nz) == 0:
                continue
            first = int(nz[0])
            if first in seen_support:
                continue
            g_val = int(np.gcd.reduce(np.abs(col[nz])))
            col_n = col // g_val
            if col_n[first] < 0:
                col_n = -col_n
            cols.append(col_n)
            for idx in nz:
                seen_support.add(int(idx))
        if cols:
            H_c = np.column_stack(cols)
            subspace_bases.append(H_c)
            subspace_chars.append(c)

    if len(subspace_bases) <= 1:
        return None

    # Machine-verify the exact algebraic decomposition theorem:
    # 1. Total dimension conservation
    if sum(H_c.shape[1] for H_c in subspace_bases) != m:
        return None
    # 2. Exact orthogonality & invertibility over Q: H_all^T H_all is strictly positive diagonal
    H_all = np.column_stack(subspace_bases)
    gram = H_all.T @ H_all
    diag_gram = np.diag(gram)
    if not (np.array_equal(gram, np.diag(diag_gram)) and np.all(diag_gram > 0)):
        return None
    # 3. Exact joint-eigenspace condition: S_b H_c == chi_c(b) * H_c for all b, c
    #    Combined with S_b K S_b^T == K and S_b G S_b^T == G, this mathematically proves
    #    H_c^T K H_{c'} == 0 and H_c^T G H_{c'} == 0 for all c != c'!
    for c_mask, H_c in zip(subspace_chars, subspace_bases):
        for b_idx, S_b in enumerate(chosen):
            expected_sign = -1 if ((c_mask >> b_idx) & 1) else 1
            if not np.array_equal(S_b @ H_c, expected_sign * H_c):
                return None

    return ExactInvolutionDecomp(
        order=m,
        num_generators=k,
        subspace_bases=subspace_bases,
        subspace_chars=subspace_chars,
        diag_gram=diag_gram,
        search_nodes=nodes_visited,
        elapsed_ms=(time.perf_counter() - t0) * 1000.0,
    )
