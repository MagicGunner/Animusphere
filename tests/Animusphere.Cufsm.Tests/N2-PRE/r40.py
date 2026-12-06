"""Positive axial pencils. Keep real-column failures separate from complex spans."""
from common import (archive,work,g2,rows,io,np,la,digest,groups,balls,residual,relative,space,save)


def span(k,g,z,v,u):
    assert len(z)==2 and z[0].imag!=0 and z[0]==z[1].conjugate()
    assert np.allclose(v[:,0],v[:,1].conj(),rtol=1e-12,atol=0)
    ratio=la.svdvals(v.real)
    assert ratio[-1]<=1e-12*ratio[0]
    return dict(imag=float(abs(z[0].imag)),complexResidual=residual(k,g,z,v),
                space=space(np.column_stack((v[:,0].real,v[:,0].imag)),u))


def analyze():
    rank8,rank6,tails={},{},{}
    rank=rows(g2/'rank.csv')
    targets={d['name']:(int(d['start']),int(d['end'])) for d in rank}
    for p in sorted((archive/'matlab').glob('R40*P_2.mat')):
        name=p.stem
        d=io.loadmat(p)
        data=io.loadmat(archive/'in'/p.name)
        k,g=data['K'],data['G']
        # Independent strong-direction basis. Recheck on unsymmetrized inputs.
        mu,u=la.eigh((g+g.T)/2,(k+k.T)/2,driver='gv')
        ref,u=1/mu[::-1],u[:,::-1]
        clusters=groups(ref)
        residual(k,g,ref[:8],u[:,:8])
        q=d['q'].ravel()
        ids=np.argsort(q.real)
        for a in clusters:
            if a[0]>=6:
                break
            v=data['modes'][:,a]
            s=la.svdvals(v/la.norm(v,axis=0))
            if s[-1]<=1e-12*s[0]:
                assert targets[name]==(a[0]+1,a[-1]+1)
                trace=io.loadmat(work/'observed'/p.name)
                assert digest(trace['K'])==digest(k) and digest(trace['G'])==digest(g)
                assert np.array_equal(trace['roots'],data['expected'])
                assert np.array_equal(trace['final'][:,a],v)
                assert not q[ids[a]].imag.any()
                first=trace['v'][:,a[0]]
                assert np.array_equal(first.conj(),trace['v'][:,a[1]])
                rawPair=[(x.real.hex(),x.imag.hex()) for x in first]
                rank8[name]=dict(cluster=targets[name],status='Failed',ratio=s[-1]/s[0],
                    firstVectorHex=rawPair,firstRootImag=trace['z'].ravel()[a[0]].imag,
                    maxReplayDelta=float(abs(trace['final']-data['modes']).max()),
                    realResidual=residual(k,g,data['expected'].ravel()[a],v),
                    rel=relative(data['expected'].ravel()[a],ref[a]),
                    alternateQZ=space(d['R'][:,ids[a]],u[:,a]),
                    beforeReal=span(k,g,trace['z'].ravel()[a],trace['v'][:,a],u[:,a]))
            idx=d['idx'].ravel().astype(int)-1
            if a[-1]<len(idx):
                z=d['sm'].ravel()[idx[a]]
                if np.any(z.imag):
                    rank6.setdefault(name,[]).append(dict(first=int(a[0])+1,
                        **span(k,g,z,d['v'][:,idx[a]],u[:,a])))
        if q.imag.any():
            intervals=balls(k,g)
            assert len(intervals)==144 and intervals[0]>0
            roots=np.array(list(map(float,intervals)))
            cert=np.load(archive/'cert'/(name+'.npz'))['q']
            ix=np.where(q[ids].imag!=0)[0]
            assert ix.min()>=7
            tails[name]=dict(status='Failed',K=digest(k),Kg=digest(g),
                realPositive=len(intervals),certError=relative(np.sort(cert),roots),
                qzDistance=relative(q[ids],roots),qzResidual=residual(k,g,q,d['R']),
                disputed=[dict(index=int(i)+1,real=q[ids[i]].real,imag=q[ids[i]].imag,
                               interval=str(intervals[i])) for i in ix])
    assert len(rank8)==4 and rank8.keys()==targets.keys()
    labels={d['name']:d['low'] for d in rows(g2/'scores.csv') if d['method']=='MATsm'}
    assert sum(labels[n]=='Rank' for n in rank6)==9
    assert len(rank6)==10 and labels['R40_20_6000_S-C_P_2']=='CutCluster' and len(tails)==4 and not tails.keys() & targets.keys()
    save('r40',dict(rank8=rank8,rank6=rank6,qzTail=tails))


analyze()
