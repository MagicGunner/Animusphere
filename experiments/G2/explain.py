"""Postmortems on stored vectors and exact transformations. No eigensolves."""
import csv
from pathlib import Path
import sys
import numpy as np
from scipy.io import loadmat
from exact import rational
from score import groups, compare, residual


def explain(p):
    with (p/'scored/scores.csv').open() as f:
        names=[r['name'] for r in csv.DictReader(f) if r['method']=='MATsm' and r['low']=='Rank']
    for name in names:
        m=loadmat(p/'matlab'/(name+'.mat'))
        obs=np.load(p/'scored'/(name+'.npz'))
        j=m['idx'].ravel().astype(int)-1
        v=m['v'][:,j]
        w=v.real.copy()
        q=obs['published']
        for s in groups(q):
            if s.stop-s.start==2 and np.linalg.norm(v[:,s].imag)>0:
                assert np.allclose(v[:,s.start].conj(),v[:,s.start+1],rtol=1e-12,atol=0)
                w[:,s.start+1]=v[:,s.start].imag
        test=compare(q,obs['publishedV'],m['sm'].ravel()[j].real,w)
        print(name,'real span',test['check'],test.get('angle'))
        assert test['check']=='Pass'
    for exponent in (-700,0,700):
        for power in (-52,-58):
            name=f'd{power}s{exponent}'
            d=loadmat(p/'in'/(name+'.mat'))
            k,g=d['K'],d['G']
            v=np.array([[2.,1],[1,-1]])
            t=rational(v)
            mu=2.**power if power==-52 else 0.
            assert t.transpose()*rational(k)*t==rational(np.ldexp(9*np.eye(2),exponent))
            assert t.transpose()*rational(g)*t==rational(np.ldexp(9*np.diag([1,mu]),exponent))
            x=np.array([1.,1/mu if mu else np.inf])
            print(name,'exact congruence',x[-1],'max residual',max(residual(k,g,x,v)))
    for name in ('len_100','raw_ssPureBending1kNmL3000mmM123','d-52s0'):
        with np.load(p/'drivers'/(name+'.npz')) as d:
            for m in ('VXN','VXP','VXS','VXB'):
                print(name,m,'ilo ihi',d[m+'_ilo'],d[m+'_ihi'],
                      'L/R scales',*[fn(d[m+'_'+key]) for key in ('lscale','rscale') for fn in (min,max)],
                      '1-norms',*d[m+'_norms'],'min E/V',min(d[m+'_rconde']),min(d[m+'_rcondv']))
                if name=='d-52s0':
                    i=np.argmax((d[m+'_alpha']/d[m+'_beta']).real)
                    print(m,'large root alpha,beta',d[m+'_alpha'][i],d[m+'_beta'][i])


if __name__=='__main__':
    explain(Path(sys.argv[1]))
