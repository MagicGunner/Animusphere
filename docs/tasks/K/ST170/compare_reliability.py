"""Compare locked historical pencils with ST170 replay outputs (column-major FP64)."""
import csv
import hashlib
import json
import math
from pathlib import Path
import struct
import sys

old, run = map(Path, sys.argv[1:3])
phase = sys.argv[3]
with (old / "final/points.csv").open(encoding="utf-8-sig") as source:
    rows = list(csv.DictReader(source))

def metrics(values):
    n = math.isqrt(len(values))
    assert len(values) == n*n
    digest = hashlib.sha256(struct.pack(f"<{n*n}d", *values)).hexdigest()
    diff = math.sqrt(sum((values[i*n+j]-values[j*n+i])**2 for j in range(n) for i in range(n)))
    norm = math.sqrt(sum(x*x for x in values))
    return digest, diff/norm if norm else 0

with (run / "final" / (phase+"-history.csv")).open("w", newline="") as output:
    writer = csv.writer(output)
    writer.writerow("id historicalStatus historicalLastStage comparedLoad historicalReason historicalLastAttempt oldVariableG oldK asymK oldLoad asymLoad newStatus newReason newK newLoad modes".split())
    for row in rows:
        axial = row["name"] == "axial" and row["status"] == "Uncertified"
        fixed = row["name"] in {"fixed1","fixed-1"}
        bend = row["name"] == "mx" and row["density"] == "1"
        if not (axial or fixed or bend):
            continue
        file = row["id"] + ".json"
        original = json.loads((old / "actual" / file).read_bytes())
        key = "F" if fixed else "G"
        prior = [*metrics(original["K"]), *metrics(original[key])]
        current = run / phase / file
        result = ["NotRun","","","",""]
        if current.is_file():
            d = json.loads(current.read_bytes())
            result = [d["status"],d.get("env",{}).get("Certification",{}).get("ReasonCode",""),
                      metrics(d["K"])[0] if "K" in d else "", metrics(d[key])[0] if key in d else "",len(d.get("modes") or [])]
            if phase == "baseline":
                assert original["status"] == d["status"] and all(original[k]==d[k] for k in ("K","G","F"))
        writer.writerow([row["id"],original["status"],"preload" if fixed and row["status"] != "Passed" else "variable",
                         key, original["env"]["Certification"]["ReasonCode"],original["env"]["Attempts"][-1]["ReasonCode"],metrics(original["G"])[0],*prior,*result])
