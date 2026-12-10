"""Recompute every remaining finite/infinite root from the original G2 MAT bytes."""
import csv
import json
import sys
from concurrent.futures import ProcessPoolExecutor
from pathlib import Path

import flint as ft
import numpy as np
from scipy.io import loadmat
from scipy.sparse.csgraph import connected_components

from reference import rational


def isolate(k, g):
    if len(k) == 1:
        a,b = ft.fmpq(*k[0,0].as_integer_ratio()),ft.fmpq(*g[0,0].as_integer_ratio())
        return [ft.arb(a/b) if b else None]
    for bits in (192,320,448):
        ft.ctx.prec=bits
        a,b=[ft.arb_mat(x.tolist()) for x in (k,g)]
        try:
            roots=ft.acb_mat(a.solve(b)).eig()
            z=sorted(roots,key=lambda x:x.real.mid())
            if (all(x.imag.contains(0) and not x.real.contains(0) and x.real.rel_accuracy_bits()>85 for x in z)
                    and all(x.real<y.real for x,y in zip(z,z[1:]))):
                return [1/x.real for x in z]
        except (ArithmeticError,ValueError):
            pass
    if len(k)>68:
        raise ArithmeticError("exact block cap")
    a,b=map(rational,(k,g))
    roots=a.solve(b).charpoly().complex_roots()
    assert sum(m for z,m in roots)==len(k)
    assert all(z.imag==0 for z,m in roots)
    assert sum(m for z,m in roots if z==0)==len(k)-b.rank()
    return [None if z==0 else 1/z.real for z,m in roots for _ in range(m)]


def run(job):
    archive,out,name=job
    data=loadmat(archive/"in"/(name+".mat"))
    k,g=data["K"],data["G"]
    count,labels=connected_components((k!=0)|(g!=0),directed=False)
    q=[]
    for i in range(count):
        ix=np.flatnonzero(labels==i)
        q.extend(isolate(k[np.ix_(ix,ix)],g[np.ix_(ix,ix)]))
    assert len(q)==len(k)
    (out/(name+".json")).write_text(json.dumps(["infinite" if z is None else z.str(95) for z in q]),encoding="utf-8")
    return name


if __name__=="__main__":
    repo,work,archive=map(Path,sys.argv[1:])
    out=work/"independent-g2-roots"
    out.mkdir(exist_ok=True)
    with (repo/"docs/tasks/G2/inventory.csv").open(encoding="utf-8-sig") as f:
        names=[r["name"] for r in csv.DictReader(f) if r["status"] in ("Enclosed","Insufficient")]
    assert len(names)==174
    jobs=[(archive,out,n) for n in names if not (work/"reference-v2"/(n+".npz")).exists() and not (out/(n+".json")).exists()]
    with ProcessPoolExecutor(3) as pool:
        for name in pool.map(run,jobs):
            print(name,flush=True)
    assert all((out/(n+".json")).exists() or (work/"reference-v2"/(n+".npz")).exists() for n in names)
