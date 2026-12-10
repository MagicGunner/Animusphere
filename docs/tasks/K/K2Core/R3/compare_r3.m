function compare_r3(upstream, actual, out)
% Independent CUFSM element assembly and dense generalized QZ on the original DOFs.
if ~isfolder(out), mkdir(out); end
addpath(genpath(upstream)); addpath(fullfile(upstream,'examples','fcFSM_examples','C_120X80X15X1'),'-begin');
[prop,~,~,~,BC]=modelData(upstream);
t=.8; h=100-t; b=60-t; d=12-t/2;
v=[b,-h/2+d;b,-h/2;0,-h/2;0,h/2;b,h/2;b,h/2-d]; xy=v(1,:);
for i=1:5, xy=[xy;v(i,:)+(1:3)'/3.*diff(v(i:i+1,:))]; end %#ok<AGROW>
n=size(xy,1); node=[(1:n)' xy ones(n,5)]; elem=[(1:n-1)' (1:n-1)' (2:n)' t*ones(n-1,1) 100*ones(n-1,1)];
el=elemprop(node,elem,n,n-1); da=t*el(:,2); A=sum(da);
center=da'*(xy(1:end-1,:)+xy(2:end,:))/(2*A);
B=[ones(n,1) xy(:,2)-center(2) center(1)-xy(:,1)];
% Two-point Gauss integration for linear basis and linear stress.
u=(1-1/sqrt(3))/2; q1=(1-u)*B(1:end-1,:)+u*B(2:end,:);
q2=u*B(1:end-1,:)+(1-u)*B(2:end,:); H=(q1'*(da.*q1)+q2'*(da.*q2))/2;
unit=B/H; ux=1/max(abs(unit(:,2))); uz=1/max(abs(unit(:,3)));
% Columns are fixed N (NaN for proportional), variable N, Mx, Mz in N and N mm.
spec={ 'axial',NaN,A,0,0; 'mx',NaN,0,ux,0; 'mxMinus',NaN,0,-ux,0;
'mz',NaN,0,0,uz; 'mzMinus',NaN,0,0,-uz; 'fixedCompression',500,0,ux,0;
'fixedTension',-500,0,0,-uz; 'fixedZero',0,0,ux,0; 'mixedLength',25000,0,ux,0; 'nearCritical',20842.9069893592,0,ux,0; 'unstable',1e5,0,ux,0;
'proportional',NaN,500,0,20000; 'scaled',NaN,1500,0,60000;
'proportionalTension',NaN,-500,-100000,0; 'allTension',NaN,-500,0,1};
rows={}; roots={}; pin='ab449cef8d05bb489df591d2e5b4e74571a793f5'; matlabVersion=version;
for c=1:size(spec,1)
    name=spec{c,1}; n0=spec{c,2}; loads=[spec{c,3:5}]'; fixed=n0;
    if isnan(fixed), fixed=0; end
    sigma=unit*loads; sf=repmat(fixed/A,n,1);
    data=jsondecode(fileread(fullfile(actual,[name '.json'])));
    assert(norm([[data.Nodes.XMm]' [data.Nodes.ZMm]']-xy,inf)<1e-12);
    ids=[data.Nodes.Id]; assert(isequal([data.Strips.StartNodeId],ids(1:end-1)) && isequal([data.Strips.EndNodeId],ids(2:end)));
    assert(isequal([data.ReferenceStress.NodalStresses.NodeId],ids));
    sv=[data.ReferenceStress.NodalStresses.LongitudinalStressMpa]';
    assert(norm(sv-sigma,inf)<1e-12*max(1,norm(sigma,inf)));
    fs=zeros(n,1);
    if ~isnan(n0)
        fs=[data.FixedStress.NodalStresses.LongitudinalStressMpa]';
        assert(data.n0==n0 && isequal([data.FixedStress.NodalStresses.NodeId],ids) && norm(fs-sf,inf)<1e-12);
    else, assert(isempty(data.FixedStress)); end
    for j=1:2
        a=data.rows(j).a; assert(a==40 && j==1 || a==375 && j==2);
        K=zeros(4*n); F=K; G=K;
        for i=1:n-1
            w=el(i,2); kl=klocal(prop(2),prop(3),prop(4),prop(5),prop(6),t,a,w,BC,1);
            [ke,ge]=trans(el(i,3),kl,kglocal(a,w,t*sigma(i),t*sigma(i+1),BC,1),1);
            [~,fe]=trans(el(i,3),kl,kglocal(a,w,t*sf(i),t*sf(i+1),BC,1),1);
            [K,G]=assemble(K,G,ke,ge,i,i+1,n,1);
            [~,F]=assemble(zeros(4*n),F,ke,fe,i,i+1,n,1);
        end
        r=data.rows(j); assert(strcmp(r.storage,'ColumnMajor'));
        rel=@(x,y)norm(x-y,'fro')/max(1,norm(y,'fro'));
        dk=rel(reshape(r.K,4*n,[]),K); dg=rel(reshape(r.G,4*n,[]),G); df=0;
        if ~isnan(n0), df=rel(reshape(r.F,4*n,[]),F); end
        assert(max([dk dg df])<=1e-12);
        E=K-F; [V,L]=eig(E,G,'qz','vector');
        valid=find(isfinite(L)&imag(L)==0&real(L)>1e-12); [lambda,idx]=sort(L(valid)); V=V(:,valid(idx));
        save(fullfile(out,sprintf('%s-%d.mat',name,a)),'matlabVersion','pin','xy','node','elem','prop','BC','a','n0','loads','sigma','sf','K','F','G','lambda','V');
        if strcmp(name,'nearCritical') && j==1
            axialRoots=eig(K,F); assert(abs(min(axialRoots(axialRoots>0))-1)<1e-10 && strcmp(r.status,'InitialIndeterminate') && isempty(r.modes));
        elseif strcmp(name,'unstable') || strcmp(name,'mixedLength') && j==1
            assert(min(eig((E+E')/2))<0 && strcmp(r.status,'InitialUnstable') && isempty(r.modes));
        elseif strcmp(name,'allTension')
            assert(isempty(lambda) && strcmp(r.status,'NoPositiveRoot') && isempty(r.modes));
        else
            assert(strcmp(r.status,'CertifiedModes')); m=r.modes; count=10;
            while count<numel(lambda) && abs(lambda(count+1)-lambda(count))<=1e-6*lambda(count+1), count=count+1; end
            assert(numel(m)==count);
            for k=1:count
                v=m(k).vector; l=m(k).lambda; err=abs(l/lambda(k)-1);
                group=find([m.ClusterId]==m(k).ClusterId);
                assert(isequal(group(:),find(abs(lambda-lambda(k))<=1e-6*lambda(k))));
                mac=NaN; angle=NaN;
                if numel(group)==1
                    mac=abs(V(:,k)'*v)^2/(norm(V(:,k))^2*norm(v)^2);
                    assert(mac>=.999);
                else
                    target=V(:,group); observed=[m(group).vector];
                    assert(rank(target)==numel(group) && rank(observed)==numel(group));
                    [qa,~]=qr(target,0); [qb,~]=qr(observed,0);
                    angle=asin(min(1,norm(qb-qa*(qa'*qb),2)));
                    assert(angle<=1e-6);
                end
                residual=norm(E*v-l*G*v)/((norm(E,'fro')+abs(l)*norm(G,'fro'))*norm(v));
                di=r.Diagnostics; ent=strcmp({di.EntityId},num2str(k));
                rr=di(ent & strcmp({di.Code},'K2.RightResidual')).NumericValue;
                lr=di(ent & strcmp({di.Code},'K2.LeftResidual')).NumericValue;
                assert(err<=1e-3 && max([lr rr residual])<=1e-8);
                stress=fs+l*sv; left=stress(1:end-1); right=stress(2:end);
                integrated=(q1'*(da.*((1-u)*left+u*right))+q2'*(da.*(u*left+(1-u)*right)))/2;
                expected=[fixed;0;0]+l*loads; published=[m(k).n;m(k).mx;m(k).mz];
                scale=A*max(abs(stress))*[1;h;b];
                assert(all(abs(expected-integrated)<=1e-12*scale) && all(abs(expected-published)<=1e-12*scale));
                roots(end+1,:)={name,a,k,l,err,mac,angle,rr,lr,residual,published(1),published(2),published(3)}; %#ok<AGROW>
            end
        end
        rows(end+1,:)={name,a,r.status,dk,df,dg,numel(r.modes)}; %#ok<AGROW>
    end
end
for pair={"mx","fixedZero";"proportional","scaled"}'
    base=roots(strcmp(roots(:,1),pair{1}),:); scaled=roots(strcmp(roots(:,1),pair{2}),:);
    for col=10:12
        x=cell2mat(base(:,col+1)); y=cell2mat(scaled(:,col+1));
        assert(all(abs(x-y)<=1e-6*max(1,abs(x))));
    end
end
writetable(cell2table(roots,'VariableNames',{'caseId','a','mode','lambda','error','MAC','clusterAngle','right','left','independentResidual','N','Mx','Mz'}),fullfile(out,'roots.csv'));
writetable(cell2table(rows,'VariableNames',{'caseId','a','status','Kdiff','Fdiff','Gdiff','count'}),fullfile(out,'points.csv'));
end
