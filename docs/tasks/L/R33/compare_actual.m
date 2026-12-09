function compare_actual(upstream,actual,regenerated,out)
% Apply frozen mode_class directly to the same raw Windows worker vectors.
addpath(genpath(fullfile(upstream,'analysis')),'-begin');
runs=jsondecode(fileread(actual));
rows=struct([]); negatives=struct([]);
for r=1:numel(runs)
    run=runs(r); d=jsondecode(fileread(fullfile(regenerated,[run.name '.json'])));
    assert(d.length==run.a);
    B=d.basis; counts=d.ranks(:)'; n=size(B,1); ids=repelem(1:4,counts);
    neg=zeros(n,1); neg(1:2)=[3;4]; neg(counts(1)+1)=5;
    v=B*neg;
    signed=mode_class(B,v,counts(1),counts(2),counts(3),1,n,1);
    alt=mode_class2(B,v,counts(1),counts(2),counts(3),1,n);
    assert(norm(signed-[50 50 0 0],inf)<1e-7 && norm(signed-alt,inf)>1);
    negatives(r).station=d.id; negatives(r).modeClass=signed; negatives(r).modeClass2=alt;
    for j=1:numel(run.comparisons)
        obs=run.comparisons(j); members=obs.members(:)';
        raw=[run.comparisons(members).vector];
        if numel(members)==1
            share=mode_class(B,raw,counts(1),counts(2),counts(3),1,n,1);
        else
            [Q,~]=qr(raw,0); transform=B\Q;
            weights=arrayfun(@(i) norm(transform(ids==i,:),'fro'),1:4);
            share=100*weights/sum(weights);
        end
        ref=d.vectors(members,:)'; angle=subspace(raw,ref);
        residual=norm(B*(B\raw)-raw,'fro')/norm(raw,'fro');
        lambda=obs.lambda; v=obs.vector;
        backward=norm(d.elastic*v-lambda*d.geometric*v)/...
            ((norm(d.elastic,'fro')+lambda*norm(d.geometric,'fro'))*norm(v));
        diff=max(abs(share(:)-obs.percent(:)));
        assert(diff<=1 && angle<=1e-6 && residual<=1e-10 && backward<=1e-8);
        row=struct('station',d.id,'originalMode',obs.ModeIndex,'cluster',obs.ClusterId,...
            'members',{num2cell(members)},'sameVectorPercent',share,'maxDifferencePP',diff,...
            'principalAngleRad',angle,'reconstructionResidual',residual,'originalResidual',backward);
        rows=[rows row]; %#ok<AGROW>
    end
end
assert(numel(runs)==6 && numel(rows)==18);
report=struct('matlab',version,'comparisons',rows,'incompatibleMetricWitness',negatives);
fid=fopen(out,'w'); assert(fid>=0); fprintf(fid,'%s\n',jsonencode(report)); fclose(fid);
end
