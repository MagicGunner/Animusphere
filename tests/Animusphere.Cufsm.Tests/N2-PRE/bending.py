"""Exact polynomial counts on the uncoupled blocks and a ball solve on N."""
from common import (work,archive,base,io,np,la,ft,read,matrix,digest,relative,
                    balls,residual,space,save)


def rational(x):
    return ft.fmpq_mat([[ft.fmpq(*v.as_integer_ratio()) for v in row] for row in x])


def blocks(k,g):
    ix=np.arange(96)//32
    outside=ix[:,None]!=ix[None,:]
    assert not k[outside].any() and not g[outside].any()
    roots=[]
    ranks=[]
    for m in range(3):
        s=slice(m*32,(m+1)*32)
        a,b=map(rational,(k[s,s],g[s,s]))
        rank=b.rank()
        # The power of mu in det(mu I - K^-1 G) must equal nullity.
        roots_mu=a.solve(b).charpoly().complex_roots()
        assert sum(mult for _,mult in roots_mu)==32
        assert sum(mult for z,mult in roots_mu if z==0)==32-rank
        for z,mult in roots_mu:
            assert z.imag==0
            if z!=0:
                assert z.real.rel_accuracy_bits()>60
                roots.extend([1/z.real]*mult)
        ranks.append(rank)
    return sorted(roots,key=float),ranks


def delta(x,y):
    indices=np.argwhere(x.view(np.uint64)!=y.view(np.uint64))
    i,j=map(int,indices[0])
    return dict(changed=len(indices),row=i,col=j,original=x[i,j].hex(),other=y[i,j].hex(),
                absFirst=abs(x[i,j]-y[i,j]),maxAbs=abs(x-y).max(),relFro=la.norm(x-y)/la.norm(x))


def run():
    name='ssPureBending1kNmL3000mmM123'
    inputs={}
    def pair(p):
        d=io.loadmat(p)
        return d['K'],d['G']
    for key in ('raw','average','integral'):
        inputs[key]=pair(archive/'in'/(key+'_'+name+'.mat'))
    sparse=read(base/'reports/N/box-input.json')
    for field,x in zip(('K','G'),inputs['raw']):
        y=np.zeros_like(x)
        for i,j,v in sparse[field]:
            y[i,j]=float.fromhex(v)
        assert np.array_equal(x,y)
    for key in ('PB','FIX'):
        inputs[key]=[matrix(work/'probe',key+field,96) for field in ('K','Kg')]
    folder=work/'axisTest'
    for replay in ('before','after'):
        assert list(map(digest,pair(folder/(replay+'.mat'))))==list(map(digest,inputs['raw']))
    inputs['axis']=pair(folder/'axis.mat')
    result={}
    cert=np.load(archive/'cert'/('raw_'+name+'.npz'))
    ix=np.where((cert['q']>0)&np.isfinite(cert['q']))[0]
    ix=ix[np.argsort(cert['q'][ix])[:6]]
    for key,(k,g) in inputs.items():
        if key=='integral':
            z,ranks=balls(k,g),[rational(g).rank()]
        else:
            z,ranks=blocks(k,g)
        roots=np.array(list(map(float,z)))
        pos=roots[roots>0]
        counts=[len(pos),len(roots)-len(pos),96-len(roots)]
        assert sum(ranks)==len(roots)
        assert counts==({'raw':[48,42,6],'average':[48,42,6],'integral':[48,48,0]}
                        .get(key,[42,42,12])), (key,counts)
        (a,b),v=la.eig(k,g,homogeneous_eigvals=True)
        assert np.all((a!=0)|(b!=0))
        den=(abs(b)*la.norm(k)+abs(a)*la.norm(g))*la.norm(v,axis=0)
        err=max(la.norm((k@v)*b-(g@v)*a,axis=0)/den)
        assert err<=1e-8
        finite=np.where(b!=0)[0]
        q=a[finite]/b[finite]
        valid=np.where((q.imag==0)&(q.real>1e-12))[0]
        chosen=valid[np.argsort(q.real[valid])[:7]]
        prefix=q[chosen].real
        u=v[:,finite[chosen]]
        mac=min(space(u[:,[i]],cert['right'][:,[ix[i]]])['mac'] for i in range(6))
        result[key]=dict(K=digest(k),Kg=digest(g),ranks=ranks,counts=counts,
            asym=[la.norm(x-x.T)/la.norm(x) for x in (k,g)],
            finite=roots.tolist(),farIntervals=[str(v) for v in z if abs(v)>1e16],
            qzCounts=[len(valid),int(sum((q.real<0)&(q.imag==0))),96-len(q),int(sum(q.imag!=0))],
            qzHomResidual=err,qzFirst7Error=relative(prefix,pos[:7]),
            qzFiniteResidual=residual(k,g,prefix,u),macVsRaw=mac,
            first6VsRaw=relative(pos[:6],cert['q'][ix]))
        if result[key]['qzCounts']==counts+[0]:
            result[key]['qzFullError']=relative(np.sort(q.real),roots)
            result[key]['qzAllFiniteResidual']=residual(k,g,q,v[:,finite])
        if key in ('raw','average','integral'):
            saved=np.load(archive/'cert'/(key+'_'+name+'.npz'))
            ids=np.flatnonzero(np.isfinite(saved['q']))
            result[key]['savedError']=relative(np.sort(saved['q'][ids]),roots)
            result[key]['savedResidual']=residual(k,g,saved['q'][ids],saved['right'][:,ids])
    for target,ref in [('FIX','raw'),('axis','raw'),('FIX','axis')]:
        result[ref+'To'+target]=[delta(a,b) for a,b in zip(inputs[ref],inputs[target])]
    # Both off-axis fill and rounding of pre-existing entries can lift the rank.
    x,y=inputs['raw'][1],inputs['FIX'][1]
    mask=(y==0)&(x!=0)
    result['supportSwapRanks']=[rational(a).rank() for a in
                               (np.where(mask,x,y),np.where(mask,y,x))]
    save('bending',result)


run()
