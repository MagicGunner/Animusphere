"""Re-isolate original roots whose saved reference balls cross an exact endpoint."""
import sys
import json
from pathlib import Path
import flint as ft
import numpy as np
from scipy.sparse.csgraph import connected_components
from endpoints import matrices, rational


def isolated(k,g):
    for prec in (768,1152):
        ft.ctx.prec=prec
        try:
            a,b=[ft.arb_mat(m.tolist()) for m in (k,g)]
            roots=sorted(ft.acb_mat(a.solve(b)).eig(),key=lambda x:x.real.mid())
            if (len(roots)==len(k) and all(z.imag.contains(0) and z.real.rel_accuracy_bits()>360 for z in roots)
                and all(x.real<y.real for x,y in zip(roots,roots[1:]))):
                return [1/z.real for z in roots],"arb eig "+str(prec)
        except (ValueError,ArithmeticError):
            pass
    a,b=map(rational,(k,g))
    poly=a.solve(b).charpoly()
    roots=poly.complex_roots()
    assert sum(m for z,m in roots)==len(k) and all(z.imag==0 for z,m in roots)
    return [None if z==0 else 1/z.real for z,m in roots for _ in range(m)],"exact rational polynomial"


def main(repo,work,archive):
    out=work/"refined-endpoints"
    out.mkdir(exist_ok=True)
    unresolved=json.loads((work/"endpoints-initial.json").read_text())["unmatched"]
    for name in sorted(set(x[0] for x in unresolved)):
        k,g=matrices(repo,work,archive,name)
        nb,labels=connected_components((k!=0)|(g!=0),directed=False)
        values=[]
        methods=[]
        for i in range(nb):
            ix=np.flatnonzero(labels==i)
            roots,method=isolated(k[np.ix_(ix,ix)],g[np.ix_(ix,ix)])
            methods.append([len(ix),method])
            values.extend("infinite" if z is None else z.str(170) for z in roots)
        assert len(values)==len(k)
        (out/(name+".json")).write_text(json.dumps(values)+"\n")
        print(name,methods,flush=True)

if __name__=="__main__":
    main(*map(Path,sys.argv[1:]))
