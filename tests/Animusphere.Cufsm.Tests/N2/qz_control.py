"""Correlated LAPACK control. Certified reference counts are read only after solving."""
import json
import sys
from pathlib import Path

import numpy as np
from scipy import linalg
from scipy.io import loadmat

from compare import digest, read_json, read_bin


def inputs(repo,work,archive):
    for file in sorted((archive/"in").glob("*.mat")):
        pair=loadmat(file)
        yield file.stem,pair["K"],pair["G"]
    for row in read_json(work/"j_inputs/j_manifest.json"):
        k,g=[read_bin(work/"j_inputs"/row[key]) for key in ("KFile","KgFile")]
        yield "J_"+row["Name"],k,g
        if row["Name"]=="J_Box_CC_UniformComp_L3000":
            yield "J_sym_"+row["Name"],(k+k.T)/2,(g+g.T)/2
    for file in (repo/"benchmarks/supplements/CR-v1").glob("*/K.bin"):
        yield "CR_"+file.parent.name,read_bin(file,"F"),read_bin(file.with_name("Kg.bin"),"F")


def run(repo,work,archive,out):
    out.mkdir()
    scored={r["name"]:r for r in read_json(work/"pairs.json")}
    output=[]
    for name,k,g in inputs(repo,work,archive):
        (alpha,beta),left,right=linalg.eig(k,g,left=True,right=True,homogeneous_eigvals=True)
        np.savez_compressed(out/(name+".npz"),alpha=alpha,beta=beta,left=left,right=right)
        bad=(alpha==0)&(beta==0)
        infinite=(beta==0)&~bad
        q=alpha[beta!=0]/beta[beta!=0]
        real=q[q.imag==0].real
        counts=[int(sum(real>1e-12)),int(sum(real<0)),int(infinite.sum()),int(sum((real>=0)&(real<=1e-12)))]
        row=scored[name]
        assert row["shaK"]==digest(k,"C") and row["shaG"]==digest(g,"C")
        nonreal=int(sum(q.imag!=0))
        output.append(dict(name=name,counts=counts,nonreal=nonreal,zeroZero=int(bad.sum()),
                     matches=(counts==row["counts"] and not nonreal and not bad.any()) if row["status"]!=3 else None))
    assert len(output)==192
    (out/"summary.json").write_text(json.dumps(output,indent=1)+"\n",encoding="utf-8")
    print("raw QZ",len(output),"count disagreements",sum(row["matches"]==False for row in output))


if __name__=="__main__":
    run(*map(Path,sys.argv[1:]))
