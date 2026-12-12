"""Compare matrices and certified prefixes of two isolated runs, excluding optional adaptive samples."""
import csv
import json
import sys
from pathlib import Path


def compare(base, candidate):
    rows = []
    for key in ("A", "B", "R", "B303"):
        paths = sorted(base.glob(key + ("??.json" if key != "B303" else ".json")))
        if len(paths) != {"A": 60, "B": 48, "R": 48, "B303": 1}[key]:
            raise ValueError(f"Incomplete input {key}")
        for path in paths:
            old = json.loads(path.read_text())
            new = json.loads((candidate / path.name).read_text())
            if old["status"] != "CertifiedModes" or any(
                old[k] != new[k] for k in ["id", "a", "ContentHash", "K", "G", "status", "RequestedCount"]
            ):
                raise ValueError(f"Input or status differs at {path.stem}")
            differences = []
            for a, b in zip(old["modes"], new["modes"], strict=True):
                if a["ClusterId"] != b["ClusterId"]:
                    raise ValueError(f"Cluster mismatch at {path.stem}")
                difference = abs(b["LoadFactorLambda"] / a["LoadFactorLambda"] - 1)
                if not difference <= .001:
                    raise ValueError(f"Root mismatch at {path.stem}")
                differences.append(difference)
            rows.append([path.stem, old["a"], len(differences), max(differences)])
    with (candidate / "report/versions.csv").open("w", newline="", encoding="ascii") as stream:
        writer = csv.writer(stream)
        writer.writerow(["id", "mm", "count", "maxRelativeRootChange"])
        writer.writerows(rows)
    print(len(rows), sum(row[2] for row in rows), max(row[3] for row in rows))


if __name__ == "__main__":
    compare(Path(sys.argv[1]), Path(sys.argv[2]))
