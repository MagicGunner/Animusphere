function compare_adaptive_signature(upstream, actualFile, out)
% The tested app supplies only length coordinates. The reference model, loading,
% matrices and generalized QZ eigenvectors are assembled independently here.
addpath(genpath(upstream));
addpath(fullfile(upstream,'examples','fcFSM_examples','C_120X80X15X1'),'-begin');
[prop,~,~,~,BC]=modelData(upstream);
actual=jsondecode(fileread(actualFile));
t=.8; h=100-t; b=60-t; d=12-t/2;
corners=[b,-h/2+d;b,-h/2;0,-h/2;0,h/2;b,h/2;b,h/2-d];
xy=corners(1,:);
for plate=1:5
    xy=[xy;corners(plate,:)+(1:3)'/3.*diff(corners(plate:plate+1,:))]; %#ok<AGROW>
end
n=size(xy,1);
node=[(1:n)' xy ones(n,5)];
elem=[(1:n-1)' (1:n-1)' (2:n)' t*ones(n-1,1) 100*ones(n-1,1)];
el=elemprop(node,elem,n,n-1); da=t*el(:,2); A=sum(da);
center=da'*(xy(1:end-1,:)+xy(2:end,:))/(2*A);
B=[ones(n,1) xy(:,2)-center(2) center(1)-xy(:,1)];
s=(1-1/sqrt(3))/2;
q1=(1-s)*B(1:end-1,:)+s*B(2:end,:);
q2=s*B(1:end-1,:)+(1-s)*B(2:end,:);
unit=B/((q1'*(da.*q1)+q2'*(da.*q2))/2);
refMoment=1/max(abs(unit(:,2)));
sigma=unit(:,2)*refMoment;
exact=solve([actual.points.a]);
denseShort=solve(logspace(log10(54),log10(58),33));
denseMid=solve(logspace(log10(550),log10(590),33));
[~,shortIdx]=min([denseShort.lambda]); [~,midIdx]=min([denseMid.lambda]);
result=struct('pin','ab449cef8d05bb489df591d2e5b4e74571a793f5','matlabVersion',version, ...
    'referenceMomentNmm',refMoment,'xy',xy,'sigma',sigma,'points',exact, ...
    'denseShort',denseShort,'denseMid',denseMid,'denseValleys',[denseShort(shortIdx) denseMid(midIdx)]);
save(fullfile(out,'adaptive-independent.mat'),'result','elem','prop','BC');
fid=fopen(fullfile(out,'adaptive-independent.json'),'w');
fprintf(fid,'%s',jsonencode(result)); fclose(fid);

    function rows=solve(lengths)
        rows=struct('a',{},'lambda',{},'mx',{},'sigmaCr',{},'mode',{},'residual',{});
        for k=1:numel(lengths)
            a=lengths(k); K=zeros(4*n); G=K;
            for strip=1:n-1
                w=el(strip,2);
                kl=klocal(prop(2),prop(3),prop(4),prop(5),prop(6),t,a,w,BC,1);
                kg=kglocal(a,w,t*sigma(strip),t*sigma(strip+1),BC,1);
                [ke,ge]=trans(el(strip,3),kl,kg,1);
                [K,G]=assemble(K,G,ke,ge,strip,strip+1,n,1);
            end
            [vectors,roots]=eig(K,G,'qz','vector');
            positive=find(isfinite(roots) & imag(roots)==0 & real(roots)>1e-12);
            [lambda,index]=min(real(roots(positive)));
            phi=real(vectors(:,positive(index)));
            residual=norm(K*phi-lambda*G*phi)/(norm(K,'fro')*norm(phi)+lambda*norm(G,'fro')*norm(phi));
            rows(k)=struct('a',a,'lambda',lambda,'mx',lambda*refMoment,'sigmaCr',lambda*max(sigma),'mode',phi,'residual',residual);
        end
    end
end
