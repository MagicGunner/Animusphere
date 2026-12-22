function verify_octagonal(root)
% Derived S-S, m=1. CUFSM ab449cef, isolated git archive. N, mm, MPa.
% Reconstruct from nominal case parameters only; never feed product matrices
% or stresses into either independent reference solve.
upstream=fullfile(root,'upstream');
addpath(genpath(upstream));
addpath(fullfile(upstream,'examples','fcFSM_examples','C_120X80X15X1'),'-begin');
[prop,~,~,~,bc]=modelData(upstream);
assert(strcmp(bc,'S-S') && norm(prop-[100 210000 210000 .3 .3 210000/2.6],inf)<1e-8);
rows={}; short={};
names=["A","A_Mx","B","B_Mx","B_fixed","B_prop","B_tension_fixed","B_tension_prop", ...
    "C","C_Mx","D","E","F","F_Mx","F90_Mz","F90_Mx","F17","B_minusMx","B_Mz", ...
    "B_minusMz","B_cyclic","A3","A6","B32","B43","B52","B_long","B_Mx_long","D_fixed","E_fixed","F_prop","F107"];
for name=names
    d=jsondecode(fileread(fullfile(root,'observations',name+".json")));
    c=d.model;
    assert(c.Name==name && d.passed && d.RequestedModeCount==10 && isequal([d.points.LengthMm]',d.lengths));
    [xy,A,H,el]=octagon(c);
    n=size(xy,1); i=(1:n)'; j=[2:n 1]';
    assert(isequal([d.Nodes.Id]',i) && isequal([d.Strips.StartNodeId]',i) && ...
        isequal([d.Strips.EndNodeId]',j) && all([d.Strips.ThicknessMm]==c.T));
    assert(max(abs(xy-[[d.Nodes.XMm]',[d.Nodes.ZMm]']),[],'all')<1e-10);
    direction=sign(c.Axis)*[abs(c.Axis)==1;abs(c.Axis)==2];
    unit=xy*(H\[-direction(2);direction(1)]);
    moment=0; axial=c.Force*(~c.Fixed);
    if c.Axis==0, axial=A;
    elseif c.Force==0 || c.Fixed, moment=1/max(abs(unit));
    else, moment=1e6;
    end
    sigma=moment*unit+axial/A;
    assert(isequal([d.NodalStresses.NodeId]',i) && norm([d.NodalStresses.LongitudinalStressMpa]'-sigma,inf)<1e-9);
    if name=="F_Mx"
        % Rotate both geometry and centroidal Mx vector by +17 degrees.
        % This biaxial stress case is an independent reference check only.
        f=c; f.Angle=17;
        [xy17,~,H17,el17]=octagon(f);
        sigma17=moment*xy17*(H17\[-sind(17);cosd(17)]);
        assert(norm(sigma17-sigma,inf)<1e-10);
    end
    for p=d.points'
        a=p.LengthMm;
        [K,G]=pencil(prop,bc,a,el,c.T,sigma,c.Fixed*c.Force/A);
        [ref,V,lq,Vq]=roots_qz(K,G);
        if name=="F_Mx"
            [K17,G17]=pencil(prop,bc,a,el17,c.T,sigma17,0);
            [~,~,q17]=roots_qz(K17,G17);
            assert(max(abs(q17(1:10)./lq(1:10)-1))<=.001);
        end
        m=p.modes; L=[m.LoadFactorLambda]; W=[m.RawEigenvector]; count=numel(L);
        assert(count>=10 && numel(ref)>count && numel(lq)>count);
        groups=cumsum([true;diff(ref)>1e-6*ref(2:end)]);
        assert(groups(count+1)>groups(count) && groups(count)==groups(10) && isequal(groups(1:count),[m.ClusterId]'));
        N=c.Fixed*c.Force+axial*L; M=direction*moment*L;
        assert(all(abs([m.CriticalAxialForceN]-N)<=1e-8*max(abs(N),1)));
        assert(all(abs([m.CriticalMomentXMxNmm]-M(1,:))<=1e-8*max(abs(M(1,:)),1)));
        assert(all(abs([m.CriticalMomentZMzNmm]-M(2,:))<=1e-8*max(abs(M(2,:)),1)));
        er=max(abs(L./ref(1:count)'-1)); eq=max(abs(L./lq(1:count)'-1));
        res=max(vecnorm(K*W-(G*W).*L)./((norm(K,'fro')+abs(L)*norm(G,'fro')).*vecnorm(W)));
        mac=1;
        for gid=1:groups(count)
            idx=find(groups==gid); Y=orth(W(:,idx));
            assert(size(Y,2)==numel(idx) && rank(Vq(:,idx))==numel(idx));
            mac=min([mac;svd(orth(V(:,idx))'*Y).^2;svd(orth(Vq(:,idx))'*Y).^2]);
        end
        assert(max(er,eq)<=.001 && res<=1e-8 && mac>=.999, name+" at "+a+" "+er+" "+eq+" "+res+" "+mac);
        rows(end+1,:)={name,a,n*4,count,L(1),ref(1),lq(1),N(1),M(1,1),M(2,1),er,eq,res,mac, ...
            max([m.NormalizedResidual]),d.seconds,groups(count)}; %#ok<AGROW>
    end
    % Outside product scope, independent short-wave diagnostic only.
    if ismember(name,["A","B","D","E","F","A_Mx","B_Mx"])
        for a=[20 30 35 40 45 50 55 60 65 70 80 90 100 120]
            [K,G]=pencil(prop,bc,a,el,c.T,sigma,0);
            [ref,~,lq]=roots_qz(K,G);
            assert(abs(ref(1)/lq(1)-1)<.001);
            short(end+1,:)={name,a,ref(1),lq(1)}; %#ok<AGROW>
        end
    end
    disp(name+" passed");
end
% Deliberately narrow section, only the independent solver samples a<40 mm.
c.D=72; c.T=1; c.R=3; c.Angle=0; c.Ns=4; c.Nr=2; c.Offset=0;
[xy,~,~,el]=octagon(c);
for a=[20 25 30 35 40 50 65 100]
    [K,G]=pencil(prop,bc,a,el,c.T,ones(size(xy,1),1),0);
    [ref,~,lq]=roots_qz(K,G);
    assert(abs(ref(1)/lq(1)-1)<.001);
    short(end+1,:)={"D72",a,ref(1),lq(1)}; %#ok<AGROW>
end
t=cell2table(rows,'VariableNames',{'model','aMm','order','modes','first','reference','qz','Ncr','Mx','Mz','maxRelative','maxQz','maxResidual','minMAC','maxProductResidual','scanSeconds','clusters'});
writetable(t,fullfile(root,'octagonal.csv'));
writetable(cell2table(short,'VariableNames',{'model','aMm','reference','qz'}),fullfile(root,'short-matlab-only.csv'));
format long g
disp([height(t),sum(t.modes),max(t.maxRelative),max(t.maxQz),max(t.maxResidual),min(t.minMAC),max(t.maxProductResidual)]);
for pair=["B","C";"B","B_cyclic";"F_Mx","F90_Mz";"F17","F107";"B_Mx","B_minusMx";"B_Mx","B_Mz";"B_Mx","B_minusMz"]'
    l=read_roots(root,pair(1)); r=read_roots(root,pair(2)); difference=max(abs(l./r-1));
    disp(pair(1)+" "+pair(2)+" relative "+difference);
    assert(difference<.001);
end
assert(max(abs(read_roots(root,"F_Mx")./read_roots(root,"F90_Mx")-1))>.01);
end

function v=read_roots(root,name)
d=jsondecode(fileread(fullfile(root,'observations',name+".json"))); v=[];
for p=d.points'
    if ismember(p.LengthMm,[40,80,600,6000]), v=[v,p.modes.LoadFactorLambda]; end %#ok<AGROW>
end
end

function [xy,A,H,el]=octagon(c)
% Solve line equations of each inward offset, then interpolate flat and
% radial points. For a sharp section the offset itself is the midline.
if c.D>0
    axis=(90:45:405)';
    normal=[cosd(axis),sind(axis)]; h=c.D/2*ones(8,1);
else
    a=atand(c.Cx/c.Cy);
    axis=[90;180-a;180;180+a;270;360-a;360;360+a];
    normal=[cosd(axis),sind(axis)];
    h=abs(normal)*[c.B;c.H]/2;
    h(2:2:end)=h(2:2:end)-c.Cx*cosd(a);
end
r=max(0,c.R-c.T/2); h=h-r-c.T/2;
for k=1:8
    pair=[mod(k-2,8)+1,k];
    center(k,:)=(normal(pair,:)\h(pair))'; %#ok<AGROW>
end
xy=[];
for k=1:8
    l=mod(k,8)+1;
    flat=interp1([0;1],center([k,l],:),(0:c.Ns-1)'/c.Ns)+r*normal(k,:);
    xy=[xy;flat]; %#ok<AGROW>
    if r>0
        angle=axis(k)+(0:c.Nr-1)'*mod(axis(l)-axis(k),360)/c.Nr;
        xy=[xy;center(l,:)+r*[cosd(angle),sind(angle)]]; %#ok<AGROW>
    end
end
xy=circshift(xy,-c.Offset,1)*[cosd(c.Angle),sind(c.Angle);-sind(c.Angle),cosd(c.Angle)];
n=size(xy,1); i=(1:n)'; j=[2:n 1]';
el=elemprop([i xy ones(n,5)],[i i j c.T*ones(n,1) 100*ones(n,1)],n,n);
da=c.T*el(:,2); A=sum(da);
assert(norm(da'*(xy(i,:)+xy(j,:))/(2*A))<1e-10);
u=(1-1/sqrt(3))/2;
v=(1-u)*xy(i,:)+u*xy(j,:); w=u*xy(i,:)+(1-u)*xy(j,:);
H=(v'*(da.*v)+w'*(da.*w))/2;
end

function [K,G]=pencil(prop,bc,a,el,t,sigma,preload)
n=numel(sigma); K=zeros(4*n); G=K;
for i=1:n
    j=mod(i,n)+1; w=el(i,2);
    kl=klocal(prop(2),prop(3),prop(4),prop(5),prop(6),t,a,w,bc,1);
    if preload~=0,kl=kl-kglocal(a,w,t*preload,t*preload,bc,1);end
    [ke,ge]=trans(el(i,3),kl,kglocal(a,w,t*sigma(i),t*sigma(j),bc,1),1);
    [K,G]=assemble(K,G,ke,ge,i,j,n,1);
end
K=full(K);G=full(G);
assert(norm(K-K','fro')<1e-12*norm(K,'fro') && norm(G-G','fro')<1e-12*norm(G,'fro'));
end

function [ref,V,lq,Vq]=roots_qz(K,G)
% Same two independent routes as tools/Reliability/Reference/verify_bending.m.
R=chol((K+K')/2); S=R'\((G+G')/2)/R;
[U,mu]=eig((S+S')/2,'vector');
[mu,ix]=sort(mu,'descend'); V=R\U(:,ix); ref=1./mu(mu>0);
s=2.^round(-.5*log2(diag(K)));
[X,D]=eig(s.*K.*s',s.*G.*s','qz');
l=diag(D); good=find(isfinite(l)&real(l)>0&abs(imag(l))<1e-8*real(l));
[lq,ix]=sort(real(l(good))); Vq=s.*X(:,good(ix));
end
