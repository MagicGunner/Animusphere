"""Prepare identical, unscaled inputs. Run from repository root."""
import sys
from pathlib import Path
import hashlib
import json
import numpy as np
from scipy.io import loadmat, savemat

sys.path.insert(0, str(Path("tests/Animusphere.Cufsm.Tests/Verification").resolve()))
import backend
import frozen
import extra
import box_certificate


def sha(x):
    return hashlib.sha256(np.array(x,dtype='<f8').tobytes()).hexdigest()


def cases(p):
    frozen.integrity()
    rows = backend.rows(p/'cases.log', ('PENCIL ',))
    assert {a for a,_ in rows} == backend.SAMPLES.keys() | backend.REFUSALS
    for (name,_),d in sorted(rows.items()):
        k,g = (np.array(d[x],float).reshape(d['n'],-1) for x in ('k','g'))
        yield name,k,g,d['count'],{}
    yield 'CommonNull',np.diag([1.,0]),np.diag([1.,0]),1,{}
    for name,k,g,h,*_ in extra.inputs():
        if 'mm' not in name:
            yield name,k,g,h,{}
        else:
            d = loadmat(p/(name+'.mat'))
            ref = dict(frozen=d['six'], expected=d['eight'], modes=d['modes'])
            yield 'integral_'+name,k,g,h,ref
            k,g = d['K'],d['G']
            yield 'raw_'+name,k,g,h,ref
            if 'Bending' in name:
                assert box_certificate.snapshot(d)==json.loads(Path('benchmarks/reports/N/box-input.json').read_text())
                yield 'average_'+name,(k+k.T)/2,(g+g.T)/2,h,ref
    for name,folder,c,r,v,_ in frozen.cases():
        if c.get('matrixFiles'):
            yield name,*frozen.pair(folder,c),len(r),dict(expected=r,modes=[] if v is None else v)
    paths = sorted((p/'samples').glob('*.mat'))
    assert len(paths)==136
    for f in paths:
        d = loadmat(f)
        yield f.stem,d['K'],d['G'],6,dict(expected=d['eight'],modes=d['modes'])


def main(p):
    out = p/'in'
    out.mkdir()
    with (p/'pairs.jsonl').open('x') as file:
        for name,k,g,count,ref in cases(p):
            assert not (out/(name+'.mat')).exists()
            savemat(out/(name+'.mat'),dict(K=k,G=g,count=count,**ref))
            print(json.dumps(dict(name=name,k=k.flatten().tolist(),g=g.flatten().tolist(),
                                  n=len(k),count=count)),file=file)
    assert len(list(out.glob('*.mat')))==179


if __name__=='__main__':
    main(Path(sys.argv[1]))
