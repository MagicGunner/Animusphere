import csv
import hashlib
import json
import math
import sys
from collections import Counter
from pathlib import Path
from zipfile import ZipFile


def read_json(package, name):
    return json.loads(package.read(name))


def verify_saved_runs(evidence, replay):
    source = (evidence / "from-final-zip/SOURCE.txt").read_text().strip()
    editor_checks = json.loads((evidence / "editor-regression-r2/editor-check.json").read_bytes())
    expected = {row["thickness"]: row for row in editor_checks["rows"]}
    with (replay / "final/points.csv").open(newline="") as stream:
        references = {row["id"]: float(row["refMin"]) for row in csv.DictReader(stream)}

    runs = []
    for thickness in (2, 4, 6):
        path = evidence / "gui" / f"t{thickness}.animusphere"
        with ZipFile(path) as package:
            draft = read_json(package, "editor-draft.json")
            inputs = read_json(package, "input.json")
            project = read_json(package, "manifest.json")
            result = read_json(package, "result.json")
            analysis = result["AnalysisResult"]
            manifest = analysis["Manifest"]
            mesh = inputs["Mesh"]
            mesh_hash = mesh["ContentHash"]
            input_hash = inputs["InputHash"]
            assert draft["RegionSubdivisions"] == {"flat-top": 2}
            assert draft["StraightSubdivisionsText"] == "1" and draft["CornerSubdivisionsText"] == "2"
            assert float(draft["ThicknessText"]) == thickness
            assert mesh_hash == expected[thickness]["refined"] != expected[thickness]["baseline"]
            assert result["BoundMeshHash"] == manifest["MeshHash"] == mesh_hash
            assert manifest["InputHash"] == result["BoundInputHash"] == project["InputSnapshotSha256"] == input_hash
            assert result["ResultSectionMesh"] == mesh and manifest["CoreCommit"] == source
            assert result["StalenessState"] == project["StalenessState"] == "Current"
            assert result["Provenance"]["SourceKind"] == "Autonomous"
            assert result["SummaryClassificationStatus"] == "Unclassified" and not result["IsEligibleForDesignCodeInput"]
            assert all(strip["ThicknessMm"] == thickness for strip in mesh["Strips"])
            assert len(mesh["Nodes"]) == len(mesh["Strips"]) == 13
            ends = Counter(node for strip in mesh["Strips"] for node in (strip["StartNodeId"], strip["EndNodeId"]))
            assert len(ends) == 13 and set(ends.values()) == {2}
            assert len({(n["XMm"], n["ZMm"]) for n in mesh["Nodes"]}) == 13
            points = analysis["Points"]
            vector_entries = project["EigenvectorEntries"]
            assert len(points) == len(vector_entries) == 17
            assert [point["LengthMm"] for point in points] == inputs["HalfWavelengthsMm"]

            max_independent_first_error = max_replay_root_error = 0.0
            for index, (point, entry) in enumerate(zip(points, vector_entries, strict=True)):
                sample = f"mx-t{thickness}-s1-i{index}"
                witness = json.loads((replay / f"actual/{sample}.json").read_bytes())
                replay_nodes = [
                    {"Id": node["Id"], "XMm": node["XMm"], "ZMm": node["ZMm"], **node["DofFlags"]}
                    for node in witness["Nodes"]
                ]
                region_kinds = ("Flat", "Corner", "Web", "Flange", "Lip", "Custom")
                replay_strips = [
                    {**strip, "RegionKind": region_kinds[strip["RegionKind"]]} for strip in witness["Strips"]
                ]
                assert mesh["Nodes"] == replay_nodes and mesh["Strips"] == replay_strips
                assert math.isclose(point["LengthMm"], witness["a"], rel_tol=5e-12)
                assert point["BucklingStatus"] == "CertifiedModes" and len(point["Modes"]) == 10
                assert point["LongitudinalTerms"] == [1] and point["EndCondition"] == "SimplySupported"
                assert entry["ModeCount"] == 10 and entry["TotalDofCount"] == 52
                vector = package.read(entry["EntryPath"])
                assert len(vector) == 52 * 10 * 8 and hashlib.sha256(vector).hexdigest() == entry["ContentSha256"]
                roots = [mode["LoadFactorLambda"] for mode in point["Modes"]]
                assert all(math.isfinite(root) and root > 0 for root in roots)
                assert all(mode["NormalizedResidual"] <= 1e-8 for mode in point["Modes"])
                ref_min = references[sample]
                max_independent_first_error = max(max_independent_first_error, abs(roots[0] / ref_min - 1))
                for actual, prior in zip(roots, witness["modes"], strict=True):
                    max_replay_root_error = max(max_replay_root_error, abs(actual / prior["LoadFactorLambda"] - 1))

            assert max_independent_first_error <= 0.001 and max_replay_root_error <= 0.001
            runs.append({
                "thicknessMm": thickness,
                "inputHash": input_hash,
                "baselineMeshHash": expected[thickness]["baseline"],
                "meshHash": mesh_hash,
                "evidenceId": manifest["EvidenceId"],
                "sourceRevision": source,
                "order": 52,
                "points": len(points),
                "modes": sum(len(point["Modes"]) for point in points),
                "firstRootAt40Mm": points[0]["Modes"][0]["LoadFactorLambda"],
                "maxIndependentFirstRootDifference": max_independent_first_error,
                "maxP3ReplayRootDifference": max_replay_root_error,
                "fileSha256": hashlib.sha256(path.read_bytes()).hexdigest()
            })

    with ZipFile(evidence / "gui/t4-outside-saved.animusphere") as package:
        draft = read_json(package, "editor-draft.json")
        inputs = read_json(package, "input.json")
        project = read_json(package, "manifest.json")
        result = read_json(package, "result.json")
        assert draft["RegionSubdivisions"] == {"flat-top": 2, "flat-right": 2}
        assert project["ActiveSelection"] is None
        assert result["StalenessState"] == project["StalenessState"] == "StaleRequiresRecompute"
        assert result["BoundMeshHash"] == expected[4]["baseline"] != inputs["Mesh"]["ContentHash"]
        outside = {"meshHash": inputs["Mesh"]["ContentHash"], "staleMeshHash": result["BoundMeshHash"]}
    return {"runs": runs, "savedOutsideAdmission": outside}


if __name__ == "__main__":
    ui_evidence, p3_replay = map(Path, sys.argv[1:])
    print(json.dumps(verify_saved_runs(ui_evidence, p3_replay), indent=2))
