"""Apply the signed gates to measured observations. Exit 1 denotes failed acceptance."""
import json
import sys
from pathlib import Path
import flint as ft

def read(p):
    return json.loads(p.read_text(encoding="utf-8-sig"))

def main(work):
    rows=read(work/"pairs.json")
    targets=read(work/"target-witness.json")
    endpoints=read(work/"endpoints.json")
    resource=read(work/"budget.json")
    probes={r["label"]:r for r in resource["cases"]}
    failures=[]
    def gate(ok,message):
        if not ok:
            failures.append(message)
    gate(len(rows)==192 and all(not x["issues"] for x in rows),"192-pair numerical comparison")
    for name,case in targets.items():
        for side in ("left","right"):
            col=case[side]
            gate(ft.arb(col["maxFullResidual"])<=ft.arb("1e-8") and col["mac"]>=.999,name+" "+side)
            if "exactKernelMacAngleRankRatio" in col:
                _,angle,ratio=col["exactKernelMacAngleRankRatio"]
                gate(angle<=1e-6 and ratio>1e-12,name+" kernel "+side)
    for d in (999999999999,1000000000000,1000000000001):
        for k in (1,2):
            dims=([1]*k if d<1000000000000 else [2])
            gate(probes[f"gap d={d} k={k}"]["dimensions"]==dims,"exact cluster "+str((d,k)))
    gate(resource["roundTripped"]==endpoints["counts"]["endpoints"]==44164 and
         not endpoints["unmatched"],"exact rational endpoints")
    rejected=probes["128 order stage 64"]
    gate(rejected["status"]=="RefusedResourceBudget" and rejected["PublishedCount"]==0
         and rejected["mainThreadAllocated"]<128*128*8,"early stage guard")
    for label in ("invalid shape","pre-cancelled","in-flight cancellation","expired batch","in-flight batch cutoff"):
        gate(probes[label]["PublishedCount"]==0,label)
    scalar=probes["scalar stage 120 tree 120"]
    gate(scalar["PublishedCount"]==0,"scalar certificate executed in uncapped parent with 120-byte process budget")
    small=probes["connected DSYGVD exact stage cap"]
    n=small["order"]
    # Three distinct K/Kg pairs (held caller, pinned ABI arguments, private shim copies)
    # plus outArr and out_tmp. Excludes all LAPACK workspace and object headers.
    lower=8*(6*n*n+2*(2*n*n+7*n+2))
    if small["PublishedCount"] and any(a["AbiReturnCode"]==0 for a in small["attempts"]):
        gate(lower<=small["MaxExplicitFp64StageBytes"],"connected native stage exceeds explicit byte cap")
    tiny=probes["eight impossible job cap"]
    gate(tiny["WorkerPeakJobCommitBytes"]<=tiny["MaxWorkerTreePeakBytes"],"worker startup peak exceeds reduced Job limit")
    slow=resource["slowStage"]
    gate(slow["status"]=="RefusedTimeout" and slow["PublishedCount"]==0,"single native call exceeded its deadline and was reported as a mathematical refusal")
    values=[x for x in rows if "fullR" in x]
    rollup=dict(finiteRoots=endpoints["counts"]["finiteRoots"],fullSpectra=len(values),
        maxOriginalRL=[max(x["fullResRL"][j] or 0 for x in values) for j in range(2)],
        minFullMacRL=[min(x[key][0] for x in values) for key in ("fullR","fullL")],
        maxFullAngleRL=[max(x[key][1] for x in values) for key in ("fullR","fullL")],
        minFullClusterRankRatioRL=[min(x[key][2] for x in values) for key in ("fullR","fullL")],
        maxRelativeFull=max(x["relativeFull"] for x in values),maxWS=max(x["workerWS"] for x in rows),
        maxJob=max(x["workerJob"] for x in rows),maxMs=max(x["ms"] for x in rows))
    result=dict(windows="Failed" if failures else "Pass",failures=failures,nativeStageLowerBound=lower,
                numeric=rollup,linux="Blocked / NotRun",macos="Blocked / NotRun")
    (work/"decision.json").write_text(json.dumps(result,indent=2)+"\n")
    print(json.dumps(result))
    return int(bool(failures))

if __name__=="__main__":
    sys.exit(main(Path(sys.argv[1])))
