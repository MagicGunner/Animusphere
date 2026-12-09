function mesh_reference(upstream,out)
% ST170 outer 170 mm, R40, one flat strip except the two top strips.
addpath(genpath(upstream));
addpath(fullfile(upstream,'examples','fcFSM_examples','C_120X80X15X1'),'-begin');
[prop,~,~,~,BC]=modelData(upstream);
assert(strcmp(BC,'S-S') && prop(2)==210000);
mkdir(out);
for t=[2 4 6]
    r=40-t/2; h=85-t/2;
    side=[-45 -h;45 -h;45+r/sqrt(2) -45-r/sqrt(2)];
    rot=[0 1;-1 0];
    xy=[side;side*rot;45 h;0 h;-45 h;-45-r/sqrt(2) 45+r/sqrt(2);side*rot^3];
    n=size(xy,1); id=(1:n)'; j=[2:n 1]';
    sigma=xy(:,2)/h;
    node=[id xy ones(n,4) sigma]; elem=[id id j t*ones(n,1) 100*ones(n,1)];
    el=elemprop(node,elem,n,n); da=t*el(:,2); A=sum(da);
    B=[ones(n,1),xy(:,2),-xy(:,1)];
    u=(1-1/sqrt(3))/2; b1=(1-u)*B+u*B(j,:); b2=u*B+(1-u)*B(j,:);
    H=(b1'*(da.*b1)+b2'*(da.*b2))/2; loads=[0 0 H(2,2)/h];
    for i=0:16
        a=40*250^(i/16); K=zeros(4*n); G=K; F=K;
        for k=1:n
            w=el(k,2);
            kl=klocal(prop(2),prop(3),prop(4),prop(5),prop(6),t,a,w,BC,1);
            gl=kglocal(a,w,t*sigma(k),t*sigma(j(k)),BC,1);
            [ke,ge]=trans(el(k,3),kl,gl,1);
            [K,G]=assemble(K,G,ke,ge,k,j(k),n,1);
        end
        R=chol((K+K')/2); T=R'\((G+G')/2)/R;
        [U,mu]=eig((T+T')/2,'vector'); [mu,index]=sort(mu,'descend');
        keep=mu>0; lambda=1./mu(keep); V=R\U(:,index(keep));
        save(fullfile(out,sprintf('mx-t%d-s1-i%d.mat',t,i)),'K','F','G','xy','lambda','V','sigma','loads','A','H','a','node','elem','prop','BC','-v7');
    end
end
end
