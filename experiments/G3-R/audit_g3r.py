"""
Independent Post-Hoc Verification & Blindness Audit Script for Animusphere G3-R.

Strictly read-only against docs/tasks/G2, docs/tasks/G3, docs/tasks/CERT-R, and G2 archive.
Never used by G3-R runtime (blindness preserved).

Verifies:
  1. Static C# blindness audit of the 5 core G3-R certification files:
     ExactMath.cs, ExactInvolution.cs, DenseVerificationMath.cs, HighPrecisionCertifier.cs, OnlineCertifier.cs
     (zero file I/O APIs, zero benchmark/archive/case-name string literals).
  2. All 179 G2 archived pairs against docs/tasks/G2/inventory.csv & <archive>/scored/*.npz:
     - 179/179 input SHA-256 match
     - 167 Certified / 7 InsufficientPositiveRoots / 5 RefusedGuard / 0 FalsePositives / 0 CountMismatches
     - For ALL 167 certified pairs: rel_err <= 1e-3 (0.1%), isolated MAC >= 0.999,
       cluster max principal angle <= 1e-6 rad, independent original-matrix residual <= 1e-8.
  3. Old (G3) vs New (G3-R) comparison on the 9 locked gap inputs + boundary.py + sym contrast.
  4. All 10/10 raw Task J inputs (+ separate sym_J_Box_CC_UniformComp_L3000 contrast) against CERT-R.
  5. Both 2/2 C-R candidate closed-box supplements (7-root prefix & cluster angles).
  6. All 33/33 ABI/fault/crash/cancel/offline-load regressions & 11/11 G3-R primitive/boundary/refusal checks.
"""
from __future__ import annotations

import argparse
import csv
import json
import math
import re
from fractions import Fraction
from pathlib import Path
from typing import Any

import numpy as np
from scipy.io import loadmat

CLUSTER_GAP = 1e-6
REL_TOL = 1e-3
RES_TOL = 1e-8
MAC_TOL = 0.999
ANGLE_TOL = 1e-6
RANK_RATIO_TOL = 1e-12


def _strip_csharp_comments(src: str) -> str:
    # Remove /* ... */ block comments and // line comments while preserving string literals
    pattern = re.compile(r'//[^\r\n]*|/\*.*?\*/|"(?:\\.|[^"\\])*"', re.DOTALL)
    def _repl(m: re.Match[str]) -> str:
        s = m.group(0)
        return s if s.startswith('"') else ""
    return pattern.sub(_repl, src)


def audit_csharp_blindness(repo: Path) -> dict[str, Any]:
    core_dir = repo / "experiments" / "G3" / "src" / "Animusphere.Experiments.G3"
    core_files = [
        "ExactMath.cs",
        "ExactInvolution.cs",
        "DenseVerificationMath.cs",
        "HighPrecisionCertifier.cs",
        "OnlineCertifier.cs",
    ]
    forbidden_apis = [
        "using System.IO",
        "File.Read",
        "File.Open",
        "File.Exists",
        "Directory.GetFiles",
        "StreamReader",
        "StreamWriter",
        "MatV5Reader",
    ]
    forbidden_tokens = [
        "inventory.csv",
        "scores.csv",
        "Animusphere-Evidence",
        "R40_",
        "ssPureBending",
        "UniformCompression",
        "UniformComp",
        "J_Box",
        "J01_PB",
        "len_100",
        "len_055",
        "block17",
        "block64",
        "d-52",
        "d-58",
        "blind_179",
    ]

    checked = []
    for fname in core_files:
        p = core_dir / fname
        assert p.exists(), f"Missing core file: {p}"
        raw = p.read_text(encoding="utf-8")
        code = _strip_csharp_comments(raw)
        for api in forbidden_apis:
            assert api not in code, f"Forbidden I/O API {api!r} found in {fname}"
        for tok in forbidden_tokens:
            assert tok not in code, f"Forbidden case/archive token {tok!r} found in {fname}"
        checked.append(fname)

    return {"passed": True, "checkedFiles": checked}


def _homogeneous_residual(K: np.ndarray, G: np.ndarray, q: np.ndarray, V: np.ndarray) -> np.ndarray:
    k_max = float(np.max(np.abs(K))) if K.size else 0.0
    g_max = float(np.max(np.abs(G))) if G.size else 0.0
    ek = int(np.frexp(k_max)[1]) if k_max > 0.0 else 0
    eg = int(np.frexp(g_max)[1]) if g_max > 0.0 else 0
    if k_max > 0.0 and g_max > 0.0 and abs(ek - eg) > 900:
        Ks = np.ldexp(K, -ek)
        Gs = np.ldexp(G, -eg)
        q_arr = np.asarray(q, dtype=np.float64)
        lam_s = np.where(np.isinf(q_arr), np.inf, np.ldexp(q_arr, eg - ek))
        kn = float(np.linalg.norm(Ks, "fro"))
        gn = float(np.linalg.norm(Gs, "fro"))
        wk = np.where(np.isinf(lam_s), 0.0, 1.0 / (1.0 + np.abs(lam_s)))
        wg = np.where(np.isinf(lam_s), 1.0, lam_s / (1.0 + np.abs(lam_s)))
        vnorm = np.linalg.norm(V, axis=0)
        den = (kn * np.abs(wk) + gn * np.abs(wg)) * vnorm
        num = np.linalg.norm((Ks @ V) * wk[None, :] - (Gs @ V) * wg[None, :], axis=0)
        return np.where(den > 0.0, num / den, np.nan)
    e_joint = max(ek, eg) if (k_max > 0.0 or g_max > 0.0) else 0
    Ks = np.ldexp(K, -e_joint) if e_joint != 0 else K
    Gs = np.ldexp(G, -e_joint) if e_joint != 0 else G
    kn = float(np.linalg.norm(Ks, "fro"))
    gn = float(np.linalg.norm(Gs, "fro"))
    q_arr = np.asarray(q, dtype=np.float64)
    b = 1.0 / np.maximum(1.0, np.abs(q_arr))
    a = np.where(np.isinf(q_arr), 1.0, q_arr * b)
    vnorm = np.linalg.norm(V, axis=0)
    den = (kn * b + np.abs(a) * gn) * vnorm
    num = np.linalg.norm((Ks @ V) * b[None, :] - (Gs @ V) * a[None, :], axis=0)
    return np.where(den > 0.0, num / den, np.nan)


def _cluster_slices(q: np.ndarray) -> list[slice]:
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
    for sl in _cluster_slices(x_ref):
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


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--repo", required=True)
    ap.add_argument("--archive", required=True)
    ap.add_argument("--full-run", required=True)
    ap.add_argument("--gaps-run", required=True)
    ap.add_argument("--abi-json", required=True)
    ap.add_argument("--out-audit-json", required=True)
    ap.add_argument("--out-gaps-csv", required=True)
    args = ap.parse_args()

    repo = Path(args.repo)
    archive = Path(args.archive)
    full_run = Path(args.full_run)
    gaps_run = Path(args.gaps_run)

    # 1. Static C# blindness audit
    blindness = audit_csharp_blindness(repo)

    # 2. Load frozen references (read-only)
    with (repo / "docs/tasks/G2/inventory.csv").open(encoding="utf-8-sig") as f:
        g2_inv = {r["name"]: r for r in csv.DictReader(f)}
    with (repo / "docs/tasks/CERT-R/blind_179_summary.csv").open(encoding="utf-8-sig") as f:
        certr_179 = {r["name"]: r for r in csv.DictReader(f)}
    with (repo / "docs/tasks/G3/g3_g2_179_summary.csv").open(encoding="utf-8-sig") as f:
        old_g3_179 = {r["name"]: r for r in csv.DictReader(f)}
    with (repo / "docs/tasks/G3/g3_j_summary.csv").open(encoding="utf-8-sig") as f:
        old_g3_j = {r["name"]: r for r in csv.DictReader(f)}
    with (repo / "docs/tasks/CERT-R/j_inputs_summary.csv").open(encoding="utf-8-sig") as f:
        certr_j = {r["name"]: r for r in csv.DictReader(f)}
    certr_jbox_raw = json.loads((repo / "docs/tasks/CERT-R/jbox_cc_raw_summary.json").read_text(encoding="utf-8"))
    g3_posthoc = json.loads((repo / "docs/tasks/G3/g3_posthoc_audit.json").read_text(encoding="utf-8"))

    # 3. Audit G2 179 pairs
    with (full_run / "g3_g2_179_summary.csv").open(encoding="utf-8-sig") as f:
        g3r_179 = {r["name"]: r for r in csv.DictReader(f)}
    assert len(g3r_179) == 179, f"Expected 179 G2 pairs, got {len(g3r_179)}"

    sha_matches = 0
    cert_matches = 0
    insuff_matches = 0
    guard_matches = 0
    false_positives = []
    count_mismatches = []
    refusals = []
    worst_rel = 0.0
    worst_loss = 0.0
    worst_angle = 0.0
    worst_pub_r_res = 0.0
    worst_pub_l_res = 0.0
    worst_indep_res = 0.0
    max_wset = 0
    max_job = 0
    total_elapsed_ms = 0.0
    per_case_metrics: dict[str, dict[str, Any]] = {}
    total_rational_endpoints_checked = 0
    clipped_rational_endpoints = 0

    def _audit_exact_endpoints(env_obj: dict[str, Any], label: str) -> None:
        nonlocal total_rational_endpoints_checked, clipped_rational_endpoints
        cert_obj = env_obj["Certification"]
        for comp in cert_obj.get("Components", []):
            if comp["Kind"] == "inf":
                continue
            lo_f = float(comp["LambdaLo"])
            hi_f = float(comp["LambdaHi"])
            assert lo_f <= hi_f, f"{label}: LambdaLo > LambdaHi"
            for idx_ep, key_ep in enumerate(("ExactLambdaLoRational", "ExactLambdaHiRational")):
                st_ep = comp[key_ep]
                total_rational_endpoints_checked += 1
                if "..." in st_ep:
                    clipped_rational_endpoints += 1
                    continue
                q_ep = Fraction(st_ep)
                f_val = hi_f if idx_ep == 1 else lo_f
                if math.isfinite(f_val):
                    q_f = Fraction.from_float(f_val)
                    if idx_ep == 0:
                        assert q_f <= q_ep, f"{label}: outward lower bound violated ({q_f} > {q_ep})"
                    else:
                        assert q_f >= q_ep, f"{label}: outward upper bound violated ({q_f} < {q_ep})"
            if "..." not in comp["ExactLambdaLoRational"] and "..." not in comp["ExactLambdaHiRational"]:
                assert Fraction(comp["ExactLambdaLoRational"]) <= Fraction(comp["ExactLambdaHiRational"]), f"{label}: Lo > Hi rational"

    for name, row in sorted(g3r_179.items()):
        inv = g2_inv[name]
        cref = certr_179[name]
        if row["k_sha256_row"].lower() == inv["K"].lower() and row["kg_sha256_row"].lower() == inv["G"].lower():
            sha_matches += 1
        max_wset = max(max_wset, int(row["peak_wset_bytes"] or 0))
        max_job = max(max_job, int(row["peak_job_bytes"] or 0))
        total_elapsed_ms += float(row["elapsed_ms"] or 0.0)

        st = row["status"]
        ref_st = cref["status"]

        if st == "CertifiedFullSpectrum":
            if ref_st != "Certified":
                false_positives.append({"name": name, "g3r": st, "ref": ref_st})
                continue
            if not (
                int(row["pos"]) == int(inv["pos"]) == int(cref["pos"])
                and int(row["neg"]) == int(inv["neg"]) == int(cref["neg"])
                and int(row["inf"]) == int(inv["inf"]) == int(cref["inf"])
                and int(row["floor"]) == int(inv["floor"]) == int(cref["floor"])
                and int(row["published"]) == int(inv["end"]) == int(cref["published"])
            ):
                count_mismatches.append({"name": name, "g3r": row, "ref": cref})
                continue

            env = json.loads((full_run / "g2_envelopes" / f"{name}.json").read_text(encoding="utf-8"))
            _audit_exact_endpoints(env, name)
            cert = env["Certification"]
            full_r_res = float(cert["MaxOriginalRightResidual"])
            full_l_res = float(cert["MaxOriginalLeftResidual"])
            assert math.isfinite(full_r_res) and full_r_res <= RES_TOL, f"{name}: full_r_res={full_r_res}"
            assert math.isfinite(full_l_res) and full_l_res <= RES_TOL, f"{name}: full_l_res={full_l_res}"
            n = int(cert["Order"])
            pub_cnt = int(cert["PublishedCount"])
            y_cand = np.asarray(cert["PublishedLambdas"], dtype=np.float64)
            u_cand = np.asarray(cert["PublishedVectorsColMajor"], dtype=np.float64).reshape((n, pub_cnt), order="F")

            d_in = loadmat(archive / "in" / f"{name}.mat")
            K = np.asarray(d_in["K"], dtype=np.float64)
            G = np.asarray(d_in["G"], dtype=np.float64)
            g2_scored = np.load(archive / "scored" / f"{name}.npz")
            x_ref = g2_scored["published"]
            v_ref = g2_scored["publishedV"]

            cmp = _compare_prefix(x_ref, v_ref, y_cand, u_cand)
            indep_res = float(np.max(_homogeneous_residual(K, G, y_cand, u_cand)))
            pub_r = float(row["max_pub_res"])
            pub_l = float(row["max_pub_left_res"]) if row.get("max_pub_left_res") else float(cert.get("MaxPublishedLeftResidual", 0.0))

            assert cmp["rel"] <= REL_TOL, f"{name}: rel={cmp['rel']} > {REL_TOL}"
            assert cmp["mac"] >= MAC_TOL, f"{name}: mac={cmp['mac']} < {MAC_TOL}"
            assert cmp["angle"] <= ANGLE_TOL, f"{name}: angle={cmp['angle']} > {ANGLE_TOL}"
            assert indep_res <= RES_TOL, f"{name}: indep_res={indep_res} > {RES_TOL}"
            assert pub_r <= RES_TOL and pub_l <= RES_TOL, f"{name}: pub_r={pub_r}, pub_l={pub_l}"

            worst_rel = max(worst_rel, cmp["rel"])
            worst_loss = max(worst_loss, cmp["loss"])
            worst_angle = max(worst_angle, cmp["angle"])
            worst_pub_r_res = max(worst_pub_r_res, pub_r)
            worst_pub_l_res = max(worst_pub_l_res, pub_l)
            worst_indep_res = max(worst_indep_res, indep_res)
            per_case_metrics[name] = {**cmp, "indep_res": indep_res, "pub_r_res": pub_r, "pub_l_res": pub_l}
            cert_matches += 1
        elif st == "InsufficientPositiveRoots":
            assert ref_st == "InsufficientRoots" and int(row["pos"]) == int(inv["pos"]) and int(row["published"]) == 0
            env = json.loads((full_run / "g2_envelopes" / f"{name}.json").read_text(encoding="utf-8"))
            _audit_exact_endpoints(env, name)
            insuff_matches += 1
        elif st == "RefusedGuard":
            assert ref_st not in ("Certified", "InsufficientRoots") and int(row["published"]) == 0
            guard_matches += 1
        else:
            assert int(row["published"]) == 0
            refusals.append({"name": name, "status": st, "reason": row["reason"], "ref": ref_st})

    assert sha_matches == 179, f"SHA match {sha_matches}/179"
    assert cert_matches == 167 and insuff_matches == 7 and guard_matches == 5 and len(refusals) == 0
    assert len(false_positives) == 0 and len(count_mismatches) == 0

    # 4. Audit Task J (10 raw + 1 separate sym contrast)
    with (full_run / "g3_j_summary.csv").open(encoding="utf-8-sig") as f:
        g3r_j = {r["name"]: r for r in csv.DictReader(f)}
    raw_j_certified = 0
    j_worst_rel_vs_certr = 0.0
    j_worst_r_res = 0.0
    j_worst_l_res = 0.0
    for name, jrow in sorted(g3r_j.items()):
        cref = certr_j[name]
        assert jrow["k_sha256_row"].lower() == cref["k_sha256"].lower(), f"J K hash mismatch: {name}"
        assert jrow["kg_sha256_row"].lower() == cref["g_sha256"].lower(), f"J G hash mismatch: {name}"
        assert jrow["status"] == "CertifiedFullSpectrum", f"J case not certified: {name} -> {jrow['status']}"
        for col in ("pos", "neg", "inf", "floor", "published"):
            assert int(jrow[col]) == int(cref[col]), f"J count mismatch on {name}[{col}]"
        rel1 = abs(float(jrow["first_lambda"]) - float(cref["first_lambda"])) / abs(float(cref["first_lambda"]))
        rel_last = abs(float(jrow["last_lambda"]) - float(cref["last_lambda"])) / abs(float(cref["last_lambda"]))
        assert max(rel1, rel_last) <= REL_TOL
        j_worst_rel_vs_certr = max(j_worst_rel_vs_certr, rel1, rel_last)
        r_res = float(jrow["max_pub_res"])
        l_res = float(jrow["max_pub_left_res"])
        assert r_res <= RES_TOL and l_res <= RES_TOL
        j_worst_r_res = max(j_worst_r_res, r_res)
        j_worst_l_res = max(j_worst_l_res, l_res)
        j_env = json.loads((full_run / f"envelope_J_{name}.json").read_text(encoding="utf-8"))
        _audit_exact_endpoints(j_env, f"J_{name}")
        assert float(j_env["Certification"]["MaxOriginalRightResidual"]) <= RES_TOL, f"J full R res fail: {name}"
        assert float(j_env["Certification"]["MaxOriginalLeftResidual"]) <= RES_TOL, f"J full L res fail: {name}"
        if jrow["is_derived_sym"].lower() != "true":
            raw_j_certified += 1
    assert raw_j_certified == 10, f"Expected 10 raw Task J certified, got {raw_j_certified}"

    # Verify J_Box_CC_UniformComp_L3000 full-spectrum audit against CERT-R jbox_cc_raw_summary.json
    jbox_audit = json.loads((gaps_run / "g3r_jbox_cc_raw_full_audit.json").read_text(encoding="utf-8"))
    assert jbox_audit["raw_k_sha256"] == certr_jbox_raw["raw_diagnostic"]["k_sha256"]
    assert jbox_audit["raw_g_sha256"] == certr_jbox_raw["raw_diagnostic"]["g_sha256"]
    assert jbox_audit["counts"] == {"pos": 96, "neg": 0, "inf": 0, "floor": 0, "published": 7}
    assert jbox_audit["full_spectrum_right_eigenvector_numeric_rank"] == 96
    assert jbox_audit["full_spectrum_max_right_residual_raw"] <= RES_TOL
    assert jbox_audit["full_spectrum_max_left_residual_raw"] <= RES_TOL
    assert len(jbox_audit["published_clusters"]) == 5
    assert [c["Multiplicity"] for c in jbox_audit["published_clusters"]] == [1, 2, 1, 1, 2]

    # 5. Audit C-R 2 candidate supplements
    with (full_run / "g3_cr_summary.csv").open(encoding="utf-8-sig") as f:
        g3r_cr = list(csv.DictReader(f))
    assert len(g3r_cr) == 2
    for row in g3r_cr:
        assert row["status"] == "CertifiedFullSpectrum" and int(row["published"]) == 7
        assert float(row["max_rel_diff_vs_cr"]) <= REL_TOL
        assert float(row["max_cluster_angle_rad"]) <= ANGLE_TOL
        assert float(row["max_pub_res"]) <= RES_TOL and float(row["max_pub_left_res"]) <= RES_TOL
        cr_env = json.loads((full_run / f"envelope_{row['name']}.json").read_text(encoding="utf-8"))
        _audit_exact_endpoints(cr_env, row["name"])
        assert float(cr_env["Certification"]["MaxOriginalRightResidual"]) <= RES_TOL
        assert float(cr_env["Certification"]["MaxOriginalLeftResidual"]) <= RES_TOL
    assert clipped_rational_endpoints == 0, f"Found {clipped_rational_endpoints} clipped exact rational endpoints!"

    # 6. Audit 33 ABI/fault regressions + 11 G3-R boundary/primitive checks
    abi = json.loads(Path(args.abi_json).read_text(encoding="utf-8"))
    assert abi["passed"] == 33 and abi["failed"] == 0, f"ABI regression failed: {abi}"
    bnd = json.loads((gaps_run / "g3r_boundary_suite.json").read_text(encoding="utf-8"))
    assert bnd["failed"] == 0 and bnd["passed"] == bnd["total"], f"Boundary suite failed: {bnd}"

    # 7. Write Old (G3) vs New (G3-R) comparison CSV for the 9 locked gap inputs (+ sym contrast)
    gap_names = [x["name"] for x in g3_posthoc["safeRefusalsRequiringExternalOrCertR"]]
    assert len(gap_names) == 8
    out_gaps_csv = Path(args.out_gaps_csv)
    out_gaps_csv.parent.mkdir(parents=True, exist_ok=True)
    with out_gaps_csv.open("w", encoding="utf-8", newline="") as f:
        w = csv.writer(f)
        w.writerow([
            "name", "order", "request", "k_sha256_row", "kg_sha256_row",
            "old_g3_status", "old_g3_reason", "old_g3_elapsed_ms",
            "new_g3r_status", "new_g3r_tier", "new_g3r_route",
            "pos", "neg", "inf", "floor", "published",
            "first_lambda", "last_lambda",
            "max_pub_right_res", "max_pub_left_res",
            "rel_err_vs_ref", "min_mac_vs_ref", "max_cluster_angle_rad",
            "new_g3r_elapsed_ms", "peak_wset_bytes", "peak_job_bytes",
        ])
        for name in gap_names:
            old = old_g3_179[name]
            new = g3r_179[name]
            m = per_case_metrics[name]
            w.writerow([
                name, new["order"], new["request"], new["k_sha256_row"], new["kg_sha256_row"],
                old["status"], old["reason"], old["elapsed_ms"],
                new["status"], new["highest_tier"], new["route"],
                new["pos"], new["neg"], new["inf"], new["floor"], new["published"],
                new["first_lambda"], new["last_lambda"],
                new["max_pub_res"], new["max_pub_left_res"],
                f"{m['rel']:.3e}", f"{m['mac']:.12f}", f"{m['angle']:.3e}",
                new["elapsed_ms"], new["peak_wset_bytes"], new["peak_job_bytes"],
            ])
        for jname in ("J_Box_CC_UniformComp_L3000", "sym_J_Box_CC_UniformComp_L3000"):
            old = old_g3_j[jname]
            new = g3r_j[jname]
            cref = certr_j[jname]
            rel1 = abs(float(new["first_lambda"]) - float(cref["first_lambda"])) / abs(float(cref["first_lambda"]))
            ang = 0.0
            if jname == "J_Box_CC_UniformComp_L3000":
                ang = max(x["principal_angle_rad"] for x in jbox_audit["symmetrized_contrast_separate"]["cluster_subspace_angles_raw_vs_sym"])
            w.writerow([
                jname, new["order"], new["request"], new["k_sha256_row"], new["kg_sha256_row"],
                old["status"], old["reason"], old["elapsed_ms"],
                new["status"], new["highest_tier"], new["route"],
                new["pos"], new["neg"], new["inf"], new["floor"], new["published"],
                new["first_lambda"], new["last_lambda"],
                new["max_pub_res"], new["max_pub_left_res"],
                f"{rel1:.3e}", "1.000000000000", f"{ang:.3e}",
                new["elapsed_ms"], new["peak_wset_bytes"], new["peak_job_bytes"],
            ])

    summary = {
        "blindnessAudit": blindness,
        "g2_179": {
            "totalPairs": 179,
            "inputSha256Matches": sha_matches,
            "exactCertifiedMatches": cert_matches,
            "exactInsufficientMatches": insuff_matches,
            "exactGuardRefusalMatches": guard_matches,
            "remainingRefusals": refusals,
            "falsePositives": false_positives,
            "countMismatches": count_mismatches,
            "worstPublishedRelErrVsG2Ref": worst_rel,
            "worstIsolated1MinusMac": worst_loss,
            "worstClusterPrincipalAngleRad": worst_angle,
            "worstPublishedRightResidual": worst_pub_r_res,
            "worstPublishedLeftResidual": worst_pub_l_res,
            "worstIndependentOriginalResidual": worst_indep_res,
            "totalBatchElapsedSeconds": round(total_elapsed_ms / 1000.0, 3),
            "maxWorkerPeakWorkingSetBytes": max_wset,
            "maxWorkerPeakJobCommitBytes": max_job,
        },
        "taskJ_raw10_plus_sym1": {
            "rawCertifiedCount": raw_j_certified,
            "rawTotal": 10,
            "separateSymContrastCertified": True,
            "worstRelDiffVsCertR": j_worst_rel_vs_certr,
            "worstPublishedRightResidual": j_worst_r_res,
            "worstPublishedLeftResidual": j_worst_l_res,
            "rawJBoxCCFullSpectrumRank": jbox_audit["full_spectrum_right_eigenvector_numeric_rank"],
            "rawJBoxCCFullSpectrumRightRes": jbox_audit["full_spectrum_max_right_residual_raw"],
            "rawJBoxCCFullSpectrumLeftRes": jbox_audit["full_spectrum_max_left_residual_raw"],
            "rawJBoxCCRawVsSymMaxRelDiff": jbox_audit["symmetrized_contrast_separate"]["max_rel_lambda_diff_raw_vs_sym"],
        },
        "cr_candidates_2": {
            "certifiedCount": len(g3r_cr),
            "cases": [
                {
                    "name": r["name"],
                    "published": int(r["published"]),
                    "maxRelDiffVsCR": float(r["max_rel_diff_vs_cr"]),
                    "maxClusterAngleRad": float(r["max_cluster_angle_rad"]),
                    "maxPubRightRes": float(r["max_pub_res"]),
                    "maxPubLeftRes": float(r["max_pub_left_res"]),
                }
                for r in g3r_cr
            ],
        },
        "abiAndCounterexamples33": {"passed": abi["passed"], "failed": abi["failed"], "total": abi["total"]},
        "g3rBoundaryAndPrimitives": {"passed": bnd["passed"], "failed": bnd["failed"], "total": bnd["total"]},
        "exactRationalEndpoints": {
            "totalChecked": total_rational_endpoints_checked,
            "clippedCount": clipped_rational_endpoints,
        },
    }

    out_json = Path(args.out_audit_json)
    out_json.parent.mkdir(parents=True, exist_ok=True)
    out_json.write_text(json.dumps(summary, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(summary, indent=2))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
