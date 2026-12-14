function verify_bending(folder,upstream,channel,variations)
% Derived ST170x4 R40 or C200x75x20x2.5 R5. Independent nominal geometry, +compression in N/mm/MPa.
addpath(genpath(upstream));
addpath(fullfile(upstream,'examples','fcFSM_examples','C_120X80X15X1'),'-begin');
[prop,~,~,~,bc]=modelData(upstream);
assert(strcmp(bc,'S-S') && norm(prop-[100 210000 210000 .3 .3 210000/2.6],inf)<1e-8);
rows={};
if nargin<3,channel=false;end
if nargin<4,variations=false;end
suites=["main","limit","directions"];
if channel,suites="channel";end
if variations
    suites=["1","C型钢_132阶","C型钢_184阶","C184","C240","Cheight","Cwidth","Clip","Ct","Cr", ...
        "Cforce","Cpure","Cprop","Qside","Qt","Qr","Qmesh","Q240","Qfixed","Qprop"];
end
for suite=suites
    p=4; if suite=="limit",p=7;end
    if channel,m=review_geometry("C",4,4);else,m=review_geometry("B",p,8);end
    files=dir(fullfile(folder,suite,'*.json'));
    expected=3; if suite=="directions",expected=9;end
    if variations,expected=1;end
    assert(length(files)==expected,"Missing scans in "+suite);
    if channel,assert(isequal(sort(string({files.name})),["fixed.json","prop.json","pure.json"]));end
    for f=files'
        d=jsondecode(fileread(fullfile(f.folder,f.name)));
        name=string(erase(f.name,'.json'));
        z=contains(name,"Z"); direction=1-2*contains(name,"Minus");
        arm=m.xy(:,2); inertia=m.I(1);
        if z, arm=-m.xy(:,1);inertia=m.I(2);end
        fixed=startsWith(name,'fixed'); propLoad=startsWith(name,'prop');
        force=1e4;
        if variations
            [m,fixed,propLoad,force]=variation(suite);
            arm=m.xy(:,2); inertia=m.I(1);
            if suite=="C184" || contains(suite,"阶") || suite=="1"
                assert(all(diff([d.LengthMm])>0));
                for a=logspace(log10(40),4,48),assert(min(abs([d.LengthMm]-a))<1e-7);end
            else
                assert(isequal([d.LengthMm],[40 120 300 750 2400 6000]));
            end
        end
        moment=direction*inertia/max(abs(arm));
        if propLoad, moment=direction*1e6;end
        sigma=arm*moment/inertia+propLoad*force/m.area;
        n=4*m.n;
        if channel
            assert(length(d)>=48 && all(diff([d.LengthMm])>0));
            for a=logspace(log10(40),4,48),assert(min(abs([d.LengthMm]-a))<1e-7);end
        elseif variations,assert(n<=240);
        elseif suite=="directions",assert(length(d)==4);else,assert(length(d)==48);end
        for point=d'
            a=point.LengthMm;
            K=zeros(n);G=K;
            for j=1:size(m.elem,1)
                w=m.el(j,2); i=m.elem(j,2); h=m.elem(j,3);
                kl=klocal(prop(2),prop(3),prop(4),prop(5),prop(6),m.t,a,w,bc,1);
                if fixed,kl=kl-kglocal(a,w,m.t*force/m.area,m.t*force/m.area,bc,1);end
                [ke,ge]=trans(m.el(j,3),kl,kglocal(a,w,m.t*sigma(i),m.t*sigma(h),bc,1),1);
                [K,G]=assemble(K,G,ke,ge,i,h,m.n,1);
            end
            K=full(K);G=full(G);
            assert(norm(K-K','fro')<1e-12*norm(K,'fro') && norm(G-G','fro')<1e-12*norm(G,'fro'));
            R=chol((K+K')/2);S=R'\((G+G')/2)/R;
            [U,mu]=eig((S+S')/2,'vector');
            [mu,ix]=sort(mu,'descend');V=R\U(:,ix);
            s=2.^round(-.5*log2(diag(K)));
            [X,D]=eig(s.*K.*s',s.*G.*s','qz');
            l=diag(D); good=find(isfinite(l)&real(l)>0&abs(imag(l))<1e-8*real(l));
            [lq,ix]=sort(real(l(good)));Vq=s.*X(:,good(ix));
            mds=point.modes; L=[mds.LoadFactorLambda];W=[mds.RawEigenvector];
            count=numel(L); assert(count>=10 && mu(count+1)>0);
            ref=1./mu(1:count+1);
            groups=cumsum([true;diff(ref)>1e-6*ref(2:end)]);
            assert(groups(end)>groups(count) && groups(count)==groups(10) && isequal(groups(1:count),[mds.ClusterId]'));
            N=force*(fixed+propLoad*L); M=moment*L;
            assert(all(abs([mds.CriticalAxialForceN]-N)<=1e-8*max(abs(N),1)));
            assert(all(abs([mds.CriticalMomentXMxNmm]-M*(~z))<=1e-8*abs(M)));
            assert(all(abs([mds.CriticalMomentZMzNmm]-M*z)<=1e-8*abs(M)));
            er=max(abs(L./ref(1:count)'-1));
            eq=max(abs(L./lq(1:count)'-1));
            res=max(vecnorm(K*W-(G*W).*L)./((norm(K,'fro')+abs(L)*norm(G,'fro')).*vecnorm(W)));
            mac=1;
            for gid=1:groups(count)
                idx=find(groups==gid); Y=orth(W(:,idx));
                assert(size(Y,2)==numel(idx));
                mac=min([mac;svd(orth(V(:,idx))'*Y).^2;svd(orth(Vq(:,idx))'*Y).^2]);
            end
            assert(max(er,eq)<=.001 && res<=1e-8 && mac>=.999, name+" at "+a);
            rows(end+1,:)={suite,name,a,n,count,L(1),ref(1),lq(1),N(1),M(1),er,eq,res,mac}; %#ok<AGROW>
        end
    end
end
t=cell2table(rows,'VariableNames',{'suite','caseId','aMm','order','modes','first','reference','qz','Ncr','Mcr','maxRelative','maxQz','maxResidual','minMAC'});
format long g
disp([height(t),sum(t.modes),max(t.maxRelative),max(t.maxQz),max(t.maxResidual),min(t.minMAC)]);
writetable(t,fullfile(folder,'bending.csv'));
end

function [m,fixed,prop,force]=variation(id)
force=10000;
if id=="Cforce",force=12000;end
prop=endsWith(id,"prop");
if startsWith(id,"C")
    dims=[210 100 50 2 4];p=4;q=3;
    if id=="Cheight",dims(1)=211;end
    if id=="Cwidth",dims(2)=102;end
    if id=="Clip",dims(3)=42;end
    if id=="Ct",dims(4)=2.2;end
    if id=="Cr",dims(5)=6;end
    if id=="C184",p=5;q=5;end
    if id=="C240",p=7;q=6;end
    m=review_geometry("C",p,q,dims);
    fixed=~prop && id~="Cpure";
else
    dims=[170 0 0 2 4];p=4;q=4;
    if id=="Qside",dims(1)=175;end
    if id=="Qt",dims(4)=2.5;end
    if id=="Qr",dims(5)=5;end
    if id=="Qmesh",p=5;q=5;end
    if id=="Q240",p=7;q=8;end
    m=review_geometry("B",p,q,dims);
    fixed=id=="Qfixed";
end
end
