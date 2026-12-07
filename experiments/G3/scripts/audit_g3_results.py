"""
Post-hoc independent audit of Animusphere G3 blind certification outputs against
G2 archived inventory (docs/tasks/G2/inventory.csv) and CERT baseline (docs/tasks/CERT/blind_179_summary.csv).

Strictly read-only against docs/tasks/G2 and docs/tasks/CERT.
Never used by G3 runtime (blindness preserved).
"""
from __future__ import annotations

import argparse
import csv
import json
from pathlib import Path


def main() -> int:
    ap = argparse.ArgumentParser()
    ap.add_argument("--repo", required=True)
    ap.add_argument("--g3-results", required=True)
    ap.add_argument("--out-json", required=True)
    args = ap.parse_args()

    repo = Path(args.repo)
    res_dir = Path(args.g3_results)

    g2_inv = {}
    with (repo / "docs/tasks/G2/inventory.csv").open(encoding="utf-8-sig") as f:
        for row in csv.DictReader(f):
            g2_inv[row["name"]] = row

    cert_ref = {}
    with (repo / "docs/tasks/CERT/blind_179_summary.csv").open(encoding="utf-8-sig") as f:
        for row in csv.DictReader(f):
            cert_ref[row["name"]] = row

    g3_rows = {}
    with (res_dir / "g3_g2_179_summary.csv").open(encoding="utf-8-sig") as f:
        for row in csv.DictReader(f):
            g3_rows[row["name"]] = row

    assert len(g3_rows) == 179, f"Expected 179 G2 pairs, got {len(g3_rows)}"

    sha_matches = 0
    exact_cert_matches = 0
    exact_insuff_matches = 0
    exact_guard_matches = 0
    false_positives = []
    honest_refusals = []
    count_mismatches = []
    worst_pub_res = 0.0
    worst_first_lam_rel = 0.0
    max_job_peak = 0
    max_wset_peak = 0

    for name, g3 in sorted(g3_rows.items()):
        inv = g2_inv[name]
        cref = cert_ref[name]
        if g3["k_sha256_row"].lower() == inv["K"].lower() and g3["kg_sha256_row"].lower() == inv["G"].lower():
            sha_matches += 1

        max_job_peak = max(max_job_peak, int(g3["peak_job_bytes"] or 0))
        max_wset_peak = max(max_wset_peak, int(g3["peak_wset_bytes"] or 0))

        g3_st = g3["status"]
        ref_st = cref["status"]

        if g3_st == "CertifiedFullSpectrum":
            if ref_st != "Certified":
                false_positives.append({"name": name, "g3_status": g3_st, "ref_status": ref_st})
            else:
                if (int(g3["pos"]) == int(cref["pos"]) and
                    int(g3["neg"]) == int(cref["neg"]) and
                    int(g3["inf"]) == int(cref["inf"]) and
                    int(g3["floor"]) == int(cref["floor"]) and
                    int(g3["published"]) == int(cref["published"])):
                    exact_cert_matches += 1
                else:
                    count_mismatches.append({
                        "name": name,
                        "g3": (g3["pos"], g3["neg"], g3["inf"], g3["floor"], g3["published"]),
                        "ref": (cref["pos"], cref["neg"], cref["inf"], cref["floor"], cref["published"]),
                    })
                if g3["max_pub_res"]:
                    worst_pub_res = max(worst_pub_res, float(g3["max_pub_res"]))
                if g3["first_lambda"] and cref["first_lambda"]:
                    r1 = float(cref["first_lambda"])
                    g1 = float(g3["first_lambda"])
                    worst_first_lam_rel = max(worst_first_lam_rel, abs(g1 - r1) / max(abs(r1), 1e-300))
        elif g3_st == "InsufficientPositiveRoots":
            if ref_st == "InsufficientRoots" and int(g3["pos"]) == int(cref["pos"]) and int(g3["published"]) == 0:
                exact_insuff_matches += 1
            elif ref_st != "InsufficientRoots":
                false_positives.append({"name": name, "g3_status": g3_st, "ref_status": ref_st})
            else:
                count_mismatches.append({"name": name, "g3": g3["pos"], "ref": cref["pos"]})
        elif g3_st == "RefusedGuard":
            if ref_st not in ("Certified", "InsufficientRoots"):
                exact_guard_matches += 1
            else:
                honest_refusals.append({"name": name, "order": int(g3["order"]), "status": g3_st, "tier": g3["highest_tier"], "reason": g3["reason"], "ref_tier": cref["highest_tier"]})
        else:
            # Explicit safe refusal (RefusedMathematical / RefusedTimeout / RefusedResourceBudget) with 0 published!
            assert int(g3["published"]) == 0, f"Published non-zero on refused case {name}!"
            honest_refusals.append({
                "name": name,
                "order": int(g3["order"]),
                "status": g3_st,
                "tier": g3["highest_tier"],
                "reason": g3["reason"],
                "ref_status": ref_st,
                "ref_tier": cref["highest_tier"],
            })

    summary = {
        "totalPairs": len(g3_rows),
        "inputSha256Matches": sha_matches,
        "exactCertifiedMatches": exact_cert_matches,
        "exactInsufficientMatches": exact_insuff_matches,
        "exactGuardRefusalMatches": exact_guard_matches,
        "falsePositives": false_positives,
        "countMismatches": count_mismatches,
        "safeRefusalsRequiringExternalOrCertR": honest_refusals,
        "safeRefusalCount": len(honest_refusals),
        "worstPublishedResidual": worst_pub_res,
        "worstFirstLambdaRelDiffVsCert": worst_first_lam_rel,
        "maxWorkerPeakWorkingSetBytes": max_wset_peak,
        "maxWorkerPeakJobCommitBytes": max_job_peak,
    }
    Path(args.out_json).write_text(json.dumps(summary, indent=2) + "\n", encoding="utf-8")
    print(json.dumps({k: v for k, v in summary.items() if k != "safeRefusalsRequiringExternalOrCertR"}, indent=2))
    print(f"Safe refusals ({len(honest_refusals)}):", [x["name"] for x in honest_refusals[:15]])
    assert sha_matches == 179, f"SHA mismatch: {sha_matches}/179"
    assert len(false_positives) == 0, f"FALSE POSITIVES DETECTED: {false_positives}"
    assert len(count_mismatches) == 0, f"COUNT MISMATCHES DETECTED: {count_mismatches}"
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
