"""C-R: independent replay, original pencil, complete spaces and boundary."""
from common import (archive, work, old, cr, read, matrix, digest, balls, groups,
                    residual, relative, space, save, io, np, la)


def check(name, bc, length, terms):
    folder=cr/name
    frozen=read(next(old.rglob('closed_box.json')))
    case=read(folder/'case.json')
    inputs=case['inputs']
    assert inputs['prop']==frozen['prop'] and inputs['elem']==frozen['elem']
    assert inputs['node']==frozen['nodeUniform1MPa']
    assert (inputs['BC'],inputs['length'],inputs['m_a'])==(bc,length,terms)
    assert inputs['lengthKind']==('halfWavelength' if bc=='S-S' else 'physicalLength')
    n=32*np.size(terms)
    entries=case['dofMapping']['entries']
    coords=[tuple(row[1:3]) for row in inputs['node']]
    turn=np.zeros((n,n))
    assert len(entries)==n
    for i,e in enumerate(entries):
        m,node,comp=i//32,(i%16)//2,'UVWR'[2*((i%32)//16)+i%2]
        assert (e['index0Based'],e['nodeId'],e['component'],e['m'])==(i,node+1,comp,m+1)
        x,y=coords[node]
        offset={'U':16,'V':1,'W':0,'R':17}[comp]
        turn[32*m+2*coords.index((-y,x))+offset,i]=-1 if comp=='W' else 1
    for replay in ('run1','run2'):
        replay_dir=work/'source'/replay/'out'/name
        assert {p.name for p in folder.iterdir()}=={p.name for p in replay_dir.iterdir()}
        for p in folder.iterdir():
            assert p.read_bytes()==(replay_dir/p.name).read_bytes(), p
    k,g,r=[matrix(folder,x,n) for x in ('K','Kg','R')]
    assert np.array_equal(r,np.eye(n))
    raw=io.loadmat(archive/'in'/('raw_'+name+'.mat'))
    assert digest(k)==digest(raw['K']) and digest(g)==digest(raw['G'])
    qball=balls(k,g)
    q=np.array(list(map(float,qball)))
    clusters=groups(q)
    assert list(map(len,clusters[:5]))==[1,2,1,1,2]
    assert qball[7]-qball[6] > qball[7]*1e-6
    qz,v=la.eig(k,g)
    # Keep any conjugate QZ candidates for diagnostics, never count them as real.
    ids=np.argsort(qz.real)
    qz,v=qz[ids],v[:,ids]
    result=dict(K=digest(k),Kg=digest(g),R=digest(r),positive=len(q),
                asym=[la.norm(a-a.T)/la.norm(a) for a in (k,g)],
                roots=[str(a) for a in qball],gap78=(q[7]-q[6])/q[7],
                qzNonReal=[dict(index=int(i)+1,real=qz[i].real,imag=qz[i].imag)
                           for i in np.flatnonzero(qz.imag)],qzError=relative(qz,q),
                qzResidual=residual(k,g,qz,v),steps={})
    # Independent symmetric inverse problem for well-conditioned cluster bases.
    mu,z=la.eigh((g+g.T)/2,(k+k.T)/2,driver='gv')
    lam,z=1/mu[::-1],z[:,::-1]
    result.update(inverseError=relative(lam,q),inverseResidual=residual(k,g,lam,z))
    comm=[la.norm(x@turn-turn@x)/la.norm(x) for x in (k,g)]
    assert max(comm)<=1e-12
    result['quarterTurn']=dict(commutators=comm,doublets=[])
    for start in (1,5):
        t=la.orth(z[:,start:start+2])
        projected=t.T@turn@t
        defects=[la.norm(turn@t-t@projected),la.norm(projected@projected+np.eye(2))]
        assert max(defects)<=1e-6
        result['quarterTurn']['doublets'].append(defects)
    steps=case['escalationSteps']
    assert [s['requestedNeigs'] for s in steps]==[6,7,8,9]
    assert steps[0]['loadFactors']==frozen[name]
    pairs=[(s['loadFactors'],'modes_eigs_k'+str(s['requestedNeigs'])) for s in steps]
    pairs.append((case['fullSpectrum']['cholSortedEigenvalues'],'modes_full_chol'))
    for values,stem in pairs:
        m=len(values)
        w=matrix(folder,stem,n)
        assert w.shape==(n,m)
        entry=dict(error=relative(values,q[:m]),residual=residual(k,g,np.array(values),w),
                   truncated=any(a[0]<m<=a[-1] for a in clusters),spaces={})
        for a in clusters:
            if a[-1]>=min(m,9):
                break
            entry['spaces'][str(a[0]+1)]=dict(dim=len(a),inverse=space(w[:,a],z[:,a]),
                                              rawQZ=space(w[:,a],v[:,a]))
        result['steps'][stem]=entry
    return result


save('compression',{name:check(name,bc,length,terms) for name,bc,length,terms in [
    ('ssUniformCompressionA200mm','S-S',200,1),
    ('ccUniformCompressionL3000mmM123','C-C',3000,[1,2,3])]})
