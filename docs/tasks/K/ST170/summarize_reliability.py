"""Join independent reviews to actual historical identities; keep refusals and missing points."""
import csv
from collections import Counter
from hashlib import sha256
import json
import math
from pathlib import Path
import struct
import sys

run = Path(sys.argv[1])
report = run / "final"

def read_csv(path):
    with path.open(encoding="utf-8-sig", newline="") as stream:
        return list(csv.DictReader(stream))

def save(name, rows):
    with (report/name).open("w",encoding="utf-8",newline="") as stream:
        writer=csv.DictWriter(stream, fieldnames=rows[0].keys())
        writer.writeheader()
        writer.writerows(rows)

def digest(values):
    return sha256(struct.pack(f"<{len(values)}d",*values)).hexdigest()

def asymmetry(values,n):
    norm=math.sqrt(sum(x*x for x in values))
    return math.sqrt(sum((values[i*n+j]-values[j*n+i])**2 for i in range(n) for j in range(n)))/norm if norm else 0

points={r["id"]:r for r in read_csv(report/"points.csv")}
assert len(points)==717
history=read_csv(report/"actual-history.csv")
counts=Counter(r["historicalStatus"] for r in history)
assert counts=={"Uncertified":61,"InitialIndeterminate":32,"CertifiedModes":53}
trace_dir=run/"historical-traces"
old_qz={(r["id"],r["pencil"]):r for r in read_csv(run/"historical-qz/diagnostics.csv")}
for row in history:
    case=row["id"]
    result=points[case]
    row.update({k:result[k] for k in ("status","order","count","maxRootError","maxResidual","minMAC","maxAngle")})
    row["firstSkewK"]=row["firstSkewG"]=""
    tested=old_qz.get((case,"preload" if case.startswith("fixed") else "variable"),{})
    for key in ("condA","condB","complexCount","maxAbsImag"):
        row["historicalQz_"+key]=tested.get(key,"")
    trace=trace_dir/(case+".json")
    if trace.exists():
        snaps=json.loads(trace.read_bytes())
        for snap in snaps:
            name=snap["MatrixName"]
            skew=asymmetry(snap["Values"],snap["RowCount"])
            if name.endswith("_local"):
                assert not skew,(case,name)
            if name.endswith("_global") and skew:
                key="firstSkewG" if "_kg_" in name else "firstSkewK"
                if not row[key]:row[key]=name
    assert row["status"]=="Passed",case
save("historical-review.csv",history)

stages=[]
hashes=[]
curves={}
for case,row in points.items():
    p=run/"actual"/(case+".json")
    data=json.loads(p.read_bytes()) if p.exists() else {}
    group=curves.setdefault((row["name"],row["t"],row["density"]),[])
    group.append((row,data.get("scanElapsedMs",0)))
    if "K" not in data:continue
    k,g=data["K"],data["G"]
    f=data["F"]
    assert not asymmetry(k,data["order"]) and not asymmetry(g,data["order"])
    if f:assert not asymmetry(f,data["order"])
    env=data["env"]
    cert=env["Certification"]
    limits=data["Budget"]
    assert limits["MaxOrder"]==240 and limits["MaxWorkCapBytes"]==16*2**20
    assert limits["MaxExplicitFp64StageBytes"]==32*2**20 and limits["MaxWorkerTreePeakBytes"]==512*2**20
    assert (limits["SingleFp64TimeoutMs"],limits["FullPairTimeoutMs"],limits["CancelGraceMs"])==(10000,120000,1000)
    if data["status"]!="CertifiedModes":assert not data.get("modes"),case
    for attempt in env["Attempts"]:
        stages.append(dict(id=case,status=data["status"],order=data["order"],tier=attempt["Tier"],
                           method=attempt["MethodId"],reason=attempt["ReasonCode"],elapsedMs=attempt["ElapsedMilliseconds"],
                           workspaceB=attempt["WorkspaceBytes"],workerB=attempt["WorkerPeakBytes"],
                           peakJobB=cert["WorkerPeakJobCommitBytes"],peakWorkingSetB=cert["WorkerPeakWorkingSetBytes"],
                           pointMs=data["elapsedMs"],scanMs=data["scanElapsedMs"]))
        assert attempt["WorkspaceBytes"]<=limits["MaxWorkCapBytes"]
    assert cert["WorkerPeakJobCommitBytes"]<=limits["MaxWorkerTreePeakBytes"]

    hashes.append(dict(id=case,inputFileSha=sha256(p.read_bytes()).hexdigest(),
                       K=digest(k),G=digest(g),F=digest(f) if f else ""))
save("actual-matrix-sha256.csv",hashes)
save("attempts.csv",stages)
summaries=[]
for (name,t,density),group in sorted(curves.items()):
    statuses=Counter(row["status"] for row,_ in group)
    valid=[row for row,_ in group if row["status"]=="Passed"]
    minimum=min(valid,key=lambda r:float(r["refMin"])) if valid else None
    summaries.append(dict(load=name,t=t,density=density,order=group[0][0]["order"],statuses=json.dumps(statuses),
                          completePassedSweep=len(valid)==17,minCheckedIndex=minimum["index"] if minimum else "",
                          observedWallMs=max(ms for _,ms in group)))
save("sweep-status.csv",summaries)
assert all(r["status"] not in {"Failed","NotRun"} for r in points.values()),"Check individual rows"
for r in points.values():
    if r["name"] in ("fixed1","fixed-1"):assert r["status"]=="Passed",r["id"]
    if r["name"]=="allTension":assert r["status"]=="VerifiedNoPositiveRoot"
print(len(points),Counter(r["status"] for r in points.values()))
