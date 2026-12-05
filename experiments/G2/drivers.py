"""LP64 SciPy wheel LAPACKE and independent transports. All work arrays private."""
import ctypes as ct
import hashlib
import json
from pathlib import Path
import sys
import textwrap
import time
import numpy as np
import scipy.linalg as la
from scipy.io import loadmat
import threadpoolctl
import psutil

libs = threadpoolctl.threadpool_info()
lib, = [x for x in libs if "scipy.libs" in x["filepath"]]
assert la.lapack.dgetrf(np.eye(1))[1].dtype.itemsize == 4
dll = ct.CDLL(lib['filepath'])
driver = dll.scipy_LAPACKE_dggevx
I,C,P = ct.c_int,ct.c_char,ct.c_void_p
driver.argtypes = [I,C,C,C,C,I,P,I,P,I,P,P,P,P,I,P,I]+[P]*8
driver.restype = I


def unpack(v,ai):
    if not ai.any():
        return v
    u = v.astype(complex)
    for j in np.flatnonzero(ai>0):
        u[:,j] += 1j*v[:,j+1]
        u[:,j+1] = u[:,j].conj()
    return u


def lap(k,g,mode):
    n = len(k)
    extra = {}
    if mode=='DGGEV':
        ar,ai,b,l,r,_,info = la.lapack.dggev(k,g)
    else:
        a,h = (np.array(x,order='F',copy=True) for x in (k,g))
        l,r = (np.empty_like(a) for _ in range(2))
        ar,ai,b,ls,rs,ce,cv = np.zeros((7,n))
        norms = np.zeros(2)
        lo,hi = I(),I()
        def ptr(x):
            return x.ctypes.data
        info = driver(102,mode[-1].encode(),b'V',b'V',b'B',n,ptr(a),n,ptr(h),n,
                      ptr(ar),ptr(ai),ptr(b),ptr(l),n,ptr(r),n,ct.byref(lo),ct.byref(hi),
                      ptr(ls),ptr(rs),ptr(norms),ptr(norms[1:]),ptr(ce),ptr(cv))
        extra = dict(ilo=lo.value,ihi=hi.value,lscale=ls,rscale=rs,norms=norms,
                     rconde=ce,rcondv=cv)
    if info:
        raise ArithmeticError('INFO='+str(info))
    return dict(alpha=ar+1j*ai,beta=b,left=unpack(l,ai),right=unpack(r,ai),**extra)


def source(path):
    src = (path/'pycufsm/fsm.py').read_text(encoding='utf8')
    if hashlib.sha256(src.encode()).hexdigest()!='1f47646c3ed0876ae0f1735b048a66d323d4fb54cfa0a774c082704efbe8dcdc':
        raise ValueError('pyCUFSM source mismatch')
    return compile(textwrap.dedent('\n'.join(src.splitlines()[389:443])), 'locked fsm.py', 'exec')


def compute(method,k,g,count,code):
    if method=='pyCUFSM':
        raw = {}
        class Capture:
            @staticmethod
            def eig(a,b):
                q,v = la.eig(a,b)
                raw.update(q=q,right=v)
                return q,v
        env = dict(k_global_ff=k,kg_global_ff=g,n_eigs=count,spla=Capture,np=np,
                   lengths=['matrix'],i=0)
        exec(code,env)
        return dict(**raw,filter=env['valid_indices'],selected=env['length_factors'],
                    selectedV=env['modes'])
    if method=='SciPy':
        ab,l,r = la.eig(k,g,left=True,homogeneous_eigvals=True)
        return dict(alpha=ab[0],beta=ab[1].real,left=l,right=r)
    if method=='DSYGVD':
        # Common power-of-two units followed by diagonal congruence.
        s = np.frexp(abs(k).max())[1]
        a,b = (np.ldexp((x+x.T)/2,-s) for x in (k,g))
        scale = np.exp2(-(np.frexp(abs(a.diagonal()))[1]//2))
        a,b = (x*scale[:,None]*scale for x in (a,b))
        mu,y = la.eigh(b,a,driver='gvd')
        v = scale[:,None]*y
        return dict(alpha=np.ones(len(mu)),beta=mu,left=v,right=v,scale=scale,exponent=s)
    return lap(k,g,method)


methods = ['DGGEV','SciPy','pyCUFSM','DSYGVD']+['VX'+v for v in 'NPSB']


def run(p,py):
    out = p/'drivers'
    out.mkdir()
    code = source(py)
    for x in libs:
        f = Path(x['filepath'])
        x.update(filepath=f.name,sha256=hashlib.sha256(f.read_bytes()).hexdigest())
    (out/'libs.json').write_text(json.dumps(libs,indent=2))
    for f in sorted((p/'in').glob('*.mat'),key=lambda f:(f.stem.startswith('R40'),f.name)):
        d = loadmat(f)
        k,g,h = d['K'],d['G'],int(d['count'].item())
        bench = f.stem in ('len_100','raw_ssPureBending1kNmL3000mmM123',
                           'R40_20_9000_S-C_Mx_2','R40_20_9000_S-C_Mx_4')
        arrays = {}
        for method in methods:
            ms = []
            for _ in range(4 if bench else 1):
                t = time.perf_counter()
                try:
                    result = compute(method,k,g,h,code)
                except (ArithmeticError,la.LinAlgError) as e:
                    result = dict(error=str(e))
                ms.append((time.perf_counter()-t)*1000)
            mem = psutil.Process().memory_info()
            result.update(ms=ms,peak=getattr(mem,'peak_wset',mem.rss))
            arrays.update({method+'_'+a:b for a,b in result.items()})
        np.savez(out/f.stem,**arrays)


if __name__=='__main__':
    run(Path(sys.argv[1]),Path(sys.argv[2]))
