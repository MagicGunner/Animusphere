"""
Animusphere CERT Blind Benchmark Runner.

Executes four self-contained verification stages and writes all outputs to an external
working directory (`--out`), keeping the Git repository completely clean of large binaries:
  1. Minimal & false-positive counterexamples (`counterexamples.py`)
  2. Blind online certification of all 179 G2 archived matrix pairs (`<archive>/in/*.mat`)
  3. Blind online certification of actual Task J assembled matrices (`<j_dir>/j_manifest.json`)
  4. Parallel scaling (1/2/3 workers), resource budget, hard timeout, and in-flight
     cooperative cancellation stress tests.

Blindness invariant:
  This runner passes ONLY raw (K, G, request, budget) to `certifier.certify_pencil`.
  It NEVER reads `<archive>/cert`, `<archive>/scored`, or `docs/tasks/G2/inventory.csv`.
"""
from __future__ import annotations

import argparse
import csv
import json
import os
import time
from concurrent.futures import ProcessPoolExecutor
from dataclasses import asdict
from multiprocessing import get_context
from pathlib import Path
from typing import Any

import numpy as np
import psutil
from scipy.io import loadmat

from certifier import CertBudget, CertResult, certify_pencil, lapack_info
from counterexamples import run_counterexamples


def _worker_certify_mat(args: tuple[str, str, int]) -> dict[str, Any]:
    """Worker entrypoint for ProcessPoolExecutor (blind: only reads K, G, count from .mat)."""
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
        out_dir = Path(out_npz_dir_s)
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
            "components_json": json.dumps([asdict(c) for c in res.components]),
            "attempts_json": json.dumps([asdict(a) for a in res.attempts]),
        }
        if res.published_lambdas is not None:
            save_dict["published_lambdas"] = res.published_lambdas
        if res.published_vectors is not None:
            save_dict["published_vectors"] = res.published_vectors
        if res.full_lambdas is not None:
            save_dict["full_lambdas"] = res.full_lambdas
        if res.full_right_vectors is not None:
            save_dict["full_right_vectors"] = res.full_right_vectors
        if res.full_left_vectors is not None:
            save_dict["full_left_vectors"] = res.full_left_vectors
        np.savez(out_dir / f"{mat_path.stem}.npz", **save_dict)

    return _result_to_row(mat_path.stem, res)


def _result_to_row(name: str, res: CertResult) -> dict[str, Any]:
    first_lam = float(res.published_lambdas[0]) if (res.published_lambdas is not None and len(res.published_lambdas) > 0) else ""
    last_lam = float(res.published_lambdas[-1]) if (res.published_lambdas is not None and len(res.published_lambdas) > 0) else ""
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
        "min_svd_ratio": f"{res.min_cluster_svd_ratio:.3e}" if np.isfinite(res.min_cluster_svd_ratio) else "",
        "max_dk_sin_theta": f"{res.max_dk_sin_theta:.3e}" if np.isfinite(res.max_dk_sin_theta) else "",
        "schur_min_sep": f"{res.schur_min_sep:.3e}" if np.isfinite(res.schur_min_sep) else "",
        "ldl_checks_verified": ldl_verified,
        "attempts": len(res.attempts),
        "elapsed_ms": round(res.elapsed_ms, 3),
        "peak_wset_bytes": res.peak_wset_bytes,
        "reason": res.reason,
    }


def _cancel_worker_proc(mat_path_s: str, ready_ev, cancel_ev, done_q) -> None:
    """Spawned process to measure in-flight cooperative cancellation latency."""
    os.environ["OPENBLAS_NUM_THREADS"] = "1"
    os.environ["OMP_NUM_THREADS"] = "1"
    d = loadmat(mat_path_s)
    K = np.asarray(d["K"], dtype=np.float64)
    G = np.asarray(d["G"], dtype=np.float64)
    req = int(d["count"].item())
    ready_ev.set()
    res = certify_pencil(K, G, req, CertBudget(timeout_s=60.0, cancel_event=cancel_ev))
    done_q.put({
        "status": res.status,
        "published_count": res.published_count,
        "elapsed_ms": res.elapsed_ms,
        "peak_wset_bytes": res.peak_wset_bytes,
        "attempts": len(res.attempts),
    })


def run_stress_suite(archive_in: Path) -> dict[str, Any]:
    """Run parallel worker scaling (1/2/3), timeout refusal, budget refusal, and in-flight cancel."""
    # Representative 18-case subset spanning Tier 0, Tier 1 (up to n=240), Tier 2, Tier 3A, Tier 3B
    sample_names = [
        "R40_20_9000_S-C_Mx_4",
        "R40_20_6000_S-C_P_2",
        "R40_40_3000_C-C_P_2",
        "R40_60_9000_S-S_P_2",
        "raw_ssPureBending1kNmL3000mmM123",
        "average_ssPureBending1kNmL3000mmM123",
        "integral_ssPureBending1kNmL3000mmM123",
        "integral_ccUniformCompressionL3000mmM123",
        "integral_ssUniformCompressionA200mm",
        "len_100",
        "len_055",
        "len_001",
        "block64-null",
        "block64-tiny",
        "d-52s0",
        "CommonNull",
        "SmallPivot",
        "Floor",
    ]
    sample_paths = [str(archive_in / f"{nm}.mat") for nm in sample_names]

    parallel_scaling = []
    for workers in (1, 2, 3):
        t0 = time.perf_counter()
        if workers == 1:
            rows = [_worker_certify_mat((p, "", 60)) for p in sample_paths]
        else:
            with ProcessPoolExecutor(max_workers=workers) as pool:
                rows = list(pool.map(_worker_certify_mat, [(p, "", 60) for p in sample_paths]))
        wall_ms = (time.perf_counter() - t0) * 1000.0
        max_peak = max(int(r["peak_wset_bytes"]) for r in rows)
        sum_case_ms = sum(float(r["elapsed_ms"]) for r in rows)
        parallel_scaling.append({
            "workers": workers,
            "cases": len(sample_paths),
            "wall_ms": round(wall_ms, 2),
            "sum_case_ms": round(sum_case_ms, 2),
            "max_worker_peak_wset_bytes": max_peak,
            "all_deterministic_statuses": [r["status"] for r in rows],
        })
    # Verify identical statuses across 1, 2, 3 workers
    assert parallel_scaling[0]["all_deterministic_statuses"] == parallel_scaling[1]["all_deterministic_statuses"]
    assert parallel_scaling[0]["all_deterministic_statuses"] == parallel_scaling[2]["all_deterministic_statuses"]
    for item in parallel_scaling:
        item.pop("all_deterministic_statuses")

    # Hard timeout refusal on Tier-3-requiring 96x96 integral_ssPureBending (Tier 1/2 ~4ms, Tier 3B ~1700ms)
    d_int = loadmat(archive_in / "integral_ssPureBending1kNmL3000mmM123.mat")
    res_to = certify_pencil(d_int["K"], d_int["G"], int(d_int["count"].item()), CertBudget(timeout_s=0.05))
    # Note: acb_mat.eig is an atomic C call inside FLINT, so timeout triggers cleanly right after ball160 or pre-ball288
    timeout_probe = {
        "case": "integral_ssPureBending1kNmL3000mmM123",
        "timeout_s": 0.05,
        "status": res_to.status,
        "published_count": res_to.published_count,
        "elapsed_ms": round(res_to.elapsed_ms, 2),
        "reason": res_to.reason,
    }
    assert res_to.status == "Timeout" and res_to.published_count == 0, f"Unexpected timeout probe: {timeout_probe}"

    # Tier-3 budget refusal on raw_ssPureBending & d-52s0
    budget_refusals = []
    for nm in ("raw_ssPureBending1kNmL3000mmM123", "d-52s0", "R40_20_9000_S-C_Mx_4"):
        dm = loadmat(archive_in / f"{nm}.mat")
        b = CertBudget(allow_tier3=False) if nm != "R40_20_9000_S-C_Mx_4" else CertBudget(max_order=200)
        r = certify_pencil(dm["K"], dm["G"], int(dm["count"].item()), b)
        budget_refusals.append({
            "case": nm,
            "status": r.status,
            "published_count": r.published_count,
            "elapsed_ms": round(r.elapsed_ms, 2),
            "reason": r.reason,
        })
        assert r.published_count == 0 and r.status in ("EscalationBudgetRefused", "BudgetExceeded")

    # In-flight cooperative cancellation probe on integral_ssPureBending (cancels after 15ms during Tier 3)
    ctx = get_context("spawn")
    ready_ev = ctx.Event()
    cancel_ev = ctx.Event()
    done_q = ctx.Queue()
    proc = ctx.Process(
        target=_cancel_worker_proc,
        args=(str(archive_in / "integral_ssPureBending1kNmL3000mmM123.mat"), ready_ev, cancel_ev, done_q),
    )
    proc.start()
    assert ready_ev.wait(60), "Cancel worker did not start"
    time.sleep(0.015)
    t_cancel = time.perf_counter()
    cancel_ev.set()
    payload = done_q.get(timeout=60)
    cancel_latency_ms = (time.perf_counter() - t_cancel) * 1000.0
    proc.join(60)
    assert proc.exitcode == 0, f"Cancel worker exitcode={proc.exitcode}"
    assert payload["status"] == "Cancelled" and payload["published_count"] == 0, f"Unexpected cancel payload: {payload}"

    return {
        "parallel_scaling": parallel_scaling,
        "timeout_probe": timeout_probe,
        "budget_refusals": budget_refusals,
        "inflight_cancel_probe": {
            "case": "integral_ssPureBending1kNmL3000mmM123",
            "cancel_signal_to_discard_ms": round(cancel_latency_ms, 2),
            **payload,
        },
    }


def run_j_inputs(j_dir: Path, out_dir: Path) -> list[dict[str, Any]]:
    manifest = json.loads((j_dir / "j_manifest.json").read_text(encoding="utf-8"))
    j_npz = out_dir / "j_cert"
    j_npz.mkdir(parents=True, exist_ok=True)
    rows = []
    for item in manifest:
        n = int(item["Order"])
        req = int(item["Request"])
        K = np.fromfile(j_dir / item["KFile"], dtype="<f8").reshape((n, n))
        G = np.fromfile(j_dir / item["KgFile"], dtype="<f8").reshape((n, n))
        res = certify_pencil(K, G, req, CertBudget(timeout_s=60.0))
        assert res.k_sha256 == item["KSha256RowMajor"], f"K hash mismatch on {item['Name']}"
        assert res.g_sha256 == item["KgSha256RowMajor"], f"Kg hash mismatch on {item['Name']}"
        save_dict: dict[str, Any] = {
            "status": res.status,
            "reason": res.reason,
            "route": res.route_summary,
            "highest_tier": res.highest_tier,
            "pos_count": res.pos_count,
            "neg_count": res.neg_count,
            "inf_count": res.inf_count,
            "floor_count": res.floor_count,
            "published_count": res.published_count,
            "elapsed_ms": res.elapsed_ms,
            "components_json": json.dumps([asdict(c) for c in res.components]),
            "attempts_json": json.dumps([asdict(a) for a in res.attempts]),
        }
        if res.published_lambdas is not None:
            save_dict["published_lambdas"] = res.published_lambdas
        if res.published_vectors is not None:
            save_dict["published_vectors"] = res.published_vectors
        if res.full_lambdas is not None:
            save_dict["full_lambdas"] = res.full_lambdas
        if res.full_right_vectors is not None:
            save_dict["full_right_vectors"] = res.full_right_vectors
        if res.full_left_vectors is not None:
            save_dict["full_left_vectors"] = res.full_left_vectors
        np.savez(j_npz / f"{item['Name']}.npz", **save_dict)
        row = _result_to_row(item["Name"], res)
        row["description"] = item["Description"]
        rows.append(row)
        print(
            f"  [J] {item['Name']:34s} n={n:3d} sym={res.symmetry_class:15s} "
            f"status={res.status:20s} tier={res.highest_tier:6s} "
            f"pos/neg/inf={res.pos_count}/{res.neg_count}/{res.inf_count} pub={res.published_count} "
            f"({res.elapsed_ms:.1f}ms)",
            flush=True,
        )
        # Per ADR-0007 Rule 1: if a raw near-symmetric J input is refused due to uncertified
        # cluster reality, ALSO evaluate its separately-labeled symmetrized version without
        # overwriting the original record!
        if res.symmetry_class == "NearSymmetric" and res.status != "Certified":
            sym_name = f"sym_{item['Name']}"
            Ks = 0.5 * (K + K.T)
            Gs = 0.5 * (G + G.T)
            res_s = certify_pencil(Ks, Gs, req, CertBudget(timeout_s=60.0))
            save_s: dict[str, Any] = {
                "status": res_s.status,
                "reason": res_s.reason,
                "route": res_s.route_summary,
                "highest_tier": res_s.highest_tier,
                "pos_count": res_s.pos_count,
                "neg_count": res_s.neg_count,
                "inf_count": res_s.inf_count,
                "floor_count": res_s.floor_count,
                "published_count": res_s.published_count,
                "elapsed_ms": res_s.elapsed_ms,
                "components_json": json.dumps([asdict(c) for c in res_s.components]),
                "attempts_json": json.dumps([asdict(a) for a in res_s.attempts]),
            }
            if res_s.published_lambdas is not None:
                save_s["published_lambdas"] = res_s.published_lambdas
            if res_s.published_vectors is not None:
                save_s["published_vectors"] = res_s.published_vectors
            np.savez(j_npz / f"{sym_name}.npz", **save_s)
            row_s = _result_to_row(sym_name, res_s)
            row_s["description"] = f"Separately-labeled (A+A^T)/2 copy of {item['Name']} (per ADR-0007 Rule 1)"
            rows.append(row_s)
            print(
                f"  [J] {sym_name:34s} n={n:3d} sym={res_s.symmetry_class:15s} "
                f"status={res_s.status:20s} tier={res_s.highest_tier:6s} "
                f"pos/neg/inf={res_s.pos_count}/{res_s.neg_count}/{res_s.inf_count} pub={res_s.published_count} "
                f"({res_s.elapsed_ms:.1f}ms)",
                flush=True,
            )
    return rows


def _write_csv(path: Path, rows: list[dict[str, Any]]) -> None:
    if not rows:
        return
    with path.open("w", encoding="utf-8", newline="") as f:
        w = csv.DictWriter(f, fieldnames=list(rows[0].keys()))
        w.writeheader()
        w.writerows(rows)


def main() -> int:
    ap = argparse.ArgumentParser(description="Animusphere CERT Blind Benchmark Runner")
    ap.add_argument("--archive", required=True, help="Path to read-only G2 evidence archive root (containing in/*.mat)")
    ap.add_argument("--j-dir", required=True, help="Path to exported Task J matrices directory (containing j_manifest.json)")
    ap.add_argument("--out", required=True, help="External output directory for CERT run artifacts")
    ap.add_argument("--workers", type=int, default=3, help="Bounded worker process count for 179-pair run (default 3)")
    args = ap.parse_args()

    archive_in = Path(args.archive) / "in"
    j_dir = Path(args.j_dir)
    out_dir = Path(args.out)
    out_dir.mkdir(parents=True, exist_ok=True)
    cert_out_dir = out_dir / "blind_179"
    cert_out_dir.mkdir(parents=True, exist_ok=True)

    print("=== Stage 1: Minimal & False-Positive Counterexamples ===", flush=True)
    prim, ce_reports = run_counterexamples()
    ce_passed = sum(1 for r in ce_reports if r.passed)
    print(f"Primitives verified: {prim}")
    print(f"Counterexamples passed: {ce_passed}/{len(ce_reports)}", flush=True)
    assert ce_passed == len(ce_reports), "Counterexample suite failed!"
    _write_csv(out_dir / "counterexamples.csv", [asdict(r) for r in ce_reports])
    (out_dir / "primitives.json").write_text(json.dumps(prim, indent=2), encoding="utf-8")

    print("\n=== Stage 2: Blind Online Certification of 179 G2 Archive Pairs ===", flush=True)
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

    from collections import Counter
    status_cnt = Counter(r["status"] for r in rows_179)
    tier_cnt = Counter((r["status"], r["highest_tier"]) for r in rows_179)
    route_cnt = Counter(r["route"] for r in rows_179)
    print(f"179 pairs completed in {wall_179_ms/1000.0:.2f}s (workers={args.workers})")
    print("  Status counts:", dict(status_cnt))
    print("  Tier counts:", {f"{k[0]}/{k[1]}": v for k, v in sorted(tier_cnt.items())})
    print("  Route counts:", dict(route_cnt), flush=True)

    print("\n=== Stage 3: Blind Online Certification of Actual Task J Matrices ===", flush=True)
    rows_j = run_j_inputs(j_dir, out_dir)
    _write_csv(out_dir / "j01_summary.csv", rows_j)

    print("\n=== Stage 4: Parallel Scaling, Budget, Timeout & In-Flight Cancel Stress Suite ===", flush=True)
    stress = run_stress_suite(archive_in)
    (out_dir / "stress_report.json").write_text(json.dumps(stress, indent=2), encoding="utf-8")
    print(json.dumps(stress, indent=2), flush=True)

    meta = {
        "lapack_lib": lapack_info(),
        "workers_179": args.workers,
        "wall_179_ms": round(wall_179_ms, 2),
        "sum_179_case_ms": round(sum(float(r["elapsed_ms"]) for r in rows_179), 2),
        "max_179_worker_peak_wset_bytes": max(int(r["peak_wset_bytes"]) for r in rows_179),
        "driver_peak_wset_bytes": int(getattr(psutil.Process().memory_info(), "peak_wset", psutil.Process().memory_info().rss)),
        "status_counts": dict(status_cnt),
        "route_counts": dict(route_cnt),
    }
    (out_dir / "run_meta.json").write_text(json.dumps(meta, indent=2), encoding="utf-8")
    print("\nCERT blind benchmark finished cleanly.", flush=True)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
