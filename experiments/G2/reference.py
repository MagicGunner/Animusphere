"""Offline certification of stored pencils. Never register as a product solver."""
import sys
from pathlib import Path
import json
import time
from concurrent.futures import ProcessPoolExecutor
import numpy as np
from scipy.io import loadmat
from scipy.sparse.csgraph import connected_components
from flint import ctx, arb, arb_mat, acb_mat
import psutil
import exact


def guard(k,g,cancel=False,limit=240):
    if cancel:
        return 'Cancelled'
    if len(k)>limit:
        return 'Budget'
    if not np.isfinite([k,g]).all():
        return 'NonFinite'
    for a in (k,g):
        if abs(a-a.T).max()>1e-12*abs(a).max():
            return 'Asymmetry'
    h = k / (abs(k).max() or 1)
    h = (h+h.T)/2
    try:
        np.linalg.cholesky(h)
    except np.linalg.LinAlgError:
        if len(k)<=32 and exact.rational(np.vstack((k,g))).rank()<len(k):
            return 'SingularPencil'
        return 'NonPositiveK'
    try:
        np.linalg.cholesky(h-1e-12*np.linalg.norm(h,np.inf)*np.eye(len(k)))
    except np.linalg.LinAlgError:
        return 'SmallPivot'
    return ''


def ball(k,g,bits):
    ctx.prec = bits
    n = len(k)
    nb, labels = connected_components((k!=0)|(g!=0), directed=False)
    left, right = np.zeros_like(k), np.zeros_like(k)
    values, cert = [], []
    for b in range(nb):
        ix = np.flatnonzero(labels==b)
        a,h = (arb_mat(v[np.ix_(ix,ix)].tolist()) for v in (k,g))
        # T=K^{-1}G via interval solve, left row w becomes w K^{-1}.
        e,l,r = acb_mat(a.solve(h)).eig(left=True,right=True)
        l = acb_mat(a.transpose()).solve(l.transpose())
        xs = sorted([v.real for v in e],key=lambda v:v.mid())
        if any(not v.imag.contains(0) for v in e):
            raise ArithmeticError("ComplexSpectrum")
        assert all(x<y for x,y in zip(xs,xs[1:])), "overlap"
        for j,z in enumerate(e):
            x = z.real
            assert not x.contains(0) and (1/x).rel_accuracy_bits()>55
            for src,dst in [(r,right),(l,left)]:
                col = [src[i,j] for i in range(len(ix))]
                pivot = max(col,key=lambda v:float(abs(v)))
                col = [v/pivot for v in col]
                assert all(v.imag.contains(0) and v.real.rad()<arb('1e-12') for v in col)
                dst[ix,len(values)] = [float(v.real) for v in col]
            values.append(float(1/x))
            cert.append(dict(block=b,multiplicity=1,mu=x.str(34),lam=(1/x).str(34)))
    return np.array(values),left,right,cert


def repeated(k,g):
    # Eigenspaces of a symmetric definite pencil. Certified cluster count;
    # vectors computed independently of the reciprocal route in direct order.
    from scipy.linalg import eigh
    assert np.array_equal(k,k.T) and np.array_equal(g,g.T)
    ctx.prec = 288
    a,h = (arb_mat(v.tolist()) for v in (k,g))
    e = acb_mat(a.solve(h)).eig(multiple=True)
    assert len(e)==len(k)
    assert all(v.imag.contains(0) and v.real>0 and v.real.rel_accuracy_bits()>55 for v in e)
    e = sorted(e,key=lambda v: -v.real.mid())
    q = np.array([float(1/v.real) for v in e])
    vals,u = eigh(k,g,driver='gv')
    assert max(abs(vals/q-1)) < 1e-3
    cert = [dict(block=0,multiplicity=1,mu=v.real.str(34),lam=(1/v.real).str(34)) for v in e]
    return q,u,u,cert


def run(f):
    d = loadmat(f)
    k,g = d['K'],d['G']
    name = f.stem
    start = time.perf_counter()
    status = guard(k,g)
    data = {}
    method = 'guard'
    errors = []
    if not status:
        _,labels = connected_components((k!=0)|(g!=0),directed=False)
        small = max(np.bincount(labels))<=32 and 'Compression' not in name
        for bits in ([384] if small else [160,288]):
            method = 'rational' if small else 'ball'+str(bits)
            try:
                q,l,r,c = exact.solve(k,g) if small else ball(k,g,bits)
                data = dict(q=q,left=l,right=r,intervals=json.dumps(c))
                break
            except (ArithmeticError,ValueError,AssertionError) as ex:
                errors.append(type(ex).__name__+':'+str(ex))
                if str(ex)=='ComplexSpectrum':
                    break
        if not data and name.startswith('integral_') and 'Compression' in name:
            method = 'cluster288'
            q,l,r,c = repeated(k,g)
            data = dict(q=q,left=l,right=r,intervals=json.dumps(c))
        if not data:
            status='Uncertified'
    ms = (time.perf_counter()-start)*1000
    mem = psutil.Process().memory_info()
    out = f.parents[1]/'cert'/name
    np.savez(out,**data,method=method,status=status,ms=ms,errors=json.dumps(errors),
             peak=getattr(mem,'peak_wset',mem.rss))
    print(name,method,status or 'enclosed',round(ms),errors,flush=True)


if __name__=='__main__':
    p = Path(sys.argv[1])
    (p/'cert').mkdir(exist_ok=True)
    files = sorted((p/'in').glob('*.mat'),key=lambda f:(f.stem.startswith('R40'),f.name))
    with ProcessPoolExecutor(3) as pool:
        list(pool.map(run,files))
