"""Summarize isolated scans. Do not count partial scans as successful or diagnostics as product runs."""
import csv
import json
import math
import sys
from statistics import median
from pathlib import Path


def read(file):
    return json.loads(file.read_text(encoding="utf-8-sig"))


def write(file, rows):
    with file.open("w", encoding="utf-8", newline="") as out:
        writer = csv.DictWriter(out, rows[0], lineterminator="\n")
        writer.writeheader()
        writer.writerows(rows)


def measure(points):
    pairs = [pair for point in points for pair in point["pairs"]]
    profiles = [pair["Profile"] for pair in pairs]
    routes = [step for pair in pairs for step in pair["route"]]

    def peak(key):
        return max((pair[key] for pair in pairs), default=None)

    return dict(roots=sum(len(p["roots"]) for p in points),
                positives=sum(pair["PositiveCount"] for pair in pairs),
                negatives=sum(pair["NegativeCount"] for pair in pairs),
                completedNative=int(sum(p["nativeCalls"] for p in profiles)),
                assemblyMs=sum(p["hostMs"]["assembly"] for p in points),
                hostResidualMs=sum(p["hostMs"].get("residual", 0) for p in points),
                **{k+"Ms": sum(p.get(k, 0) for p in profiles)
                   for k in ("lapack", "positive", "residual", "completion", "enclosure",
                             "inertia", "rank", "clusterAudit")},
                compensated=sum(s["MethodId"] == "CompensatedGershgorin" for s in routes),
                ball288=sum(s["MethodId"] == "Ball288" for s in routes),
                ball288Ms=sum(s["ElapsedMilliseconds"] for s in routes if s["MethodId"] == "Ball288"),
                solverRoundTripMs=sum(p["TotalElapsedMilliseconds"] for p in pairs),
                workerPeakWsBytes=peak("WorkerPeakWorkingSetBytes"),
                workerPeakJobCommitBytes=peak("WorkerPeakJobCommitBytes"))


def rounded(metrics):
    return {k: round(v, 4) if k.endswith("Ms") else v for k, v in metrics.items()}


def inspect(run, file, scan, stations):
    data = read(file)
    pts = data["points"]
    label = dict(run=run, spec=file.stem, order=data["order"])
    if len(set(p["length"] for p in pts)) != len(pts):
        raise ValueError(f"{file}: repeated point")
    for i, p in enumerate(pts, 1):
        if p["order"] != data["order"] or not all(
            math.isfinite(r["LoadFactorLambda"]) and r["LoadFactorLambda"] > 0 and
            0 <= r["NormalizedResidual"] <= 1e-8 for r in p["roots"]
        ) or any(pair.get("outOfInterval") for pair in p["pairs"]):
            raise ValueError(f"{file}: bad station {i}")
        stations.append(dict(**label, index=i, halfWaveMm=p["length"], status=p["status"],
                             pointMs=p["elapsedMs"], **rounded(measure([p])),
                             trace=" | ".join(p["trace"])))
    metrics = measure(pts)
    if run == "V1.0.1" and data["name"] not in ("D", "T") and (
            len(pts) < data["count"] or any(p["status"] != "CertifiedModes" for p in pts)):
        raise ValueError(f"{file}: incomplete candidate scan")
    if "Failed" not in data["status"] and (data["Started"] != len(pts) or
            data["HostNativeCalls"] != metrics["completedNative"]):
        raise ValueError(f"{file}: incomplete instrumentation")
    scan.append(dict(**label, initial=data["count"], k=data["k"],
                     path="service" if data["service"] else "diagnostic",
                     chaining="off" if data["diagnostic"] else "on",
                     status=data["status"].strip(), scanMs=data["scanMs"],
                     medianPointMs=median(p["elapsedMs"] for p in pts) if pts else None,
                     maxPointMs=max((p["elapsedMs"] for p in pts), default=None),
                     started=data["Started"], finished=len(pts), solverCalls=data["SolverCalls"],
                     nativeCalls=data["HostNativeCalls"], hostPeakWsBytes=data["hostPeak"],
                     **rounded(metrics), meshHash=data["ContentHash"]))
    return data


def verify(candidate, examples):
    for key, n, points, roots in (("A-60-10-on", 84, 92, 920), ("B-48-10-on", 192, 48, 497),
                                  ("B-48-10-on-6000", 192, 48, 499)):
        data = candidate[key]
        if (not data["service"] or data["status"].strip() != "Completed" or data["scanMs"] > 180000 or
                data["order"] != n or len(data["points"]) != points or
                any(p["status"] != "CertifiedModes" or len(p["roots"]) < 10 for p in data["points"]) or
                sum(len(p["roots"]) for p in data["points"]) != roots):
            raise ValueError(f"{key}: missing certified points or roots")
        if examples and key != "B-48-10-on":
            result = read(examples / f"{n}.json")
            if (data["ContentHash"] != result["ContentHash"] or len(result["points"]) != points or
                    {p["length"]: p["roots"] for p in data["points"]} !=
                    {p["LengthMm"]: p["modes"] for p in result["points"]}):
                raise ValueError(f"{key}: release example differs")
            print(key, points, roots, result["scanMs"], "ms, exact release match")
    refused = candidate["D-2-10-on"]
    if refused["order"] != 292 or "K2.General.Order" not in refused["status"] or any(
        refused[k] for k in ("Started", "SolverCalls", "HostNativeCalls")
    ):
        raise ValueError("D: missing admission guard")
    tension = candidate["T-48-10-on"]
    if ("K2.NoPositiveRoot" not in tension["status"] or len(tension["points"]) != 48 or
            any(p["roots"] or p["status"] != "NoPositiveRoot" or
                not any("1..48=Negative" in trace for trace in p["trace"]) or
                p["pairs"][0]["NegativeCount"] != 48 for p in tension["points"])):
        raise ValueError("T: unexplained missing modes")


if __name__ == "__main__":
    if len(sys.argv) not in (4, 5):
        sys.exit("summarize.py <before-folder> <candidate-folder> <output> [unpacked-v101-examples]")
    scans, stations = [], []
    for run, directory in zip(("V1.0", "V1.0.1"), map(Path, sys.argv[1:3])):
        results = {f.stem: inspect(run, f, scans, stations) for f in sorted(directory.glob("*-*.json"))}
        if not results:
            raise ValueError(f"No measurements in {directory}")
    verify(results, Path(sys.argv[4]) if len(sys.argv) == 5 else None)
    out = Path(sys.argv[3])
    out.mkdir(parents=True, exist_ok=True)
    write(out / "benchmark.csv", scans)
    write(out / "stations.csv", stations)
    print(len(scans), "scans and", len(stations), "completed stations")
