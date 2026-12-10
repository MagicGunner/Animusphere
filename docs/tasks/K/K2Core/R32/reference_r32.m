function reference_r32(upstream,actualDir,out)
% Only half-wavelengths, mesh coordinates (checked) and case names come from the run.
% Assemble using pinned CUFSM. Save unrounded pencils and both sides of QZ.
if ~isfolder(out), mkdir(out); end
addpath(genpath(upstream));
addpath(fullfile(upstream,'examples','fcFSM_examples','C_120X80X15X1'),'-begin');
[prop,~,~,~,BC]=modelData(upstream);
t=.8; h=100-t; b=60-t; d=12-t/2;
corner=[b,-h/2+d;b,-h/2;0,-h/2;0,h/2;b,h/2;b,h/2-d];
xy=corner(1,:);
for j=1:5
    xy=[xy;corner(j,:)+(1:3)'/3.*diff(corner(j:j+1,:))]; %#ok<AGROW>
end
n=size(xy,1); node=[(1:n)' xy ones(n,5)];
elem=[(1:n-1)' (1:n-1)' (2:n)' t*ones(n-1,1) 100*ones(n-1,1)];
el=elemprop(node,elem,n,n-1); area=t*el(:,2); A=sum(area);
[A0,xc,zc,Ix,Iz,Ixz,~,~,~,J,xs,zs,Cw,~,~,wn]=cutwp_prop2(xy,elem(:,2:4));
assert(abs(A-A0)<1e-10);
save(fullfile(out,'section.mat'),'xy','A','xc','zc','Ix','Iz','Ixz','J','xs','zs','Cw','wn','prop','BC');
B=[ones(n,1) xy(:,2)-zc xc-xy(:,1)];
s=(1-1/sqrt(3))/2; q1=(1-s)*B(1:end-1,:)+s*B(2:end,:); q2=s*B(1:end-1,:)+(1-s)*B(2:end,:);
unit=B/((q1'*(area.*q1)+q2'*(area.*q2))/2);
for file=dir(fullfile(actualDir,'*.json'))'
    input=jsondecode(fileread(fullfile(actualDir,file.name)));
    n0=0; Nref=0; Mref=1/max(abs(unit(:,2)));
    switch input.load
        case 'axial', Nref=A; Mref=0;
        case 'bending'
        case 'fixed-compression', n0=500;
        case 'fixed-tension', n0=-500;
        case 'prop-compression', Nref=500; Mref=100000;
        case 'prop-tension', Nref=-500; Mref=100000;
        otherwise, error('Unknown case');
    end
    sigma=unit*[Nref;Mref;0]; sf=repmat(n0/A,n,1);
    assert(norm([[input.Nodes.XMm]' [input.Nodes.ZMm]']-xy,inf)<1e-12);
    if ~isempty(input.ReferenceStress)
        assert(norm([input.ReferenceStress.NodalStresses.LongitudinalStressMpa]'-sigma,inf)<1e-10);
    end
    if n0~=0 && ~isempty(input.FixedStress)
        assert(input.FixedAxialForceN==n0 && norm([input.FixedStress.NodalStresses.LongitudinalStressMpa]'-sf,inf)<1e-12);
    end
    lengths=unique([input.lengths(:);[input.points.a]']);
    for j=1:numel(lengths)
        a=lengths(j);
        name=fullfile(out,sprintf('%s-%s.mat',input.load,num2hex(a)));
        if isfile(name), continue; end
        K=zeros(4*n); F=K; G=K;
        for i=1:n-1
            w=el(i,2);
            kl=klocal(prop(2),prop(3),prop(4),prop(5),prop(6),t,a,w,BC,1);
            [ke,ge]=trans(el(i,3),kl,kglocal(a,w,t*sigma(i),t*sigma(i+1),BC,1),1);
            [~,fe]=trans(el(i,3),kl,kglocal(a,w,t*sf(i),t*sf(i+1),BC,1),1);
            [K,G]=assemble(K,G,ke,ge,i,i+1,n,1);
            [~,F]=assemble(zeros(4*n),F,ke,fe,i,i+1,n,1);
        end
        E=K-F;
        [right,lambda,left]=eig(E,G,'qz','vector');
        [R,cholFlag]=chol((E+E')/2);
        reciprocal=[];
        if cholFlag==0
            H=R'\((G+G')/2)/R;
            reciprocal=eig((H+H')/2);
        end
        save(name,'a','K','F','G','right','left','lambda','cholFlag','reciprocal','sigma','sf','Nref','Mref','n0');
    end
end
end
