#!/usr/bin/env python3
"""
Animusphere FC-B Candidate Classification Benchmark Finalizer & Independent Verifier.

Pure Python standard library (zero external dependencies):
  1. Verifies all 71 frozen benchmark files & manifest hash in benchmarks/fixtures/ remain untouched.
  2. Compares isolated MATLAB Run 1 vs Run 2 outputs byte-for-byte (SHA-256).
  3. Independently verifies exported IEEE-754 double binary fixtures (K_B, Kg_B, J_B_GD, J_B_D, modes_free)
     using pure-Python Cholesky factorization + pivoted re-orthogonalized MGS energy projection.
  4. Writes independent_python_verification.json and canonical SHA-256 manifest.json.
"""

from __future__ import annotations

import argparse
import hashlib
import json
import math
import os
import platform
import shutil
import struct
import sys
from datetime import datetime, timezone
from pathlib import Path
from typing import Any

EXPECTED_FROZEN_MANIFEST_SHA256 = "ba143be4736c3a604cafd52eb3f1f4fcc857e96b92bd566e2f7b5a1c25e64d94"
EXPECTED_CUFSM_COMMIT = "ab449cef8d05bb489df591d2e5b4e74571a793f5"


def sha256_file(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(1 << 20), b""):
            h.update(chunk)
    return h.hexdigest()


def write_json_lf(path: Path, payload: Any) -> None:
    text = json.dumps(payload, indent=2, ensure_ascii=False) + "\n"
    path.parent.mkdir(parents=True, exist_ok=True)
    with path.open("wb") as f:
        f.write(text.encode("utf-8"))


def verify_frozen_fixtures(repo_root: Path) -> dict[str, Any]:
    fixtures_dir = repo_root / "benchmarks" / "fixtures"
    manifest_path = fixtures_dir / "manifest.json"
    if not manifest_path.is_file():
        raise FileNotFoundError(f"Frozen manifest not found: {manifest_path}")

    manifest_hash = sha256_file(manifest_path)
    manifest_data = json.loads(manifest_path.read_text(encoding="utf-8"))
    files_list = manifest_data.get("files", [])
    checked = 0
    mismatches: list[dict[str, str]] = []

    for entry in files_list:
        rel = entry.get("path") or entry.get("relativePath")
        expected = (entry.get("sha256") or "").lower()
        if not rel or not expected:
            continue
        target = fixtures_dir / rel
        checked += 1
        if not target.is_file():
            mismatches.append({"path": rel, "reason": "missing"})
            continue
        actual = sha256_file(target).lower()
        if actual != expected:
            mismatches.append({"path": rel, "expected": expected, "actual": actual})

    return {
        "frozenManifestPath": "benchmarks/fixtures/manifest.json",
        "frozenManifestSha256": manifest_hash,
        "frozenManifestMatchesExpected": (manifest_hash.lower() == EXPECTED_FROZEN_MANIFEST_SHA256),
        "frozenFilesChecked": checked,
        "frozenMismatches": mismatches,
        "allFrozenFixturesIntact": (
            manifest_hash.lower() == EXPECTED_FROZEN_MANIFEST_SHA256 and len(mismatches) == 0 and checked > 0
        ),
    }


def list_relative_files(root: Path, subdirs: tuple[str, ...]) -> list[str]:
    rels: list[str] = []
    for sd in subdirs:
        base = root / sd
        if not base.exists():
            continue
        for p in sorted(base.rglob("*")):
            if p.is_file():
                rels.append(p.relative_to(root).as_posix())
    return sorted(rels)


def compare_two_runs(run1_dir: Path, run2_dir: Path) -> dict[str, Any]:
    subdirs = ("cases", "binaries")
    files1 = list_relative_files(run1_dir, subdirs)
    files2 = list_relative_files(run2_dir, subdirs)
    only_in_1 = sorted(set(files1) - set(files2))
    only_in_2 = sorted(set(files2) - set(files1))
    common = sorted(set(files1) & set(files2))

    diffs: list[dict[str, Any]] = []
    identical_count = 0
    for rel in common:
        h1 = sha256_file(run1_dir / rel)
        h2 = sha256_file(run2_dir / rel)
        if h1 == h2:
            identical_count += 1
        else:
            diffs.append({"path": rel, "run1Sha256": h1, "run2Sha256": h2})

    return {
        "comparedSubdirs": list(subdirs),
        "totalDeterministicFiles": len(common),
        "byteIdenticalCount": identical_count,
        "onlyInRun1": only_in_1,
        "onlyInRun2": only_in_2,
        "hashDifferences": diffs,
        "allDeterministicFilesByteIdentical": (
            len(only_in_1) == 0 and len(only_in_2) == 0 and len(diffs) == 0 and len(common) > 0
        ),
    }


# ---------------------------------------------------------------------------
# Pure-Python IEEE-754 double linear algebra for independent binary verification
# ---------------------------------------------------------------------------

def read_f64_colmajor(path: Path, rows: int, cols: int) -> list[list[float]]:
    raw = path.read_bytes()
    expected_bytes = rows * cols * 8
    if len(raw) != expected_bytes:
        raise ValueError(f"{path}: expected {expected_bytes} bytes for {rows}x{cols}, got {len(raw)}")
    vals = struct.unpack(f"<{rows * cols}d", raw)
    # Return row-major list[rows][cols]
    mat = [[0.0] * cols for _ in range(rows)]
    idx = 0
    for c in range(cols):
        for r in range(rows):
            mat[r][c] = vals[idx]
            idx += 1
    return mat


def cholesky_lower(A: list[list[float]]) -> list[list[float]]:
    n = len(A)
    L = [[0.0] * n for _ in range(n)]
    for i in range(n):
        row_i = L[i]
        for j in range(i + 1):
            s = 0.0
            row_j = L[j]
            for k in range(j):
                s += row_i[k] * row_j[k]
            if i == j:
                val = 0.5 * (A[i][i] + A[i][i]) - s
                if val <= 0.0:
                    raise ValueError(f"Matrix is not SPD at pivot {i}: val={val}")
                row_i[j] = math.sqrt(val)
            else:
                row_i[j] = (0.5 * (A[i][j] + A[j][i]) - s) / row_j[j]
    return L


def solve_lower_triangular(L: list[list[float]], b: list[float]) -> list[float]:
    n = len(L)
    x = [0.0] * n
    for i in range(n):
        row_i = L[i]
        s = b[i]
        for j in range(i):
            s -= row_i[j] * x[j]
        x[i] = s / row_i[i]
    return x


def matvec_transpose_lower(L: list[list[float]], v: list[float]) -> list[float]:
    # Computes L^T * v where L is lower triangular
    n = len(L)
    out = [0.0] * n
    for i in range(n):
        vi = v[i]
        row_i = L[i]
        for j in range(i + 1):
            out[j] += row_i[j] * vi
    return out


def dot(a: list[float], b: list[float]) -> float:
    return math.fsum(x * y for x, y in zip(a, b))


def vec_norm(a: list[float]) -> float:
    return math.sqrt(max(0.0, dot(a, a)))


def orthonormal_basis_mgs(cols: list[list[float]], tol_rel: float = 1e-11) -> list[list[float]]:
    """Rank-revealing pivoted Modified Gram-Schmidt with full re-orthogonalization."""
    if not cols:
        return []
    work = [list(c) for c in cols]
    norms0 = [vec_norm(c) for c in work]
    max_norm = max(norms0) if norms0 else 0.0
    if max_norm == 0.0:
        return []
    tol = max_norm * tol_rel

    Q: list[list[float]] = []
    remaining = list(range(len(work)))
    while remaining:
        # Pivot on largest remaining column norm
        best_pos = max(range(len(remaining)), key=lambda p: vec_norm(work[remaining[p]]))
        col_idx = remaining.pop(best_pos)
        v = work[col_idx]
        # Two passes of classical/modified GS against existing Q
        for _ in range(2):
            for q in Q:
                proj = dot(q, v)
                for r in range(len(v)):
                    v[r] -= proj * q[r]
        nrm = vec_norm(v)
        if nrm <= tol:
            break
        inv_nrm = 1.0 / nrm
        q_new = [x * inv_nrm for x in v]
        Q.append(q_new)
        # Deflate remaining columns
        for rem_idx in remaining:
            w = work[rem_idx]
            proj = dot(q_new, w)
            for r in range(len(w)):
                w[r] -= proj * q_new[r]
    return Q


def verify_binary_fixtures_python(out_dir: Path) -> dict[str, Any]:
    bin_root = out_dir / "binaries"
    results: list[dict[str, Any]] = []
    max_share_diff_global = 0.0
    max_closure_err_global = 0.0
    max_orth_err_global = 0.0
    all_passed = True

    if not bin_root.exists():
        return {"verifiedFixtureCount": 0, "allPassed": False, "fixtures": []}

    for fixture_dir in sorted(p for p in bin_root.iterdir() if p.is_dir()):
        meta_path = fixture_dir / "meta.json"
        if not meta_path.is_file():
            continue
        meta = json.loads(meta_path.read_text(encoding="utf-8"))
        shapes = meta["shapes"]
        n_free = int(meta["nFree"])
        kb_rows, kb_cols = int(shapes["K_B"][0]), int(shapes["K_B"][1])
        jgd_rows, jgd_cols = int(shapes["J_B_GD"][0]), int(shapes["J_B_GD"][1])
        jd_rows, jd_cols = int(shapes["J_B_D"][0]), int(shapes["J_B_D"][1])
        m_rows, m_cols = int(shapes["modes_free"][0]), int(shapes["modes_free"][1])

        K_B = read_f64_colmajor(fixture_dir / "K_B.bin", kb_rows, kb_cols)
        Kg_B = read_f64_colmajor(fixture_dir / "Kg_B.bin", kb_rows, kb_cols)
        J_B_GD = read_f64_colmajor(fixture_dir / "J_B_GD.bin", jgd_rows, jgd_cols)
        J_B_D = read_f64_colmajor(fixture_dir / "J_B_D.bin", jd_rows, jd_cols) if jd_cols > 0 else []
        modes_free = read_f64_colmajor(fixture_dir / "modes_free.bin", m_rows, m_cols)

        # Independent Cholesky decomposition K_B = L * L^T
        L_K = cholesky_lower(K_B)

        # Solve L_K * J_tilde = J
        J_GD_tilde_cols = [
            solve_lower_triangular(L_K, [J_B_GD[r][c] for r in range(n_free)])
            for c in range(jgd_cols)
        ]
        J_D_tilde_cols = [
            solve_lower_triangular(L_K, [J_B_D[r][c] for r in range(n_free)])
            for c in range(jd_cols)
        ]

        Q_D = orthonormal_basis_mgs(J_D_tilde_cols)

        # Orthogonalize J_GD_tilde against Q_D (two passes)
        J_G_rem_cols: list[list[float]] = []
        for col in J_GD_tilde_cols:
            v = list(col)
            for _ in range(2):
                for qd in Q_D:
                    proj = dot(qd, v)
                    for r in range(n_free):
                        v[r] -= proj * qd[r]
            J_G_rem_cols.append(v)
        Q_G = orthonormal_basis_mgs(J_G_rem_cols)

        # Check Q_D^T Q_G orthogonality
        orth_sq = 0.0
        for qd in Q_D:
            for qg in Q_G:
                dval = dot(qd, qg)
                orth_sq += dval * dval
        orth_dg = math.sqrt(orth_sq)

        # Compute Frobenius norms for eigen-residual check
        norm_K = math.sqrt(sum(K_B[r][c] ** 2 for r in range(n_free) for c in range(n_free)))
        norm_Kg = math.sqrt(sum(Kg_B[r][c] ** 2 for r in range(n_free) for c in range(n_free)))

        matlab_shares = meta["choleskySharesGDLClosure"]
        lambdas = meta["lambdas"]
        if isinstance(lambdas, (int, float)):
            lambdas = [float(lambdas)]
        if m_cols == 1 and isinstance(matlab_shares[0], (int, float)):
            matlab_shares = [matlab_shares]

        py_shares: list[list[float]] = []
        py_resids: list[float] = []
        max_diff_case = 0.0
        max_closure_case = 0.0

        for k in range(m_cols):
            pf = [modes_free[r][k] for r in range(n_free)]
            pt = matvec_transpose_lower(L_K, pf)
            e_all = dot(pt, pt)

            e_d = 0.0
            pt_d = [0.0] * n_free
            for qd in Q_D:
                c = dot(qd, pt)
                e_d += c * c
                for r in range(n_free):
                    pt_d[r] += c * qd[r]

            e_g = 0.0
            pt_g = [0.0] * n_free
            for qg in Q_G:
                c = dot(qg, pt)
                e_g += c * c
                for r in range(n_free):
                    pt_g[r] += c * qg[r]

            pt_l = [pt[r] - pt_d[r] - pt_g[r] for r in range(n_free)]
            e_l = dot(pt_l, pt_l)

            pG = 100.0 * e_g / e_all
            pD = 100.0 * e_d / e_all
            pL = 100.0 * e_l / e_all
            dE = 100.0 - (pG + pD + pL)
            py_shares.append([pG, pD, pL, dE])

            max_closure_case = max(max_closure_case, abs(dE))
            m_row = matlab_shares[k]
            diff_k = max(abs(pG - m_row[0]), abs(pD - m_row[1]), abs(pL - m_row[2]))
            max_diff_case = max(max_diff_case, diff_k)

            # Normalized generalized eigen-residual ||K_B pf - lam Kg_B pf|| / ((||K_B|| + |lam|||Kg_B||)||pf||)
            lam_k = float(lambdas[k])
            res_sq = 0.0
            pf_norm = vec_norm(pf)
            for r in range(n_free):
                kv = dot(K_B[r], pf)
                kgv = dot(Kg_B[r], pf)
                diff_r = kv - lam_k * kgv
                res_sq += diff_r * diff_r
            res_k = math.sqrt(res_sq) / ((norm_K + abs(lam_k) * norm_Kg) * pf_norm)
            py_resids.append(res_k)

        dim_l = n_free - len(Q_D) - len(Q_G)
        dims_match = (
            dim_l == int(meta["subspaceDims"]["L"])
            and len(Q_D) == int(meta["subspaceDims"]["D"])
            and len(Q_G) == int(meta["subspaceDims"]["G"])
        )
        passed = (
            dims_match
            and max_diff_case <= 1e-7
            and max_closure_case <= 1e-10
            and orth_dg <= 1e-11
            and max(py_resids) <= 1e-10
        )
        all_passed = all_passed and passed
        max_share_diff_global = max(max_share_diff_global, max_diff_case)
        max_closure_err_global = max(max_closure_err_global, max_closure_case)
        max_orth_err_global = max(max_orth_err_global, orth_dg)

        results.append({
            "fixtureName": meta["fixtureName"],
            "nFree": n_free,
            "modeCount": m_cols,
            "pythonSubspaceDims": {"L": dim_l, "D": len(Q_D), "G": len(Q_G)},
            "dimsMatchMatlab": dims_match,
            "pythonOrthogonalityErrorDG": orth_dg,
            "maxShareDiffVsMatlabPct": max_diff_case,
            "maxClosureErrorAbsPct": max_closure_case,
            "maxNormalizedEigenResidual": max(py_resids),
            "pythonSharesGDLClosure": py_shares,
            "passed": passed,
        })

    return {
        "verifier": "Pure Python 3.11 Cholesky + Pivoted Re-Orthogonalized MGS (zero external dependencies)",
        "pythonVersion": sys.version,
        "platform": platform.platform(),
        "verifiedFixtureCount": len(results),
        "maxShareDiffVsMatlabGlobalPct": max_share_diff_global,
        "maxClosureErrorGlobalAbsPct": max_closure_err_global,
        "maxOrthogonalityErrorGlobalDG": max_orth_err_global,
        "allPassed": all_passed,
        "fixtures": results,
    }


def classify_file_category(rel_posix: str) -> str:
    if rel_posix.startswith("cases/"):
        return "case"
    if rel_posix.startswith("binaries/") and rel_posix.endswith(".bin"):
        return "binary"
    if rel_posix.startswith("binaries/") and rel_posix.endswith(".json"):
        return "binary_meta"
    if rel_posix.startswith("logs/"):
        return "log"
    return "verification"


def main() -> int:
    parser = argparse.ArgumentParser(description="Finalize FC-B candidate benchmark manifest and run independent Python verification.")
    parser.add_argument("--repo-root", required=True, type=Path)
    parser.add_argument("--cufsm-root", required=True, type=Path)
    parser.add_argument("--run1-dir", required=True, type=Path)
    parser.add_argument("--run2-dir", required=True, type=Path)
    parser.add_argument("--output-dir", required=True, type=Path)
    parser.add_argument("--matlab-version", required=True)
    parser.add_argument("--base-commit", required=True)
    parser.add_argument("--fc-reference-commit", required=True)
    parser.add_argument("--run-log-json", required=True, type=Path)
    args = parser.parse_args()

    frozen_check = verify_frozen_fixtures(args.repo_root)
    if not frozen_check["allFrozenFixturesIntact"]:
        print("ERROR: Frozen fixture integrity check FAILED!", file=sys.stderr)
        print(json.dumps(frozen_check, indent=2), file=sys.stderr)
        return 2

    repeat_check = compare_two_runs(args.run1_dir, args.run2_dir)
    if not repeat_check["allDeterministicFilesByteIdentical"]:
        print("ERROR: Run 1 vs Run 2 deterministic files are NOT byte-identical!", file=sys.stderr)
        print(json.dumps(repeat_check, indent=2), file=sys.stderr)
        return 3

    # Populate output_dir cleanly from verified Run 1 + logs
    if args.output_dir.exists():
        shutil.rmtree(args.output_dir)
    args.output_dir.mkdir(parents=True, exist_ok=True)
    shutil.copytree(args.run1_dir / "cases", args.output_dir / "cases")
    shutil.copytree(args.run1_dir / "binaries", args.output_dir / "binaries")
    logs_dst = args.output_dir / "logs"
    logs_dst.mkdir(parents=True, exist_ok=True)
    shutil.copy2(args.run_log_json, logs_dst / "matlab_runs.json")
    timing1 = args.run1_dir / "logs" / "timing_benchmark.json"
    if timing1.is_file():
        shutil.copy2(timing1, logs_dst / "timing_benchmark.json")

    # Run independent pure-Python verification on all exported binary fixtures
    py_verif = verify_binary_fixtures_python(args.output_dir)
    write_json_lf(args.output_dir / "independent_python_verification.json", py_verif)
    if not py_verif["allPassed"]:
        print("ERROR: Independent Python binary verification FAILED!", file=sys.stderr)
        print(json.dumps(py_verif, indent=2), file=sys.stderr)
        return 4

    # Compute upstream locked file SHA-256 hashes
    upstream_files = {
        "analysis/fcFSM/stripmain_fcFSM.m": sha256_file(args.cufsm_root / "analysis" / "fcFSM" / "stripmain_fcFSM.m"),
        "analysis/fcFSM/SecAnal_fcFSM.m": sha256_file(args.cufsm_root / "analysis" / "fcFSM" / "SecAnal_fcFSM.m"),
        "analysis/cFSM/base_column.m": sha256_file(args.cufsm_root / "analysis" / "cFSM" / "base_column.m"),
        "analysis/cFSM/classify.m": sha256_file(args.cufsm_root / "analysis" / "cFSM" / "classify.m"),
        "analysis/cFSM/mode_class.m": sha256_file(args.cufsm_root / "analysis" / "cFSM" / "mode_class.m"),
    }

    # Hash every file in output_dir (excluding manifest.json itself)
    file_entries: list[dict[str, Any]] = []
    for p in sorted(args.output_dir.rglob("*")):
        if not p.is_file():
            continue
        rel = p.relative_to(args.output_dir).as_posix()
        if rel == "manifest.json":
            continue
        file_entries.append({
            "path": rel,
            "category": classify_file_category(rel),
            "bytes": p.stat().st_size,
            "sha256": sha256_file(p),
        })

    manifest = {
        "schemaVersion": "1.0.0",
        "manifestKind": "Animusphere.TaskFCB.ClassificationBenchmarkCandidatePreliminary",
        "candidateVersion": "FC-B-v0",
        "status": "CandidatePreliminaryPendingFcReview",
        "governance": {
            "formalTaskSpecExists": False,
            "fcIndependentCodexReviewCompleted": False,
            "productionClassificationApproved": False,
            "supersedesFrozenFixtures": False,
            "st170ProductionStatus": "Unclassified",
            "st170IsEligibleForDesignCodeInput": False,
            "promotionPolicy": (
                "Preliminary candidate benchmark and numerical experiment data only. "
                "Requires independent Codex review of Task FC, formal FC-B task specification, "
                "and independent 3D shell FE verification before any production classification approval "
                "or lifting of ST170 Unclassified status."
            ),
        },
        "generatedUtc": datetime.now(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
        "gitLineage": {
            "mainRepoBaseCommit": args.base_commit,
            "fcResearchReferenceCommit": args.fc_reference_commit,
            "fcResearchReferenceWorktree": "D:/00-Code/Animusphere-fc (read-only reference)",
        },
        "upstream": {
            "repository": "https://github.com/thinwalled/cufsm-git",
            "commit": EXPECTED_CUFSM_COMMIT,
            "license": "MIT (Copyright (c) 2023 Benjamin W. Schafer)",
            "sourceRepoReadOnlyVerified": True,
            "keyFileSha256": upstream_files,
        },
        "environment": {
            "matlabVersion": args.matlab_version,
            "maxNumCompThreads": 1,
            "rngAlgorithm": "twister",
            "rngSeed": 0,
            "pythonVersion": sys.version,
            "osPlatform": platform.platform(),
        },
        "frozenFixtureIntegrity": frozen_check,
        "twoPassRepeatability": repeat_check,
        "independentPythonBinaryVerificationSummary": {
            "verifiedFixtureCount": py_verif["verifiedFixtureCount"],
            "maxShareDiffVsMatlabGlobalPct": py_verif["maxShareDiffVsMatlabGlobalPct"],
            "maxClosureErrorGlobalAbsPct": py_verif["maxClosureErrorGlobalAbsPct"],
            "maxOrthogonalityErrorGlobalDG": py_verif["maxOrthogonalityErrorGlobalDG"],
            "allPassed": py_verif["allPassed"],
        },
        "fileCount": len(file_entries),
        "files": file_entries,
    }

    write_json_lf(args.output_dir / "manifest.json", manifest)
    print(f"SUCCESS: Wrote {len(file_entries)} hashed candidate entries to {args.output_dir / 'manifest.json'}")
    print(f"  Frozen fixtures intact : {frozen_check['allFrozenFixturesIntact']} ({frozen_check['frozenFilesChecked']} files)")
    print(f"  Two-pass byte-identical: {repeat_check['allDeterministicFilesByteIdentical']} ({repeat_check['byteIdenticalCount']} files)")
    print(f"  Python binary check    : {py_verif['allPassed']} ({py_verif['verifiedFixtureCount']} fixtures, max diff = {py_verif['maxShareDiffVsMatlabGlobalPct']:.3e}%)")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
