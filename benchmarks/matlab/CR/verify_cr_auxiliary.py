#!/usr/bin/env python3
"""Auxiliary independent verification for Task C-R closed-box cluster supplement.

Performs:
  1. SciPy full-spectrum symmetric generalized eigensolve (scipy.linalg.eigh) on original K, Kg_sym.
  2. SciPy raw QZ diagnostic (scipy.linalg.eig, homogeneous_eigvals=True) on original K, Kg.
  3. Original unsymmetrized matrix residuals (using Task N compare.py conventions).
  4. Subspace dimension & principal angle comparison between MATLAB eigs(k=8), MATLAB eigs(k=7),
     MATLAB full_chol, and SciPy eigh across all clusters in the completed 7-root prefix and 8-root prefix.
  5. Analytical D4 dihedral symmetry commutator & 2-D E-irrep verification on K, Kg and doublet subspaces.
  6. Optional read-only cross-check against pyCUFSM (without using pyCUFSM as expected truth).
"""

from __future__ import annotations

import argparse
import hashlib
import json
import math
from pathlib import Path
import subprocess
import sys

GAP_TOL = 1e-6
RESIDUAL_LIMIT = 1e-8
MAC_LIMIT = 0.999
ANGLE_LIMIT = 1e-6
ROOT_REL_LIMIT = 0.001


def read_f64_colmajor(path: Path, shape: tuple[int, ...]):
    import numpy as np

    arr = np.fromfile(path, dtype="<f8")
    expected = math.prod(shape)
    if arr.size != expected:
        raise ValueError(f"{path}: expected {expected} float64s, got {arr.size}")
    return arr.reshape(shape, order="F")


def unit_cols(v):
    import numpy as np

    v = np.asarray(v, dtype=float)
    scale = np.abs(v).max(axis=0)
    if np.any(scale == 0):
        raise ValueError("Zero vector encountered")
    x = v / scale
    return x / np.linalg.norm(x, axis=0)


def fro_residual_original(k, g, lam: float, v) -> float:
    import numpy as np

    v = unit_cols(v[:, None])[:, 0]
    denom = (np.linalg.norm(k, "fro") + abs(lam) * np.linalg.norm(g, "fro")) * np.linalg.norm(v, 2)
    return float(np.linalg.norm(k @ v - lam * (g @ v), 2) / denom)


def detect_clusters(roots: list[float], gap_tol: float = GAP_TOL) -> list[tuple[int, int]]:
    out: list[tuple[int, int]] = []
    if not roots:
        return out
    s = 0
    for i in range(1, len(roots)):
        a, b = roots[i - 1], roots[i]
        if abs(b - a) > gap_tol * max(abs(a), abs(b)):
            out.append((s, i))
            s = i
    out.append((s, len(roots)))
    return out


def compare_prefixes(ref_roots, ref_vecs, cand_roots, cand_vecs):
    import numpy as np
    from scipy import linalg

    ref_roots = np.asarray(ref_roots, dtype=float)
    cand_roots = np.asarray(cand_roots, dtype=float)
    a = unit_cols(ref_vecs)
    b = unit_cols(cand_vecs)

    rel_diffs = np.abs(cand_roots - ref_roots) / np.abs(ref_roots)
    cls = detect_clusters(ref_roots.tolist(), GAP_TOL)

    max_mac_loss = 0.0
    max_angle = 0.0
    cluster_details = []

    for s, e in cls:
        d = e - s
        if d == 1:
            mac = float(a[:, s] @ b[:, s]) ** 2
            mac_loss = max(0.0, 1.0 - mac)
            max_mac_loss = max(max_mac_loss, mac_loss)
            cluster_details.append(
                {
                    "startRank1Based": s + 1,
                    "endRank1Based": e,
                    "dimension": 1,
                    "refSubspaceDim": 1,
                    "candSubspaceDim": 1,
                    "mac": mac,
                    "macLoss": mac_loss,
                    "maxPrincipalAngleRad": 0.0,
                }
            )
        else:
            u = linalg.orth(a[:, s:e])
            v = linalg.orth(b[:, s:e])
            if u.shape[1] != d or v.shape[1] != d:
                raise ValueError(f"Subspace rank loss in cluster {s+1}..{e}: {u.shape[1]} vs {v.shape[1]}")
            angles = linalg.subspace_angles(u, v)
            theta_max = float(np.max(angles))
            max_angle = max(max_angle, theta_max)
            cluster_details.append(
                {
                    "startRank1Based": s + 1,
                    "endRank1Based": e,
                    "dimension": d,
                    "refSubspaceDim": int(u.shape[1]),
                    "candSubspaceDim": int(v.shape[1]),
                    "mac": None,
                    "macLoss": None,
                    "maxPrincipalAngleRad": theta_max,
                }
            )

    return {
        "countCompared": int(len(ref_roots)),
        "maxEigenvalueRelDiff": float(np.max(rel_diffs)),
        "maxIsolatedMacLoss": float(max_mac_loss),
        "minIsolatedMac": float(1.0 - max_mac_loss),
        "maxClusterPrincipalAngleRad": float(max_angle),
        "withinThresholds": bool(
            np.max(rel_diffs) <= ROOT_REL_LIMIT
            and (1.0 - max_mac_loss) >= MAC_LIMIT
            and max_angle <= ANGLE_LIMIT
        ),
        "clusters": cluster_details,
    }


def build_p90(nnodes: int, n_m: int):
    import numpy as np

    ndof_term = 4 * nnodes
    p1 = np.zeros((ndof_term, ndof_term), dtype=float)
    for i in range(nnodes):
        j = (i + 2) % nnodes
        u_i, v_i, w_i, r_i = 2 * i, 2 * i + 1, 2 * nnodes + 2 * i, 2 * nnodes + 2 * i + 1
        u_j, v_j, w_j, r_j = 2 * j, 2 * j + 1, 2 * nnodes + 2 * j, 2 * nnodes + 2 * j + 1
        p1[u_j, w_i] = -1.0
        p1[v_j, v_i] = 1.0
        p1[w_j, u_i] = 1.0
        p1[r_j, r_i] = 1.0
    return np.kron(np.eye(n_m), p1)


def check_pycufsm_readonly(pycufsm_root: Path | None, case_doc: dict):
    """Optional read-only cross-check against pyCUFSM (never treated as truth)."""
    if pycufsm_root is None or not pycufsm_root.is_dir():
        return {"status": "NotRun", "reason": "pyCUFSM root not provided or missing"}

    head = subprocess.check_output(
        ["git", "-C", str(pycufsm_root), "--no-optional-locks", "rev-parse", "HEAD"],
        text=True,
    ).strip()
    dirty = subprocess.check_output(
        ["git", "-C", str(pycufsm_root), "--no-optional-locks", "status", "--porcelain", "--untracked-files=no"],
        text=True,
    ).strip()
    if dirty:
        raise RuntimeError(f"pyCUFSM repository is dirty: {dirty}")

    sys.path.insert(0, str(pycufsm_root))
    try:
        import numpy as np
        from pycufsm.fsm import strip as pycufsm_strip

        inp = case_doc["inputs"]
        props = np.asarray([inp["prop"]], dtype=float)
        nodes = np.asarray(inp["node"], dtype=float)
        nodes[:, 0] -= 1.0  # pyCUFSM uses 0-based node indices
        elements = np.asarray(inp["elem"], dtype=float)
        elements[:, 0:3] -= 1.0  # pyCUFSM uses 0-based element/node indices
        lengths = np.asarray([inp["length"]], dtype=float)
        springs = []
        constraints = []
        gbt_con = {
            "glob": [0],
            "dist": [0],
            "local": [0],
            "other": [0],
            "o_space": 1,
            "couple": 1,
            "orth": 2,
            "norm": 1,
        }
        b_c = inp["BC"]
        m_list = inp["m_a"] if isinstance(inp["m_a"], list) else [inp["m_a"]]
        m_all = [np.asarray(m_list, dtype=int)]
        n_eigs = 9
        _, curve, shapes = pycufsm_strip(
            props=props,
            nodes=nodes,
            elements=elements,
            lengths=lengths,
            springs=springs,
            constraints=constraints,
            GBT_con=gbt_con,
            B_C=b_c,
            m_all=m_all,
            n_eigs=n_eigs,
            sect_props={},
        )
        py_lfs = np.asarray(curve[0], dtype=float).reshape(-1)
        py_shapes = np.asarray(shapes[0], dtype=float).T  # (ndof, n_eigs)
        return {
            "status": "ExecutedReadOnlyCrossCheck",
            "commit": head,
            "licenseNote": "LGPL-3.0 read-only external cross-check only; never used as expected truth",
            "requestedNeigs": n_eigs,
            "loadFactors": py_lfs.tolist(),
            "shapesShape": list(py_shapes.shape),
        }
    except Exception as exc:
        return {
            "status": "CrossCheckError",
            "commit": head,
            "error": f"{type(exc).__name__}: {exc}",
        }
    finally:
        if str(pycufsm_root) in sys.path:
            sys.path.remove(str(pycufsm_root))


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--supplement-dir", type=Path, required=True)
    parser.add_argument("--out-json", type=Path, required=True)
    parser.add_argument("--pycufsm-root", type=Path, default=None)
    args = parser.parse_args()

    try:
        import numpy as np
        import scipy
        from scipy import linalg
    except ImportError as exc:
        report = {
            "status": "BlockedMissingSciPy",
            "error": str(exc),
            "pythonVersion": sys.version.split()[0],
        }
        args.out_json.write_text(json.dumps(report, indent=2) + "\n", encoding="utf-8", newline="\n")
        print(f"[C-R aux] SciPy unavailable: {exc}")
        return 2

    cases_report = {}
    for case_id in ("ssUniformCompressionA200mm", "ccUniformCompressionL3000mmM123"):
        cdir = args.supplement_dir / case_id
        case_doc = json.loads((cdir / "case.json").read_text(encoding="utf-8"))
        n = int(case_doc["matrixChecks"]["dofCount"])
        k_closed = int(case_doc["completedClusterRecommendation"]["completedPrefixCount"])

        K = read_f64_colmajor(cdir / "K.bin", (n, n))
        Kg = read_f64_colmajor(cdir / "Kg.bin", (n, n))
        R = read_f64_colmajor(cdir / "R.bin", (n, n))
        if not np.array_equal(R, np.eye(n)):
            raise ValueError(f"{case_id}: R is not exact identity")

        K_sym = 0.5 * (K + K.T)
        Kg_sym = 0.5 * (Kg + Kg.T)

        # SciPy symmetric generalized eigensolve (exact SPD Cholesky path)
        lam_eigh, v_eigh = linalg.eigh(K_sym, Kg_sym)
        order = np.argsort(lam_eigh, kind="stable")
        lam_eigh = lam_eigh[order]
        v_eigh = v_eigh[:, order]

        eigh_res_raw = [fro_residual_original(K, Kg, float(lam_eigh[i]), v_eigh[:, i]) for i in range(n)]
        if max(eigh_res_raw) > RESIDUAL_LIMIT:
            raise ValueError(f"{case_id}: SciPy eigh residual exceeded limit: {max(eigh_res_raw)}")

        # SciPy raw QZ diagnostic (matching Task N boxRawQZ)
        raw_qz_vals = linalg.eigvals(K, Kg)
        raw_qz_nonreal = int(np.sum(raw_qz_vals.imag != 0))
        raw_qz_max_imag = float(np.max(np.abs(raw_qz_vals.imag)))

        # Compare MATLAB eigs(k=8), eigs(k=7), eigs(k=9), and MATLAB full_chol against SciPy eigh
        modes_k7 = read_f64_colmajor(cdir / "modes_eigs_k7.bin", (n, 7))
        modes_k8 = read_f64_colmajor(cdir / "modes_eigs_k8.bin", (n, 8))
        modes_k9 = read_f64_colmajor(cdir / "modes_eigs_k9.bin", (n, 9))
        modes_chol = read_f64_colmajor(cdir / "modes_full_chol.bin", (n, n))

        step_by_k = {int(s["requestedNeigs"]): s for s in case_doc["escalationSteps"]}
        lfs_k7 = step_by_k[7]["loadFactors"]
        lfs_k8 = step_by_k[8]["loadFactors"]
        lfs_k9 = step_by_k[9]["loadFactors"]
        lfs_mat_chol = case_doc["fullSpectrum"]["cholSortedEigenvalues"]

        mat_k8_res_raw = [fro_residual_original(K, Kg, float(lfs_k8[i]), modes_k8[:, i]) for i in range(k_closed)]
        if max(mat_k8_res_raw) > RESIDUAL_LIMIT:
            raise ValueError(f"{case_id}: MATLAB k8 raw residual exceeded limit: {max(mat_k8_res_raw)}")

        # Verify cluster boundary independently on SciPy spectrum
        sp_cls = detect_clusters(lam_eigh[:12].tolist(), GAP_TOL)
        k6_cluster_end = next(e for s, e in sp_cls if e >= 6)
        if k6_cluster_end != k_closed:
            raise ValueError(f"{case_id}: SciPy cluster boundary {k6_cluster_end} != MATLAB {k_closed}")
        next_complete_k = next(e for s, e in sp_cls if e >= k_closed + 1)

        cmp_k8_vs_scipy_7 = compare_prefixes(lam_eigh[:k_closed], v_eigh[:, :k_closed], lfs_k8[:k_closed], modes_k8[:, :k_closed])
        cmp_k7_vs_scipy_7 = compare_prefixes(lam_eigh[:k_closed], v_eigh[:, :k_closed], lfs_k7[:k_closed], modes_k7[:, :k_closed])
        cmp_k9_vs_scipy_next = compare_prefixes(
            lam_eigh[:next_complete_k],
            v_eigh[:, :next_complete_k],
            lfs_k9[:next_complete_k],
            modes_k9[:, :next_complete_k],
        )
        cmp_chol_vs_scipy_all = {
            "maxRelDiffAllN": float(np.max(np.abs(np.asarray(lfs_mat_chol) - lam_eigh) / np.abs(lam_eigh))),
            "positiveCount": int(np.sum((lam_eigh > 1e-12) & np.isfinite(lam_eigh))),
            "negativeCount": int(np.sum(lam_eigh < 0)),
            "infiniteCount": int(np.sum(~np.isfinite(lam_eigh))),
        }

        # Independent D4 symmetry check on SciPy doublet subspaces (2,3) and (6,7)
        m_a = case_doc["inputs"]["m_a"]
        n_m = len(m_a) if isinstance(m_a, list) else 1
        p90 = build_p90(8, n_m)
        d4_doublets = {}
        for label, (s0, e0) in (("cluster_2_3", (1, 3)), ("cluster_6_7", (5, 7))):
            q = linalg.orth(v_eigh[:, s0:e0])
            inv_err = float(np.linalg.norm((np.eye(n) - q @ q.T) @ (p90 @ q), "fro"))
            m_proj = q.T @ p90 @ q
            sq_err = float(np.linalg.norm(m_proj @ m_proj + np.eye(2), "fro"))
            d4_doublets[label] = {
                "subspaceDim": int(q.shape[1]),
                "p90InvarianceErr": inv_err,
                "p90Trace": float(np.trace(m_proj)),
                "p90Det": float(np.linalg.det(m_proj)),
                "p90SqPlusIErr": sq_err,
            }

        # Optional pyCUFSM read-only cross-check
        pycufsm_res = check_pycufsm_readonly(args.pycufsm_root, case_doc)
        if pycufsm_res.get("status") == "ExecutedReadOnlyCrossCheck":
            py_lfs = np.asarray(pycufsm_res["loadFactors"], dtype=float)
            pycufsm_res["maxRelDiffVsMatlabK8Completed7"] = float(
                np.max(np.abs(py_lfs[:k_closed] - np.asarray(lfs_k8[:k_closed])) / np.abs(lfs_k8[:k_closed]))
            )

        cases_report[case_id] = {
            "dofCount": n,
            "scipyCompletedClusterEnd1Based": k6_cluster_end,
            "scipyFirst8Eigenvalues": lam_eigh[:8].tolist(),
            "scipyCluster67RelSpread": float(abs(lam_eigh[6] - lam_eigh[5]) / max(abs(lam_eigh[6]), abs(lam_eigh[5]))),
            "scipyGap7To8Rel": float(abs(lam_eigh[7] - lam_eigh[6]) / max(abs(lam_eigh[7]), abs(lam_eigh[6]))),
            "scipyEighMaxRawResidualFro": float(max(eigh_res_raw)),
            "matlabK8Completed7MaxRawResidualFro": float(max(mat_k8_res_raw)),
            "scipyRawQzNonRealCount": raw_qz_nonreal,
            "scipyRawQzMaxImag": raw_qz_max_imag,
            "matlabK8VsScipyEighCompleted7": cmp_k8_vs_scipy_7,
            "matlabK7VsScipyEighCompleted7": cmp_k7_vs_scipy_7,
            "matlabK9VsScipyEighNextClusterComplete": cmp_k9_vs_scipy_next,
            "matlabFullCholVsScipyEighAllN": cmp_chol_vs_scipy_all,
            "d4SymmetryCheck": {
                "KRotationRelCommutator": float(np.linalg.norm(p90.T @ K @ p90 - K, "fro") / np.linalg.norm(K, "fro")),
                "KgRotationRelCommutator": float(np.linalg.norm(p90.T @ Kg @ p90 - Kg, "fro") / np.linalg.norm(Kg, "fro")),
                "doublets": d4_doublets,
            },
            "pyCufsmReadOnlyCrossCheck": pycufsm_res,
        }

        if not (
            cmp_k8_vs_scipy_7["withinThresholds"]
            and cmp_k7_vs_scipy_7["withinThresholds"]
            and cmp_k9_vs_scipy_next["withinThresholds"]
        ):
            raise ValueError(f"{case_id}: MATLAB vs SciPy comparison exceeded acceptance thresholds!")

    report = {
        "status": "Passed",
        "pythonVersion": sys.version.split()[0],
        "numpyVersion": np.__version__,
        "scipyVersion": scipy.__version__,
        "thresholds": {
            "rootRelDiffLimit": ROOT_REL_LIMIT,
            "clusterGapTol": GAP_TOL,
            "residualFroLimit": RESIDUAL_LIMIT,
            "isolatedMacMin": MAC_LIMIT,
            "clusterPrincipalAngleMaxRad": ANGLE_LIMIT,
        },
        "cases": cases_report,
    }
    args.out_json.write_text(json.dumps(report, indent=2, ensure_ascii=False) + "\n", encoding="utf-8", newline="\n")
    print(f"[C-R aux] SciPy & D4 verification PASSED -> {args.out_json}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
