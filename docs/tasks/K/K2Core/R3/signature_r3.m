function signature_r3(upstream, out)
% Independent original-DOF CUFSM assembly and generalized QZ.
addpath(genpath(upstream));
addpath(fullfile(upstream,'examples','fcFSM_examples','C_120X80X15X1'),'-begin');
[prop,~,~,~,BC]=modelData(upstream);
t=0.8; h=100-t; b=60-t; d=12-t/2;
v=[b,-h/2+d;b,-h/2;0,-h/2;0,h/2;b,h/2;b,h/2-d];
xy=v(1,:);
for i=1:5
    xy=[xy;v(i,:)+(1:3)'/3.*diff(v(i:i+1,:))]; %#ok<AGROW>
end
n=size(xy,1);
node=[(1:n)' xy ones(n,5)];
elem=[(1:n-1)' (1:n-1)' (2:n)' t*ones(n-1,1) 100*ones(n-1,1)];
el=elemprop(node,elem,n,n-1); da=t*el(:,2); A=sum(da);
center=da'*(xy(1:end-1,:)+xy(2:end,:))/(2*A);
B=[ones(n,1) xy(:,2)-center(2) center(1)-xy(:,1)];
u=(1-1/sqrt(3))/2;
q1=(1-u)*B(1:end-1,:)+u*B(2:end,:);
q2=u*B(1:end-1,:)+(1-u)*B(2:end,:);
H=(q1'*(da.*q1)+q2'*(da.*q2))/2;
unit=B/H;
coarse=logspace(log10(40),log10(6000),16);
coarse(1)=40; coarse(end)=6000;
for axisIndex=[2 3]
    moment=1/max(abs(unit(:,axisIndex)));
    sigma=unit(:,axisIndex)*moment;
    initial=solve(coarse,sigma,moment);
    vals=[initial.lambda];
    ix=find(vals(2:end-1)<vals(1:end-2) & vals(2:end-1)<vals(3:end))+1;
    if ~isempty(ix), break, end
end
assert(~isempty(ix),'No interior valley on coarse sweep');
[~,initialValleyIndex]=min(vals(ix)); initialValleyIndex=ix(initialValleyIndex);
refined=solve(logspace(log10(coarse(initialValleyIndex-1)),log10(coarse(initialValleyIndex+1)),11),sigma,moment);
[~,refinedValleyIndex]=min([refined.lambda]); assert(refinedValleyIndex>1 && refinedValleyIndex<numel(refined));
confirm=solve(logspace(log10(refined(refinedValleyIndex-1).a),log10(refined(refinedValleyIndex+1).a),11),sigma,moment);
[vfinal,finalValleyIndex]=min([confirm.lambda]); assert(finalValleyIndex>1 && finalValleyIndex<numel(confirm));
[~,secondIndex]=min(abs(coarse(ix)-580)); secondIndex=ix(secondIndex);
assert(secondIndex~=initialValleyIndex,'The second valley must be distinct');
second=solve(logspace(log10(coarse(secondIndex-1)),log10(coarse(secondIndex+1)),13),sigma,moment);
[~,secondMinimum]=min([second.lambda]); assert(secondMinimum>1 && secondMinimum<numel(second));
secondConfirm=solve(logspace(log10(second(secondMinimum-1).a),log10(second(secondMinimum+1).a),13),sigma,moment);
[~,secondFinal]=min([secondConfirm.lambda]); assert(secondFinal>1 && secondFinal<numel(secondConfirm));
record=struct('pin','ab449cef8d05bb489df591d2e5b4e74571a793f5','matlabVersion',version, ...
    'axisIndex',axisIndex,'referenceStress',sigma,'referenceMomentNmm',moment,'nodes',xy, ...
    'coarse',initial,'refined',refined,'confirm',confirm, ...
    'second',second,'secondConfirm',secondConfirm,'secondValleys',[initial(secondIndex) second(secondMinimum) secondConfirm(secondFinal)],'valleys',[initial(initialValleyIndex) refined(refinedValleyIndex) confirm(finalValleyIndex)]);
save(fullfile(out,'sig-matlab.mat'),'record','node','elem','prop','BC');
fid=fopen(fullfile(out,'signature-independent.json'),'w');
fprintf(fid,'%s',jsonencode(record)); fclose(fid);
disp([axisIndex length(coarse) initialValleyIndex coarse(initialValleyIndex) vals(initialValleyIndex) refined(refinedValleyIndex).a refined(refinedValleyIndex).lambda confirm(finalValleyIndex).a vfinal]);

    function pts=solve(lengths,stress,refMoment)
        pts=struct('a',{},'lambda',{},'sigmaCrMpa',{},'momentCrNmm',{},'mode',{},'residual',{});
        for j=1:numel(lengths)
            a=lengths(j); K=zeros(4*n); G=K;
            for s=1:n-1
                w=el(s,2);
                kl=klocal(prop(2),prop(3),prop(4),prop(5),prop(6),t,a,w,BC,1);
                kg=kglocal(a,w,t*stress(s),t*stress(s+1),BC,1);
                [ke,ge]=trans(el(s,3),kl,kg,1);
                [K,G]=assemble(K,G,ke,ge,s,s+1,n,1);
            end
            [V,L]=eig(K,G,'qz','vector');
            i=find(isfinite(L) & abs(imag(L))==0 & real(L)>1e-12);
            [lambda,k]=min(real(L(i)));
            mode=real(V(:,i(k)));
            res=norm(K*mode-lambda*G*mode)/(norm(K,'fro')*norm(mode)+lambda*norm(G,'fro')*norm(mode));
            pts(j)=struct('a',a,'lambda',lambda,'sigmaCrMpa',max(stress)*lambda, ...
                'momentCrNmm',refMoment*lambda,'mode',mode,'residual',res);
        end
    end
end
