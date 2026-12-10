"""Audit ST170 product point files, resource envelopes, and desktop exports."""
import csv
import hashlib
import json
import math
from pathlib import Path
import struct
import sys

folder = Path(sys.argv[1])
report = folder / "final"
actual = folder / "actual"
rows = list(csv.DictReader((report / "points.csv").open(encoding="utf-8-sig")))
reliability = sys.argv[2:] == ["--reliability"]
if reliability:
    rows = [r for r in rows if int(r["density"]) <= 3 and
            not (r["name"] in {"fixed1", "fixed-1"} and r["t"] != "4")]
assert len(rows) == 445 and len({r["id"] for r in rows}) == len(rows)
assert not any(r["status"] in {"Failed", "NotRun", "ScanDeadline"} for r in rows)
candidate = [r for r in rows if r["name"] == "mx" and r["density"] == "1"]
assert len(candidate) == 51 and all(r["status"] == "Passed" for r in candidate)

def digest(values):
    return hashlib.sha256(struct.pack(f"<{len(values)}d", *values)).hexdigest()

hash_name = "original-suite-matrix-sha256.csv" if reliability else "actual-matrix-sha256.csv"
with (report / hash_name).open("w", newline="") as output:
    writer = csv.writer(output)
    writer.writerow(["case", "K_iEEE754_LE_column_major", "KgVariable", "KgFixed"])
    for row in rows:
        data = json.loads((actual / (row["id"] + ".json")).read_bytes())
        assert data["order"] in (48, 96, 144) and data["storage"] == "ColumnMajor"
        k, g = digest(data["K"]), digest(data["G"])
        if data["F"] is None:
            prov = data["env"]["Provenance"]
            assert k == prov["KSha256ColMajor"].lower() and g == prov["KgSha256ColMajor"].lower()
        writer.writerow([row["id"], k, g, digest(data["F"]) if data["F"] else ""])

def modes(name, i):
    return json.loads((actual / f"{name}-t4-s1-i{i}.json").read_bytes())["modes"]

for i in range(17):
    for name, other, factor in [("mx", "reverse", 1), ("mx", "fixedZero", 1), ("prop1", "scaled", 3)]:
        left, right = modes(name, i), modes(other, i)
        assert len(left) == len(right) >= 10
        for a,b in zip(left,right):
            assert math.isclose(a["LoadFactorLambda"], factor*b["LoadFactorLambda"], rel_tol=1e-6)
            sign = -1 if other == "reverse" else 1
            assert math.isclose(a["CriticalMomentXMxNmm"], sign*b["CriticalMomentXMxNmm"], rel_tol=1e-6)
            assert math.isclose(a["CriticalAxialForceN"], b["CriticalAxialForceN"], rel_tol=1e-6,abs_tol=1e-9)

pairs = []
for phase in ("before", "after"):
    base = folder / "editor"
    doc = json.loads((base / (phase + ".json")).read_bytes())
    with (base / (phase + ".csv")).open(encoding="utf-8-sig") as stream:
        exported = list(csv.DictReader(line for line in stream if not line.startswith("#")))
    samples = {(series["originalModeNumber"], v["originalLengthIndex"]): v for series in doc["series"] for v in series["samples"]}
    for row in exported:
        sample = samples[int(row["original_mode_number"]), int(row["original_length_index"])]
        for field,key in [("length_mm","lengthMm"),("load_factor","loadFactor"),("critical_moment_mx_nmm","criticalMomentXMxNmm"),("critical_axial_force_n","criticalAxialForceN"),("critical_compressive_stress_mpa","criticalCompressiveStressMpa")]:
            assert float(row[field]) == sample[key]
    assert len(samples) >= 170 and len(exported) >= len(samples)
    pairs.append((doc["series"],doc["provenance"]["resultDigestSha256"],exported))
assert pairs[0] == pairs[1], "Changed curve, source digest or numeric CSV on reopen"
print(f"{len(rows)} points, {len(candidate)} candidate stations, {len(pairs[0][2])} exported rows before/after")
