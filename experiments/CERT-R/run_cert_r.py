"""
Animusphere CERT-R Blind Benchmark & Verification Runner.

Executes four self-contained verification stages and writes large outputs to `--out`:
  1. CERT-R full counterexample & boundary cluster suite (`test_cert_r.py`, 48 cases + primitives)
  2. Blind online certification of all 179 G2 archived matrix pairs (`<archive>/in/*.mat`)
     within B2 budget (240 order, 512 MiB RSS ceiling, 120 s timeout, 288-bit ball cap)
  3. Blind online certification of all 10 actual Task J assembled matrices (`<j_dir>/j_manifest.json`),
     including full raw-bytes certification of `J_Box_CC_UniformComp_L3000` (low-end, complete
     clusters, full spectrum, original residuals, SVD ranks & subspaces) plus a separately-labeled
     symmetrized reference check that NEVER overwrites the original pair.
  4. Detailed JSON report for `J_Box_CC_UniformComp_L3000` raw bytes & G3 diagnostic payload.

Blindness invariant:
  Passes ONLY raw (K, G, request, budget) to `certifier_r.certify_pencil`.
  NEVER reads `<archive>/cert`, `<archive>/scored`, or `docs/tasks/G2/inventory.csv`.
"""
from __future__ import annotations

import argparse
import csv
import json
import os
import sys
import time
from collections import Counter
from concurrent.futures import ProcessPoolExecutor
from dataclasses import asdict
from pathlib import Path
from typing import Any

import numpy as np
import psutil
import scipy.linalg as la
from scipy.io import loadmat

HERE = Path(__file__).resolve().parent
if str(HERE) not in sys.path:
    sys.path.insert(0, str(HERE))

from certifier_r import CertBudget, CertResult, certify_pencil, homogeneous_residual, lapack_info  # noqa: E402
from g3_adapter import certify_from_raw_bytes, format_g3_diagnostic_record  # noqa: E402
from test_cert_r import run_all_tests  # noqa: E402


def _result_to_row(name: str, res: CertResult) -> dict[str, Any]:
    first_lam = (
        float(res.published_lambdas[0])
        if (res.published_lambdas is not None and len(res.published_lambdas) > 0)
        else ""
    )
    last_lam = (
        float(res.published_lambdas[-1])
        if (res.published_lambdas is not None and len(res.published_lambdas) > 0)
        else ""
    )
    ldl_verified = sum(1 for c in res.ldl_inertia_checks if c.get("verified"))
    return {
        "name": name,
        "order": res.order,
        "request": res.request,
        "k_sha256": res.k_sha256,
        "g_sha256": res.g_sha256,
        "symmetry_class": res.symmetry_class,
        "k_asym_rel": f"{res.k_asym_rel:.3e}",
        "g_asym_rel": f"{res.g_asym_rel:.3e}",
        "blocks": ";".join(str(x) for x in res.block_orders),
        "status": res.status,
        "highest_tier": res.highest_tier,
        "route": res.route_summary,
        "pos": res.pos_count,
        "neg": res.neg_count,
        "inf": res.inf_count,
        "floor": res.floor_count,
        "published": res.published_count,
        "first_lambda": first_lam,
        "last_lambda": last_lam,
        "max_right_res": f"{res.max_right_residual:.3e}" if np.isfinite(res.max_right_residual) else "",
        "max_left_res": f"{res.max_left_residual:.3e}" if np.isfinite(res.max_left_residual) else "",
        "max_pub_res": f"{res.max_published_residual:.3e}" if np.isfinite(res.max_published_residual) else "",
        "max_pub_left_res": (
            f"{res.max_published_left_residual:.3e}" if np.isfinite(res.max_published_left_residual) else ""
        ),
        "min_svd_ratio": f"{res.min_cluster_svd_ratio:.3e}" if np.isfinite(res.min_cluster_svd_ratio) else "",
        "max_dk_sin_theta": f"{res.max_dk_sin_theta:.3e}" if np.isfinite(res.max_dk_sin_theta) else "",
        "schur_min_sep": f"{res.schur_min_sep:.3e}" if np.isfinite(res.schur_min_sep) else "",
        "ldl_checks_verified": ldl_verified,
        "attempts": len(res.attempts),
        "elapsed_ms": round(res.elapsed_ms, 3),
        "peak_wset_bytes": res.peak_wset_bytes,
        "rss_bytes": res.rss_bytes,
        "reason": res.reason,
    }


def _save_cert_npz(path: Path, res: CertResult) -> None:
    save_dict: dict[str, Any] = {
        "status": res.status,
        "reason": res.reason,
        "route": res.route_summary,
        "highest_tier": res.highest_tier,
        "k_sha256": res.k_sha256,
        "g_sha256": res.g_sha256,
        "symmetry_class": res.symmetry_class,
        "pos_count": res.pos_count,
        "neg_count": res.neg_count,
        "inf_count": res.inf_count,
        "floor_count": res.floor_count,
        "published_count": res.published_count,
        "elapsed_ms": res.elapsed_ms,
        "peak_wset_bytes": res.peak_wset_bytes,
        "rss_bytes": res.rss_bytes,
        "components_json": json.dumps([c.to_summary_dict() for c in res.components]),
        "clusters_json": json.dumps([asdict(c) for c in res.published_clusters]),
        "attempts_json": json.dumps([asdict(a) for a in res.attempts]),
    }
    if res.published_lambdas is not None:
        save_dict["published_lambdas"] = res.published_lambdas
    if res.published_vectors is not None:
        save_dict["published_vectors"] = res.published_vectors
    if res.published_left_vectors is not None:
        save_dict["published_left_vectors"] = res.published_left_vectors
    if res.full_lambdas is not None:
        save_dict["full_lambdas"] = res.full_lambdas
    if res.full_right_vectors is not None:
        save_dict["full_right_vectors"] = res.full_right_vectors
    if res.full_left_vectors is not None:
        save_dict["full_left_vectors"] = res.full_left_vectors
    np.savez(path, **save_dict)


def _worker_certify_mat(args: tuple[str, str, int]) -> dict[str, Any]:
    os.environ["OPENBLAS_NUM_THREADS"] = "1"
    os.environ["OMP_NUM_THREADS"] = "1"
    mat_path_s, out_npz_dir_s, timeout_s = args
    mat_path = Path(mat_path_s)
    d = loadmat(mat_path)
    K = np.asarray(d["K"], dtype=np.float64)
    G = np.asarray(d["G"], dtype=np.float64)
    req = int(d["count"].item())
    res = certify_pencil(K, G, req, CertBudget(timeout_s=float(timeout_s)))
    if out_npz_dir_s:
        _save_cert_npz(Path(out_npz_dir_s) / f"{mat_path.stem}.npz", res)
    return _result_to_row(mat_path.stem, res)


def _write_csv(path: Path, rows: list[dict[str, Any]]) -> None:
    if not rows:
        return
    with path.open("w", encoding="utf-8", newline="") as f:
        w = csv.DictWriter(f, fieldnames=list(rows[0].keys()))
        w.writeheader()
        w.writerows(rows)


def run_j_inputs(j_dir: Path, out_dir: Path) -> tuple[list[dict[str, Any]], dict[str, Any]]:
    manifest = json.loads((j_dir / "j_manifest.json").read_text(encoding="utf-8"))
    j_npz = out_dir / "j_cert"
    j_npz.mkdir(parents=True, exist_ok=True)
    rows: list[dict[str, Any]] = []
    jbox_report: dict[str, Any] = {}

    for item in manifest:
        name = item["Name"]
        n = int(item["Order"])
        req = int(item["Request"])
        k_bytes = (j_dir / item["KFile"]).read_bytes()
        g_bytes = (j_dir / item["KgFile"]).read_bytes()

        # Certify directly from raw unmodified bytes via G3 adapter (zero symmetrization)
        res = certify_from_raw_bytes(k_bytes, g_bytes, order=n, request=req, storage_order="row_major", budget=CertBudget())
        assert res.k_sha256 == item["KSha256RowMajor"], f"K hash mismatch on {name}"
        assert res.g_sha256 == item["KgSha256RowMajor"], f"Kg hash mismatch on {name}"

        _save_cert_npz(j_npz / f"{name}.npz", res)
        row = _result_to_row(name, res)
        row["description"] = item["Description"]
        rows.append(row)
        print(
            f"  [J] {name:34s} n={n:3d} sym={res.symmetry_class:15s} "
            f"status={res.status:16s} tier={res.highest_tier:6s} "
            f"pos/neg/inf={res.pos_count}/{res.neg_count}/{res.inf_count} pub={res.published_count} "
            f"({res.elapsed_ms:.1f}ms)",
            flush=True,
        )

        # Dedicated deep report for J_Box_CC_UniformComp_L3000 raw bytes + separate symmetrized contrast
        if name == "J_Box_CC_UniformComp_L3000":
            K = np.frombuffer(k_bytes, dtype="<f8").reshape((n, n)).copy()
            G = np.frombuffer(g_bytes, dtype="<f8").reshape((n, n)).copy()
            # Separately-labeled symmetrized version for contrast ONLY (never overwrites raw pair!)
            Ks = 0.5 * (K + K.T)
            Gs = 0.5 * (G + G.T)
            res_s = certify_pencil(Ks, Gs, req, CertBudget())
            _save_cert_npz(j_npz / f"sym_{name}.npz", res_s)
            row_s = _result_to_row(f"sym_{name}", res_s)
            row_s["description"] = f"Separately-labeled (A+A^T)/2 contrast copy of {name} (raw pair NOT overwritten)"
            rows.append(row_s)

            # Full-spectrum rank & original-coordinate residuals on raw bytes
            full_diag: dict[str, Any] = {}
            if res.status == "Certified" and res.full_lambdas is not None and res.full_right_vectors is not None and res.full_left_vectors is not None:
                ord_full = np.argsort(res.full_lambdas)
                fl = res.full_lambdas[ord_full]
                fr = res.full_right_vectors[:, ord_full]
                fl_v = res.full_left_vectors[:, ord_full]
                fr = fr / np.linalg.norm(fr, axis=0, keepdims=True)
                fl_v = fl_v / np.linalg.norm(fl_v, axis=0, keepdims=True)
                rr_full = homogeneous_residual(K, G, fl, fr)
                rl_full = homogeneous_residual(K.T, G.T, fl, fl_v)
                s_all = la.svdvals(fr)

                # Compare raw certified published prefix against separately-labeled symmetrized contrast
                contrast: dict[str, Any] = {}
                if res_s.status == "Certified" and res.published_lambdas is not None and res_s.published_lambdas is not None:
                    assert res.published_vectors is not None and res_s.published_vectors is not None
                    rel_diff = float(np.max(np.abs(res.published_lambdas / res_s.published_lambdas - 1.0)))
                    cluster_angles = []
                    for cl in res.published_clusters:
                        idxs = [m - 1 for m in cl.mode_indices_1based]
                        va = res.published_vectors[:, idxs]
                        vb = res_s.published_vectors[:, idxs]
                        wa, _, _ = la.svd(va, full_matrices=False)
                        wb, _, _ = la.svd(vb, full_matrices=False)
                        ang = float(np.arcsin(min(1.0, float(la.norm(wb - wa @ (wa.T @ wb), 2)))))
                        cluster_angles.append({
                            "modes_1based": cl.mode_indices_1based,
                            "principal_angle_rad": ang,
                        })
                    contrast = {
                        "sym_k_sha256": res_s.k_sha256,
                        "sym_g_sha256": res_s.g_sha256,
                        "sym_status": res_s.status,
                        "sym_published_count": res_s.published_count,
                        "max_rel_lambda_diff_raw_vs_sym": rel_diff,
                        "cluster_subspace_angles_raw_vs_sym": cluster_angles,
                    }

                full_diag = {
                    "full_spectrum_count": int(len(fl)),
                    "full_spectrum_lambda_min": float(fl[0]),
                    "full_spectrum_lambda_max": float(fl[-1]),
                    "full_spectrum_max_right_residual_raw": float(np.max(rr_full)),
                    "full_spectrum_max_left_residual_raw": float(np.max(rl_full)),
                    "full_spectrum_right_eigenvector_matrix_svd_ratio": float(s_all[-1] / s_all[0]),
                    "full_spectrum_right_eigenvector_numeric_rank": int(np.sum(s_all > 1e-12 * s_all[0])),
                    "lowest_12_lambdas_raw": [float(v) for v in fl[:12]],
                    "symmetrized_contrast_separate": contrast,
                }

            jbox_report = {
                "raw_diagnostic": format_g3_diagnostic_record(res),
                "full_spectrum_verification": full_diag,
            }

    return rows, jbox_report


def main() -> int:
    ap = argparse.ArgumentParser(description="Animusphere CERT-R Blind Benchmark Runner")
    ap.add_argument("--archive", required=True, help="Read-only G2 evidence archive root (containing in/*.mat)")
    ap.add_argument("--j-dir", required=True, help="Exported Task J matrices directory (containing j_manifest.json)")
    ap.add_argument("--out", required=True, help="External output directory for CERT-R run artifacts")
    ap.add_argument("--workers", type=int, default=3, help="Bounded worker process count for 179-pair run (default 3)")
    args = ap.parse_args()

    archive_in = Path(args.archive) / "in"
    j_dir = Path(args.j_dir)
    out_dir = Path(args.out)
    out_dir.mkdir(parents=True, exist_ok=True)
    cert_out_dir = out_dir / "blind_179"
    cert_out_dir.mkdir(parents=True, exist_ok=True)

    print("=== Stage 1: CERT-R Boundary Cluster, Scale, Ordering, Chain & Counterexample Suite ===", flush=True)
    prim, ce_reports = run_all_tests()
    ce_passed = sum(1 for r in ce_reports if r.passed)
    print(f"Primitives verified: {prim}")
    print(f"CERT-R tests passed: {ce_passed}/{len(ce_reports)}", flush=True)
    assert ce_passed == len(ce_reports), "CERT-R test suite failed!"
    _write_csv(out_dir / "cert_r_tests.csv", [asdict(r) for r in ce_reports])
    (out_dir / "primitives.json").write_text(json.dumps(prim, indent=2), encoding="utf-8")

    print("\n=== Stage 2: Blind Re-Verification of 179 G2 Archive Pairs (B2 Budget) ===", flush=True)
    mat_files = sorted(archive_in.glob("*.mat"), key=lambda f: (f.stem.startswith("R40"), f.name))
    assert len(mat_files) == 179, f"Expected 179 .mat inputs, found {len(mat_files)}"
    t0 = time.perf_counter()
    tasks = [(str(f), str(cert_out_dir), 120) for f in mat_files]
    if args.workers <= 1:
        rows_179 = [_worker_certify_mat(t) for t in tasks]
    else:
        with ProcessPoolExecutor(max_workers=args.workers) as pool:
            rows_179 = list(pool.map(_worker_certify_mat, tasks))
    wall_179_ms = (time.perf_counter() - t0) * 1000.0
    rows_179.sort(key=lambda r: r["name"])
    _write_csv(out_dir / "blind_179_summary.csv", rows_179)

    status_cnt = Counter(r["status"] for r in rows_179)
    tier_cnt = Counter((r["status"], r["highest_tier"]) for r in rows_179)
    route_cnt = Counter(r["route"] for r in rows_179)
    print(f"179 pairs completed in {wall_179_ms/1000.0:.2f}s (workers={args.workers})")
    print("  Status counts:", dict(status_cnt))
    print("  Tier counts:", {f"{k[0]}/{k[1]}": v for k, v in sorted(tier_cnt.items())})
    print("  Route counts:", dict(route_cnt), flush=True)

    print("\n=== Stage 3: Blind Re-Verification of Actual Task J Matrices (Raw Bytes) ===", flush=True)
    rows_j, jbox_report = run_j_inputs(j_dir, out_dir)
    _write_csv(out_dir / "j_inputs_summary.csv", rows_j)
    (out_dir / "jbox_cc_raw_certification.json").write_text(
        json.dumps(jbox_report, indent=2, allow_nan=False), encoding="utf-8"
    )

    meta = {
        "lapack_lib": lapack_info(),
        "workers_179": args.workers,
        "wall_179_ms": round(wall_179_ms, 2),
        "sum_179_case_ms": round(sum(float(r["elapsed_ms"]) for r in rows_179), 2),
        "max_179_worker_peak_wset_bytes": max(int(r["peak_wset_bytes"]) for r in rows_179),
        "max_179_worker_rss_bytes": max(int(r["rss_bytes"]) for r in rows_179),
        "driver_peak_wset_bytes": int(
            getattr(psutil.Process().memory_info(), "peak_wset", psutil.Process().memory_info().rss)
        ),
        "status_counts": dict(status_cnt),
        "tier_counts": {f"{k[0]}/{k[1]}": v for k, v in sorted(tier_cnt.items())},
        "route_counts": dict(route_cnt),
    }
    (out_dir / "run_meta.json").write_text(json.dumps(meta, indent=2), encoding="utf-8")
    print("\nCERT-R blind benchmark finished cleanly.", flush=True)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
