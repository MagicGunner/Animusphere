"""Small independent witnesses, reference-source checks and case-level exceptions."""
import json
import hashlib
import math
import sys
from pathlib import Path
from fractions import Fraction

import flint as ft
import numpy as np
from scipy.io import loadmat

from compare import vectors, read_json, groups, residual, space, read_bin, rational


def fro_ball(a):
    return sum(x*x for x in a.entries()).sqrt()


def main(repo, work, archive):
    ft.ctx.prec=320
    result={}
    manifests={}
    for base in (repo/"benchmarks/fixtures",repo/"benchmarks/supplements/CR-v1"):
        entries=read_json(base/"manifest.json")["files"]
        assert {x["path"] for x in entries} | {"manifest.json"} == {p.relative_to(base).as_posix() for p in base.rglob("*") if p.is_file()}
        for x in entries:
            p=base/x["path"]
            assert p.stat().st_size==x["bytes"] and hashlib.sha256(p.read_bytes()).hexdigest()==x["sha256"]
        manifests[base.name]=[len(entries),sum(x["bytes"] for x in entries),hashlib.sha256((base/"manifest.json").read_bytes()).hexdigest()]
    result["sources"]=manifests
    result["rounding"]=[]
    for x in read_json(work/"rounding.json"):
        q=Fraction(int(x["num"]),int(x["den"]))
        lo,hi=float(x["lo"]),float(x["hi"])
        assert lo<=q<=hi and math.nextafter(lo,math.inf)==hi
        result["rounding"].append([str(q),lo.hex(),hi.hex()])
    d=999999999999
    gap=Fraction(10**6,d)
    assert gap>Fraction(1,10**6)
    probe=read_json(work/"probes.json")
    assert probe[0]["dimensions"]==[1] and probe[1]["dimensions"]==[2]
    result["twoMode"]={"lower":str(1-gap),"upper":"1","actualGap":str(gap),"excess":str(gap-Fraction(1,10**6)),"probes":probe}

    case="J_Official_len_100"
    n=76
    k,g=[read_bin(work/"j_inputs"/(case+"_"+key+".bin")) for key in ("K","Kg")]
    full,vr,vl,*_=vectors(work/"capture"/("J_"+case+".bin"),n)
    errors=[residual(k.T,g.T,[q],vl[:,j:j+1]) for j,q in enumerate(full)]
    j=int(np.argmax(errors))
    a,b=[ft.arb_mat(x.T.tolist()) for x in (k,g)]
    y=ft.arb_mat(vl[:,j:j+1].tolist())
    q=ft.arb(full[j])
    independent=fro_ball(a*y-(b*y)*q)/((fro_ball(a)+abs(q)*fro_ball(b))*fro_ball(y))
    assert independent > ft.arb("1e-8")
    cert=read_json(work/"capture"/("J_"+case+".json"))["Certification"]
    result[case]={"bufferColumn1":j+1,"orderedIndex1":int(np.where(np.argsort(full)==j)[0][0])+1,"lambda":float(q),
                  "returnedLeftResidual":independent.str(48),"claimedFullLeft":cert["MaxOriginalLeftResidual"],
                  "leftColumnSha":hashlib.sha256(vl[:,j].astype("<f8").tobytes()).hexdigest()}
    for key in ("raw","average"):
        name=key+"_ssPureBending1kNmL3000mmM123"
        n=96
        data=loadmat(archive/"in"/(name+".mat"))
        full,vr,vl,*_=vectors(work/"capture"/(name+".bin"),n)
        c=np.argsort(full)
        g=data["G"]
        # Independent exact left and right kernels in original free DOF coordinates.
        nullspace={}
        for side,mat,got in (("right",g,vr),("left",g.T,vl)):
            a=rational(mat)
            basis,null=a.numer_denom()[0].nullspace()
            assert null==6 and a.rank()==90
            ref=np.array([[float(ft.arb(ft.fmpq(basis[i,j],max(abs(basis[h,j]) for h in range(n))))) for j in range(null)] for i in range(n)])
            nullspace[side]=space(ref,got[:,np.isinf(full)],[list(range(null))])
        with np.load(archive/"cert"/(name+".npz")) as old:
            o=np.argsort(old["q"])
            # G2 constructed each simple finite column by a validated minor on the
            # original rational block; compare the same sorted eigenvalue directly.
            vals=old["q"][o]
            candidates=[]
            for ix in groups(vals):
                if len(ix)==1:
                    i=ix[0]
                    mac=space(old["right"][:,o[[i]]],vr[:,c[[i]]],[[0]])[0]
                    candidates.append((mac,i,int(c[i]),float(vals[i])))
            mac,i,col,value=min(candidates)
        result[name]={"exactKernelAnglesRL":[nullspace["right"][1],nullspace["left"][1]],
                      "archivedMinorWorstRightMac":mac,"finiteSortedIndex1":i+1,"bufferColumn1":col+1,"lambda":value}
    links={"J01_PB_Centroid":"raw_ssPureBending1kNmL3000mmM123","J01_PB_FrozenStress":"raw_ssPureBending1kNmL3000mmM123","J_Box_CC_UniformComp_L3000":"raw_ccUniformCompressionL3000mmM123","J_Box_SS_UniformComp_a200":"raw_ssUniformCompressionA200mm","J_Official_len_001":"len_001","J_Official_len_055":"len_055","J_Official_len_100":"len_100","J_Derived_cc_135":"cc_135","J_Derived_pb_a30":"bend_30"}
    assembly={}
    for name,source in links.items():
        mat=loadmat(archive/"in"/(source+".mat"))
        k,g=[read_bin(work/"j_inputs"/(name+"_"+key+".bin")) for key in ("K","Kg")]
        assembly[name]=[source,*[np.linalg.norm(x-mat[key])/np.linalg.norm(mat[key]) for key,x in (("K",k),("G",g))]]
    # The archive's sc_135 has a different term set. Use the matching C fixture.
    d=read_json(repo/"benchmarks/fixtures/derived_small_suite/bc_multiterm.json")
    sc=next(x for x in d["cases"] if x["subcaseId"]=="sc_123")
    name="J_Derived_sc_123"
    sk,sg=[read_bin(work/"j_inputs"/(name+"_"+key+".bin")) for key in ("K","Kg")]
    _,_,_,pub,pr,_=vectors(work/"capture"/("J_"+name+".bin"),len(sk))
    sq=np.array(sc["loadFactors"])
    sv=np.array(sc["mode1Vector"]).reshape(-1,1)
    result["sc123Frozen"]={"relativeFirst6":float(max(abs(pub[:6]/sq-1))),
        "mode1MAC":space(sv,pr[:,:1],[[0]])[0],"mode1Residual":residual(sk,sg,sq[:1],sv),
        "matrixFiles":sc["matrixFiles"]}
    name="J_Box_CC_UniformComp_L3000"
    k,g=[read_bin(work/"j_inputs"/(name+"_"+key+".bin")) for key in ("K","Kg")]
    blocks=read_json(work/"involution-bases.json")
    assert sorted(i for block in blocks for i in block["ix"])==list(range(96))
    result["involution"]=[]
    for block in blocks:
        ix=block["ix"]
        outside=sorted(set(range(96))-set(ix))
        assert all(not x[np.ix_(ix,outside)].any() and not x[np.ix_(outside,ix)].any() for x in (k,g))
        hs=[ft.fmpq_mat(cols).transpose() for cols in block["columns"]]
        h=ft.fmpq_mat([sum(([v[i,j] for j in range(v.ncols())] for v in hs),[]) for i in range(len(ix))])
        gram=h.transpose()*h
        assert all((gram[i,j]>0 if i==j else gram[i,j]==0) for i in range(len(ix)) for j in range(len(ix)))
        for a in (rational(k[np.ix_(ix,ix)]),rational(g[np.ix_(ix,ix)])):
            for i,u in enumerate(hs):
                du=u.transpose()*u
                for v in hs[i+1:]:
                    assert not any((u.transpose()*a*v).entries()) and not any((v.transpose()*a*u).entries())
                for operator in (a,a.transpose()):
                    assert operator*u == u*du.solve(u.transpose()*operator*u)
        result["involution"].append(dict(order=len(ix),generators=block["generators"],dimensions=[v.ncols() for v in hs],
            verified="positive diagonal Gram, zero K/G cross blocks, left/right lifting identities over Q"))
    result["matchingJInputs"]=assembly
    cr={}
    for path in (repo/"benchmarks/supplements/CR-v1").glob("*/K.bin"):
        root=path.parent
        k,g=read_bin(path,"F"),read_bin(path.with_name("Kg.bin"),"F")
        n=len(k)
        c=read_json(root/"case.json")
        rec=c["completedClusterRecommendation"]
        q=np.array(rec["completedLoadFactorsFromK8"][:7])
        v=np.fromfile(root/"modes_eigs_k8.bin","<f8").reshape(n,8,order="F")[:,:7]
        _,_,_,p,pr,_=vectors(work/"capture"/("CR_"+root.name+".bin"),n)
        cr[root.name]=dict(dimensions=[len(x) for x in groups(q)],macAngleRatio=space(v,pr,groups(q)),rootError=float(max(abs(q/p-1))),matlabResidual=residual(k,g,q,v))
    result["CRv1"]=cr
    result["gapReplay"]={}
    for path in sorted((work/"separate/gaps").glob("envelope_gap_*.json")):
        name=path.stem[len("envelope_gap_"):]
        label=("J_"+name if "J_Box" in name else name)
        runs=[read_json(path),read_json(work/"run/developer/gaps"/path.name),read_json(work/"capture"/(label+".json"))]
        for key in ("KSha256RowMajor","KgSha256RowMajor"):
            assert len({env["Provenance"][key] for env in runs})==1
        for key in ("Status","PositiveCount","NegativeCount","InfiniteCount","FloorCount","PublishedCount","FullLambdas","PublishedVectorsColMajor"):
            assert all(env["Certification"][key]==runs[0]["Certification"][key] for env in runs)
        result["gapReplay"][name]=runs[0]["Certification"]["PublishedCount"]
    assert len(result["gapReplay"])==10
    return result


if __name__=="__main__":
    repo,work,archive,dest=map(Path,sys.argv[1:])
    dest.write_text(json.dumps(main(repo,work,archive),indent=2,allow_nan=False)+"\n",encoding="utf-8",newline="\n")
