"""Verify the saved projects against the corresponding audited same-mesh jobs."""
import csv
import hashlib
import json
import math
import sys
from pathlib import Path
from zipfile import ZipFile

folder = Path(sys.argv[1])
manifest = Path(sys.argv[2])
with manifest.open(encoding="utf-8-sig", newline="") as stream:
    expected = {r["shape"] for r in csv.DictReader(stream) if r["id"] == r["shape"] + "-mx"}
files = sorted((folder / "examples").glob("*.animusphere"))
assert {p.stem for p in files} == expected
records = []
for project in files:
    with ZipFile(project) as archive:
        model = json.loads(archive.read("input.json"))
    point = json.loads((folder / "actual" / (project.stem + "-mx.json")).read_text(encoding="utf-8-sig"))
    mesh = model["Mesh"]
    assert model["InputHash"] == project.with_suffix(".sha256").read_text()
    assert model["HalfWavelengthsMm"] == [40, 178.25, 300, 10000]
    def nodes(source):
        return {p["Id"]: (p["XMm"], p["ZMm"]) for p in source["Nodes"]}
    def strips(source):
        return sorted((s["StartNodeId"], s["EndNodeId"], s["ThicknessMm"], s["MaterialId"]) for s in source["Strips"])
    a, b = nodes(mesh), nodes(point)
    assert a.keys() == b.keys() and all(math.dist(a[key], b[key]) <= 1e-10 for key in a)
    assert strips(mesh) == strips(point)
    assert model["Loading"]["AxialForceN"] == model["Loading"]["MomentZMzNmm"] == 0
    assert math.isclose(model["Loading"]["MomentXMxNmm"], point["VariableStress"]["ReferenceMomentXMxNmm"], rel_tol=1e-12)
    records.append([project.name, hashlib.sha256(project.read_bytes()).hexdigest(), model["InputHash"]])
with (folder / "projects.csv").open("w", newline="") as stream:
    writer = csv.writer(stream)
    writer.writerow(["project", "packageSha256", "frozenInputSha256"])
    writer.writerows(records)
