"""Audit transport logs. No imports from G or P1. Run at N repo root."""
import json
from pathlib import Path
import sys
import numpy as np
import compare as n
import frozen

LABEL = dict(positive="AcceptedPositiveReal", negative="RejectedNegative",
             infinite="RejectedNonFinite", small="RejectedZeroOrNearZero")
REFUSALS = {"Zero", "Complex", "IndefiniteK", "SmallPivot"}
# Analytic spectra of the four-dimensional congruences and diagonal cases.
SAMPLES = {
    "Mixed": (3,[-.5,.25,1,2]), "Singular": (2,[-1,.5,2,np.inf]),
    "Repeated": (2,[.25,1,1,4]), "Near": (2,[.25,1,1/(1-2**-26),4]),
    "Truncation": (2,[-1/64,-1/128,.5,1]), "Short": (2,[-1,1]),
    "TinyMu": (2,[1,1e16]), "Floor": (1,[5e-13,1e-12]),
    "Tension": (1,[-1,-.5]), "Unloaded": (1,[np.inf,np.inf])}


def rows(path, markers):
    result = {}
    with Path(path).open(encoding="utf-8-sig") as f:
        for line in f:
            if not line.lstrip().startswith(markers):
                continue
            item = json.loads(line[line.index("{"):])
            key = (item["name"],item.get("backend","GR1"))
            n.require(key not in result,f"duplicate {key}")
            result[key] = item
    return result


def check(row,k,g,count,q,u,mat=None,mv=None):
    size = len(k)
    cand = sorted(row["candidates"],key=lambda x: np.inf if x["root"] is None else x["root"])
    r = np.array([np.inf if x["root"] is None else x["root"] for x in cand])
    err = n.match(q,r)
    n.metadata(size,len(r))
    n.metadata([LABEL[n.kind(x)] for x in q],[x["kind"] for x in cand])
    v = n.real([x["vector"] for x in cand]).T
    n.errors(np.ones(size),np.linalg.norm(v,axis=0),atol=0,rtol=1e-12)
    p = np.flatnonzero([n.kind(x)=="positive" for x in q])
    end = n.prefix(q[p],count)
    labels = [None]*size
    for index,s in enumerate(n.clusters(q[p]),1):
        for j in p[s]:
            labels[j] = index
    n.metadata(labels,[x["cluster"] for x in cand])
    n.metadata(list(r[p[:end]]),row["selected"])
    n.metadata((max(0,count-end),"Completed" if end>=count else "Failed"),
               (row["missing"],row["status"]))
    weights = np.ones(size)
    loss,angle = n.modes(q,u,v,weights)
    if np.any(g):
        recomputed = n.check_pairs(k,g,r,v)
        reported = n.real([x["residual"] for x in cand])
        n.require(np.all((reported>=0)&(reported<=n.RESIDUAL)), "bad backend residual")
        n.require(max(abs(recomputed-reported))<=1e-14, "inconsistent residual")
        worst = max(recomputed)
        ref_res = max(n.check_pairs(k,g,q,u))
        if row["name"] == "len_100":
            for j in [68,72,74]:
                print("recovered",j+1,r[j],recomputed[j])
    else:
        n.require(all(x["residual"] is None for x in cand) and not end,"zero denominator")
        worst = ref_res = "undefined"
    mat_err = mat_loss = "-"
    if mat is not None:
        mat_err = max(n.match(mat,r[p[:end]]))
    if mv is not None:
        j = mv.shape[1]
        n.require(n.prefix(q[p],j)==j, "incomplete reference vectors")
        mat_loss,_ = n.modes(mat[:j],mv,v[:,p[:j]],weights)
    return [len(p),sum(q<0),sum(np.isinf(q)),end,row["missing"],err.argmax()+1,
            max(err),worst,ref_res,loss,angle,mat_err,mat_loss]


def run(path):
    frozen.integrity()
    pencils = {name:(*frozen.pair(folder,c),r,v)
               for name,folder,c,r,v,_ in frozen.cases() if c.get("matrixFiles")}
    data = rows(path,("PENCIL ","FROZEN "))
    names = pencils.keys() | SAMPLES.keys() | REFUSALS
    n.metadata({(s,"GR1") for s in names}|{(s,"G1") for s in pencils},set(data))
    print("case check solve pos neg inf returned gap rank relQZ res refRes MAC_loss angle relMAT MAT_loss ms bytes")
    for name in sorted(names):
        row = data[name,"GR1"]
        size = row["n"]
        mat = mv = None
        if name in pencils:
            k,g,mat,mv = pencils[name]
            count = len(mat)
        else:
            k,g = [n.real(row[key]).reshape(size,size) for key in ("k","g")]
            if name in REFUSALS:
                ev = np.linalg.eigvalsh(k)
                n.require(min(ev)<=1e-12*max(ev),"unexpected K")
                n.metadata(("Failed",1,1,[],[]),(row["status"],row["count"],row["missing"],
                                                  row["selected"],row["candidates"]))
                from scipy.linalg import eigvals
                print(name,"Passed Failed unsafe_K",eigvals(k,g))
                continue
            count,expected = SAMPLES[name]
        n.metadata((len(k),count),(size,row["count"]))
        q,u = n.qz(k,g)
        if mat is None:
            n.match(expected,q)
        result = check(row,k,g,count,q,u,mat,mv)
        print(name,"Passed",row["status"],*result,row.get("ms","-"),row.get("bytes","-"))
    old = data["len_100","G1"]
    n.metadata(("Failed",[],10),(old["status"],old["selected"],old["missing"]))
    bad = [(i,x["residual"]) for i,x in enumerate(sorted(old["candidates"],key=lambda x:x["root"]),1)
           if x["residual"]>n.RESIDUAL]
    n.metadata([69,73,75],[i for i,_ in bad])
    print("G1 len_100 Failed reported",bad)


if __name__ == "__main__":
    run(sys.argv[1])
