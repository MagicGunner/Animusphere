"""Rational reciprocal characteristic polynomial on exact common blocks."""
import numpy as np
from flint import ctx, fmpq, fmpq_mat, arb, arb_mat
from scipy.sparse.csgraph import connected_components


def rational(a):
    return fmpq_mat([[fmpq(*float(v).as_integer_ratio()) for v in row] for row in a])


def kernel(a, m):
    u, r = a.numer_denom()[0].nullspace()
    assert r == m, "defective eigenvalue"
    return np.array([[float(arb(u[i,j])/max(abs(u[h,j]) for h in range(a.nrows())))
                       for j in range(m)] for i in range(a.nrows())])


def vector(a, b, x):
    # Shift only to choose a normalization pivot. Then certify a minor
    # with the actual interval root, fixing one unknown to 1.
    n = a.nrows()
    if n == 1:
        return np.ones((1, 1))
    z = b - a * (x.mid() * (1 + arb(2)**-70))
    y = z.solve(arb_mat(n, 1, [2**i for i in range(n)]))
    j = max(range(n), key=lambda i: abs(float(y[i,0])))
    z = b - a*x
    cols = [i for i in range(n) if i != j]
    for omit in [j]+cols:
        rows = [i for i in range(n) if i != omit]
        try:
            h = arb_mat([[z[r,c] for c in cols] for r in rows]).solve(
                arb_mat([[-z[r,j]] for r in rows]))
        except ZeroDivisionError:
            continue
        if all(v.is_finite() and v.rad() < arb('1e-20') for v in h.entries()):
            v = np.ones((n,1))
            v[cols,0] = list(map(float,h.entries()))
            return v
    raise ArithmeticError("uncertified minor")


def solve(k,g):
    ctx.prec = 384
    n = len(k)
    nb, labels = connected_components((k!=0)|(g!=0), directed=False)
    left, right = np.zeros_like(k), np.zeros_like(k)
    values, cert = [], []
    for block in range(nb):
        ix = np.flatnonzero(labels == block)
        assert len(ix) <= 32, 'exact block budget'
        a,b = (rational(t[np.ix_(ix,ix)]) for t in (k,g))
        poly = a.solve(b).charpoly()
        roots = poly.complex_roots()
        assert sum(m for _,m in roots) == len(ix)
        null = 0
        for z,m in roots:
            assert z.imag == 0
            x = z.real
            if x == 0:
                null += m
                lam = np.inf
            else:
                assert x>0 or x<0
                assert (1/x).rel_accuracy_bits() > 80
                lam = float(1/x)
                assert np.isfinite(lam) and lam != 0
            c = len(values)
            for u,v,dst in [(a,b,right),(a.transpose(),b.transpose(),left)]:
                if x==0 or m>1:
                    # Only rational repeated roots supported on this path.
                    t = fmpq(*float(x).as_integer_ratio())
                    assert poly(t)==0
                    w = kernel(v-u*t,m)
                else:
                    w = vector(arb_mat(u),arb_mat(v),x)
                dst[ix,c:c+m] = w
            values.extend([lam]*m)
            cert.append(dict(block=block,indices=ix.tolist(),multiplicity=m,
                             mu=x.str(34),lam=(1/x).str(34) if x!=0 else 'infinite'))
        assert null == len(ix)-b.rank()
    return np.array(values),left,right,cert
