function reference(upstream,out,densities,corners,fixedThickness)
if nargin<3, densities=1:3; end
if nargin<4, corners=2*densities; end
if nargin<5, fixedThickness=false; end
assert(numel(corners)==numel(densities));
% Independent rounded midsurface, signed fields and CUFSM matrix assembly.
addpath(genpath(upstream));
addpath(fullfile(upstream,'examples','fcFSM_examples','C_120X80X15X1'),'-begin');
[prop,~,~,~,BC]=modelData(upstream);
assert(strcmp(BC,'S-S') && abs(prop(2)-210000)<1e-8);
if ~isfolder(out), mkdir(out); end
for meshIndex=1:numel(densities)
 d=densities(meshIndex); cdiv=corners(meshIndex);
 for t=[2,4,6]
    r=40-t/2; h=85-t/2;
    theta=(-pi/2)+(0:cdiv-1)'*pi/(2*cdiv);
    side=[-45+(0:d-1)'*90/d,-h*ones(d,1);45+r*cos(theta),-45+r*sin(theta)];
    xy=[side;side*rot(1);side*rot(2);side*rot(3)];
    n=size(xy,1); j=[2:n 1]'; id=(1:n)';
    node=[id xy ones(n,5)]; elem=[id id j t*ones(n,1) 100*ones(n,1)];
    el=elemprop(node,elem,n,n); da=t*el(:,2); A=sum(da);
    B=[ones(n,1),xy(:,2),-xy(:,1)];
    u=(1-1/sqrt(3))/2; b1=(1-u)*B+u*B(j,:); b2=u*B+(1-u)*B(j,:);
    H=(b1'*(da.*b1)+b2'*(da.*b2))/2;
    moment=H(2,2)/h;
    % name, fixed N, proportional N, proportional Mx.
    cases={'axial',0,A,0;'mx',0,0,moment};
    if d==1 && t==4
        cases=[cases;{'reverse',0,0,-moment;'fixed1',10*A,0,moment;'fixed-1',-10*A,0,moment;
            'prop1',0,10*A,20*moment;'prop-1',0,-10*A,20*moment;'scaled',0,30*A,60*moment;
            'fixedZero',0,0,moment;'allTension',0,-10*A,moment}];
    end
    if fixedThickness
        if t==4 || d~=1,continue;end
        cases={'fixed1',10*A,0,moment;'fixed-1',-10*A,0,moment};
    end
    for i=0:16
        a=40*250^(i/16); K=zeros(4*n); axial=K; bending=K;
        for k=1:n
            w=el(k,2); z=xy(:,2)/h;
            kl=klocal(prop(2),prop(3),prop(4),prop(5),prop(6),t,a,w,BC,1);
            [ke,ge]=trans(el(k,3),kl,kglocal(a,w,t,t,BC,1),1);
            [~,be]=trans(el(k,3),kl,kglocal(a,w,t*z(k),t*z(j(k)),BC,1),1);
            [K,axial]=assemble(K,axial,ke,ge,k,j(k),n,1);
            [~,bending]=assemble(zeros(4*n),bending,ke,be,k,j(k),n,1);
        end
        pointCases=cases;
        if ~fixedThickness && t==2 && d==1 && i==0
            R=chol((K+K')/2); S=R'\((axial+axial')/2)/R;
            critical=A/max(eig((S+S')/2));
            writematrix(critical,fullfile(out,'critical-N.txt'));
            pointCases=[cases;{'near',critical,0,moment;'above',1.2*critical,0,moment;'below',0.8*critical,0,moment}];
        end
        for c=1:size(pointCases,1)
            name=pointCases{c,1}; loads=[pointCases{c,2:4}]; F=loads(1)/A*axial;
            G=loads(2)/A*axial+loads(3)/moment*bending; E=K-F;
            % The reciprocal symmetric pencil supplies a full basis at repeated roots.
            [R,flag]=chol((E+E')/2);
            V=[]; lambda=[];
            if flag==0 && ~any(strcmp(name,{'near','above'}))
            T=R'\((G+G')/2)/R; [U,mu]=eig((T+T')/2,'vector');
            [mu,index]=sort(mu,'descend'); keep=mu>0;
            lambda=1./mu(keep); V=R\U(:,index(keep));
            end
            sigma=loads(2)/A+loads(3)/moment*xy(:,2)/h;
            save(fullfile(out,sprintf('%s-t%d-s%d-i%d.mat',name,t,d,i)),'K','F','G','xy','lambda','V','sigma','loads','A','H','a','node','elem','prop','BC','-v7');
        end
    end
 end
end
end
function m=rot(i)
m=[0 1;-1 0]^i;
end
