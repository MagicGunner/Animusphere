"""Summarize the complete independent comparisons by parameter family."""
import csv
import math
import sys
from collections import defaultdict
from pathlib import Path

folder = Path(sys.argv[1])
def rows(name):
    with (folder / name).open(encoding="utf-8-sig", newline="") as stream:
        return list(csv.DictReader(stream))

def family(row):
    return row["id"].split("-")[0]

def within(row, fields, limit):
    return all(float(row[field]) <= limit for field in fields)

def same_modes(row, fields):
    return all(float(row[field]) >= 0.999 for field in fields)

mesh = rows("mesh.csv")
scans = defaultdict(list)
for row in rows("scan.csv"):
    scans[row["id"], row["initialValley"]].append(row)
for group in scans.values():
    group.sort(key=lambda r: int(r["pass"]))

fields = ["family", "meshChecks", "meshPassed", "valleys", "scanPassed", "nonfiniteInitial"]
with (folder / "convergence-summary.csv").open("w", newline="", encoding="utf-8") as stream:
    writer = csv.DictWriter(stream, fieldnames=fields)
    writer.writeheader()
    initial = rows("initial-scan.csv")
    for name in sorted({family(row) for row in mesh}):
        checks = [row for row in mesh if family(row) == name]
        valleys = [g for g in scans.values() if family(g[0]) == name]
        mesh_ok = sum(within(r, ("change1","change2","vsReference"), 0.005)
                      and same_modes(r, ("MAC1","MAC2","MACReference")) for r in checks)
        scan_ok = sum(len(g) >= 2 and all(within(r, ("lengthChange","rootChange"), 0.005)
                      and same_modes(r, ("MAC",)) and r["endpoint"] == "0" for r in g[-2:]) for g in valleys)
        missing = sum(not math.isfinite(float(r["lowestRoot"])) for r in initial if family(r) == name)
        writer.writerow(dict(zip(fields, (name,len(checks),mesh_ok,len(valleys),scan_ok,missing))))
