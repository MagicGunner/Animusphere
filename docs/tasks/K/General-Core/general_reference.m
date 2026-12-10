function general_reference(upstream,folder,manifest)
% Rebuild the reference from nominal geometry and signed centroidal resultants.

addpath(genpath(upstream));
addpath(fullfile(upstream,'examples','fcFSM_examples','C_120X80X15X1'),'-begin');
[prop,~,~,~,BC]=modelData(upstream);
assert(strcmp(BC,'S-S') && abs(prop(2)-210000)<1e-8);
cases=readtable(manifest,'TextType','string');
cases=cases(cases.expected~="Order",:);
for k=1:height(cases)
 s=cases(k,:); t=s.thickness; a=s.halfWave;
 [path,closed]=midline(s);
 n=size(path,1); ne=n-~closed;
 external=(1:n)';
 if any(s.shape==["Z","Hat"])
    joints=(1:s.flat:n)';
    external=[joints;setdiff(external,joints)];
 end
 xy=path(external,:); [~,i]=ismember((1:ne)',external);
 [~,j]=ismember(mod((1:ne)',n)+1,external);
 node=[(1:n)' xy ones(n,5)]; elem=[(1:ne)' i j t*ones(ne,1) 100*ones(ne,1)];
 el=elemprop(node,elem,n,ne); da=t*el(:,2); A=sum(da);
 center=da'*(xy(i,:)+xy(j,:))/(2*A);
 B=[ones(n,1),xy(:,2)-center(2),center(1)-xy(:,1)];
 u=(1-1/sqrt(3))/2; b1=(1-u)*B(i,:)+u*B(j,:); b2=u*B(i,:)+(1-u)*B(j,:);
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
 for z=1:ne
    w=el(z,2); kl=klocal(prop(2),prop(3),prop(4),prop(5),prop(6),t,a,w,BC,1);
    [ke,ge]=trans(el(z,3),kl,kglocal(a,w,t*sigma(i(z)),t*sigma(j(z)),BC,1),1);
    [~,fe]=trans(el(z,3),kl,kglocal(a,w,t*loads(1)/A,t*loads(1)/A,BC,1),1);
    [K,G]=assemble(K,G,ke,ge,i(z),j(z),n,1);
    [~,F]=assemble(zeros(4*n),F,ke,fe,i(z),j(z),n,1);
 end
 E=K-F; [R,flag]=chol((E+E')/2); lambda=[]; V=[];
 if flag==0
    S=R'\((G+G')/2)/R; [U,mu]=eig((S+S')/2,'vector');
    [mu,idx]=sort(mu,'descend'); V=R\U(:,idx(mu>0)); lambda=1./mu(mu>0);
 end
 save(fullfile(folder,'reference',s.id+".mat"),'K','F','G','xy','lambda','V','sigma','loads','A','H','a','t','node','elem','external','prop','BC','-v7');
end
end


function [xy,closed]=midline(s)
h=s.height; w=s.width; t=s.thickness; lip=s.lip; r=s.radius;
closed=any(s.shape==["Rect","Square","ST170","CustomST"]);
u=(0:s.flat-1)'/s.flat; xy=[];
if closed && r>0
  for side=0:3
    dims=[w,h]; b=dims(1+mod(side,2)); d=dims(2-mod(side,2));
    cx=b/2-r; cz=d/2-r; angle=(-pi/2)+(0:s.corner-1)'*pi/(2*s.corner);
    flat=[cx*(2*u-1), zeros(size(u))-(d-t)/2];
    arc=[cx+(r-t/2)*cos(angle),-cz+(r-t/2)*sin(angle)];
    xy=[xy;[flat;arc]*[0 1;-1 0]^side]; %#ok<AGROW>
  end
  return
end
switch s.shape
case {"C","CustomC"}
  z=(h-t)/2; x=w-t; l=lip-t/2;
  corners=[x,-z+l;x,-z;0,-z;0,z;x,z;x,z-l];
case "Z"
  corners=[w,-h/2+lip;w,-h/2;0,-h/2;0,h/2;-w,h/2;-w,h/2-lip];
case "Hat"
  corners=[-w/2-lip,0;-w/2,0;-w/3,h;w/3,h;w/2,0;w/2+lip,0];
case "Rect"
  corners=[-1,-1;1,-1;1,1;-1,1;-1,-1].*[(w-t)/2,(h-t)/2];
otherwise, error('Unexpected section');
end
for k=1:size(corners,1)-1
  xy=[xy;(1-u).*corners(k,:)+u.*corners(k+1,:)]; %#ok<AGROW>
end
if ~closed, xy=[xy;corners(end,:)]; end
end
