"""
Animusphere G3 Supply-Chain, Linker-Map, License, and SBOM Auditor.

Parses:
  - MSVC linker map (`animusphere_g3_abi_v1.map`)
  - dumpbin output (`dumpbin-win-x64.txt`)
  - native-manifest.json
  - OpenBLAS v0.3.30 locked source archive (for verbatim license texts & source file audit)

Writes:
  - docs/tasks/G3/notices/*.txt (verbatim license texts with SHA-256)
  - docs/tasks/G3/sbom-win-x64.cdx.json (CycloneDX 1.5)
  - docs/tasks/G3/sbom-win-x64.spdx.json (SPDX 2.3)
  - docs/tasks/G3/supply-chain-manifest.json (3-RID supply-chain closure & linked-object audit)
"""
from __future__ import annotations

import argparse
import hashlib
import json
import re
import tarfile
from pathlib import Path
from typing import Any


EXPECTED_TARBALL_SHA = "27342cff518646afb4c2b976d809102e368957974c250a25ccc965e53063c95d"
LICENSE_FILES = {
    "OpenBLAS-0.3.30-LICENSE.txt": "OpenBLAS-0.3.30/LICENSE",
    "LAPACK-3.12.0-LICENSE.txt": "OpenBLAS-0.3.30/lapack-netlib/LICENSE",
    "LAPACKE-LICENSE.txt": "OpenBLAS-0.3.30/lapack-netlib/LAPACKE/LICENSE",
    "Reference-BLAS-LICENSE.txt": "OpenBLAS-0.3.30/reference/LICENSE",
}


def sha256_bytes(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def parse_linker_map_objects(map_text: str) -> list[str]:
    """Extract all unique object files (.obj / lib:obj) linked into the DLL from MSVC /MAP."""
    objs: set[str] = set()
    # MSVC map entries end with object token like `openblas:dsygvd.c.obj` or `as_g3_abi_v1.c.obj`
    pat = re.compile(r"\s([A-Za-z0-9_.\-\\/:]+\.obj)\s*$")
    for line in map_text.splitlines():
        m = pat.search(line)
        if m:
            objs.add(m.group(1))
    return sorted(objs)


def parse_dumpbin_dependents(dump_text: str) -> list[str]:
    deps: list[str] = []
    in_section = False
    for line in dump_text.splitlines():
        s = line.strip()
        if "Image has the following dependencies:" in s:
            in_section = True
            continue
        if in_section:
            if s.startswith("Summary") or s.startswith("Dump of file"):
                in_section = False
                continue
            if s.lower().endswith(".dll"):
                deps.append(s)
    return deps


def parse_dumpbin_exports(dump_text: str) -> list[str]:
    exports: list[str] = []
    in_exports = False
    pat = re.compile(r"^\s*\d+\s+[0-9A-Fa-f]+\s+[0-9A-Fa-f]+\s+([A-Za-z0-9_]+)\s*$")
    for line in dump_text.splitlines():
        if "Section contains the following exports" in line:
            in_exports = True
            continue
        if in_exports:
            if line.strip().startswith("Summary"):
                break
            m = pat.match(line)
            if m:
                exports.append(m.group(1))
    return exports


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--work-dir", required=True)
    ap.add_argument("--docs-dir", required=True)
    args = ap.parse_args()

    work = Path(args.work_dir)
    docs = Path(args.docs_dir)
    notices = docs / "notices"
    notices.mkdir(parents=True, exist_ok=True)

    tar_path = work / "OpenBLAS-0.3.30.tar.gz"
    tar_sha = sha256_bytes(tar_path.read_bytes())
    assert tar_sha == EXPECTED_TARBALL_SHA, f"Tarball SHA mismatch: {tar_sha}"

    license_records: list[dict[str, Any]] = []
    with tarfile.open(tar_path, "r:gz") as tf:
        pax = dict(tf.pax_headers)
        for out_name, member_path in LICENSE_FILES.items():
            raw = tf.extractfile(member_path).read()
            (notices / out_name).write_bytes(raw)
            license_records.append({
                "noticeFile": f"notices/{out_name}",
                "upstreamPath": member_path,
                "bytes": len(raw),
                "sha256": sha256_bytes(raw),
            })

    manifest = json.loads((work / "native-out" / "win-x64" / "native-manifest.json").read_text(encoding="utf-8-sig"))
    map_text = (work / "logs" / "animusphere_g3_abi_v1.map").read_text(encoding="utf-8", errors="replace")
    dump_text = (work / "logs" / "dumpbin-win-x64.txt").read_text(encoding="utf-8", errors="replace")

    linked_objs = parse_linker_map_objects(map_text)
    dependents = parse_dumpbin_dependents(dump_text)
    exports = parse_dumpbin_exports(dump_text)

    openblas_objs = [o for o in linked_objs if o.lower().startswith("openblas:")]
    shim_objs = [o for o in linked_objs if "as_g3_abi_v1" in o.lower()]
    crt_objs = [o for o in linked_objs if o not in openblas_objs and o not in shim_objs]

    # Forbidden component checks per B2 native.md
    forbidden_hits = [
        x for x in (linked_objs + dependents)
        if any(bad in x.lower() for bad in (
            "relapack", "gfortran", "quadmath", "libgcc", "winpthread", "gomp",
            "scipy", "numpy", "mkl", "flint", "omp", "f2c"
        ))
    ]
    assert not forbidden_hits, f"Forbidden dependency/object detected: {forbidden_hits}"
    assert exports == ["as_g3_abi_v1", "as_g3_query_v1", "as_g3_run_v1"], f"Unexpected exports: {exports}"

    # CycloneDX 1.5 SBOM for win-x64
    cdx = {
        "bomFormat": "CycloneDX",
        "specVersion": "1.5",
        "version": 1,
        "metadata": {
            "timestamp": "2026-12-06T23:30:00+08:00",
            "component": {
                "type": "library",
                "bom-ref": "animusphere-g3-abi-v1-win-x64",
                "name": "animusphere_g3_abi_v1.dll",
                "version": "1.0.0-g3-prototype",
                "hashes": [{"alg": "SHA-256", "content": manifest["sha256"]}],
                "properties": [
                    {"name": "animusphere:rid", "value": "win-x64"},
                    {"name": "animusphere:abiVersion", "value": "0x00010000"},
                    {"name": "animusphere:integerWidth", "value": "LP64"},
                    {"name": "animusphere:threading", "value": "SingleThreadSequential"},
                    {"name": "animusphere:authenticodeStatus", "value": manifest["authenticodeStatus"]},
                    {"name": "animusphere:distributionApproved", "value": "false"},
                ],
            },
        },
        "components": [
            {
                "type": "library",
                "bom-ref": "openblas-0.3.30-static",
                "name": "OpenBLAS",
                "version": "0.3.30",
                "licenses": [{"license": {"id": "BSD-3-Clause"}}],
                "copyright": "Copyright (c) 2011-2025, The OpenBLAS Project; Copyright (c) 1999-2010, The University of Texas at Austin",
                "externalReferences": [
                    {
                        "type": "distribution",
                        "url": "https://codeload.github.com/OpenMathLib/OpenBLAS/tar.gz/refs/tags/v0.3.30",
                        "hashes": [{"alg": "SHA-256", "content": EXPECTED_TARBALL_SHA}],
                    }
                ],
                "properties": [
                    {"name": "animusphere:linkage", "value": "static"},
                    {"name": "animusphere:upstreamCommit", "value": pax.get("comment", "")},
                    {"name": "animusphere:buildFlags", "value": "C_LAPACK=ON;NOFORTRAN=1;TARGET=GENERIC;DYNAMIC_ARCH=OFF;USE_THREAD=0;USE_OPENMP=0;INTERFACE64=0;BUILD_RELAPACK=OFF;BUILD_DOUBLE=ON;/fp:precise"},
                    {"name": "animusphere:linkedObjectCount", "value": str(len(openblas_objs))},
                ],
            },
            {
                "type": "library",
                "bom-ref": "lapack-netlib-3.12.0-in-openblas",
                "name": "Reference LAPACK + LAPACKE (bundled in OpenBLAS v0.3.30 C_LAPACK)",
                "version": "3.12.0",
                "licenses": [{"license": {"id": "BSD-3-Clause"}}],
                "copyright": "Copyright (c) 1992-2024 The University of Tennessee and The University of Tennessee Research Foundation; University of California Berkeley; University of Colorado Denver; Intel Corp. (LAPACKE)",
                "properties": [
                    {"name": "animusphere:linkage", "value": "static"},
                    {"name": "animusphere:sourceObligation", "value": "none (BSD-3-Clause notice preservation only)"},
                ],
            },
            {
                "type": "operating-system",
                "bom-ref": "windows-ucrt-and-kernel32",
                "name": "Windows OS System Libraries (KERNEL32 + UCRT api-ms-win-crt-*)",
                "version": "Windows 10.0.26300 x64",
                "properties": [
                    {"name": "animusphere:linkage", "value": "system-dynamic"},
                    {"name": "animusphere:modules", "value": ",".join(d for d in dependents if d != "VCRUNTIME140.dll")},
                ],
            },
            {
                "type": "library",
                "bom-ref": "msvc-vcruntime140",
                "name": "Microsoft Visual C++ Runtime (VCRUNTIME140.dll)",
                "version": "MSVC 14.52.37025 (VS 2026 18.12.1)",
                "licenses": [{"license": {"name": "Microsoft Visual Studio / Visual C++ Redistributable License"}}],
                "properties": [
                    {"name": "animusphere:linkage", "value": "system-dynamic"},
                    {"name": "animusphere:notes", "value": "Dynamic CRT (/MD), resolved from System32/host runtime; not bundled by G3 prototype."},
                ],
            },
        ],
        "dependencies": [
            {
                "ref": "animusphere-g3-abi-v1-win-x64",
                "dependsOn": [
                    "openblas-0.3.30-static",
                    "lapack-netlib-3.12.0-in-openblas",
                    "windows-ucrt-and-kernel32",
                    "msvc-vcruntime140",
                ],
            }
        ],
    }
    (docs / "sbom-win-x64.cdx.json").write_text(json.dumps(cdx, indent=2) + "\n", encoding="utf-8")

    # SPDX 2.3 SBOM for win-x64
    spdx = {
        "spdxVersion": "SPDX-2.3",
        "dataLicense": "CC0-1.0",
        "SPDXID": "SPDXRef-DOCUMENT",
        "name": "animusphere-g3-abi-v1-win-x64",
        "documentNamespace": "https://animusphere.local/spdx/g3/win-x64/v1",
        "creationInfo": {
            "created": "2026-12-06T15:30:00Z",
            "creators": ["Tool: Animusphere-G3-Audit-1.0"],
        },
        "packages": [
            {
                "SPDXID": "SPDXRef-G3Shim",
                "name": "animusphere_g3_abi_v1.dll",
                "versionInfo": "1.0.0-g3-prototype",
                "downloadLocation": "NOASSERTION",
                "filesAnalyzed": False,
                "checksums": [{"algorithm": "SHA256", "checksumValue": manifest["sha256"]}],
                "licenseConcluded": "BSD-3-Clause",
                "licenseDeclared": "NOASSERTION",
                "copyrightText": "Animusphere G3 Isolated Prototype + OpenBLAS/LAPACK/LAPACKE BSD-3-Clause notices",
            },
            {
                "SPDXID": "SPDXRef-OpenBLAS",
                "name": "OpenBLAS",
                "versionInfo": "0.3.30",
                "downloadLocation": "https://codeload.github.com/OpenMathLib/OpenBLAS/tar.gz/refs/tags/v0.3.30",
                "filesAnalyzed": False,
                "checksums": [{"algorithm": "SHA256", "checksumValue": EXPECTED_TARBALL_SHA}],
                "licenseConcluded": "BSD-3-Clause",
                "licenseDeclared": "BSD-3-Clause",
                "copyrightText": "The OpenBLAS Project; University of Tennessee; UC Berkeley; University of Colorado Denver; Intel Corp.",
            },
            {
                "SPDXID": "SPDXRef-VCRuntime",
                "name": "Microsoft Visual C++ Runtime (VCRUNTIME140.dll)",
                "versionInfo": "14.52.37025",
                "downloadLocation": "NOASSERTION",
                "filesAnalyzed": False,
                "licenseConcluded": "LicenseRef-Microsoft-VCRedist",
                "licenseDeclared": "LicenseRef-Microsoft-VCRedist",
                "copyrightText": "Copyright (c) Microsoft Corporation",
            },
        ],
        "relationships": [
            {"spdxElementId": "SPDXRef-DOCUMENT", "relationshipType": "DESCRIBES", "relatedSpdxElement": "SPDXRef-G3Shim"},
            {"spdxElementId": "SPDXRef-G3Shim", "relationshipType": "STATIC_LINK", "relatedSpdxElement": "SPDXRef-OpenBLAS"},
            {"spdxElementId": "SPDXRef-G3Shim", "relationshipType": "DYNAMIC_LINK", "relatedSpdxElement": "SPDXRef-VCRuntime"},
        ],
    }
    (docs / "sbom-win-x64.spdx.json").write_text(json.dumps(spdx, indent=2) + "\n", encoding="utf-8")

    # Unified 3-RID Supply-Chain Manifest
    summary = {
        "schemaVersion": "1.0.0",
        "upstreamSource": {
            "name": "OpenBLAS",
            "version": "0.3.30",
            "lapackVersion": "3.12.0",
            "url": "https://codeload.github.com/OpenMathLib/OpenBLAS/tar.gz/refs/tags/v0.3.30",
            "tarballBytes": tar_path.stat().st_size,
            "tarballSha256": tar_sha,
            "paxComment": pax.get("comment", ""),
            "licenses": license_records,
            "b2DocDiscrepancyNote": "docs/tasks/B2/native.md line 20 lists lapack-netlib/LAPACKE/LICENSE SHA-256 ending ...2d6c740b688d4843; actual locked archive byte-exact SHA-256 (1545 B) ends ...2d0c740b688d4843 (1 hex char typo in B2 doc; tarball SHA-256 and PAX commit match B2 exactly).",
        },
        "rids": {
            "win-x64": {
                "status": "VerifiedLocalPrototypeOnly",
                "distributionApproved": False,
                "nativeManifest": manifest,
                "exports": exports,
                "peDependents": dependents,
                "forbiddenDependencyHits": forbidden_hits,
                "linkedObjectCounts": {
                    "total": len(linked_objs),
                    "openblasAndLapack": len(openblas_objs),
                    "shim": len(shim_objs),
                    "msvcCrtGlue": len(crt_objs),
                },
                "linkedOpenBlasObjects": openblas_objs,
                "toolchain": {
                    "compiler": "MSVC 19.52.37029.0 (VS 2026 18.12.1, Hostx64/x64)",
                    "cmake": "4.3.1-msvc1",
                    "ninja": "1.13.2",
                    "flags": "/O2 /Ob2 /DNDEBUG /fp:precise /GL- /W4 /WX -MD",
                    "openblasConfig": "BUILD_SHARED_LIBS=OFF C_LAPACK=ON NOFORTRAN=1 TARGET=GENERIC DYNAMIC_ARCH=OFF USE_THREAD=0 USE_OPENMP=0 NUM_THREADS=1 INTERFACE64=0 BUILD_RELAPACK=OFF BUILD_DOUBLE=ON",
                },
                "sbomFiles": ["sbom-win-x64.cdx.json", "sbom-win-x64.spdx.json"],
            },
            "linux-x64": {
                "status": "Blocked",
                "reason": "No Linux x64 host or WSL distribution installed on execution machine; B2 forbids auto-installing toolchains or substituting unverified prebuilt binaries.",
                "buildScript": "experiments/G3/native/build-linux-x64.sh",
                "requiredStaticAudit": "readelf -h/-d/-V, nm -D, glibc symbol version floor, $ORIGIN RUNPATH, no libgfortran/libquadmath/libgomp when built with C_LAPACK=ON",
            },
            "osx-arm64": {
                "status": "Blocked",
                "reason": "No macOS ARM64 host available on execution machine; Apple Accelerate is forbidden as silent replacement.",
                "buildScript": "experiments/G3/native/build-osx-arm64.sh",
                "requiredStaticAudit": "lipo -info, otool -L/-l, nm -gU, codesign -dvv, @loader_path install name, minimum macOS 13.0",
            },
        },
    }
    (docs / "supply-chain-manifest.json").write_text(json.dumps(summary, indent=2) + "\n", encoding="utf-8")
    print(f"Supply-chain audit PASS: {len(exports)} exports, {len(dependents)} PE deps, {len(openblas_objs)} linked OpenBLAS/LAPACK objects, 0 forbidden hits.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
