"""Verify archived numerical outcomes and original-index/cluster identities. Python standard library."""
import csv
import json
import math
import sys
from collections import Counter
from pathlib import Path


def read(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def mac(x, y):
    return sum(a*b for a, b in zip(x, y, strict=True))**2 / (sum(a*a for a in x)*sum(b*b for b in y))


def baseline(folder, historic):
    current = read(folder/"actual/bending-baseline.json")
    prior = read(historic)
    assert len(current["points"]) == len(prior["points"]) == 25
    for i, (point, old) in enumerate(zip(current["points"], prior["points"], strict=True)):
        mode = point["modes"][0]
        assert point["status"] == old["status"] == "CertifiedModes"
        assert old["index"] == i and point["a"] == old["a"] and mode["ModeIndex"] == old["ModeIndex"]
        assert abs(mode["lambda"]/old["lambda"]-1) <= 1e-8 and mac(mode["vector"], old["mode"]) >= .999
    assert current["points"][-1]["a"] == 10000


def table(path):
    with path.open(encoding="utf-8-sig", newline="") as f:
        return list(csv.DictReader(f))


def verify(folder):
    runs = {p.stem: read(p) for p in (folder/"actual").glob("*.json")}
    loads = ("axial","bending","fixed-compression","fixed-tension","prop-compression","prop-tension")
    expected = {f"{load}-{band}" for load in loads for band in ("before","20k","40k")}
    expected.update(("bending-baseline","bending-valley","bending-tail","axial-tail","axial-crossing","axial-torsion"))
    assert runs.keys() == expected
    summary = []
    statuses = Counter()
    for name, run in sorted(runs.items()):
        points = run["points"]
        trace = run["SignatureScan"]
        assert run["status"] == "Completed" and len(run["lengths"]) <= 60
        assert len(points) <= 108 and len(trace["Passes"]) <= 6 and 0 < run["elapsedMs"] <= 180000
        assert sorted(a for p in trace["Passes"] for a in p["HalfWavelengthsMm"]) == [p["a"] for p in points]
        tracks = trace["LongWavelength"]["Branches"]
        assert len({b["TrackId"] for b in tracks}) == len(tracks)
        for b in tracks:
            assert run["Manifest"]["EvidenceId"] in b["EvidenceReference"]
            prev = None
            for obs in b["Observations"]:
                i = obs["OriginalLengthIndex"]
                ids = obs["OriginalModeNumbers"]
                assert prev is None or i == prev + 1
                assert set(ids) <= {m["ModeIndex"] for m in points[i]["modes"]} and ids
                if prev is None:
                    assert obs["AdjacentMac"] is None and obs["AdjacentMaxSubspaceAngleRadians"] is None
                elif len(ids) == 1:
                    assert obs["AdjacentMac"] >= .99 and obs["AdjacentMaxSubspaceAngleRadians"] is None
                else:
                    assert 0 <= obs["AdjacentMaxSubspaceAngleRadians"] <= math.acos(math.sqrt(.99))+1e-12
                prev = i
        minima = trace["LongWavelength"]["Minima"]
        for item in minima:
            i = item["Mode"]["OriginalLengthIndex"]
            assert item["Mode"]["OriginalModeNumber"] in {m["ModeIndex"] for m in points[i]["modes"]}
            if item["Location"] == 0:
                b = item["Bracket"]; l, h = b["LowerLengthIndex"], b["UpperLengthIndex"]
                assert l < i < h and b["State"] == 0 and points[h]["a"]/points[l]["a"]-1 <= .005
            else:
                assert i == (0 if item["Location"] == 1 else len(points)-1) and item["Bracket"] is None
        bad = [p for p in points if p["status"] != "CertifiedModes"]
        assert all(not p["modes"] for p in bad)
        if bad:
            assert all(m["Location"] == 0 for m in minima)
        peak_ws = max(p["workingSet"] for p in points)
        peak_job = max(p["jobCommit"] for p in points)
        assert 0 < max(peak_ws, peak_job) <= 512*1024**2
        counts = Counter(p["status"] for p in points)
        statuses.update(counts)
        summary.append(dict(run=name, initial=len(run["lengths"]), points=len(points), certified=counts["CertifiedModes"],
                            firstNoncertifiedMm=bad[0]["a"] if bad else None, outcomes=dict(counts), ms=run["elapsedMs"],
                            peakWorkerBytes=peak_ws, peakJobBytes=peak_job, minima=minima))
    for name in ("bending-20k","bending-tail"):
        r = runs[name]
        assert r["SignatureScan"]["LongWavelength"]["Minima"][0]["Location"] == 2
        assert all(l["modes"][0]["mx"] > h["modes"][0]["mx"] for l,h in zip(r["points"],r["points"][1:]))
    a, b = runs["bending-20k"]["points"][-1], runs["bending-tail"]["points"][0]
    assert a["a"] == b["a"] and mac(a["modes"][0]["vector"], b["modes"][0]["vector"]) >= .999
    valley = runs["bending-valley"]
    assert len(valley["SignatureScan"]["Passes"]) >= 3 and valley["SignatureScan"]["LongWavelength"]["Minima"][0]["Location"] == 0
    crossing = runs["axial-crossing"]
    group, = [t for t in crossing["SignatureScan"]["LongWavelength"]["Branches"]
              if t["Observations"][0]["OriginalModeNumbers"] == [1,2]]
    lo, hi = (group["Observations"][i]["OriginalLengthIndex"] for i in (0,-1))
    l, h = crossing["points"][lo-1]["modes"], crossing["points"][hi+1]["modes"]
    swap = [mac(l[i]["vector"],h[1-i]["vector"]) for i in (0,1)]
    assert min(swap) >= .99
    roots = table(folder/"audit/roots.csv")
    clusters = table(folder/"audit/clusters.csv")
    states = table(folder/"audit/points.csv")
    assert len(states) == sum(statuses.values()) and all(r["pass"]=="1" for r in roots+clusters)
    assert len(roots) == sum(len(p["modes"]) for r in runs.values() for p in r["points"])
    assert len(clusters) >= hi-lo+1
    assert len({(r["run"],r["index"],r["mode"]) for r in roots}) == len(roots)
    refined = read(folder/"audit/near-decimal.json")
    assert all(m["applicationMac"] >= .999 for m in refined["modes"])
    report = dict(runs=summary,statuses=dict(statuses),comparedModes=len(roots),maxPhysicalRelativeError=max(float(r["physicalError"]) for r in roots),
                  minIsolatedMac=min(float(r["mac"]) for r in roots if r["angle"]=="NaN"),
                  maxClusterAngle=max(float(r["angle"]) for r in clusters),
                  maxResidual=max(float(r[k]) for r in roots for k in ("refLeft","refRight","appOnRef","appMaxLR")),
                  crossingMac=swap, maxIndependentRootSpread=max(float(r["refSpread"]) for r in roots))
    (folder/"audit/summary.json").write_text(json.dumps(report, indent=2),encoding="utf-8")


if __name__ == "__main__":
    if not __debug__:
        raise RuntimeError("Verification requires assertions enabled")
    kind, output, prior = sys.argv[1:]
    baseline(Path(output), Path(prior))
    if kind == "all":
        verify(Path(output))
