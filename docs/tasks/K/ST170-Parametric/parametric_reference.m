function parametric_reference(upstream,folder,manifest,batch,compact)
% Rebuild the reference from nominal geometry and signed centroidal resultants.
if nargin<5, compact=false; end
addpath(genpath(upstream));
addpath(fullfile(upstream,'examples','fcFSM_examples','C_120X80X15X1'),'-begin');
[prop,~,~,~,BC]=modelData(upstream);
assert(strcmp(BC,'S-S') && abs(prop(2)-210000)<1e-8);
cases=readtable(manifest,'TextType','string');
cases=cases(cases.batch==batch,:);
for k=1:height(cases)
 s=cases(k,:); t=s.thickness; a=s.halfWave; counts=s{1,6:13};
 xy=[];
 for side=0:3
    p=counts(2*side+1); q=counts(2*side+2);
    theta=(-pi/2)+(0:q-1)'*pi/(2*q);
    flat=[-45+(0:p-1)'*90/p, repmat(t/2-85,p,1)];
    corner=[45+(40-t/2)*cos(theta),-45+(40-t/2)*sin(theta)];
    xy=[xy;[flat;corner]*[0 1;-1 0]^side]; %#ok<AGROW>
 end
 n=size(xy,1); id=(1:n)'; j=[2:n 1]';
 node=[id xy ones(n,5)]; elem=[id id j t*ones(n,1) 100*ones(n,1)];
 el=elemprop(node,elem,n,n); da=t*el(:,2); A=sum(da);
 center=da'*(xy+xy(j,:))/(2*A);
 B=[ones(n,1),xy(:,2)-center(2),center(1)-xy(:,1)];
 u=(1-1/sqrt(3))/2; b1=(1-u)*B+u*B(j,:); b2=u*B+(1-u)*B(j,:);
 H=(b1'*(da.*b1)+b2'*(da.*b2))/2;
 moment=1/max(abs(B*(H\[0;1;0]))); signN=1-2*endsWith(s.load,"Minus");
 switch s.load
 case "axial", loads=[0,A,0];
 case "mx", loads=[0,0,moment];
 case {"fixedPlus","fixedMinus"}, loads=[signN*10*A,0,moment];
 case {"propPlus","propMinus"}, loads=[0,signN*10*A,20*moment];
 otherwise, error('Unknown load');
 end
 sigma=B*(H\[loads(2:3)';0]); K=zeros(4*n); G=K; F=K;
 for z=1:n
    w=el(z,2); kl=klocal(prop(2),prop(3),prop(4),prop(5),prop(6),t,a,w,BC,1);
    [ke,ge]=trans(el(z,3),kl,kglocal(a,w,t*sigma(z),t*sigma(j(z)),BC,1),1);
    [~,fe]=trans(el(z,3),kl,kglocal(a,w,t*loads(1)/A,t*loads(1)/A,BC,1),1);
    [K,G]=assemble(K,G,ke,ge,z,j(z),n,1);
    [~,F]=assemble(zeros(4*n),F,ke,fe,z,j(z),n,1);
 end
 E=K-F; [R,flag]=chol((E+E')/2); lambda=[]; V=[];
 if flag==0
    S=R'\((G+G')/2)/R; [U,mu]=eig((S+S')/2,'vector');
    [mu,idx]=sort(mu,'descend'); V=R\U(:,idx(mu>0)); lambda=1./mu(mu>0);
 end
 if compact
    group=abs(lambda-lambda(1))<=1e-6*lambda(1);
    basis=st170_common_field(xy,V(:,group),counts(1),counts(2));
    root=lambda(1);
    save(fullfile(folder,'reference',s.id+".mat"),'root','basis','counts','a','t');
    continue
 end
 save(fullfile(folder,'reference',s.id+".mat"),'K','F','G','xy','lambda','V','sigma','loads','A','H','a','t','node','elem','prop','BC','-v7');
end
end
