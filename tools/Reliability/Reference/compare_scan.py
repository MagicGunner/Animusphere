"""Check station and published root identities between the independent driver and a completed Desktop scan."""
import argparse
import csv
import json
import math
from pathlib import Path


def compare(run, scans):
    point_counts = {}
    with (run / "report/points.csv").open(encoding="utf-8") as file:
        for row in csv.DictReader(file):
            point_counts[row["id"]] = int(row["count"])
    results = {}
    for name, points, expected, spec in (("A", 60, 92, "A-60-10-on"),
                                         ("B", 48, 48, "B-48-10-on"),
                                         ("R", 48, 48, "B-48-10-on-6000")):
        file = scans / (spec + ".json")
        data = json.loads(file.read_text(encoding="utf-8"))
        if not (data["service"] and data["status"].strip() == "Completed" and
                not data["diagnostic"] and len(data["points"]) == expected):
            raise ValueError(f"Incomplete or diagnostic scan {file}")
        count = 0
        for i, point in enumerate(data["points"]):
            station = f"{name}{i+1:02d}" if i < points else f"F{i-points+1:02d}"
            actual = json.loads((run / f"{station}.json").read_text())
            if not (actual["ContentHash"] == data["ContentHash"] and
                    actual["status"] == point["status"] == "CertifiedModes" and
                    actual["a"] == point["length"] and
                    len(point["roots"]) == point_counts[station] == len(actual["modes"])):
                raise ValueError(f"Station mismatch {station}")
            for a, b in zip(actual["modes"], point["roots"], strict=True):
                if not (math.isfinite(a["LoadFactorLambda"]) and
                        all(a[key] == b[key] for key in ["LoadFactorLambda", "NormalizedResidual", "ClusterId"])):
                    raise ValueError(f"Mode mismatch {station}")
                count += 1
        results[name] = {"stations": expected, "roots": count,
                         "sameLengthsRootsResidualsAndClusterIds": True}
    return results


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("run", type=Path)
    parser.add_argument("scans", type=Path)
    args = parser.parse_args()
    print(json.dumps(compare(args.run, args.scans), indent=2))
