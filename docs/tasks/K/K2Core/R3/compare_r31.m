function compare_r31(upstream, actualDir, out)
% The application supplies only the abscissae and mesh density labels.
% Geometry, load components, K/Kg and QZ eigenpairs are separate CUFSM calculations.
if ~isfolder(out), mkdir(out); end
addpath(genpath(upstream));
addpath(fullfile(upstream,'examples','fcFSM_examples','C_120X80X15X1'),'-begin');
[prop,~,~,~,BC]=modelData(upstream);
pin='ab449cef8d05bb489df591d2e5b4e74571a793f5';
spec={'01-axial',0,1,0; '02-bending',0,0,1; ...
      '03-fixed-compression',500,0,1; '04-fixed-tension',-500,0,1; ...
      '05-proportional-compression',0,500,100000; '06-proportional-tension',0,-500,100000};
sources=dir(fullfile(actualDir,'*.json'));
for k=1:numel(sources)
    [~,name]=fileparts(sources(k).name);
    caseIndex=find(strcmp(spec(:,1),name));
    matches=regexp(name,'^mesh-([3-6])-(?:short-[0-5]|middle-[0-5]|long)$','tokens','once');
    if ~isempty(matches)
        caseIndex=2; subdivision=str2double(matches{1});
    elseif strcmp(name,'long-branch')
        caseIndex=2; subdivision=3;
    elseif ~isempty(caseIndex)
        subdivision=3;
    else
        continue
    end
    input=jsondecode(fileread(fullfile(actualDir,sources(k).name)));
    t=.8; h=100-t; b=60-t; d=12-t/2;
    corner=[b,-h/2+d;b,-h/2;0,-h/2;0,h/2;b,h/2;b,h/2-d];
    xy=corner(1,:);
    for j=1:5
        xy=[xy;corner(j,:)+(1:subdivision)'/subdivision.*diff(corner(j:j+1,:))]; %#ok<AGROW>
    end
    n=size(xy,1);
    node=[(1:n)' xy ones(n,5)];
    elem=[(1:n-1)' (1:n-1)' (2:n)' t*ones(n-1,1) 100*ones(n-1,1)];
    el=elemprop(node,elem,n,n-1); area=t*el(:,2); A=sum(area);
    center=area'*(xy(1:end-1,:)+xy(2:end,:))/(2*A);
    B=[ones(n,1) xy(:,2)-center(2) center(1)-xy(:,1)];
    s=(1-1/sqrt(3))/2; q1=(1-s)*B(1:end-1,:)+s*B(2:end,:); q2=s*B(1:end-1,:)+(1-s)*B(2:end,:);
    unit=B/((q1'*(area.*q1)+q2'*(area.*q2))/2);
    n0=spec{caseIndex,2};
    Nref=spec{caseIndex,3}; Mref=spec{caseIndex,4};
    if caseIndex==1, Nref=A; end
    if ismember(caseIndex,2:4), Mref=1/max(abs(unit(:,2))); end
    sigma=unit*[Nref;Mref;0]; sf=repmat(n0/A,n,1);
    aValues=[input.points.a];
    assert(norm([[input.Nodes.XMm]' [input.Nodes.ZMm]']-xy,inf)<1e-12,name);
    assert(norm([input.ReferenceStress.NodalStresses.LongitudinalStressMpa]'-sigma,inf)<1e-12*max(1,norm(sigma,inf)),name);
    if ismember(caseIndex,3:4)
        assert(input.FixedAxialForceN==n0 && norm([input.FixedStress.NodalStresses.LongitudinalStressMpa]'-sf,inf)<1e-12,name);
    else
        assert(isempty(input.FixedAxialForceN),name);
    end
    rows=struct('a',{},'lambda',{},'n',{},'mx',{},'sigma',{},'mode',{},'residual',{},'observedResidual',{},'gap',{});
    witnesses=struct('a',{},'K',{},'F',{},'G',{});
    keep=unique([1, round(numel(aValues)/2),numel(aValues)]);
    for j=1:numel(aValues)
        a=aValues(j); K=zeros(4*n); F=K; G=K;
        for i=1:n-1
            w=el(i,2);
            kl=klocal(prop(2),prop(3),prop(4),prop(5),prop(6),t,a,w,BC,1);
            [ke,ge]=trans(el(i,3),kl,kglocal(a,w,t*sigma(i),t*sigma(i+1),BC,1),1);
            [~,fe]=trans(el(i,3),kl,kglocal(a,w,t*sf(i),t*sf(i+1),BC,1),1);
            [K,G]=assemble(K,G,ke,ge,i,i+1,n,1);
            [~,F]=assemble(zeros(4*n),F,ke,fe,i,i+1,n,1);
        end
        E=K-F;
        if n0~=0
            [~,p]=chol((E+E')/2);
            assert(p==0,'Fixed initial state is not positive definite for %s at %.12g',name,a);
        end
        [vectors,roots]=eig(E,G,'qz','vector');
        pos=find(isfinite(roots) & imag(roots)==0 & real(roots)>1e-12);
        [positive,order]=sort(real(roots(pos)));
        assert(numel(positive)>=2,name);
        lambda=positive(1); v=real(vectors(:,pos(order(1))));
        residual=@(x,r) norm(E*x-r*G*x)/((norm(E,'fro')+abs(r)*norm(G,'fro'))*norm(x));
        observed=input.points(j);
        rows(j)=struct('a',a,'lambda',lambda,'n',n0+lambda*Nref,'mx',lambda*Mref, ...
            'sigma',max(sf+lambda*sigma),'mode',v,'residual',residual(v,lambda), ...
            'observedResidual',residual(observed.mode,observed.lambda),'gap',positive(2)/lambda-1);
        if ismember(j,keep)
            witnesses(end+1)=struct('a',a,'K',K,'F',F,'G',G); %#ok<AGROW>
        end
    end
    result=struct('pin',pin,'matlabVersion',version,'subdivision',subdivision,'n0',n0, ...
        'referenceN',Nref,'referenceMX',Mref,'sigmaFixed',sf,'sigmaVariable',sigma,'points',rows);
    save(fullfile(out,[name '.mat']),'pin','xy','node','elem','prop','BC','result','witnesses');
    f=fopen(fullfile(out,[name '.json']),'w');
    fprintf(f,'%s',jsonencode(result)); fclose(f);
end
end

