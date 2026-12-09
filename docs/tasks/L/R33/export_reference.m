function export_reference(upstream,out)
% Independent reference, using only the frozen source tree and the model below.
addpath(genpath(fullfile(upstream,'analysis')),'-begin');
addpath(fullfile(upstream,'analysis','cFSM'),'-begin');
assert(strcmp(which('cutwp_prop2'),fullfile(upstream,'analysis','cutwp_prop2.m')));
set(groot,'defaultFigureVisible','off'); rng(33);
if ~isfolder(out), mkdir(out); end
for specimen=1:6
    subdivisions=3;
    if specimen==4, subdivisions=4; end
    t=0.8; h=100-t; b=60-t; lip=12-t/2;
    corners=[b,-h/2+lip;b,-h/2;0,-h/2;0,h/2;b,h/2;b,h/2-lip];
    xy=corners(1,:);
    for edge=1:5
        xy=[xy;corners(edge,:)+(1:subdivisions)'/subdivisions.*diff(corners(edge:edge+1,:))]; %#ok<AGROW>
    end
    n=size(xy,1); nd=4*n; prop=[100 210000 210000 0.3 0.3 210000/2.6];
    node=[(1:n)' xy ones(n,5)];
    elem=[(1:n-1)' (1:n-1)' (2:n)' t*ones(n-1,1) 100*ones(n-1,1)];
    names={'axial-short','axial-long','bending','mesh-variant','axial-cluster','axial-intermediate'};
    lengths=[100 3000 54 100 NaN 800]; a=lengths(specimen);
    if specimen==3, node(:,8)=xy(:,2)/(h/2); end
    if specimen==5, a=crossing(node,elem,prop); end
    [K,G]=pencil(node,elem,prop,a);
    [V,roots]=positive(K,G);
    [raw,ng,ndist,nl]=base_column(node,elem,prop,a,'S-S',1);
    B=base_update(1,1,raw,a,1,node,elem,prop,ng,ndist,nl,'S-S',1,1);
    ranks=[ng ndist nl nd-ng-ndist-nl];
    ids=repelem(1:4,ranks); members=1;
    if specimen==5
        gaps=diff(roots(1:4))./roots(2:4); [small,i]=min(gaps(1:2));
        assert(small<1e-6 && all(gaps(setdiff(1:3,i))>1e-6));
        members=i:i+1;
    end
    original=V(:,members); [Q,~]=qr(original,0);
    % Trace of each coefficient block acting on the displacement projector.
    % This is an independent expression for the multi-column extension.
    dual=B\eye(nd); projector=Q*Q'; block=zeros(1,4);
    for group=1:4
        rows=dual(ids==group,:);
        block(group)=sqrt(max(0,trace(rows*projector*rows')));
    end
    clusterPercent=100*block/sum(block);
    percentages=zeros(4,4);
    for j=1:4
        percentages(j,:)=mode_class(B,V(:,j),ng,ndist,nl,1,nd,1);
    end
    coefficients=zeros(nd,4);
    starts=[1 1+cumsum(ranks(1:3))];
    coefficients(starts(1:3),1:3)=eye(3);
    coefficients(starts,4)=[1;2;3;4];
    witnesses=B*coefficients;
    for j=1:4
        known(j,:)=mode_class(B,witnesses(:,j),ng,ndist,nl,1,nd,1); %#ok<AGROW>
    end
    reduced=[];
    if ismember(specimen,[1 4])
        fields={'glob','dist','local','other'};
        for group=1:3
            opt=struct('ospace',1,'norm',1,'couple',1,'orth',1);
            for k=1:4, opt.(fields{k})=double(k==group)*ones(1,ranks(k)); end
            [curve,shape]=stripmain(prop,node,elem,a,0,0,opt,'S-S',{1},ranks(group),false);
            T=B(:,ids==group); [q,lam]=positive(T'*K*T,T'*G*T);
            ref=curve{1}(1,2); v=T*q(:,1); force=K*v-lam(1)*G*v;
            denominator=(norm(K,'fro')+abs(lam(1))*norm(G,'fro'))*norm(v);
            kRed=T'*K*T; gRed=T'*G*T;
            res=norm(T'*force)/((norm(kRed,'fro')+abs(lam(1))*norm(gRed,'fro'))*norm(q(:,1)));
            rr=struct('group',group,'stripRoot',ref,'root',lam(1),'relativeError',abs(lam(1)/ref-1),...
                'constrainedResidual',res,'rawImbalance',norm(force)/denominator,...
                'angle',subspace(shape{1}(:,1),v),'vector',v','stripVector',shape{1}(:,1)');
            assert(rr.relativeError<=1e-3 && res<=1e-8 && rr.angle<=1e-6);
            reduced=[reduced rr]; %#ok<AGROW>
        end
    end
    d=struct('id',names{specimen},'length',a,'subdivisions',subdivisions,'xy',xy,'stress',node(:,8)',...
        'ranks',ranks,'basis',B,'elastic',K,'geometric',G,'roots',roots(1:5)',...
        'vectors',V(:,1:4)','percent',percentages,'members',members,'clusterPercent',clusterPercent,...
        'witnessVectors',witnesses','witnessPercent',known,'constrained',{reduced});
    % Preserve the same array shape for a singleton membership.
    d.members=num2cell(members);
    path=fullfile(out,[d.id '.json']); f=fopen(path,'w'); assert(f>=0);
    fprintf(f,'%s\n',jsonencode(d)); fclose(f);
    fprintf('%s a=%.17g ranks=%s roots=%s\n',d.id,a,mat2str(ranks),mat2str(roots(1:3)',12));
end
end

function [K,G]=pencil(node,elem,prop,a)
n=size(node,1); el=elemprop(node,elem,n,n-1); K=zeros(4*n); G=K;
for e=1:n-1
    t=elem(e,4); w=el(e,2);
    kl=klocal(prop(2),prop(3),prop(4),prop(5),prop(6),t,a,w,'S-S',1);
    gl=kglocal(a,w,t*node(e,8),t*node(e+1,8),'S-S',1);
    [ke,ge]=trans(el(e,3),kl,gl,1);
    [K,G]=assemble(K,G,ke,ge,e,e+1,n,1);
end
end

function [V,lambda]=positive(K,G)
% Diagonal equilibration and reciprocal symmetric-definite solve, including signed G.
s=1./sqrt(diag(K)); k=s.*K.*s'; g=s.*G.*s';
[Z,mu]=eig((g+g')/2,(k+k')/2,'chol','vector');
idx=find(mu>0); [lambda,order]=sort(1./mu(idx));
V=s.*Z(:,idx(order)); V=V./vecnorm(V);
end

function a=crossing(node,elem,prop)
grid=logspace(log10(40),log10(3000),140); values=zeros(numel(grid),2);
for j=1:numel(grid), values(j,:)=gaps(node,elem,prop,grid(j)); end
for pair=1:2
    for j=2:numel(grid)-1
        if values(j,pair)<min(values([j-1 j+1],pair))
            fun=@(x) onegap(node,elem,prop,x,pair);
            center=fminbnd(fun,grid(j-1),grid(j+1),optimset('TolX',1e-11));
            if fun(center)<1e-7
                a=fzero(@(x) fun(x)-4e-7,[grid(j-1) center]);
                return
            end
        end
    end
end
error('No resolved crossing in the prescribed interval');
end

function d=onegap(node,elem,prop,a,pair)
g=gaps(node,elem,prop,a); d=g(pair);
end

function d=gaps(node,elem,prop,a)
[K,G]=pencil(node,elem,prop,a); [~,r]=positive(K,G);
d=(diff(r(1:3))./r(2:3))';
end
