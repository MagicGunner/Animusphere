"""N-only test inputs and independent checks for the disposable Probe adapter."""
from fractions import Fraction
import hashlib
import json
from pathlib import Path
import sys
import numpy as np
from scipy.linalg import eigh
import backend
import compare as n
import frozen


def determinant(a):
    return a[0,0]*a[1,1]-a[0,1]*a[1,0]


def exact_rank(matrix):
    """Rational row reduction of the supplied binary64 entries, sparse rows."""
    pivots = {}
    for row in matrix:
        v = {j:Fraction(float(x)) for j,x in enumerate(row) if x}
        while v:
            j = min(v)
            if j not in pivots:
                pivots[j] = {k:x/v[j] for k,x in v.items()}
                break
            factor = v[j]
            for k,x in pivots[j].items():
                y = v.get(k,0)-factor*x
                if y:
                    v[k] = y
                else:
                    v.pop(k,None)
    return len(pivots)


def inputs():
    # The constant term of det(K-lambda G) is det K, leading term det G.
    # Check root 1 exactly; obtain the other by Vieta on the actual input bits.
    for power in (-52,-58):
        d = 2.**power
        for exponent in (-700,0,700):
            k = np.ldexp([[2.,-1],[-1,5]],exponent)
            g = np.ldexp([[1+d,1-2*d],[1-2*d,1+4*d]],exponent)
            a,b = (np.vectorize(Fraction)(x) for x in (k,g))
            n.require(determinant(a-b)==0 and determinant(a)!=0, "unit root")
            root = float(determinant(a)/determinant(b)) if determinant(b) else np.inf
            yield f"d{power}s{exponent}", k,g,2,np.array([1,root]),np.array([[2.,1],[1,-1]])
    # A regular well-conditioned K, one very weak (or exactly zero) Kg
    # direction and a separated, well-resolved positive leading root.
    for size in [16,17,64]:
        for weak in [0.,2.**-48]:
            k,g = np.eye(size),np.diag(np.arange(1.,size+1))
            g[:2,:2] = [[1+weak,1-weak],[1-weak,1+weak]]
            q = [0.5,1/(2*weak) if weak else np.inf,*list(1/np.arange(3.,size+1))]
            u = np.eye(size)
            u[:2,:2] = [[1,1],[1,-1]]
            order = np.argsort(q)
            yield f"block{size}-{'tiny' if weak else 'null'}",k,g,1,np.array(q)[order],u[:,order]
    for name,_,_,roots,_,args in frozen.cases():
        if "mm" not in name:
            continue
        k,g,_ = frozen.assemble(*args)
        # Construct exactly symmetric inputs. Keep original assembly for C audit.
        k,g = [(x+x.T)/2 for x in (k,g)]
        q,u = eigh(k,g) if "Compression" in name else n.qz(k,g)
        n.match(roots,q[(q>n.FLOOR)&np.isfinite(q)][:len(roots)])
        yield name,k,g,6,q,u


def observed_box(folder):
    from scipy.io import loadmat
    for name,_,_,roots,_,args in frozen.cases():
        if "mm" not in name:
            continue
        data = loadmat(folder/(name+".mat"))
        k,g = data["K"],data["G"]
        for a,b in zip((k,g),frozen.assemble(*args)[:2]):
            n.errors(a,b,atol=1e-12*abs(a).max())
        six,eight = data["six"].ravel(),data["eight"].ravel()
        n.errors(roots,six,atol=0)
        n.match(six,eight[:6])
        q,u = eigh(k,g) if "Compression" in name else n.qz(k,g)
        pos = np.flatnonzero((q>n.FLOOR)&np.isfinite(q))
        end = n.prefix(q[pos],6)
        n.require(end<=len(eight)==8,"short MATLAB expansion")
        err = max(n.match(eight[:end],q[pos[:end]]))
        r = max(n.check_pairs(k,g,eight,data["modes"],1e-12))
        mac,angle = n.modes(eight[:end],data["modes"][:,:end],u[:,pos[:end]],np.ones(len(k)))
        print("MATLAB",name,"end",end,"roots",eight[:end].tolist(),"rel",err,
              "res",r,"MAC_loss",mac,"angle",angle,"refRes",max(n.check_pairs(k,g,q,u)),
              "positive/negative/infinite",len(pos),sum(q<0),sum(np.isinf(q)))
        yield name,k,g,6,q,u


def encode(name,k,g,count):
    return json.dumps(dict(name=name,n=len(k),count=count,k=k.ravel().tolist(),
                           g=g.ravel().tolist()),allow_nan=False)


def run(folder,export,matlab):
    frozen.integrity()
    samples = list(observed_box(folder) if matlab else inputs())
    n.metadata(3 if matlab else 15,len(samples))
    path = folder/("observed.jsonl" if matlab else "inputs.jsonl")
    text = "".join(encode(*case[:4])+"\n" for case in samples)
    if export:
        with path.open("x",encoding="utf8",newline="\n") as f:
            f.write(text)
        return
    n.require(path.read_text(encoding="utf8")==text,"changed inputs")
    data = backend.rows(folder/("observed.log" if matlab else "extra.log"),("NPROBE ",))
    n.metadata({(s[0],"GR1") for s in samples},set(data))
    print("inputsSHA256",hashlib.sha256(path.read_bytes()).hexdigest())
    print("case solve count gap selected ms bytes codes")
    failures = []
    for name,k,g,count,q,u in samples:
        row = data[name,"GR1"]
        print(name,row["status"],count,row["missing"],row["selected"],row["ms"],row["bytes"],*row["codes"])
        if name == "d-52s0":
            raw,v = n.qz(k,g)
            diff = abs(raw[1]/q[1]-1)
            print("rawQZ","Failed" if diff>n.ROOT else "Passed",raw[1],diff,n.residual(k,g,raw[1],v[:,1]))
            if diff>n.ROOT:
                failures.append("rawQZ")
        if name.startswith("ssPureBending"):
            print("box Kg numerical rank",np.linalg.matrix_rank(g),"of",len(k),
                  "QZ finite positives",sum(np.isfinite(q)&(q>n.FLOOR)))
            if matlab:
                # B=K^-1 G conceptually only. Nullity of the block equals
                # nullity of B^2. Equality with nullity of B excludes chains
                # at zero, so nullity gives algebraic multiplicity at infinity.
                rk,rg = exact_rank(k),exact_rank(g)
                rb = exact_rank(np.block([[g,k],[np.zeros_like(k),g]]))
                n.require(rk==len(k) and rb==rk+rg,"unresolved infinite multiplicity")
                print("exact rank K/G/block",rk,rg,rb,"infinite",rk-rg)
                if sum(np.isinf(q)) != rk-rg:
                    failures.append("boxRawQZNullity")
        if not row["candidates"]:
            n.metadata(("Failed",count,[]),(row["status"],row["missing"],row["selected"]))
            failures.append(name)
            continue
        result = backend.check(row,k,g,count,q,u)
        print("comparison Passed relRoot res refRes MAC_loss angle",*result[6:11])
    if failures:
        print("Failed",*failures)
        sys.exit(1)


if __name__ == "__main__":
    run(Path(sys.argv[1]),"--export" in sys.argv,"--matlab" in sys.argv)
