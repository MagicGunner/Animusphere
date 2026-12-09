function mesh_audit(folder)
% Reuse the signed matrix, root, cluster membership and modal comparison.
addpath(fullfile(fileparts(mfilename('fullpath')),'..','ST170'));
report=fullfile(folder,'final');
audit(folder,report);
points=readtable(fullfile(report,'points.csv'),'TextType','string');
rows=cell(51,6);
assert(height(points)==51);
for t=[2 4 6]
    for i=0:16
        id=sprintf('mx-t%d-s1-i%d',t,i);
        row=points(points.id==id,:);
        assert(height(row)==1 && row.status=="Passed",'%s: %s',id,strjoin(row.reason));
        s=load(fullfile(folder,'reference',[id '.mat']));
        d=jsondecode(fileread(fullfile(folder,'actual',[id '.json'])));
        assert(d.order==52 && numel(d.Nodes)==13 && numel(d.Strips)==13);
        cert=d.env.Certification;
        V=[d.modes.RawEigenvector]; U=reshape(d.publishedLeft,d.order,[]);
        lambda=[d.modes.LoadFactorLambda];
        assert(isequal(size(U),size(V)) && isequal(lambda,cert.PublishedLambdas(:)'));
        denom=norm(s.K,'fro')+abs(lambda)*norm(s.G,'fro');
        lr=vecnorm(s.K'*U-(s.G'*U).*lambda)./(denom.*vecnorm(U));
        rr=vecnorm(s.K*V-(s.G*V).*lambda)./(denom.*vecnorm(V));
        assert(all(isfinite([lr rr])) && max([lr rr])<=1e-8);
        rows{(t/2-1)*17+i+1,1}=id;
        rows((t/2-1)*17+i+1,2:6)={d.ContentHash,numel(lambda),max(lr),max(rr),d.scanElapsedMs};
    end
end
writetable(cell2table(rows,'VariableNames',{'id','meshHash','count','left','right','scanElapsedMs'}),fullfile(report,'residuals.csv'));
end
