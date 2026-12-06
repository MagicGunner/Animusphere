"""Independent N2-PRE checks. Run from the pinned repository root with python -B."""
import csv
import hashlib
import json
import sys
from pathlib import Path

import flint as ft
import numpy as np
import scipy.io as io
import scipy.linalg as la

if not __debug__:
    raise RuntimeError('Assertions required')
work, archive, out = map(Path, sys.argv[1:])
base = Path('benchmarks')
cr = base / 'supplements/CR-v1'
fc = base / 'candidates/FC-B-v0'
old = base / 'fixtures'
g2 = Path('docs/tasks/G2')
ft.ctx.prec = 288


def read(path):
    return json.loads(path.read_bytes())


def rows(path):
    with path.open(encoding='utf-8-sig', newline='') as f:
        return list(csv.DictReader(f))


def sha(data):
    return hashlib.sha256(data).hexdigest()


def digest(a):
    if hasattr(a,'toarray'):
        a=a.toarray()
    return sha(a.astype('<f8').tobytes(order='F'))


def matrix(folder, stem, n):
    return np.fromfile(folder/(stem+'.bin'), dtype='<f8').reshape(n,-1,order='F')


def save(name, data):
    out.mkdir(parents=True, exist_ok=True)
    (out/(name+'.json')).write_text(json.dumps(data, indent=2, allow_nan=False)+'\n',
                                   encoding='utf8', newline='\n')


def verify(folder, entries, exhaustive):
    names = {r['path'] for r in entries}
    assert len(names)==len(entries)
    if exhaustive:
        assert names|{'manifest.json'}=={p.relative_to(folder).as_posix()
                                         for p in folder.rglob('*') if p.is_file()}
    for r in entries:
        p=folder/r['path']
        assert p.stat().st_size==int(r['bytes']) and sha(p.read_bytes())==r['sha256'], p
    return dict(files=len(names),bytes=sum(int(r['bytes']) for r in entries))


def sources():
    result={}
    for folder,count in ((old,71),(cr,20),(fc,59)):
        m=folder/'manifest.json'
        result[folder.name]=dict(manifest=sha(m.read_bytes()),**verify(folder,read(m)['files'],True))
        assert result[folder.name]['files']==count
    assert result['fixtures']['manifest']=='ba143be4736c3a604cafd52eb3f1f4fcc857e96b92bd566e2f7b5a1c25e64d94'
    result['G2']=verify(archive,rows(g2/'files.csv'),False)
    assert result['G2']==dict(files=1037,bytes=734992472)
    paths=['benchmarks/matlab/CR/export_cr_supplement.m',
           'benchmarks/matlab/FC-B/export_fcb_candidates.m','docs/tasks/G2/files.csv',
           'docs/tasks/FC/evidence/fc_experiments_results.json',
           'docs/tasks/FC/evidence/fc_cholesky_and_racking.json']
    result['sourceSHA256']={p:sha(Path(p).read_bytes()) for p in paths}
    src=work/'source/run1/orig_copy/analysis'
    for p in ('stripmain.m','fcFSM/SecAnal_fcFSM.m'):
        result['sourceSHA256'][p]=sha((src/p).read_bytes())
    save('sources',result)


def residual(k,g,q,v):
    # Frobenius matrix norm, Euclidean vector norm. Check every column.
    den=(la.norm(k)+abs(q)*la.norm(g))*la.norm(v,axis=0)
    r=la.norm(k@v-(g@v)*q,axis=0)/den
    assert (den>0).all() and (r<=1e-8).all(), r
    return float(r.max())


def groups(q):
    assert np.all(np.isfinite(q)) and np.all(q>1e-12) and np.all(np.diff(q)>=0)
    return np.split(np.arange(len(q)),1+np.where(np.diff(q)>1e-6*q[1:])[0])


def space(x,y):
    assert x.shape==y.shape
    bases=[]
    for v in (x,y):
        u,s,_=la.svd(v/la.norm(v,axis=0),full_matrices=False)
        assert s[-1]>1e-12*s[0]
        bases.append(u)
    a,b=bases
    if x.shape[1]==1:
        mac=float(abs(np.vdot(a,b))**2)
        assert mac>=.999, mac
        return dict(mac=min(1.,mac))
    angle=float(np.arcsin(min(1.,la.norm(b-a@(a.conj().T@b),2))))
    assert angle<=1e-6, angle
    return dict(angle=angle)


def relative(x,y):
    assert np.shape(x)==np.shape(y)
    e=float(np.max(abs(np.asarray(x)-y)/abs(np.asarray(y))))
    assert e<=.001, e
    return e


def balls(k,g):
    # No symmetrization. Distinct real projections + conjugacy exclude complex roots.
    a,b=[ft.acb_mat(x.tolist()) for x in (k,g)]
    z=a.solve(b).eig()
    assert len(z)==len(k) and all(v.imag.contains(0) and not v.real.contains(0) for v in z)
    q=sorted([1/v.real for v in z],key=lambda v:v.mid())
    assert all(x<y for x,y in zip(q,q[1:]))
    assert min(x.rel_accuracy_bits() for x in q)>60
    return q


if __name__=='__main__':
    sources()
