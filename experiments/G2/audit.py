"""Check saved observations, never regenerate or overwrite inputs."""
import csv
import json
from pathlib import Path
import sys
import numpy as np
from scipy.io import loadmat
from flint import arb, arb_mat, ctx
import inputs
import exact
from reference import guard
from score import groups, compare, residual, prefix


def intervals(ref):
    records=json.loads(str(ref['intervals']))
    return [(c['block'],arb(c['lam'])) for c in records if c['lam']!='infinite'
            for _ in range(c['multiplicity'])]


def definite(k):
    # Verified strict diagonal dominance after congruence with a binary64
    # triangular factor. Sylvester's law; positivity also proves full rank.
    from scipy.linalg import solve_triangular
    u=solve_triangular(np.linalg.cholesky(k).T,np.eye(len(k)))
    v=arb_mat(u.tolist())
    h=v.transpose()*arb_mat(k.tolist())*v
    assert all(h[i,i]>sum(abs(h[i,j]) for j in range(len(k)) if j!=i)
               for i in range(len(k)))


def box(p):
    root='ssPureBending1kNmL3000mmM123'
    ranges=[]
    originals=[]
    text=Path('benchmarks/reports/N/certificate.txt').read_text().splitlines()
    for src in ('raw','average','integral'):
        name=src+'_'+root
        a=loadmat(p/'in'/(name+'.mat'))
        k,g=a['K'],a['G']
        ref=np.load(p/'cert'/(name+'.npz'))
        definite(k)
        rank=exact.rational(g).rank()
        chain=exact.rational(np.block([[g,k],[0*g,g]])).rank() if rank<96 else 192
        assert (rank,chain)==((96,192) if src=='integral' else (90,186))
        print(src,'ranks',96,rank,chain,'lowest',*sorted(ref['q'][ref['q']>0])[:6])
        iv=intervals(ref)
        if src=='integral':
            assert len(iv)==96 and sum(v>0 for _,v in iv)==48
            print('integral off-block max K/G',abs(k[:32,32:]).max(),abs(g[:32,32:]).max())
            continue
        terms=np.arange(96)//32
        assert not any(t[terms[:,None]!=terms].any() for t in (k,g))
        ranges.append(sorted((x for _,x in iv),key=lambda x:x.mid()))
        originals.append(ref)
        for b in range(3):
            xs=sorted((x for i,x in iv if i==b),key=lambda x:x.mid())
            assert len(xs)==30 and sum(x>0 for x in xs)==16
            s=slice(32*b,32*b+32)
            assert exact.rational(g[s,s]).rank()==30
            if src=='raw':
                # Independent determinant evaluations from N's Newton polynomial.
                degree,poly,_=inputs.box_certificate.polynomial(k[s,s],g[s,s])
                assert degree==len(xs)
                prior=list(map(float,text[b+1].split()[-4:]))
                for x,lo,hi in zip(xs[-2:],prior[::2],prior[1::2]):
                    assert x>lo and x<hi
                prev=-np.inf
                for x in xs:
                    y=float(x)
                    lo,hi=y-abs(y)*1e-12,y+abs(y)*1e-12
                    assert prev<lo and x>lo and x<hi and poly(lo)*poly(hi)<0
                    prev=hi
            print(src,b,'16+ 14- 2inf',*[float(x) for x in xs[-2:]])
    error=max(float(abs(y/x-1).upper()) for x,y in zip(*ranges))
    print('average change below 1e-30 hypothesis', 'Pass' if error<1e-30 else 'Failed')
    assert error<=.001
    x,y=originals
    i,j=np.argsort(x['q']),np.argsort(y['q'])
    change=compare(x['q'][i],x['right'][:,i],y['q'][j],y['right'][:,j])
    assert change['check']=='Pass'
    print('average finite relative upper bound',error,'basis',change)


def verify(p):
    ctx.prec=256
    out=p/'scored'
    with (out/'inventory.csv').open() as f:
        rows={r['name']:r for r in csv.DictReader(f)}
    assert len(rows)==179
    # Independent analytic spectra for G samples, N stress and weak directions.
    analytic={name:(np.array(x),None) for name,(_,x) in inputs.backend.SAMPLES.items()}
    for name,k,g,h,x,u in inputs.extra.inputs():
        if 'mm' in name:
            break
        analytic[name]=(x,u)
    negative=inputs.backend.REFUSALS|{'CommonNull'}
    short={'Short','Tension','Unloaded','Floor','d-58s0','d-58s-700','d-58s700'}
    rank_fail=[]
    completed=0
    for name,row in rows.items():
        a=loadmat(p/'in'/(name+'.mat'))
        k,g,h=a['K'],a['G'],int(row['request'])
        assert inputs.sha(k)==row['K'] and inputs.sha(g)==row['G']
        obs=np.load(out/(name+'.npz'))
        ref=np.load(p/'cert'/(name+'.npz'))
        if name in negative:
            status='SmallPivot' if name=='SmallPivot' else 'SingularPencil' if name=='CommonNull' else 'NonPositiveK'
            assert row['status']==status and 'published' not in obs
            continue
        ix=obs['order']
        q,v=ref['q'][ix],ref['right'][:,ix]
        if name in analytic:
            x,u=analytic[name]
            np.testing.assert_allclose(q,x,rtol=1e-13,atol=0)
            if u is not None:
                assert compare(x,u,q,v)['check']=='Pass'
        if name in short:
            assert row['status']=='Insufficient' and 'published' not in obs
            continue
        assert row['status']=='Enclosed'
        if row['method']=='cluster288':
            definite(k)
        cert=sorted((t for _,t in intervals(ref)),key=lambda t:t.mid())
        choice=row['choice']
        full=q if choice=='certificate' else np.sort(obs[choice+'_q'].real)
        assert len(cert)==sum(np.isfinite(full)) and len(full)==len(k)
        for t,y in zip(cert,full):
            assert abs(arb(float(y))/t-1)<arb('.001')
            assert t>arb('1e-12') or t<0
        # Check uncertainty cannot move the cluster boundaries.
        for i,(x,y) in enumerate(zip(cert,cert[1:])):
            delta=abs(y-x)
            close=abs(q[i+1]-q[i])<=1e-6*max(abs(q[i+1]),abs(q[i]))
            if close:
                assert delta<arb('1e-6')*abs(x) or delta<arb('1e-6')*abs(y)
            else:
                assert x<y and delta>arb('1e-6')*abs(x) and delta>arb('1e-6')*abs(y)
        j=prefix(q,h)
        y,w=obs['published'],obs['publishedV']
        assert len(y)==len(j)>=h and np.all(residual(k,g,y,w)<=1e-8)
        if name in ('Repeated','Near'):
            assert len(y)==3
        if 'Compression' in name:
            assert len(y)==7 and row['frozenCluster']=='CutCluster'
        if row['pubRel']:
            assert float(row['pubRel'])<=.001
        if name.startswith('R40'):
            assert row['qz_check']=='Pass'
        if row['pub_check'] not in ('','Pass'):
            assert row['pub_check']=='Rank' and name.startswith('R40') and '_P_' in name
            rank_fail.append(name)
        completed+=1
    assert completed==167
    print('enclosed',completed,'short',len(short),'guard',len(negative))
    print('MATLAB stripmain reference vector failures',len(rank_fail),*rank_fail)
    box(p)
    if '--strict-reference' in sys.argv and rank_fail:
        raise SystemExit(1)


if __name__=='__main__':
    verify(Path(sys.argv[1]))
