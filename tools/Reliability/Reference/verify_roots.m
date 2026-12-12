function verify_roots(folder)
% Independent CUFSM element/assembly, full QZ and symmetric reciprocal solutions.
% N, mm, MPa. Compression positive, sigma_ref=+1 MPa, S-S, m=1 only.
upstream=fullfile(folder,'upstream');
addpath(genpath(upstream));
addpath(fullfile(upstream,'examples','fcFSM_examples','C_120X80X15X1'),'-begin');
[prop,~,~,~,bc]=modelData(upstream);
assert(strcmp(bc,'S-S') && norm(prop-[100 210000 210000 .3 .3 210000/2.6],inf)<1e-8);
cases=readtable(fullfile(folder,'cases.csv'),'TextType','string');
assert(ismember(height(cases),[157,189]) && numel(unique(cases.id))==height(cases));
out=fullfile(folder,'report');
if ~isfolder(out),mkdir(out);end
rows={}; roots={};
for i=1:height(cases)
    id=cases.id(i); a=cases.halfWave(i);
    model=geometry(cases.section(i),4,8);
    [K,G,lambda,V]=reference(model,a,prop,bc);
    [lq,Vq]=fullQz(K,G);
    d=jsondecode(fileread(fullfile(folder,id+".json")));
    assert(strcmp(d.id,id) && abs(d.a-a)<1e-10 && strcmp(d.storage,'ColumnMajor'));
    assert(strcmp(d.status,'CertifiedModes') && d.RequestedCount==10, "No certificate at "+id);
    assert(norm([[d.Nodes.XMm]' [d.Nodes.ZMm]']-model.xy,inf)<1e-10);
    assert(isequal([[d.Strips.StartNodeId]',[d.Strips.EndNodeId]'],model.elem(:,2:3)));
    assert(norm([d.CentroidXMm,d.CentroidZMm]-model.center,inf)<1e-10);
    inertia=[d.IxxMm4,d.IzzMm4,d.IxzMm4];
    assert(abs(d.AreaMm2/model.area-1)<1e-12 && norm(inertia-model.I)/norm(model.I)<1e-12);
    s=d.VariableStress;
    assert(max(abs([s.NodalStresses.LongitudinalStressMpa]-1))<1e-12);
    assert(abs(s.BackCalculatedAxialForceN/model.area-1)<1e-12);
    assert(norm([s.BackCalculatedMomentXMxNmm,s.BackCalculatedMomentZMzNmm])<1e-7);
    dk=norm(reshape(d.K,size(K))-K,'fro')/norm(K,'fro');
    dg=norm(reshape(d.G,size(G))-G,'fro')/norm(G,'fro');
    assert(max(dk,dg)<=1e-12);
    m=d.modes; L=[m.LoadFactorLambda]; count=10;
    % Consecutive relative gaps define a connected cluster. Include the whole boundary.
    start=[true; diff(lambda)>1e-6*lambda(2:end)];
    groups=cumsum(start);
    while count<numel(lambda) && ~start(count+1), count=count+1; end
    assert(numel(L)==count && isequal([m.ClusterId]',groups(1:count)));
    assert(max(abs([m.CriticalAxialForceN]./(L*model.area)-1))<=1e-10);
    U=reshape(d.PublishedLeftVectorsColMajor,size(K,1),[]);
    W=[m.RawEigenvector];
    dr=abs(L./lambda(1:count)'-1);
    dq=abs(L./lq(1:count)'-1);
    left=residual(K',G',U,L); right=residual(K,G,W,L);
    rq=residual(K,G,Vq(:,1:count),lq(1:count)');
    allr=[left,right,rq,[m.NormalizedResidual]];
    assert(max([dr,dq])<=.001 && all(isfinite(allr)) && max(allr)<=1e-8,"Root/residual at "+id);
    minMac=1; maxAngle=0;
    for k=1:count
        g=find(groups==groups(k));
        [mac,angle]=similarity(V(:,g),W(:,g));
        [macQ,angleQ]=similarity(Vq(:,g),W(:,g));
        minMac=min([minMac,mac,macQ]);maxAngle=max([maxAngle,angle,angleQ]);
        assert(minMac>=.999 && maxAngle<=1e-6,"Modal mismatch at "+id+" k="+k);
        roots(end+1,:)={id,k,groups(k),numel(g),lambda(k),lq(k),L(k),dr(k),dq(k), ...
            left(k),right(k),rq(k),mac,macQ,angle,angleQ}; %#ok<AGROW>
    end
    rows(end+1,:)={id,a,string(d.ContentHash),size(K,1),count,model.area,model.I(1),model.I(2), ...
        dk,dg,lambda(1),lq(1),L(1),max(dr),max(dq),max(left),max(right),max(rq),minMac,maxAngle}; %#ok<AGROW>
end
writetable(cell2table(rows,'VariableNames',{'id','mm','meshHash','order','count','areaMm2','IxxMm4','IzzMm4', ...
    'dK','dKg','CUFSM','QZ','actual','maxRel','maxRelQZ','maxLeft','maxRight','maxQzResidual','minMac','maxAngleRad'}),fullfile(out,'points.csv'));
writetable(cell2table(roots,'VariableNames',{'id','index','cluster','multiplicity','CUFSM','QZ','actual','rel','relQZ', ...
    'left','right','qzResidual','MAC','MACQZ','angleRad','angleQZRad'}),fullfile(out,'roots.csv'));
meshStudy(out,prop,bc);
fprintf('%d stations, %d modes passed. MATLAB %s, %s\n',height(cases),size(roots,1),version,computer);
end

function m=geometry(name,p,q)
if name=="A"
    t=1; tips=[80 -45;80 -60;0 -60;0 60;80 60;80 45];
    xy=interp1((0:5)',tips,(0:.25:5)');
    i=(1:20)';j=i+1;
else
    t=4;xy=[];
    for side=0:3
        theta=-pi/2+(0:q-1)'*pi/(2*q);
        flat=[-45+(0:p-1)'*90/p,repmat(t/2-85,p,1)];
        corner=[45+(40-t/2)*cos(theta),-45+(40-t/2)*sin(theta)];
        xy=[xy;[flat;corner]*[0 1;-1 0]^side]; %#ok<AGROW>
    end
    i=(1:size(xy,1))';j=[2:size(xy,1),1]';
end
n=size(xy,1);node=[(1:n)' xy ones(n,5)];elem=[i i j t*ones(size(i)) 100*ones(size(i))];
el=elemprop(node,elem,n,numel(i)); da=t*el(:,2);area=sum(da);
center=da'*(xy(i,:)+xy(j,:))/(2*area);
% Midline integration with two Gauss points, exact for quadratic products.
u=(1-1/sqrt(3))/2;
v=(1-u)*xy(i,:)+u*xy(j,:)-center;
w=u*xy(i,:)+(1-u)*xy(j,:)-center;
H=(v'*(da.*v)+w'*(da.*w))/2;
m=struct('n',n,'t',t,'xy',xy,'el',el,'elem',elem,'center',center,'area',area,'I',[H(2,2),H(1,1),H(1,2)]);
end

function [K,G,lambda,V]=reference(m,a,prop,bc)
K=zeros(4*m.n);G=K;
for k=1:size(m.elem,1)
    w=m.el(k,2);
    kl=klocal(prop(2),prop(3),prop(4),prop(5),prop(6),m.t,a,w,bc,1);
    [ke,ge]=trans(m.el(k,3),kl,kglocal(a,w,m.t,m.t,bc,1),1);
    [K,G]=assemble(K,G,ke,ge,m.elem(k,2),m.elem(k,3),m.n,1);
end
K=full(K);G=full(G);
assert(norm(K-K','fro')<=1e-12*norm(K,'fro') && norm(G-G','fro')<=1e-12*norm(G,'fro'));
[R,flag]=chol((K+K')/2);assert(flag==0);
S=R'\((G+G')/2)/R;
[U,mu]=eig((S+S')/2,'vector');assert(all(mu>0));
[mu,ix]=sort(mu,'descend');lambda=1./mu;V=R\U(:,ix);
end

function [lq,Vq]=fullQz(K,G)
% Power-of-two congruence. Keep the original (unsymmetrized) matrices for QZ and residuals.
s=2.^round(-.5*log2(diag(K)));
[X,D]=eig(s.*K.*s',s.*G.*s','qz');
l=diag(D);
assert(all(isfinite(l)) && all(real(l)>0) && max(abs(imag(l)./real(l)))<1e-7);
[lq,ix]=sort(real(l));Vq=s.*X(:,ix);
end

function r=residual(K,G,X,L)
r=vecnorm(K*X-(G*X).*L)./((norm(K,'fro')+abs(L)*norm(G,'fro')).*vecnorm(X));
end

function [mac,angle]=similarity(A,B)
Q=orth(A);U=orth(B);assert(size(Q,2)==size(A,2) && size(U,2)==size(A,2));
mac=min(1,min(svd(Q'*U))^2);
angle=0;
if size(Q,2)>1, angle=asin(min(1,norm(U-Q*(Q'*U),2))); end
end

function meshStudy(out,prop,bc)
% Reference only. These independent meshes do not change the product limit.
addpath(fullfile(fileparts(mfilename('fullpath')),'..','..','..','docs','tasks','K','ST170'));
grids=[4 8;5 10;7 14;10 18;13 22;16 26]; rows={};
for a=[102.38114748554268,303.219,632.4555320336759]
    base=[];prev=NaN;
    for i=1:size(grids,1)
        p=grids(i,1);q=grids(i,2);
        m=geometry("B",p,q);
        [K,G,lambda,V]=reference(m,a,prop,bc);
        ix=find(abs(lambda/lambda(1)-1)<=1e-6);
        field=st170_common_field(m.xy,V(:,ix),p,q);
        if isempty(base), base=field; end
        mac=NaN;
        if size(field,2)==size(base,2),mac=similarity(base,field);end
        r=max(residual(K,G,V(:,ix),lambda(ix)'));
        rows(end+1,:)={a,p,q,4*m.n,lambda(1),abs(prev/lambda(1)-1),mac,numel(ix),r}; %#ok<AGROW>
        prev=lambda(1);
    end
end
writetable(cell2table(rows,'VariableNames',{'mm','straight','corner','order','CUFSM','change','MAC192','dimension','residual'}),fullfile(out,'mesh.csv'));
m=geometry("B",4,8); rows={};
for a=[296:2:302,303.219,304:2:320]
    [K,G,lambda,V]=reference(m,a,prop,bc);
    rows(end+1,:)={a,lambda(1),residual(K,G,V(:,1),lambda(1))}; %#ok<AGROW>
end
writetable(cell2table(rows,'VariableNames',{'mm','CUFSM','residual'}),fullfile(out,'neighborhood.csv'));
rows={};
for bounds=[90 270;120 340]
    % All evaluations, including the final values, use the actual CUFSM matrices.
    [a,~,flag]=fminbnd(@(x) lowest(m,x,prop,bc),bounds(1),bounds(2),optimset('TolX',1e-5));
    [K,G,lambda,V]=reference(m,a,prop,bc);
    assert(flag==1 && a>bounds(1) && a<bounds(2));
    assert(lowest(m,a-.02,prop,bc)>lambda(1) && lowest(m,a+.02,prop,bc)>lambda(1));
    rows(end+1,:)={bounds(1),bounds(2),a,lambda(1),residual(K,G,V(:,1),lambda(1))}; %#ok<AGROW>
end
writetable(cell2table(rows,'VariableNames',{'loMm','hiMm','mm','CUFSM','residual'}),fullfile(out,'refined.csv'));
end

function y=lowest(m,a,prop,bc)
[~,~,lambda]=reference(m,a,prop,bc);
y=lambda(1);
end
