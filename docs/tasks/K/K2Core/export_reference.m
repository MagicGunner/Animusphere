function export_reference(upstream,out)
% Upstream is an isolated git archive of the pinned CUFSM revision.
addpath(genpath(upstream));
addpath(fullfile(upstream,'examples','fcFSM_examples','C_120X80X15X1'),'-begin');
[prop,original,originalElem,~,BC,~,springs,constraints,neigs]=modelData(upstream);
assert(isequal(size(original),[17 8]) && all(original(:,8)==1));
lengths=[60 100 300 600 1200 3000 6000];
m_all=repmat({1},size(lengths));
GBTcon=struct('glob',0,'dist',0,'local',0,'other',0,'ospace',1,'couple',1,'orth',2,'norm',1);
set(groot,'defaultFigureVisible','off');
rng(1);
for name=["upstream","editor100","editor125"]
    if name=="upstream"
        node=original; elem=originalElem;
    else
        t=1+0.25*(name=="editor125");
        h=121-t; b=81-t; d=15.5-t/2;
        vertices=[b,-h/2+d;b,-h/2;0,-h/2;0,h/2;b,h/2;b,h/2-d];
        coords=vertices(1,:);
        for side=1:5
            coords=[coords;vertices(side,:)+(1:3)'/3.*diff(vertices(side:side+1,:))]; %#ok<AGROW>
        end
        node=[(1:16)' coords ones(16,5)];
        elem=[(1:15)' (1:15)' (2:16)' t*ones(15,1) 100*ones(15,1)];
    end
    [curve,shapes]=stripmain(prop,node,elem,lengths,springs,constraints,GBTcon,BC,m_all,neigs,false);
    n=size(node,1); strips=size(elem,1);
    elprop=elemprop(node,elem,n,strips);
    K=cell(size(lengths)); Kg=K;
    for j=1:numel(lengths)
        a=lengths(j); k=sparse(4*n,4*n); g=k;
        for i=1:strips
            b=elprop(i,2); t=elem(i,4); ends=elem(i,2:3);
            kl=klocal(prop(2),prop(3),prop(4),prop(5),prop(6),t,a,b,BC,1);
            gl=kglocal(a,b,node(ends(1),8)*t,node(ends(2),8)*t,BC,1);
            [ke,ge]=trans(elprop(i,3),kl,gl,1);
            [k,g]=assemble(k,g,ke,ge,ends(1),ends(2),n,1);
        end
        K{j}=full(k); Kg{j}=full(g);
    end
    matlabVersion=version;
    upstreamCommit='ab449cef8d05bb489df591d2e5b4e74571a793f5';
    save(fullfile(out,name+".mat"),'matlabVersion','upstreamCommit','prop','node','elem','BC','springs','constraints','m_all','lengths','GBTcon','neigs','curve','shapes','K','Kg','-v7');
end
end
