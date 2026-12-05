"""Run at repo root. Optional argument is an isolated MATLAB export directory."""
from pathlib import Path
from hashlib import sha256
import json
import sys
import numpy as np
import compare as n
from strip import assemble

ROOT = Path("benchmarks/fixtures")
HASH = "ba143be4736c3a604cafd52eb3f1f4fcc857e96b92bd566e2f7b5a1c25e64d94"


def read(p):
    return json.loads(p.read_bytes())


def digest(p):
    return sha256(p.read_bytes()).hexdigest()


def integrity(fresh=None):
    n.metadata(HASH, digest(ROOT/"manifest.json"))
    frozen = read(ROOT/"manifest.json")
    frozen.pop("generatedUtc")
    n.metadata("ab449cef8d05bb489df591d2e5b4e74571a793f5", frozen["upstream"]["commit"])
    for name, h in frozen["isolationPatches"].items():
        n.metadata(h, digest(ROOT.parent/"matlab/patches"/name))
    files = frozen["files"]
    expected = {e["path"] for e in files}
    n.require(len(expected) == len(files) == 71, "inventory")
    for folder in (ROOT, fresh) if fresh else (ROOT,):
        actual = read(folder/"manifest.json")
        actual.pop("generatedUtc")
        n.require(actual == frozen, "changed manifest fields")
        n.metadata(expected | {"manifest.json"},
                   {p.relative_to(folder).as_posix() for p in folder.rglob("*") if p.is_file()})
        for e in files:
            p = folder/e["path"]
            n.require(p.stat().st_size == e["bytes"] and digest(p) == e["sha256"], str(p))


def binary(path, shape):
    return n.real(np.fromfile(path, dtype="<f8").reshape(shape, order="F"))


def cases():
    folder = ROOT/"official_batchcufsm5"
    meta = read(folder/"metadata.json")
    curve = read(folder/"curve.json")
    shape = read(folder/"shapes.meta.json")
    n.metadata(dict(length="in", force="kip", stress="ksi", moment="kip*in"), meta["units"])
    n.metadata(("in", 10, [76,10,100], 608000, "column-major", "little-endian"),
               (curve["lengthUnit"], curve["neigs"], shape["shape"], shape["byteLength"],
                shape["storageOrder"], shape["byteOrder"]))
    vectors = binary(folder/shape["file"], shape["shape"])
    lengths, roots = curve["halfWavelengths"], n.real(curve["loadFactors"])
    n.errors(np.logspace(0,3,100), lengths, atol=0)
    nodes = meta["nodeBeforeStripmain"]
    n.require(roots.shape == (100,10) and np.all(abs(vectors).max(axis=0) == 1)
              and len(nodes) == 19 and all(row[7] == 50 for row in nodes), "official input/shape")
    config = meta["solverConfig"]
    for tag in ("localMin","distMin"):
        i = config[tag+"Index1Based"]-1
        n.metadata((lengths[i],roots[i,0]),(config[tag+"HalfWavelength"],config[tag+"LF"]))
        n.require(roots[i,0]<min(roots[i-1,0],roots[i+1,0]),"minimum neighborhood")
    n.require(np.all(roots>n.FLOOR) and np.all(np.diff(roots,axis=1)>=0),"official spectrum")
    n.metadata(("S-S",1,76,10,0,0),(config["BC"],config["m_a"],config["dofCount"],
               config["neigs"],config["springs"],config["constraints"]))
    n.metadata([100,29500,29500,.3,.3,11346.15],meta["prop"])
    n.metadata(list(range(1,20)),[row[0] for row in nodes])
    n.metadata([[i,i,i+1,.1,100] for i in range(1,19)],meta["elemAfterDoubler"])
    coords = np.asarray(nodes)[:,1:3]
    n.errors(np.asarray(meta["nodeCoarse"])[:,1:3],coords[::2],atol=0)
    n.errors((coords[:-1:2]+coords[2::2])/2,coords[1::2],atol=0)
    delta = np.diff(coords,axis=0)
    props = np.asarray(meta["elprop"])
    n.errors(np.linalg.norm(delta,axis=1),props[:,1],atol=0)
    n.errors(delta/props[:,1,None],np.column_stack((np.cos(props[:,2]),np.sin(props[:,2]))),
             atol=1e-14)
    probes = {p["lengthIndex1Based"]: p for p in meta["probes"]}
    n.metadata([1,20,29,55,100], sorted(probes))
    for i, length in enumerate(lengths,1):
        v = vectors[:,:,i-1]
        r = roots[i-1]
        path, case = folder, {}
        if i in probes:
            p = probes[i]
            path = folder/p["probeDir"]
            case = read(path/"probe.json")
            n.metadata((i,length,length,"S-S",1,76,True,10,r[0]),
                       (case["lengthIndex1Based"],case["halfWavelength"],p["halfWavelength"],
                        case["BC"],case["m_a"],case["dofCount"],case["RIsIdentity"],
                        case["numModesReturned"],p["mode1LoadFactor"]))
            n.errors(r, case["filteredLoadFactors"], atol=0, rtol=0)
            n.errors(r, sorted(case["rawEigenvaluesReal"])[:10], atol=0)
            n.require(not any(case["rawEigenvaluesImag"]), "raw complex root")
            n.metadata(list(abs(v).argmax(axis=0)+1),case["normPivotIndex1Based"])
            n.metadata([1,9],[e["elemIndex1Based"] for e in case["elementProbes"]])
            for e in case["elementProbes"]:
                j = e["elemIndex1Based"]
                n.metadata((j,j+1,.1,5,5,[8,8]),(e["nodei1Based"],e["nodej1Based"],
                           e["thickness"],e["Ty1"],e["Ty2"],e["matrixShape"]))
                n.errors(props[j-1,1:3],[e["width"],e["alphaRad"]],atol=0)
            for norm in ("2Norm","FroNorm"):
                n.metadata(max(case["normalizedResiduals"+norm]),p["maxNormalizedResidual"+norm])
        yield f"len_{i:03}",path,case,r,v,(meta["prop"],nodes,meta["elemAfterDoubler"],length,"S-S",[1])
    folder = ROOT/"derived_small_suite"
    for name in ("bc_multiterm","pure_bending_indefinite"):
        suite = read(folder/(name+".json"))
        base = suite["prop"],suite["node"],suite["elem"]
        for c in suite["cases"]:
            if name == "bc_multiterm":
                args = (*base,c["physicalLength"],c["BC"],c["m_a"])
                yield c["subcaseId"],folder,c,c["loadFactors"],n.real(c["mode1Vector"])[:,None],args
            else:
                a = c["halfWavelength"]
                n.match(c["fullQzTop10Positive"],c["eigsReturnedLoadFactors"])
                yield f"bend_{a}",folder,c,c["fullQzTop10Positive"],None,(*base,a,"S-S",[1])
    box = read(folder/"closed_box.json")
    for key,bc,length,m in [("ssUniformCompressionA200mm","S-S",200,[1]),
                            ("ccUniformCompressionL3000mmM123","C-C",3000,[1,2,3]),
                            ("ssPureBending1kNmL3000mmM123","S-S",3000,[1,2,3])]:
        nodes = box["nodePureBending1kNm" if "Bending" in key else "nodeUniform1MPa"]
        yield key,folder,{},box[key],None,(box["prop"],nodes,box["elem"],length,bc,m)


def pair(path, c):
    f = c["matrixFiles"]
    return [binary(path/f[s],f["shape"]) for s in ("K","Kg")]


def si(args,k,g):
    """Independent SI assembly back to common energy and DOF units."""
    prop,nodes,elem,length,bc,m = args
    prop,nodes,elem = [np.array(x,dtype=float) for x in (prop,nodes,elem)]
    inch,kip = 25.4,4448.2216152605
    prop[[1,2,5]] *= kip/inch**2
    nodes[:,1:3] *= inch
    nodes[:,7] *= kip/inch**2
    elem[:,3] *= inch
    a,b,_ = assemble(prop,nodes,elem,inch*length,bc,m)
    scale = np.full(len(k),inch)
    scale[2*len(nodes)+1::2] = 1.
    factor = np.outer(scale,scale)/(inch*kip)
    return max(n.errors(x,y*factor,atol=1e-12*abs(x).max())[1] for x,y in ((k,a),(g,b)))


def audit(name,path,c,roots,v,args):
    k,g,blocks = assemble(*args,c.get("bcIntegralsM1",c.get("integrals")),
                          c.get("mode1UnamplifiedSamples"),None if v is None else v[:,0])
    checks = []
    if c.get("matrixFiles"):
        frozen = pair(path,c)
        checks.extend(zip(frozen,(k,g)))
        k,g = frozen
        for e in c.get("elementProbes",[]):
            for key,file in e["files"].items():
                checks.append((binary(path/file,(8,8)),blocks[e["elemIndex1Based"]][key]))
    matrix = [n.errors(a,b,atol=1e-12*abs(a).max()) for a,b in checks]
    np.linalg.cholesky(k)
    if "UniformCompression" in name:
        # Independent definite solve for the repeated box spectrum. Keep raw
        # complex QZ as a separate diagnostic, never project it to real roots.
        from scipy.linalg import eigvals, eigh
        raw = eigvals(k,g)
        print("boxRawQZ",name,"nonreal",sum(raw.imag != 0),
              "maxImag",max(abs(raw.imag)))
        q,u = eigh(k,g)
    else:
        q,u = n.qz(k,g)
    qr = n.check_pairs(k,g,q,u)
    pos = np.flatnonzero((q > n.FLOOR) & np.isfinite(q))
    if "fullQzFiniteCount" in c:
        n.metadata((len(q),len(pos),sum(q<0)),(c["fullQzFiniteCount"],
                   c["fullQzPositiveFiniteCount"],c["fullQzNegativeFiniteCount"]))
        n.match(sorted(c["fullQzTop5NegativeClosestToZero"]),q[q<0][-5:])
    selected = pos[:n.prefix(q[pos],len(roots))]
    if len(selected) > len(roots):
        prefix_error = max(n.match(roots,q[selected[:len(roots)]]))
        raise ValueError(f"incomplete frozen cluster, need {len(selected)}, "
                         f"tail={q[selected[-2:]]}, prefixError={prefix_error}")
    err = n.match(roots,q[selected])
    metrics = ["-"]*3
    if v is not None:
        r = roots[:v.shape[1]]
        n.require(n.prefix(q[pos],len(r)) == len(r), "truncated vector cluster")
        res = n.check_pairs(k,g,r,v,1e-12)
        if c.get("matrixFiles"):
            s = np.linalg.norm(k@v-(g@v)*r,axis=0)
            s /= (np.linalg.norm(k,2)+np.abs(r)*np.linalg.norm(g,2))*np.linalg.norm(v,axis=0)
            n.require(max(s) <= 1e-12, "MATLAB spectral residual")
            n.errors(c["normalizedResiduals2Norm"][:len(r)],s,atol=1e-14)
            if "normalizedResidualsFroNorm" in c:
                n.errors(c["normalizedResidualsFroNorm"],res,atol=1e-14)
        metrics = [max(res),*n.modes(r,v,u[:,pos[:len(r)]],np.ones(len(k)))]
    return [len(checks),*(np.max(matrix,axis=0) if matrix else ["-","-"]),
            len(q),len(pos),len(roots),err.argmax()+1,max(err),max(qr),*metrics,
            si(args,k,g) if name.startswith("len_") else "-"]


def a01():
    z = read(ROOT/"derived_asymmetric_z_a01/a01_report.json")
    p = z["propertiesHelpers"]
    xy = n.real(z["node"])[:,1:3]-[p["xcg"],p["zcg"]]
    c,s = np.cos(p["thetaRad"]),np.sin(p["thetaRad"])
    for row in z["scenarios"]:
        stress = np.array(row["nodalStresses"])
        force = np.zeros(3)
        for _,i,j,t,_ in z["elem"]:
            ids = [int(i)-1,int(j)-1]
            points = xy[ids]
            load = np.array([[2,1],[1,2]]) @ stress[ids]*t*np.linalg.norm(points[1]-points[0])/6
            force += np.r_[sum(load),load @ points]
        axial,mz,mx = force
        result = [axial,mx,-mz,c*mx-s*mz,-s*mx-c*mz]
        n.errors([row["backCalculated"][k] for k in ("P","Mxx","Mzz","M11","M22")],result,atol=1e-7)
        print("actions",row["scenarioId"],*result)


if __name__ == "__main__":
    integrity(Path(sys.argv[1]) if len(sys.argv)>1 else None)
    print("SHA256 Passed 71 files, fresh export", "Passed" if len(sys.argv)>1 else "NotRun")
    print("case prefixCheck blocks maxAbs relF n refPos k rank relRoot refRes MATLABres MAC_loss angle SIrelF")
    failures = []
    for name,*data in cases():
        try:
            print(name,"Passed",*audit(name,*data))
        except (ValueError,ArithmeticError) as error:
            failures.append(name)
            print(name,"Failed",error)
    a01()
    if failures:
        sys.exit(1)
