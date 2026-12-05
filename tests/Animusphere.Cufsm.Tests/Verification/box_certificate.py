"""Exact determinant interpolation for the three uncoupled MATLAB S-S box terms."""
from fractions import Fraction
import hashlib
import json
from pathlib import Path
import sys
import numpy as np
from scipy.io import loadmat
import compare as n
from extra import exact_rank


def determinant(a):
    rows = [[Fraction(x) for x in row] for row in a]
    d = Fraction(1)
    for j in range(len(rows)):
        if not rows[j][j]:
            pivot = next((i for i in range(j+1,len(rows)) if rows[i][j]),None)
            if pivot is None:
                return Fraction(0)
            rows[pivot],rows[j] = rows[j],rows[pivot]
            d = -d
        d *= rows[j][j]
        for row in rows[j+1:]:
            if row[j]:
                ratio = row[j]/rows[j][j]
                for h in range(j+1,len(row)):
                    if rows[j][h]:
                        row[h] -= ratio*rows[j][h]
    return d


def polynomial(k,g):
    # Degree <= rank(G) by multilinearity. Newton forward differences
    # give det(K-xG) at every rational x without floating polynomial fits.
    degree = exact_rank(g)
    a,b = (np.vectorize(Fraction)(x) for x in (k,g))
    values = [determinant(a-i*b) for i in range(degree+1)]
    coeff = []
    while values:
        coeff.append(values[0])
        values = [y-x for x,y in zip(values,values[1:])]

    def evaluate(x):
        x = Fraction(x)
        r = coeff[-1]
        for i in reversed(range(degree)):
            r = coeff[i]+(x-i)*r/(i+1)
        return r

    n.require(evaluate(-1)==determinant(a+b) and coeff[-1]!=0,"degree/interpolation check")
    return degree,evaluate,coeff


def certify(k,g):
    degree,p,coeff = polynomial(k,g)
    q,_ = n.qz(k,g)
    brackets = [(x-abs(x)*1e-7,x+abs(x)*1e-7) for x in q if np.isfinite(x)]
    # For |x| >> degree, leading Newton terms approach monomials.
    # This approximation only proposes intervals. Acceptance uses exact signs.
    hints = np.roots([1,float(degree*coeff[-2]/coeff[-1]),
                      float(degree*(degree-1)*coeff[-3]/coeff[-1])])
    for x in n.real(hints):
        brackets.append((x-abs(x)*1e-9,x+abs(x)*1e-9))
    brackets.sort()
    n.require(len(brackets)==degree,"missing interval")
    n.require(all(a[1]<b[0] for a,b in zip(brackets,brackets[1:])),"overlapping intervals")
    for a,b in brackets:
        n.require(p(a)*p(b)<0,f"no sign change {a} {b}")
    return brackets


def snapshot(data):
    """Text evidence, row-major binary64 values. No new expected eigenvalues."""
    return {key:[[int(i),int(j),float(a[i,j]).hex()] for i,j in zip(*np.nonzero(a))]
            for key,a in ((key,data[key]) for key in ("K","G"))}


def run(path):
    import frozen
    frozen.integrity()
    key = "ssPureBending1kNmL3000mmM123"
    six = frozen.read(frozen.ROOT/"derived_small_suite/closed_box.json")[key]
    if path.is_dir():
        data = loadmat(path/(key+".mat"))
        n.errors(six,data["six"].ravel(),atol=0)
    else:
        encoded = json.loads(path.read_text(encoding="utf8"))
        data = {k:np.zeros((96,96)) for k in ("K","G")}
        for k,rows in encoded.items():
            for i,j,x in rows:
                data[k][i,j] = float.fromhex(x)
        n.require(snapshot(data)==encoded,"invalid sparse evidence")
    evidence = json.dumps(snapshot(data),separators=(",",":"))
    print("nonzeroHexSHA256",hashlib.sha256(evidence.encode()).hexdigest())
    k,g = data["K"],data["G"]
    terms = np.arange(96)//32
    for a in (k,g):
        n.require(a.shape==(96,96) and not a[terms[:,None]!=terms].any(),"coupled terms")
    intervals = []
    for term in range(3):
        s = slice(term*32,(term+1)*32)
        local = certify(k[s,s],g[s,s])
        print("m",term+1,"finite",len(local),"negative",sum(b<0 for a,b in local),
              "distant intervals",*map(float,local[-2]),*map(float,local[-1]))
        intervals.extend(local)
    pos = sorted((a,b) for a,b in intervals if a>0)
    n.require(len(pos)==48 and len(intervals)==90,"exact spectrum")
    n.require(len(six)==6 and all(x[1]<y[0] for x,y in zip(pos,pos[1:])),
              "ambiguous positive order")
    for x,(a,b) in zip(six,pos):
        n.require(a<x<b,"MATLAB root outside bracket")
    print("Passed 48 positive 42 negative 6 infinite, MATLAB first six within certified intervals")


if __name__ == "__main__":
    run(Path(sys.argv[1]))
