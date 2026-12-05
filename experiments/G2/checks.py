"""Fault injection and a separate in-flight cancellation probe."""
from multiprocessing import get_context
from pathlib import Path
import sys
import time
import numpy as np
from scipy.io import loadmat
from score import score, roots, kinds, compare
from reference import guard


def worker(path,ready,cancel,finished):
    from drivers import lap
    d=loadmat(path)
    ready.set()
    lap(d['K'],d['G'],'VXN')
    # Finish native work, discard unpublished results on cancellation.
    if cancel.is_set():
        finished.set()


def checks(p):
    eye=np.eye(3)
    assert guard(eye,eye,cancel=True)=='Cancelled'
    assert guard(eye,eye,limit=2)=='Budget'
    assert guard(eye,np.full_like(eye,np.nan))=='NonFinite'
    assert guard(eye,np.triu(np.ones_like(eye)))=='Asymmetry'
    assert kinds(roots(dict(alpha=np.array([0,1,1e300,1+1e-20j]),
                            beta=np.array([0,0,1e-300,1])))).tolist()==[
                                'invalid','inf','invalid','complex']
    x=np.array([1.,2.,2.])
    v=eye.copy()
    v[:,2]=v[:,1]
    assert compare(x,eye,x,v)['check']=='Rank'
    assert compare(x,eye,x[::-1],eye)['check']!='Pass'
    assert compare(x,eye,x,np.roll(eye,1,axis=0))['check']=='Space'
    ref=dict(q=x,right=eye)
    split=dict(**ref,selected=x[:2],selectedV=eye[:,:2])
    assert score(np.diag(x),eye,2,ref,split)[0]['low']=='CutCluster'
    assert score(eye,eye,2,{},ref)[0]['full']!='Pass'
    # Count every retained matrix and disallow accidental input drift.
    from inputs import sha, frozen
    frozen.integrity()
    import json
    seen=set()
    for line in (p/'pairs.jsonl').open():
        rec=json.loads(line)
        name=rec['name']
        assert name not in seen
        seen.add(name)
        d=loadmat(p/'in'/(name+'.mat'))
        for key in ['K','G']:
            assert sha(d[key])==sha(rec[key.lower()])
        assert d['count'].item()==rec['count'] and len(d['K'])==rec['n']
    assert len(seen)==179
    print('guards, corruptions, matrix transport and frozen hashes passed',flush=True)
    ctx=get_context('spawn')
    ready,cancel,finished=(ctx.Event() for _ in range(3))
    proc=ctx.Process(target=worker,args=(p/'in/R40_20_9000_S-C_Mx_4.mat',ready,cancel,finished))
    proc.start()
    assert ready.wait(60)
    time.sleep(.02)
    t=time.perf_counter()
    cancel.set()
    assert finished.wait(60)
    print('n240 DGGEVX N cooperative discard ms',1000*(time.perf_counter()-t))
    proc.join(60)
    assert proc.exitcode==0


if __name__=='__main__':
    checks(Path(sys.argv[1]))
