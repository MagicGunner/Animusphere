#!/usr/bin/env python3
"""Build the master benchmarks/fixtures/manifest.json with full SHA-256 provenance."""

from __future__ import annotations

import argparse
import datetime as dt
import hashlib
import json
from pathlib import Path
import subprocess
import sys

LOCKED_COMMIT = "ab449cef8d05bb489df591d2e5b4e74571a793f5"
LOCKED_TREE = "9c786d418b4cd577215898c043a4c9737062db7b"
LOCKED_DESCRIBE = "v5.70-13-gab449ce"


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
    sha_blob = hashlib.sha256(blob_bytes).hexdigest()
    sha_lf = hashlib.sha256(blob_bytes.replace(b"\r\n", b"\n")).hexdigest()
    return {
        "sha256UpstreamBlob": sha_blob,
        "sha256LfNormalized": sha_lf,
        "upstreamBlobBytes": str(len(blob_bytes)),
    }


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--fixtures-dir", type=Path, required=True)
    parser.add_argument("--orig-env-json", type=Path, required=True)
    parser.add_argument("--obs-env-json", type=Path, required=True)
    parser.add_argument("--summary-json", type=Path, required=True)
    parser.add_argument("--cufsm-root", type=Path, required=True)
    parser.add_argument("--patches-dir", type=Path, required=True)
    args = parser.parse_args()

    orig_env = json.loads(args.orig_env_json.read_text(encoding="utf-8"))
    obs_env = json.loads(args.obs_env_json.read_text(encoding="utf-8"))
    summary = json.loads(args.summary_json.read_text(encoding="utf-8"))

    # Compute canonical SHA-256 of every resolved upstream .m file from locked Git blob (read-only)
    resolved_files: dict[str, dict[str, str]] = {}
    for fname, entry in orig_env["whichAll"].items():
        all_rel = entry.get("allRelative", [])
        if isinstance(all_rel, str):
            all_rel = [all_rel]
        for rel in all_rel:
            if not rel or rel in resolved_files:
                continue
            resolved_files[rel] = git_blob_info(args.cufsm_root, rel)

    # Hash patches in benchmarks/matlab/patches
    patch_hashes: dict[str, str] = {}
    if args.patches_dir.is_dir():
        for p in sorted(args.patches_dir.glob("*.patch")):
            patch_hashes[p.name] = sha256_file(p)

    # Enumerate all fixture files under benchmarks/fixtures (excluding manifest.json itself)
    fixture_files: list[dict[str, object]] = []
    for f in sorted(args.fixtures_dir.rglob("*")):
        if not f.is_file():
            continue
        rel = f.relative_to(args.fixtures_dir).as_posix()
        if rel == "manifest.json":
            continue
        fixture_files.append(
            {
                "path": rel,
                "bytes": f.stat().st_size,
                "sha256": sha256_file(f),
            }
        )

    manifest = {
        "schemaVersion": "1.0.0",
        "manifestKind": "Animusphere.TaskC.MatlabBenchmarks",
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
            "note": (
                "batchcufsm5.m adds analysis before helpers using default addpath (prepend), "
                "so helpers/ shadows analysis/ for cutwp_prop2, doubler, shapef, stresgen, yieldMP. "
                "Note that orig_copy/examples/batchcufsm5.m had line 24 patched to point to the "
                "isolated copy; its unmodified upstream blob hash is audited by reference/manifests/audit.py."
            ),
        },
        "isolationPatches": patch_hashes,
        "unitProvenance": {
            "officialBatchcufsm5Units": {
                "length": "in",
                "force": "kip",
                "stressAndModulus": "ksi",
                "moment": "kip*in",
                "evidence": [
                    "interface/template.m:60-61,164-182 (kip&in. vs N&mm toggles)",
                    "helpers/templatecalc.m:176-180 (kipin==1 -> E=29500, else E=203000)",
                    "interface/loading.m:48-55 (E<30000 -> fy=50 ksi; E>199000 -> fy=345 MPa)",
                    "examples/batchcufsm5.m:56,101 (E=29500, G=11346.15 rounded, fy=50)",
                ],
                "roundedShearModulusNote": (
                    "batchcufsm5.m specifies G=11346.15 instead of 29500/(2*(1+0.3))=11346.153846153846. "
                    "Benchmarks preserve exact upstream G without recomputing from E and nu."
                ),
            },
            "siConversionFactorsExact": {
                "inchToMm": 25.4,
                "kipToN": 4448.2216152605,
                "ksiToMPa": 4448.2216152605 / (25.4 * 25.4),
                "basis": "Exact SI definitions: 1 in = 25.4 mm, 1 lb = 0.45359237 kg, g_n = 9.80665 m/s^2",
            },
        },
        "binaryFormat": {
            "dataType": "IEEE-754 float64 (double)",
            "byteOrder": "little-endian",
            "storageOrder": "column-major (MATLAB native Fortran order)",
            "dofOrderPerTerm": "[U_1, V_1, ..., U_n, V_n, W_1, R_1, ..., W_n, R_n]",
        },
        "verificationSummary": summary,
        "cases": [
            {
                "caseId": "official_batchcufsm5",
                "caseKind": "Official",
                "status": "Passed",
                "directory": "official_batchcufsm5",
                "description": (
                    "Official examples/batchcufsm5.m reproduced in isolated copy (scalar path ifVec=false, "
                    "19 nodes, 18 strips after doubler, uniform axial compression +50 ksi, 100 S-S half-wavelengths 1..1000 in, neigs=10)."
                ),
            },
            {
                "caseId": "derived_asymmetric_z_a01",
                "caseKind": "Derived",
                "status": "DiscrepancyPreservedForReview",
                "directory": "derived_asymmetric_z_a01",
                "description": (
                    "Asymmetric lipped Z-section (Ixz != 0, theta != 0) comparing helpers/stresgen.m vs analysis/stresgen.m "
                    "M11 sign, theta radians vs degrees handling, MxxtoM11 consistency, and exact midline force/moment back-integration."
                ),
            },
            {
                "caseId": "derived_bc_multiterm",
                "caseKind": "Derived",
                "status": "Passed",
                "directory": "derived_small_suite",
                "description": (
                    "10-node open channel under S-S, C-C, S-C with consecutive [1,2,3] and sparse [1,3,5] longitudinal terms, "
                    "exporting BC_I1_5 integrals, assembled K/Kg, eigenvalues, and modes."
                ),
            },
            {
                "caseId": "derived_pure_bending_indefinite",
                "caseKind": "Derived",
                "status": "Passed",
                "directory": "derived_small_suite",
                "description": (
                    "10-node open channel under pure Mxx bending (indefinite Kg with tension and compression), "
                    "comparing upstream eigs against full eig(Kff, Kgff) QZ spectrum."
                ),
            },
            {
                "caseId": "derived_closed_box",
                "caseKind": "Derived",
                "status": "Passed",
                "directory": "derived_small_suite",
                "description": (
                    "Single-cell closed 170x170x4 mm box (SI units) verifying cutwp_prop2 closed-section J and NaN fields "
                    "(Xs, Ys, Cw, B1, B2, w) plus S-S and C-C buckling load factors."
                ),
            },
        ],
        "files": fixture_files,
    }

    out_path = args.fixtures_dir / "manifest.json"
    out_path.write_text(
        json.dumps(manifest, indent=2, ensure_ascii=False) + "\n",
        encoding="utf-8",
        newline="\n",
    )
    print(f"Wrote {out_path} ({len(fixture_files)} fixture files hashed).")
    return 0


if __name__ == "__main__":
    sys.exit(main())
