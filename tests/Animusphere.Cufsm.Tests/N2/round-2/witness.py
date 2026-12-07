"""Final-column checks. All vectors use the original free DOF coordinates."""
import hashlib
import json
import sys
from pathlib import Path

import flint as ft
import numpy as np

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
from compare import groups, oracle, rational, read_json, space, vectors
from endpoints import matrices
from forensics import fro_ball


def columns(a):
    return hashlib.sha256(a.astype("<f8").tobytes(order="F")).hexdigest()


def ball_errors(k,g,q,cols):
    a,b,v = [ft.arb_mat(m.tolist()) for m in (k,g,cols)]
    av,bv = a*v,b*v
    an,bn = fro_ball(a),fro_ball(b)
    err=[]
    for j,x in enumerate(q):
        alpha,beta = (ft.arb(1),ft.arb(0)) if np.isinf(x) else (ft.arb(float(x)),ft.arb(1))
        norm=sum((v[i,j]**2 for i in range(len(q))),ft.arb(0)).sqrt()
        numerator=sum(((beta*av[i,j]-alpha*bv[i,j])**2 for i in range(len(q))),ft.arb(0)).sqrt()
        err.append(numerator/((abs(beta)*an+abs(alpha)*bn)*norm))
    return err


def exact_kernel(g, columns):
    a=rational(g)
    basis,null=a.numer_denom()[0].nullspace()
    assert a.rank()==90 and null==6
    ref=np.empty((len(g),null))
    for j in range(null):
        scale=max(abs(basis[i,j]) for i in range(len(g)))
        ref[:,j]=[float(ft.arb(ft.fmpq(basis[i,j],scale))) for i in range(len(g))]
    return space(ref,columns,[list(range(null))])


def main(repo,work,archive):
    names=("raw_ssPureBending1kNmL3000mmM123","average_ssPureBending1kNmL3000mmM123","J_J_Official_len_100")
    old=read_json(repo/"benchmarks/reports/N2/pairs.json")
    rows=read_json(work/"pairs.json")
    assert [(x["name"],x["shaK"],x["shaG"]) for x in rows]==[(x["name"],x["shaK"],x["shaG"]) for x in old]
    ft.ctx.prec=320
    details={}
    cluster_record={}
    for row in rows:
        name,n=row["name"],row["n"]
        base=work/"run/developer/full_run"
        primary=base/"g2_envelopes"/(name+".json")
        if not primary.exists(): primary=base/("envelope_"+name+".json")
        observed=read_json(work/"capture"/(name+".json"))["Certification"]
        named=read_json(primary)["Certification"]
        for field in ("Status","ReasonCode","Components","PublishedClusters","FullLambdas","PublishedLambdas","PublishedVectorsColMajor"):
            assert named[field]==observed[field], (name,field)
        if row["status"]==3: continue
        q,r,l,*_=vectors(work/"capture"/(name+".bin"),n)
        truth,left,right,source=oracle(name,work,archive)
        ref=np.array([np.inf if x is None else float(x) for x in truth])
        ci,ri=np.argsort(q),np.argsort(ref)
        records=[]
        for ix in groups(ref[ri]):
            ids=np.array(ix); subset=[list(range(len(ix)))]
            records.append([ix[0]+1,len(ix),*[space(y[:,ri[ids]],x[:,ci[ids]],subset)
                            for x,y in ((r,right),(l,left))]])
        cluster_record[name]=records
        if name not in names: continue
        k,g=matrices(repo,work,archive,name)
        ordered_index=70 if name==names[-1] else 89
        col,refcol=ci[ordered_index-1],ri[ordered_index-1]
        results={}
        for side,a,basis,target in (("right",k,r,right),("left",k.T,l,left)):
            gm=g if side=="right" else g.T
            errors=ball_errors(a,gm,q,basis)
            item=dict(sortedColumnResidual=errors[col].str(48),maxFullResidual=max(errors,key=float).str(48),
                      colSha=columns(basis[:,col]),fullBasisSha=columns(basis),
                      mac=space(target[:,[refcol]],basis[:,[col]],[[0]])[0])
            if name!=names[-1]:
                item["exactKernelMacAngleRankRatio"]=exact_kernel(gm,basis[:,np.isinf(q)])
            results[side]=item
        details[name]=dict(index=ordered_index,column=int(col+1),value=float(q[col]),K=row["shaK"],Kg=row["shaG"],
                           counts=row["counts"],basisRankRL=row["basisRankRL"],reference=source,**results,
                           claimedRL=[observed["MaxOriginalRightResidual"],observed["MaxOriginalLeftResidual"]])
    assert len(details)==3 and len(cluster_record)==187
    for file,obj in (("target-witness",details),("full-clusters",cluster_record)):
        (work/(file+".json")).write_text(json.dumps(obj,indent=1,allow_nan=False)+"\n")
    print("192 original identities and named/anonymous components checked;",len(cluster_record),"full cluster ledgers")


if __name__=="__main__":
    main(*map(Path,sys.argv[1:]))
