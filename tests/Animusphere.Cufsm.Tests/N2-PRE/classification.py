"""Energy subspaces by nested SVD. No engineering classifier."""
from common import (fc,work,Path,io,la,np,read,matrix,digest,space,relative,
                    residual,groups,save)


def project(k,h,d,v):
    l=la.cholesky((k+k.T)/2,lower=True)
    def basis(a):
        u,s,_=la.svd(la.solve_triangular(l,a,lower=True),full_matrices=False)
        assert s[-1]>1e-12*s[0]
        return u
    b,t=basis(h),basis(d)
    assert la.norm(t-b@(b.T@t))<1e-11
    global_basis=b@la.null_space(t.T@b)
    orth=la.norm(t.T@global_basis)
    assert orth<=1e-11
    x=l.T@v
    # Use independent GD projector for the local component.
    parts=[global_basis@(global_basis.T@x), t@(t.T@x), x-b@(b.T@x)]
    shares=100*np.array([np.sum(p*p,axis=0) for p in parts]).T/np.sum(x*x,axis=0)[:,None]
    closure=100-shares.sum(axis=1)
    rec=la.solve_triangular(l.T,sum(parts))
    error=max(la.norm(rec-v,axis=0)/la.norm(v,axis=0))
    assert max(abs(closure))<=1e-8 and error<=1e-10
    dims=[len(k)-b.shape[1],t.shape[1],global_basis.shape[1]]
    assert sum(dims)==len(k)
    return dict(dimLDG=dims,orth=orth,reconstruction=error,
                closure=max(abs(closure)),firstGDL=shares[0].tolist()), shares, x, parts


def rotation(x,parts,indices,mixed):
    # Orthonormalize the eigenspace in energy metric, not Euclidean DOFs.
    _,r=la.qr(x[:,indices],mode='economic')
    rng=np.random.default_rng(42)
    spectra=[]
    drift=0.
    for p in parts:
        v=la.solve_triangular(r.T,p[:,indices].T,lower=True).T
        m=100*v.T@v
        values=la.eigvalsh(m)
        spectra.append(values.tolist())
        for _ in range(24):
            a,_=la.qr(rng.normal(size=m.shape))
            drift=max(drift,max(abs(la.eigvalsh(a.T@m@a)-values)))
    spread=max(np.ptp(v) for v in spectra)
    assert drift<=1e-10 and (spread>5 if mixed else spread<=1e-6)
    return dict(spectraGDL=spectra,spread=spread,drift=drift,ambiguous=mixed)


def solve(k,g,n):
    mu,u=la.eigh((g+g.T)/2,(k+k.T)/2,subset_by_index=[len(k)-n,len(k)-1])
    assert min(mu)>0
    return 1/mu[::-1],u[:,::-1]


def fixture(path):
    meta=read(path/'meta.json')
    k,g,h,d,v=[matrix(path,s,meta['nFree']) for s in
               ('K_B','Kg_B','J_B_GD','J_B_D','modes_free')]
    q=np.array(meta['lambdas'])
    result,shares,x,parts=project(k,h,d,v)
    assert result['dimLDG']==[meta['subspaceDims'][s] for s in 'LDG']
    diff=float(abs(shares-np.array(meta['choleskySharesGDLClosure'])[:,:3]).max())
    assert diff<=1e-7
    ref,u=solve(k,g,len(q)+2)
    result.update(shareDiff=diff,residual=residual(k,g,q,v),
                  inverseResidual=residual(k,g,ref,u),rootError=relative(q,ref[:len(q)]),
                  spaces=[],truncated=False,boundary=ref[len(q)-1:len(q)+2].tolist())
    for ix in groups(ref):
        if ix[-1]>=len(q):
            result['truncated']=bool(ix[0]<len(q))
            break
        result['spaces'].append(dict(first=int(ix[0])+1,dim=len(ix),**space(v[:,ix],u[:,ix])))
        if (path.name.startswith('G7') and ix[0]==0) or (path.name.startswith('G2') and ix[0]==1):
            mixed='crossing' in path.name
            assert len(ix)==(3 if mixed else 2)
            result['rotation']=rotation(x,parts,ix,mixed)
    return result


def ends():
    cases=read(next((fc/'cases').glob('G6*')))['longitudinal_term_convergence']
    earlier=read(Path('docs/tasks/FC/evidence/fc_experiments_results.json'))['groupD']
    result={}
    for bc in ('S-S','C-C','S-C'):
        for length,kind,terms in [(3000,'axial',[3,6]),(6000,'bend',[6,10])]:
            key=f"L{length}_{bc.replace('-','')}_{kind}"
            result[key]=[]
            for m in terms:
                data=io.loadmat(work/'observed'/f'{bc}_{length}_{m}.mat')
                k,g,h,d=[data[s] for s in ('K','G','H','D')]
                q,v=solve(k,g,8)
                ix=groups(q)[0]
                assert ix[-1]<7
                check,share,x,parts=project(k,h,d,v[:,ix])
                if len(ix)>1:
                    check['rotation']=rotation(x,parts,ix,False)
                expected=next(e for e in cases[key] if e['termCount']==m)
                diff=max(abs(share[0]-expected['mode1SharesGDLClosure'][:3]))
                assert diff<=.01
                check.update(m=m,K=digest(k),Kg=digest(g),first=q[0],
                             residual=residual(k,g,q,v),shareDiff=diff,
                             rootError=relative(q[:6],expected['lambdas']))
                if m==6:
                    label=f"D_ST170_t4_{bc.replace('-','')}_{kind}_m1_6"
                    a=next(p for p in earlier[label]['points'] if p['length_mm']==length)['modes'][0]
                    check['fcRootError']=relative(q[0],a['lambda'])
                    check['fcShareDiff']=max(abs(share[0]-[a[f'matlab_{s}_pct'] for s in 'GDL']))
                    assert check['fcShareDiff']<=.01
                result[key].append(check)
    return result


fixtures={p.name:fixture(p) for p in sorted((fc/'binaries').iterdir())}
assert len(fixtures)==8
corner=io.loadmat(work/'observed/corner.mat')
dims=[]
for suffix in ('','0'):
    h,d=corner['h'+suffix],corner['d'+suffix]
    h=h.toarray() if hasattr(h,'toarray') else h
    dims.append([int(np.linalg.matrix_rank(h)),int(np.linalg.matrix_rank(h@d))])
assert dims==[[4,1],[20,17]]
scope=io.loadmat(work/'observed/scope.mat')
assert scope['ratio'].item()>.45 and scope['failure'].item()=='MATLAB:badsubscript'
long={}
sweep=read(next((fc/'cases').glob('G8*')))['conditioningSweepSS']
for length in (30000,60000):
    data=io.loadmat(work/'observed'/f'long{length}.mat')
    k,g,h,d=[data[s] for s in ('K','G','H','D')]
    q,v=solve(k,g,3)
    check,share,_,_=project(k,h,d,v[:,:2])
    a=next(e for e in sweep if e['lengthMm']==length)
    saved=a['upstreamBackslash']['sharesGDLAndClosureErr']
    assert abs(100-sum(saved))<1e-10 and abs(saved[-1])>1e-6
    diff=max(abs(share[0]-a['choleskyWhitened']['sharesGDLAndClosureErr'][:3]))
    assert diff<=.01
    check.update(K=digest(k),Kg=digest(g),residual=residual(k,g,q,v),
                 rootError=relative(q[0],a['lambda1']),shareDiff=diff,
                 archivedSignedClosure=saved[-1])
    long[length]=check
save('classification',dict(fixtures=fixtures,cornerRanksGD_D=dims,ends=ends(),
    R50cornerFraction=scope['ratio'].item(),traditional=scope['failure'].item(),long=long))
