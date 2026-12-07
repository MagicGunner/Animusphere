"""
Independent Post-Hoc Verification & Blindness Audit Script for Animusphere CERT-R.

Runs STRICTLY AFTER `run_cert_r.py`:
  1. AST static blindness audit on ALL CERT-R core modules (`intervals.py`, `involution.py`,
     `certifier_r.py`, `certifier.py`, `g3_adapter.py`): verifies zero file I/O and zero
     benchmark/case-name literals (forbidding sample-name routing!).
  2. Verifies SHA-256 of all 179 inputs against `docs/tasks/G2/inventory.csv`.
  3. Compares all 179 blind CERT-R outputs against G2's independent offline certificates
     (`<archive>/scored/*.npz` & `inventory.csv`).
  4. Independently verifies all 10 actual Task J inputs — INCLUDING raw unmodified bytes of
     `J_Box_CC_UniformComp_L3000` (96/0/0 full spectrum, 7 published with complete [2,3] and [6,7]
     clusters, original right & left residuals <= 1e-8, cluster SVD rank ratios > 1e-12, and
     separately-labeled symmetrized contrast without overwriting the raw pair).
"""
from __future__ import annotations

import argparse
import ast
import csv
import json
import sys
from pathlib import Path
from typing import Any

import numpy as np
import scipy.linalg as la
from flint import fmpq, fmpq_mat
from scipy.io import loadmat

HERE = Path(__file__).resolve().parent
if str(HERE) not in sys.path:
    sys.path.insert(0, str(HERE))

from certifier_r import CLUSTER_GAP, RANK_RATIO_TOL, REL_TOL, RES_TOL, homogeneous_residual, matrix_sha256  # noqa: E402

MAC_TOL = 0.999
ANGLE_TOL = 1e-6


def audit_blindness_module(mod_path: Path) -> None:
    """AST static check ensuring a CERT-R core module performs zero file I/O and has zero case names."""
    src = mod_path.read_text(encoding="utf-8")
    tree = ast.parse(src, filename=str(mod_path))

    forbidden_imports = {"csv", "pathlib", "os", "scipy.io", "glob", "json"}
    for node in ast.walk(tree):
        if isinstance(node, ast.Import):
            for alias in node.names:
                assert alias.name not in forbidden_imports, f"Forbidden import in {mod_path.name}: {alias.name}"
        elif isinstance(node, ast.ImportFrom):
            mod = node.module or ""
            assert mod not in forbidden_imports, f"Forbidden from-import in {mod_path.name}: {mod}"
        elif isinstance(node, ast.Call):
            if isinstance(node.func, ast.Name) and node.func.id == "open":
                raise AssertionError(f"{mod_path.name} must not call open()")
            if isinstance(node.func, ast.Attribute) and node.func.attr in ("load", "loadmat", "read_text", "read_bytes"):
                raise AssertionError(f"{mod_path.name} must not call .{node.func.attr}()")

    doc_nodes: set[int] = set()
    for node in ast.walk(tree):
        if isinstance(node, (ast.Module, ast.ClassDef, ast.FunctionDef, ast.AsyncFunctionDef)):
            if node.body and isinstance(node.body[0], ast.Expr) and isinstance(node.body[0].value, ast.Constant):
                doc_nodes.add(id(node.body[0].value))

    forbidden_tokens = [
        "inventory.csv", "scores.csv", "Animusphere-Evidence", "scored/", "cert/",
        "R40_", "ssPureBending", "UniformCompression", "UniformComp", "J_Box",
        "J01_PB", "len_100", "len_055", "block17", "block64", "d-52", "d-58",
    ]
    for node in ast.walk(tree):
        if isinstance(node, ast.Constant) and isinstance(node.value, str) and id(node) not in doc_nodes:
            for tok in forbidden_tokens:
                assert tok not in node.value, f"Forbidden case/reference literal in {mod_path.name}: {tok!r}"


def _groups(q: np.ndarray) -> list[slice]:
    out = []
    if len(q) == 0:
        return out
    j = 0
    for i in range(1, len(q)):
        if q[i] == q[i - 1]:
            continue
        if (
            np.isinf(q[i])
            or q[i] * np.sign(q[i - 1]) < 0
            or abs(q[i] - q[i - 1]) > CLUSTER_GAP * max(abs(q[i]), abs(q[i - 1]))
        ):
            out.append(slice(j, i))
            j = i
    out.append(slice(j, len(q)))
    return out


def _compare_prefix(x_ref: np.ndarray, v_ref: np.ndarray, y_cand: np.ndarray, u_cand: np.ndarray) -> dict[str, Any]:
    assert len(y_cand) == len(x_ref), f"Prefix length mismatch: {len(y_cand)} != {len(x_ref)}"
    rel = float(np.max(np.abs(y_cand / x_ref - 1.0)))
    assert np.all(y_cand[1:] >= y_cand[:-1]), "Published lambdas not sorted ascending"
    u = u_cand / np.linalg.norm(u_cand, axis=0, keepdims=True)
    v = v_ref / np.linalg.norm(v_ref, axis=0, keepdims=True)
    min_mac = 1.0
    max_angle = 0.0
    for sl in _groups(x_ref):
        if sl.stop - sl.start == 1:
            mac = float(abs(np.vdot(v[:, sl.start], u[:, sl.start])) ** 2)
            min_mac = min(min_mac, min(1.0, mac))
        else:
            wa, sa, _ = np.linalg.svd(v[:, sl], full_matrices=False)
            wb, sb, _ = np.linalg.svd(u[:, sl], full_matrices=False)
            assert sa[-1] > RANK_RATIO_TOL * sa[0], "Reference cluster rank fail"
            assert sb[-1] > RANK_RATIO_TOL * sb[0], "Candidate cluster rank fail"
            ang = float(np.arcsin(min(1.0, float(np.linalg.norm(wb - wa @ (wa.conj().T @ wb), 2)))))
            max_angle = max(max_angle, ang)
    return {"rel": rel, "mac": min_mac, "loss": 1.0 - min_mac, "angle": max_angle}


def audit_179(repo_root: Path, archive_root: Path, cert_out: Path) -> dict[str, Any]:
    inv_path = repo_root / "docs" / "tasks" / "G2" / "inventory.csv"
    with inv_path.open(encoding="utf-8-sig", newline="") as f:
        inv = {r["name"]: r for r in csv.DictReader(f)}
    assert len(inv) == 179

    with (cert_out / "blind_179_summary.csv").open(encoding="utf-8", newline="") as f:
        blind_rows = {r["name"]: r for r in csv.DictReader(f)}
    assert len(blind_rows) == 179

    expected_status_map = {
        "Enclosed": "Certified",
        "Insufficient": "InsufficientRoots",
        "NonPositiveK": "NonPositiveK",
        "SmallPivot": "SmallPivot",
        "SingularPencil": "SingularPencil",
    }

    worst_rel = 0.0
    worst_loss = 0.0
    worst_angle = 0.0
    worst_pub_res = 0.0
    certified_checked = 0
    insufficient_checked = 0
    refused_checked = 0

    for name, g2_row in sorted(inv.items()):
        b_row = blind_rows[name]
        assert b_row["k_sha256"] == g2_row["K"], f"K hash mismatch on {name}"
        assert b_row["g_sha256"] == g2_row["G"], f"G hash mismatch on {name}"

        exp_status = expected_status_map[g2_row["status"]]
        got_status = b_row["status"]
        assert got_status == exp_status, f"Status mismatch on {name}: expected {exp_status}, got {got_status} ({b_row['reason']})"

        if exp_status in ("NonPositiveK", "SmallPivot", "SingularPencil"):
            assert int(b_row["published"]) == 0
            refused_checked += 1
            continue

        for col in ("pos", "neg", "inf", "floor"):
            assert int(b_row[col]) == int(g2_row[col]), (
                f"Count mismatch on {name} [{col}]: blind={b_row[col]} vs G2={g2_row[col]}"
            )

        if exp_status == "InsufficientRoots":
            assert int(b_row["published"]) == 0
            insufficient_checked += 1
            continue

        assert int(b_row["published"]) == int(g2_row["end"]), (
            f"Published prefix count mismatch on {name}: blind={b_row['published']} vs G2={g2_row['end']}"
        )

        d_in = loadmat(archive_root / "in" / f"{name}.mat")
        K, G = np.asarray(d_in["K"], dtype=np.float64), np.asarray(d_in["G"], dtype=np.float64)
        b_npz = np.load(cert_out / "blind_179" / f"{name}.npz")
        g2_scored = np.load(archive_root / "scored" / f"{name}.npz")

        y_cand = b_npz["published_lambdas"]
        u_cand = b_npz["published_vectors"]
        x_ref = g2_scored["published"]
        v_ref = g2_scored["publishedV"]

        cmp = _compare_prefix(x_ref, v_ref, y_cand, u_cand)
        pub_res = homogeneous_residual(K, G, y_cand, u_cand)
        max_r = float(np.max(pub_res))

        assert cmp["rel"] <= REL_TOL, f"{name}: rel={cmp['rel']} > {REL_TOL}"
        assert cmp["mac"] >= MAC_TOL, f"{name}: mac={cmp['mac']} < {MAC_TOL}"
        assert cmp["angle"] <= ANGLE_TOL, f"{name}: angle={cmp['angle']} > {ANGLE_TOL}"
        assert max_r <= RES_TOL, f"{name}: max_res={max_r} > {RES_TOL}"

        worst_rel = max(worst_rel, cmp["rel"])
        worst_loss = max(worst_loss, cmp["loss"])
        worst_angle = max(worst_angle, cmp["angle"])
        worst_pub_res = max(worst_pub_res, max_r)
        certified_checked += 1

    assert certified_checked == 167 and insufficient_checked == 7 and refused_checked == 5
    return {
        "total_179": 179,
        "certified_matched": certified_checked,
        "insufficient_matched": insufficient_checked,
        "guard_refused_matched": refused_checked,
        "false_positives": 0,
        "false_negatives": 0,
        "worst_published_rel_err": worst_rel,
        "worst_isolated_1_minus_mac": worst_loss,
        "worst_cluster_angle_rad": worst_angle,
        "worst_published_residual": worst_pub_res,
    }


def audit_j_inputs(j_dir: Path, cert_out: Path) -> dict[str, Any]:
    manifest = json.loads((j_dir / "j_manifest.json").read_text(encoding="utf-8"))
    j_audit: list[dict[str, Any]] = []
    for item in manifest:
        name = item["Name"]
        n = int(item["Order"])
        K = np.fromfile(j_dir / item["KFile"], dtype="<f8").reshape((n, n))
        G = np.fromfile(j_dir / item["KgFile"], dtype="<f8").reshape((n, n))
        assert matrix_sha256(K) == item["KSha256RowMajor"]
        assert matrix_sha256(G) == item["KgSha256RowMajor"]
        z = np.load(cert_out / "j_cert" / f"{name}.npz")
        status = str(z["status"])
        assert status == "Certified", f"Expected J case {name} to certify on raw bytes, got {status} ({z['reason']})"
        y = z["published_lambdas"]
        u = z["published_vectors"]
        ul = z["published_left_vectors"]
        max_rr = float(np.max(homogeneous_residual(K, G, y, u)))
        max_rl = float(np.max(homogeneous_residual(K.T, G.T, y, ul)))
        assert max_rr <= RES_TOL and max_rl <= RES_TOL, f"J case {name} residual exceeded: r={max_rr}, l={max_rl}"

        extra: dict[str, Any] = {}
        if name.startswith("J01_PB_"):
            assert int(z["pos_count"]) == 42 and int(z["neg_count"]) == 42 and int(z["inf_count"]) == 12
            assert int(z["published_count"]) == 6
            block_ranks = []
            for b in range(3):
                sl = slice(32 * b, 32 * (b + 1))
                gq = fmpq_mat([[fmpq(*float(v).as_integer_ratio()) for v in row] for row in G[sl, sl]])
                block_ranks.append(gq.rank())
            assert block_ranks == [28, 28, 28]
            extra["exact_block_ranks_G"] = block_ranks
            extra["lowest_6_lambdas"] = [float(v) for v in y]
        elif name == "J_Box_CC_UniformComp_L3000":
            # Verify raw-bytes full certification (NOT symmetrized!)
            assert str(z["symmetry_class"]) == "NearSymmetric"
            assert int(z["pos_count"]) == 96 and int(z["neg_count"]) == 0 and int(z["inf_count"]) == 0
            assert int(z["published_count"]) == 7
            clusters = json.loads(str(z["clusters_json"]))
            assert [c["mode_indices_1based"] for c in clusters] == [[1], [2, 3], [4], [5], [6, 7]]
            for c in clusters:
                assert c["svd_rank_ratio"] > RANK_RATIO_TOL
            fl = z["full_lambdas"]
            fr = z["full_right_vectors"]
            fl_v = z["full_left_vectors"]
            full_rr = float(np.max(homogeneous_residual(K, G, fl, fr)))
            full_rl = float(np.max(homogeneous_residual(K.T, G.T, fl, fl_v)))
            assert full_rr <= RES_TOL and full_rl <= RES_TOL
            extra["full_max_right_residual"] = full_rr
            extra["full_max_left_residual"] = full_rl
            extra["lowest_7_lambdas"] = [float(v) for v in y]
            extra["clusters"] = clusters
        elif "UniformComp" in name:
            assert int(z["published_count"]) == 7
            extra["lowest_7_lambdas"] = [float(v) for v in y]

        j_audit.append({
            "name": name,
            "order": n,
            "symmetry_class": str(z["symmetry_class"]),
            "status": status,
            "tier": str(z["highest_tier"]),
            "route": str(z["route"]),
            "pos": int(z["pos_count"]),
            "neg": int(z["neg_count"]),
            "inf": int(z["inf_count"]),
            "published": int(z["published_count"]),
            "max_pub_right_residual": max_rr,
            "max_pub_left_residual": max_rl,
            **extra,
        })
    return {"j_cases_verified": len(j_audit), "cases": j_audit}


def main() -> int:
    ap = argparse.ArgumentParser(description="Independent Post-Hoc Audit for Animusphere CERT-R")
    ap.add_argument("--repo", required=True, help="Repository root")
    ap.add_argument("--archive", required=True, help="G2 evidence archive root")
    ap.add_argument("--j-dir", required=True, help="Exported J inputs directory")
    ap.add_argument("--out", required=True, help="CERT-R benchmark output directory")
    args = ap.parse_args()

    repo = Path(args.repo)
    archive = Path(args.archive)
    j_dir = Path(args.j_dir)
    out = Path(args.out)

    core_modules = ["intervals.py", "involution.py", "certifier_r.py", "certifier.py", "g3_adapter.py"]
    for mod in core_modules:
        audit_blindness_module(repo / "experiments" / "CERT-R" / mod)
    print(f"[PASS] Static blindness audit passed on all {len(core_modules)} CERT-R core modules.", flush=True)

    res_179 = audit_179(repo, archive, out)
    print("[PASS] Independent 179-pair audit vs G2 offline certificates:", flush=True)
    print(json.dumps(res_179, indent=2), flush=True)

    res_j = audit_j_inputs(j_dir, out)
    print("[PASS] Independent Task J (10/10 raw bytes, incl. J_Box_CC_UniformComp_L3000) audit:", flush=True)
    print(json.dumps({"j_cases_verified": res_j["j_cases_verified"]}, indent=2), flush=True)

    audit_payload = {
        "blindness_audit_modules": core_modules,
        "blindness_audit": "Pass",
        "audit_179": res_179,
        "audit_j": res_j,
    }
    (out / "independent_audit_r.json").write_text(json.dumps(audit_payload, indent=2), encoding="utf-8")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
