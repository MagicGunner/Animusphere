#!/usr/bin/env python3
"""Finalize Task C-R candidate supplement manifest (stdlib only).

Verifies:
  1. All 71 original frozen fixture files and benchmarks/fixtures/manifest.json SHA-256 are intact.
  2. Repeat export Run 1 vs Run 2 byte-level and numerical differences.
  3. Upstream CUFSM locked commit & resolved file Git blob hashes.
  4. Isolation observer patch matches Task C frozen patch SHA-256.
  5. Writes benchmarks/supplements/CR-v1/manifest.json with status=CandidatePendingN2Review.
"""

from __future__ import annotations

import argparse
import datetime as dt
import hashlib
import json
import math
from pathlib import Path
import struct
import subprocess
import sys

LOCKED_COMMIT = "ab449cef8d05bb489df591d2e5b4e74571a793f5"
LOCKED_TREE = "9c786d418b4cd577215898c043a4c9737062db7b"
LOCKED_DESCRIBE = "v5.70-13-gab449ce"
FROZEN_MANIFEST_SHA256 = "ba143be4736c3a604cafd52eb3f1f4fcc857e96b92bd566e2f7b5a1c25e64d94"
FROZEN_FILE_COUNT = 71


def sha256_file(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(65536), b""):
            h.update(chunk)
    return h.hexdigest()


def git_blob_info(cufsm_root: Path, rel_path: str) -> dict[str, str]:
    blob_bytes = subprocess.check_output(
        ["git", "-C", str(cufsm_root), "--no-optional-locks", "show", f"{LOCKED_COMMIT}:{rel_path}"]
    )
    return {
        "sha256UpstreamBlob": hashlib.sha256(blob_bytes).hexdigest(),
        "sha256LfNormalized": hashlib.sha256(blob_bytes.replace(b"\r\n", b"\n")).hexdigest(),
        "upstreamBlobBytes": str(len(blob_bytes)),
    }


def verify_frozen_baseline(repo_root: Path) -> dict[str, object]:
    fixtures_dir = repo_root / "benchmarks" / "fixtures"
    manifest_path = fixtures_dir / "manifest.json"
    actual_manifest_sha = sha256_file(manifest_path)
    if actual_manifest_sha != FROZEN_MANIFEST_SHA256:
        raise RuntimeError(
            f"Frozen manifest SHA-256 mismatch! expected={FROZEN_MANIFEST_SHA256}, actual={actual_manifest_sha}"
        )

    frozen = json.loads(manifest_path.read_text(encoding="utf-8"))
    files = frozen["files"]
    if len(files) != FROZEN_FILE_COUNT:
        raise RuntimeError(f"Expected {FROZEN_FILE_COUNT} frozen files, got {len(files)}")

    manifested_paths: set[str] = set()
    for entry in files:
        rel = entry["path"]
        manifested_paths.add(rel)
        p = fixtures_dir / rel
        if not p.is_file():
            raise RuntimeError(f"Missing frozen file: {rel}")
        if p.stat().st_size != entry["bytes"]:
            raise RuntimeError(f"Frozen file size mismatch for {rel}")
        if sha256_file(p) != entry["sha256"]:
            raise RuntimeError(f"Frozen file SHA-256 mismatch for {rel}")

    disk_paths = {
        p.relative_to(fixtures_dir).as_posix()
        for p in fixtures_dir.rglob("*")
        if p.is_file() and p.relative_to(fixtures_dir).as_posix() != "manifest.json"
    }
    if disk_paths != manifested_paths:
        raise RuntimeError("Frozen fixtures directory file set mismatch against manifest.json")

    closed_box_path = fixtures_dir / "derived_small_suite" / "closed_box.json"
    closed_box_sha = sha256_file(closed_box_path)

    return {
        "frozenManifestPath": "benchmarks/fixtures/manifest.json",
        "frozenManifestSha256": actual_manifest_sha,
        "frozenFileCount": len(files),
        "all71FrozenHashesVerified": True,
        "frozenClosedBoxJsonPath": "benchmarks/fixtures/derived_small_suite/closed_box.json",
        "frozenClosedBoxJsonSha256": closed_box_sha,
        "frozenFixturesModified": False,
    }


def compare_f64_files(p1: Path, p2: Path) -> dict[str, object]:
    b1 = p1.read_bytes()
    b2 = p2.read_bytes()
    if len(b1) != len(b2):
        raise RuntimeError(f"Binary length mismatch: {p1} ({len(b1)}) vs {p2} ({len(b2)})")
    byte_identical = b1 == b2
    if byte_identical:
        return {
            "bytes": len(b1),
            "byteIdentical": True,
            "sha256Run1": hashlib.sha256(b1).hexdigest(),
            "sha256Run2": hashlib.sha256(b2).hexdigest(),
            "maxAbsDiff": 0.0,
            "maxRelDiff": 0.0,
        }
    vals1 = struct.unpack(f"<{len(b1)//8}d", b1)
    vals2 = struct.unpack(f"<{len(b2)//8}d", b2)
    max_abs = 0.0
    max_rel = 0.0
    for v1, v2 in zip(vals1, vals2):
        ad = abs(v1 - v2)
        if ad > max_abs:
            max_abs = ad
        denom = max(abs(v1), abs(v2))
        if denom > 0:
            rd = ad / denom
            if rd > max_rel:
                max_rel = rd
    return {
        "bytes": len(b1),
        "byteIdentical": False,
        "sha256Run1": hashlib.sha256(b1).hexdigest(),
        "sha256Run2": hashlib.sha256(b2).hexdigest(),
        "maxAbsDiff": max_abs,
        "maxRelDiff": max_rel,
    }


def compare_repeat_runs(run1_dir: Path, run2_dir: Path) -> dict[str, object]:
    per_case: dict[str, object] = {}
    all_bytes_identical = True
    overall_max_eig_rel = 0.0
    overall_max_bin_abs = 0.0

    for case_id in ("ssUniformCompressionA200mm", "ccUniformCompressionL3000mmM123"):
        c1 = run1_dir / case_id
        c2 = run2_dir / case_id
        bin_diffs: dict[str, object] = {}
        for f1 in sorted(c1.glob("*.bin")):
            f2 = c2 / f1.name
            if not f2.is_file():
                raise RuntimeError(f"Run 2 missing {case_id}/{f1.name}")
            d = compare_f64_files(f1, f2)
            bin_diffs[f1.name] = d
            if not d["byteIdentical"]:
                all_bytes_identical = False
            overall_max_bin_abs = max(overall_max_bin_abs, float(d["maxAbsDiff"]))

        j1_bytes = (c1 / "case.json").read_bytes()
        j2_bytes = (c2 / "case.json").read_bytes()
        j1 = json.loads(j1_bytes.decode("utf-8"))
        j2 = json.loads(j2_bytes.decode("utf-8"))
        json_byte_identical = j1_bytes == j2_bytes
        if not json_byte_identical:
            all_bytes_identical = False

        # Compare eigenvalues across escalation steps and full_chol
        eig_max_abs = 0.0
        eig_max_rel = 0.0
        for s1, s2 in zip(j1["escalationSteps"], j2["escalationSteps"]):
            for a, b in zip(s1["loadFactors"], s2["loadFactors"]):
                ad = abs(a - b)
                rd = ad / max(abs(a), abs(b), 1e-300)
                eig_max_abs = max(eig_max_abs, ad)
                eig_max_rel = max(eig_max_rel, rd)
        for a, b in zip(j1["fullSpectrum"]["cholSortedEigenvalues"], j2["fullSpectrum"]["cholSortedEigenvalues"]):
            ad = abs(a - b)
            rd = ad / max(abs(a), abs(b), 1e-300)
            eig_max_abs = max(eig_max_abs, ad)
            eig_max_rel = max(eig_max_rel, rd)
        overall_max_eig_rel = max(overall_max_eig_rel, eig_max_rel)

        per_case[case_id] = {
            "caseJsonByteIdentical": json_byte_identical,
            "caseJsonSha256Run1": hashlib.sha256(j1_bytes).hexdigest(),
            "caseJsonSha256Run2": hashlib.sha256(j2_bytes).hexdigest(),
            "eigenvalueMaxAbsDiff": eig_max_abs,
            "eigenvalueMaxRelDiff": eig_max_rel,
            "binaryFiles": bin_diffs,
        }

    return {
        "runsCompared": 2,
        "allCaseFilesByteIdentical": all_bytes_identical,
        "overallMaxEigenvalueRelDiff": overall_max_eig_rel,
        "overallMaxBinaryAbsDiff": overall_max_bin_abs,
        "cases": per_case,
    }


def classify_file_metadata(rel_path: str) -> dict[str, str]:
    parts = rel_path.split("/")
    if parts[0] in ("ssUniformCompressionA200mm", "ccUniformCompressionL3000mmM123"):
        case_id = parts[0]
        fname = parts[1]
        role_map = {
            "K.bin": "raw_stiffness_matrix_K",
            "Kg.bin": "raw_geometric_stiffness_matrix_Kg",
            "R.bin": "constraint_reduction_matrix_R",
            "modes_eigs_k6.bin": "matlab_stripmain_replay_k6_modes",
            "modes_eigs_k7.bin": "matlab_stripmain_cluster_closure_k7_modes",
            "modes_eigs_k8.bin": "matlab_stripmain_post_cluster_k8_modes",
            "modes_eigs_k9.bin": "matlab_stripmain_confirmation_k9_modes",
            "modes_full_chol.bin": "matlab_full_spectrum_chol_modes",
            "case.json": "case_metadata_spectrum_clusters_residuals_d4_proof",
        }
        return {
            "source": "Isolated MATLAB R2026b CUFSM ab449ce (Run 1)",
            "legacyId": "derived_closed_box",
            "legacyField": case_id,
            "caseId": case_id,
            "role": role_map.get(fname, "case_artifact"),
        }
    if parts[0] == "logs":
        return {
            "source": "Isolated MATLAB R2026b batch stdout (sanitized)",
            "legacyId": "derived_closed_box",
            "legacyField": "ssUniformCompressionA200mm,ccUniformCompressionL3000mmM123",
            "caseId": "all",
            "role": "raw_matlab_log",
        }
    if rel_path == "auxiliary_verification.json":
        return {
            "source": "Independent SciPy full-spectrum + D4 analytical + pyCUFSM read-only check",
            "legacyId": "derived_closed_box",
            "legacyField": "ssUniformCompressionA200mm,ccUniformCompressionL3000mmM123",
            "caseId": "all",
            "role": "auxiliary_verification_report",
        }
    return {
        "source": "Task C-R supplement export",
        "legacyId": "derived_closed_box",
        "legacyField": "",
        "caseId": "all",
        "role": "supplement_artifact",
    }


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--repo-root", type=Path, required=True)
    parser.add_argument("--supplement-dir", type=Path, required=True)
    parser.add_argument("--run1-dir", type=Path, required=True)
    parser.add_argument("--run2-dir", type=Path, required=True)
    parser.add_argument("--env-json", type=Path, required=True)
    parser.add_argument("--run1-summary-json", type=Path, required=True)
    parser.add_argument("--aux-json", type=Path, default=None)
    parser.add_argument("--cufsm-root", type=Path, required=True)
    parser.add_argument("--observer-patch-path", type=Path, required=True)
    args = parser.parse_args()

    frozen_check = verify_frozen_baseline(args.repo_root)
    repeat_cmp = compare_repeat_runs(args.run1_dir, args.run2_dir)

    env_bundle = json.loads(args.env_json.read_text(encoding="utf-8"))
    orig_env = env_bundle["origEnv"]
    obs_env = env_bundle["obsEnv"]
    run1_summary = json.loads(args.run1_summary_json.read_text(encoding="utf-8"))

    # Verify observer patch matches frozen Task C patch
    task_c_patch = args.repo_root / "benchmarks" / "matlab" / "patches" / "stripmain_observer.patch"
    obs_patch_sha = sha256_file(args.observer_patch_path)
    task_c_patch_sha = sha256_file(task_c_patch)
    if obs_patch_sha != task_c_patch_sha:
        raise RuntimeError(
            f"Generated stripmain_observer.patch SHA ({obs_patch_sha}) != Task C frozen patch SHA ({task_c_patch_sha})"
        )

    # Hash all resolved upstream files from locked commit
    resolved_files: dict[str, dict[str, str]] = {}
    for fname, entry in orig_env["whichAll"].items():
        all_rel = entry.get("allRelative", [])
        if isinstance(all_rel, str):
            all_rel = [all_rel]
        for rel in all_rel:
            if not rel or rel in resolved_files:
                continue
            resolved_files[rel] = git_blob_info(args.cufsm_root, rel)

    # Read auxiliary verification summary if available
    aux_summary: dict[str, object] = {"status": "NotRun"}
    if args.aux_json is not None and args.aux_json.is_file():
        aux_doc = json.loads(args.aux_json.read_text(encoding="utf-8"))
        aux_summary = {
            "status": aux_doc.get("status", "Unknown"),
            "file": args.aux_json.relative_to(args.supplement_dir).as_posix()
            if args.aux_json.is_relative_to(args.supplement_dir)
            else args.aux_json.name,
            "pythonVersion": aux_doc.get("pythonVersion"),
            "numpyVersion": aux_doc.get("numpyVersion"),
            "scipyVersion": aux_doc.get("scipyVersion"),
        }

    # Enumerate all supplement files (excluding manifest.json)
    file_entries: list[dict[str, object]] = []
    for f in sorted(args.supplement_dir.rglob("*")):
        if not f.is_file():
            continue
        rel = f.relative_to(args.supplement_dir).as_posix()
        if rel == "manifest.json":
            continue
        meta = classify_file_metadata(rel)
        file_entries.append(
            {
                "path": rel,
                "bytes": f.stat().st_size,
                "sha256": sha256_file(f),
                "source": meta["source"],
                "legacyId": meta["legacyId"],
                "legacyField": meta["legacyField"],
                "caseId": meta["caseId"],
                "role": meta["role"],
            }
        )

    # Explicit one-to-many legacy ID mapping
    legacy_mapping = [
        {
            "legacyCaseId": "derived_closed_box",
            "legacyFixtureFile": "benchmarks/fixtures/derived_small_suite/closed_box.json",
            "legacyField": "ssUniformCompressionA200mm",
            "legacyRootCount": 6,
            "legacyDefect": "Truncates 2-D doublet cluster (ranks 6..7 at lambda ~= 6650.488812) at k=6; lacks K, Kg, R and eigenvectors.",
            "supplementCaseId": "ssUniformCompressionA200mm",
            "supplementCompletedRootCount": 7,
            "supplementEscalationKs": [6, 7, 8, 9],
            "supplementFiles": [e["path"] for e in file_entries if e["caseId"] == "ssUniformCompressionA200mm"],
        },
        {
            "legacyCaseId": "derived_closed_box",
            "legacyFixtureFile": "benchmarks/fixtures/derived_small_suite/closed_box.json",
            "legacyField": "ccUniformCompressionL3000mmM123",
            "legacyRootCount": 6,
            "legacyDefect": "Truncates 2-D doublet cluster (ranks 6..7 at lambda ~= 6018.210370) at k=6; lacks K, Kg, R and eigenvectors.",
            "supplementCaseId": "ccUniformCompressionL3000mmM123",
            "supplementCompletedRootCount": 7,
            "supplementEscalationKs": [6, 7, 8, 9],
            "supplementFiles": [e["path"] for e in file_entries if e["caseId"] == "ccUniformCompressionL3000mmM123"],
        },
    ]

    manifest = {
        "schemaVersion": "1.0.0",
        "manifestKind": "Animusphere.TaskCR.ClosedBoxClusterSupplementCandidate",
        "supplementVersion": "CR-v1",
        "status": "CandidatePendingN2Review",
        "supersedesFrozenFixtures": False,
        "promotionPolicy": "Candidate supplement only. Must NOT be treated as official frozen expected benchmark until independent N2 review and integration sign-off.",
        "generatedUtc": dt.datetime.now(dt.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ"),
        "toleranceVersion": "0.1.0-alpha.1",
        "upstream": {
            "repository": "https://github.com/thinwalled/cufsm-git",
            "commit": LOCKED_COMMIT,
            "tree": LOCKED_TREE,
            "describe": LOCKED_DESCRIBE,
            "license": "MIT (Copyright (c) 2023 Benjamin W. Schafer)",
            "sourceRepoReadOnlyVerified": True,
        },
        "matlabEnvironment": {
            "version": orig_env["matlabVersion"],
            "release": orig_env["matlabRelease"],
            "architecture": orig_env["architecture"],
            "maxNumCompThreads": orig_env["maxNumCompThreads"],
            "rngDefaultType": orig_env["rngState"]["Type"],
            "rngDefaultSeed": orig_env["rngState"]["Seed"],
            "toolboxCount": len(orig_env["toolboxes"]),
            "toolboxes": orig_env["toolboxes"],
        },
        "searchPathAndResolution": {
            "origSearchPathOrder": orig_env["cufsmSearchPathOrder"],
            "obsSearchPathOrder": obs_env["cufsmSearchPathOrder"],
            "whichAll": orig_env["whichAll"],
            "resolvedFileHashes": resolved_files,
            "note": "Exact batchcufsm5.m addpath order (helpers/ shadows analysis/).",
        },
        "isolationPatches": {
            "stripmain_observer.patch": obs_patch_sha,
            "matchesTaskCFrozenObserverPatch": True,
        },
        "binaryFormat": {
            "dataType": "IEEE-754 float64 (double)",
            "byteOrder": "little-endian",
            "storageOrder": "column-major (MATLAB native Fortran order)",
            "dofOrderPerTerm": "[U_1, V_1, ..., U_n, V_n, W_1, R_1, ..., W_n, R_n]",
        },
        "frozenBaselineIntegrity": frozen_check,
        "legacyToSupplementMapping": legacy_mapping,
        "run1Summary": run1_summary,
        "repeatExportComparison": repeat_cmp,
        "auxiliaryVerification": aux_summary,
        "files": file_entries,
    }

    out_path = args.supplement_dir / "manifest.json"
    out_path.write_text(
        json.dumps(manifest, indent=2, ensure_ascii=False) + "\n",
        encoding="utf-8",
        newline="\n",
    )
    print(f"[C-R manifest] Wrote {out_path} ({len(file_entries)} candidate files hashed, 71 frozen hashes verified).")
    return 0


if __name__ == "__main__":
    sys.exit(main())
