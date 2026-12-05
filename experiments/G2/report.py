"""Score saved observations without running a solver."""
import csv
import json
from pathlib import Path
import sys
import numpy as np
from scipy.io import loadmat
from inputs import sha, backend
from score import compare, score, prefix, groups, residual, kinds, check_res


def table(path,rows):
    fields = list(dict.fromkeys(k for row in rows for k in row))
    with path.open('w',encoding='utf8',newline='') as f:
        writer=csv.DictWriter(f,fields,lineterminator='\n')
        writer.writeheader()
        writer.writerows(rows)


def observations(p,name,data,n):
    for method in ('G1','GR1'):
        d=data.pop((name,method))
        cs=d['candidates']
        q=np.array([np.inf if c['root'] is None else c['root'] for c in cs])
        u=np.array([c['vector'] or [np.nan]*n for c in cs]).reshape(-1,n).T
        pool=[i for i,c in enumerate(cs) if c['kind']=='AcceptedPositiveReal']
        ix=[]
        for root in d['selected']:
            j=next(i for i in pool if q[i]==root and i not in ix)
            ix.append(j)
        yield method,dict(q=q,right=u,selected=q[ix],selectedV=u[:,ix],ms=[d['ms']],
                          alloc=d['bytes'],filter=np.isin(np.arange(len(cs)),pool),
                          reported=max((c['residual'] or 0 for c in cs),default=0),
                          failed=d['status']!='Completed',codes='|'.join(d['codes']))
    a=loadmat(p/'matlab'/(name+'.mat'))
    yield 'MATqz',dict(q=a['q'],right=a['R'],left=a['W'],ms=a['ms'].ravel(),mem=a['bytes'].item())
    ix=a['idx'].ravel().astype(int)-1
    q=a['sm'].ravel()
    u=a['v'].reshape(n,-1)
    yield 'MATsm',dict(q=q,right=u,selected=q[ix].real,selectedV=u[:,ix].real,
                       ms=a['smMs'].ravel(),mem=a['bytes'].item(),failed=a['flag'].item()!=0,
                       codes=str(a['errorID'].ravel().tolist()) if a['flag'].item()!=0 else '')
    with np.load(p/'drivers'/(name+'.npz')) as z:
        for method in sorted(set(key.split('_')[0] for key in z)):
            yield method,{s.split('_',1)[1]:z[s] for s in z if s.startswith(method+'_')}


def metadata(p,name,k,g):
    row=dict(name=name,n=len(k),K=sha(k),G=sha(g))
    for key,a in [('K',k),('G',g)]:
        avg=(a+a.T)/2
        scale=abs(a).max() or 1
        row['avg'+key]=np.linalg.norm((avg-a)/scale)/(np.linalg.norm(a/scale) or 1)
    if name.startswith('R40'):
        s=loadmat(p/'samples'/(name+'.mat'))
        assert sha(s['K'])==sha(k) and sha(s['G'])==sha(g)
        assert np.array_equal(s['R'],np.eye(len(k))) and list(s['m'].ravel())==[1,2,3]
        xy=s['node'][:,1:3]
        f=s['node'][:,7]
        t=s['elem'][0,3]
        b=t*np.linalg.norm(xy-np.roll(xy,-1,axis=0),axis=1)
        f2=np.roll(f,-1)
        load=b@(f+f2)/2
        mz,mx=(b*(2*f+f2))@xy/6+(b*(2*f2+f))@np.roll(xy,-1,axis=0)/6
        case=name.split('_')[4]
        radius=40-t/2
        assert np.allclose(np.linalg.norm(abs(xy)-45,axis=1),radius,rtol=1e-14)
        avg={'Mx':0,'P':1,'R05':.5,'R10':1,'R20':2}[case]
        expected=b.sum()*avg*(1 if case=='P' else 1e6*max(xy[:,1])/s['Ixx'].item())
        assert abs(load-expected)<1e-7 and abs(mz)<1e-6 and abs(mx-1e6*(case!='P'))<1e-6
        row.update(node=sha(s['node']),elem=sha(s['elem']),P=load,Mxx=mx,Mzz=-mz,
                   stressMin=f.min(),stressMax=f.max())
    return row


def run(p):
    out=p/'scored'
    out.mkdir(exist_ok=True)
    rows,inventory,brackets=[],[],[]
    data=backend.rows(p/'managed.jsonl',('{',))
    assert len(data)==358
    for f in sorted((p/'in').glob('*.mat')):
        name=f.stem
        a=loadmat(f)
        k,g,h=a['K'],a['G'],int(a['count'].item())
        n=len(k)
        ref=dict(np.load(p/'cert'/(name+'.npz')))
        row=metadata(p,name,k,g)
        row.update(request=h,method=str(ref['method']),status=str(ref['status']),ms=ref['ms'].item(),
                   peak=ref['peak'].item())
        details={}
        if 'q' in ref:
            ix=np.argsort(ref['q'])
            q=ref['q']=ref['q'][ix]
            v=ref['right']=ref['right'][:,ix]
            l=ref['left']=ref['left'][:,ix]
            j=prefix(q,h)
            r=residual(k,g,q,v)
            lr=residual(k.T,g.T,q,l)
            row.update(pos=sum(kinds(q)=='pos'),neg=sum(q<0),inf=sum(np.isinf(q)),
                       floor=sum(kinds(q)=='floor'),end=len(j),res=max(r),leftRes=max(lr),
                       first=q[j[0]] if len(j) else '',last=q[j[-1]] if len(j) else '',
                       next=q[j[-1]+1] if len(j) and j[-1]+1<n else '')
            assert len(q)==n and (name=='Unloaded' or (np.all(r<=1e-8) and np.all(lr<=1e-8)))
            row['status']='Enclosed' if len(j)>=h else 'Insufficient'
            details.update(order=ix,refRes=r,refLeftRes=lr,refSelected=j,
                           groups=[[s.start,s.stop] for s in groups(q)])
            if 'expected' in a:
                x=a['expected'].ravel()[:len(j)]
                assert len(x)==len(j)
                row['refRel']=max(abs(q[j]/x-1))
                u=a['modes'][:,:len(j)]
                nv=u.shape[1]
                row['refCols']=nv
                if nv:
                    test=check_res(compare(q[j][:nv],v[:,j][:,:nv],x[:nv],u),
                                   residual(k,g,x[:nv],u))
                    row.update({'mat_'+a:b for a,b in test.items()})
                if 'frozen' in a:
                    row['frozenRel']=max(abs(q[j[:6]]/a['frozen'].ravel()-1))
                    row['frozenCluster']='CutCluster' if len(j)>6 else 'Whole'
            if ('Bending' in name or 'Compression' in name or name.startswith(('block','d-'))
                    or name in backend.SAMPLES):
                for c in json.loads(str(ref['intervals'])):
                    brackets.append(dict(name=name,**{a:b for a,b in c.items() if a!='indices'}))
        passes=[]
        for method,d in observations(p,name,data,n):
            ms=d['ms']
            result=dict(name=name,method=method,ms=np.median(ms[-3:]))
            for key in ('mem','peak','alloc','codes'):
                if key in d:
                    result[key]=d[key]
            if 'error' in d:
                result.update(full='ERROR',low='ERROR',codes=str(d['error']))
            else:
                stats,detail=score(k,g,h,ref,d)
                details.update({method+'_'+a:b for a,b in detail.items()})
                result.update(stats)
                if 'rconde' in d:
                    result.update(minE=min(d['rconde']),minV=min(d['rcondv']))
                if stats['full']==stats['low']=='Pass':
                    passes.append(method)
            rows.append(result)
        if row['status']=='Enclosed':
            # Offline gate only. A fast result is checked against ALL certified pairs.
            choice=next((m for m in ('DSYGVD','VXN') if m in passes),'certificate')
            row['choice']=choice
            if choice=='certificate':
                details.update(published=q[j],publishedV=v[:,j])
            else:
                details.update(published=details[choice+'_selected'],publishedV=details[choice+'_selectedV'])
            y,w=details['published'],details['publishedV']
            if 'expected' in a:
                row['pubRel']=max(abs(y/x-1))
                if nv:
                    pub=compare(x[:nv],u,y[:nv],w[:,:nv])
                    row.update({'pub_'+key:value for key,value in pub.items()})
            if name.startswith('R40'):
                other=compare(details['MATqz_selected'].real,details['MATqz_selectedV'],y,w)
                row.update({'qz_'+key:value for key,value in other.items()})
        np.savez(out/name,**details)
        inventory.append(row)
    assert not data and len(inventory)==179 and len(rows)==179*12
    table(out/'inventory.csv',inventory)
    table(out/'scores.csv',rows)
    table(out/'intervals.csv',brackets)


if __name__=='__main__':
    run(Path(sys.argv[1]))
