function export_r2(upstream,out)
% Upstream is an isolated git archive of the pinned CUFSM revision.
addpath(genpath(upstream));
addpath(fullfile(upstream,'examples','fcFSM_examples','C_120X80X15X1'),'-begin');
[prop,~,~,~,BC,~,springs,constraints,~]=modelData(upstream);
neigs=16; % Look past the ten requested modes to detect a cut boundary cluster.
GBTcon=struct('glob',0,'dist',0,'local',0,'other',0,'ospace',1,'couple',1,'orth',2,'norm',1);
set(groot,'defaultFigureVisible','off');
rng(1);
for fixture=["small","large"]
    if fixture=="small"
        H=100; B=60; D=12; t=0.8; lengths=[40 375 4800];
    else
        H=180; B=95; D=25; t=2; lengths=[75 950 6000];
    end
    m_all=repmat({1},size(lengths));
    for subdivisions=[3 4 6]
        name=fixture+"-n"+subdivisions;
        h=H-t; b=B-t; d=D-t/2;
        vertices=[b,-h/2+d;b,-h/2;0,-h/2;0,h/2;b,h/2;b,h/2-d];
        coords=vertices(1,:);
        for side=1:5
            coords=[coords; vertices(side,:)+(1:subdivisions)'/subdivisions.*diff(vertices(side:side+1,:))]; %#ok<AGROW>
        end
        k=size(coords,1); ne=k-1;
        node=[(1:k)' coords ones(k,5)];
        elem=[(1:ne)' (1:ne)' (2:k)' t*ones(ne,1) 100*ones(ne,1)];
        [curve,shapes]=stripmain(prop,node,elem,lengths,springs,constraints,GBTcon,BC,m_all,neigs,false);
        n=size(node,1); strips=size(elem,1);
        elprop=elemprop(node,elem,n,strips);
        K=cell(size(lengths)); Kg=K;
        for j=1:numel(lengths)
            a=lengths(j); k=sparse(4*n,4*n); g=k;
            for i=1:strips
                width=elprop(i,2); ends=elem(i,2:3);
                kl=klocal(prop(2),prop(3),prop(4),prop(5),prop(6),t,a,width,BC,1);
                gl=kglocal(a,width,node(ends(1),8)*t,node(ends(2),8)*t,BC,1);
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
end
