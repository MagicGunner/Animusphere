"""Independent checks in original DOFs. Infinity is a candidate until certified."""
import numpy as np

FLOOR, GAP, REL, RES, MAC, ANGLE = 1e-12, 1e-6, .001, 1e-8, .999, 1e-6


def roots(d):
    if 'q' in d:
        return d['q'].ravel()
    a,b = d['alpha'],d['beta']
    with np.errstate(all='ignore'):
        q = a.astype(complex)/b
    q[~np.isfinite(q)] = np.nan
    q[(b==0)&np.isfinite(a)&(a!=0)] = np.inf
    return q


def kinds(q):
    return np.select([np.isnan(q),q.imag!=0,np.isinf(q),q.real<0,q.real>FLOOR],
                     ['invalid','complex','inf','neg','pos'],'floor')


def groups(q):
    j = 0
    for i in range(1,len(q)):
        if q[i]==q[i-1]:
            continue
        if np.isinf(q[i]) or q[i]*np.sign(q[i-1])<0 or abs(q[i]-q[i-1])>GAP*max(abs(q[i]),abs(q[i-1])):
            yield slice(j,i)
            j = i
    if len(q):
        yield slice(j,len(q))


def prefix(q,h):
    ids = np.flatnonzero(kinds(q)=='pos')
    ids = ids[np.argsort(q[ids].real)]
    for s in groups(q[ids].real):
        if s.stop>=h:
            return ids[:s.stop]
    return ids


def residual(k,g,q,u):
    # Homogeneous equivalent for representable quotients. Shared power scale.
    scale = max(abs(k).max(),abs(g).max()) or 1
    k,g = k/scale,g/scale
    with np.errstate(all='ignore'):
        b = 1/np.maximum(1,abs(q))
        a = np.where(np.isinf(q),1,q*b)
        den = (np.linalg.norm(k)*b+abs(a)*np.linalg.norm(g))*np.linalg.norm(u,axis=0)
        return np.linalg.norm((k@u)*b-(g@u)*a,axis=0)/den


def compare(x,v,y,u):
    # Sorted full spectrum, or actual publication order (do not re-sort).
    if len(y)!=len(x) or not np.array_equal(kinds(x),kinds(y)):
        return dict(check='CountOrKind')
    if not len(x):
        return dict(check='Empty')
    y = y.real
    finite = np.isfinite(x)
    err = float(np.max(abs(y[finite]/x[finite]-1),initial=0))
    why = ['Root'] if err>REL else []
    if (y[1:]<y[:-1]).any():
        why.append('Order')
    if u.shape!=v.shape or not np.isfinite(u).all() or np.any(np.linalg.norm(u,axis=0)==0):
        return dict(rel=err,check='+'.join(why+['MissingVector']))
    u = u/np.linalg.norm(u,axis=0)
    v = v/np.linalg.norm(v,axis=0)
    mac,angle = 1.,0.
    single = []
    for s in groups(x):
        if s.stop-s.start==1:
            single.append(s.start)
            continue
        bases=[]
        for t in (v,u):
            w,d,_ = np.linalg.svd(t[:,s],full_matrices=False)
            if d[-1]<=1e-12*d[0]:
                return dict(rel=err,check='Rank')
            bases.append(w)
        a,b=bases
        angle=max(angle,np.arcsin(min(1.,np.linalg.norm(b-a@(a.conj().T@b),2))))
    if single:
        mac = min(1.,float(min(abs((v[:,single].conj()*u[:,single]).sum(axis=0))**2)))
    if mac<MAC or angle>ANGLE:
        why.append('Space')
    return dict(rel=err,loss=1-mac,angle=angle,check='+'.join(why) or 'Pass')


def check_res(result,res):
    if res.size:
        mask=np.isfinite(res)
        if mask.any():
            result['res']=max(res[mask])
        if not mask.all() or np.any(res>RES):
            result['check'] += '+Residual'
    return result


def score(k,g,h,ref,d):
    q,u = roots(d),d['right']
    typ=kinds(q)
    stats={key:int(sum(typ==key)) for key in ['pos','neg','inf','floor','complex','invalid']}
    r=residual(k,g,q,u)
    detail=dict(q=q,kind=typ,res=r)
    if 'left' in d:
        lr=residual(k.T,g.T,q.conj(),d['left'])
        detail['leftRes']=lr
        if np.isfinite(lr).any():
            stats['leftRes']=np.nanmax(lr)
    ix=prefix(q,h)
    y,w=d.get('selected',q[ix]),d.get('selectedV',u[:,ix])
    detail.update(selected=y,selectedV=w)
    stats.update(ret=len(y),pool=int(sum(d.get('filter',typ=='pos'))))
    if 'q' not in ref:
        stats.update(full='Ineligible',low='Ineligible')
        return stats,detail
    x,v=ref['q'],ref['right']
    order=np.argsort(q.real)
    allcheck=check_res(compare(x,v,q[order],u[:,order]),r)
    if 'left' in d and (np.any(~np.isfinite(lr)) or np.any(lr>RES)):
        allcheck['check']+='+LeftResidual'
    if 'reported' in d:
        allcheck['res']=max(allcheck.get('res',0),d['reported'])
    j=prefix(x,h)
    low=check_res(compare(x[j],v[:,j],y,w),residual(k,g,y,w))
    if len(j)<h:
        low['check']='Insufficient' if len(y)<=len(j) else 'Extra'
    elif len(y)==h<len(j):
        low['check']='CutCluster'
    if d.get('failed',False) and low['check']=='Pass':
        low['check']='DriverFailure'
    if len(y):
        stats['first']=y[0].real
    for label,result in [('full',allcheck),('low',low)]:
        stats[label]=result.pop('check')
        stats.update({label+'_'+a:b for a,b in result.items()})
    return stats,detail
