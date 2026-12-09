function prefix_residuals(folder)
% Verify both published bases in original coordinates on independent stage replays.
rows={};
for suite=["prefix-replay","stage-vectors"]
    for file=dir(fullfile(folder,suite,'*.json'))'
        [~,id]=fileparts(file.name);
        d=jsondecode(fileread(fullfile(folder,'actual',file.name)));
        raw=jsondecode(fileread(fullfile(file.folder,file.name)));
        n=d.order; K=reshape(d.K,n,n);G=reshape(d.G,n,n);
        if suite=="prefix-replay"
            stages={raw.LastEnvelope,raw.left,raw.right,K,G,'variable'};
        else
            F=reshape(d.F,n,n);
            stages={raw.preload,raw.preloadLeft,raw.preload.Certification.PublishedVectorsColMajor,K,F,'preload'};
            if ~isempty(raw.shifted)
                stages(end+1,:)={raw.shifted,raw.shiftedLeft,raw.shifted.Certification.PublishedVectorsColMajor,K-F,G,'shifted'};
            end
        end
        for j=1:size(stages,1)
            c=stages{j,1}.Certification;
            if c.PublishedCount==0, continue;end
            A=stages{j,4};B=stages{j,5};lambda=c.PublishedLambdas(:).';
            V=reshape(stages{j,3},n,[]);U=reshape(stages{j,2},n,[]);
            denom=norm(A,'fro')+abs(lambda)*norm(B,'fro');
            lr=vecnorm(A'*U-(B'*U).*lambda)./(denom.*vecnorm(U));
            rr=vecnorm(A*V-(B*V).*lambda)./(denom.*vecnorm(V));
            assert(all(isfinite([rr lr])) && max([rr lr])<=1e-8,'Original-coordinate residual failed');
            rows(end+1,:)={id,stages{j,6},n,numel(lambda),max(lr),max(rr)}; %#ok<AGROW>
        end
    end
end
writetable(cell2table(rows,'VariableNames',{'id','stage','order','count','left','right'}),fullfile(folder,'final','replayed-residuals.csv'));
end