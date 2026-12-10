function reliability_diagnostics(folder,history)
% Full unmodified QZ on each historical refusal and the corresponding candidate.
tableOld=readtable(fullfile(history,'final','points.csv'),'TextType','string');
sel=tableOld.name=="axial" & tableOld.status=="Uncertified" | ismember(tableOld.name,["fixed1","fixed-1"]);
for side=["historical","candidate"]
    source=fullfile(history,'actual');
    if side=="candidate", source=fullfile(folder,'actual'); end
    out=fullfile(folder,side+"-qz"); if ~isfolder(out),mkdir(out);end
    rows={};
    for id=tableOld.id(sel)'
        file=fullfile(source,id+".json"); if ~isfile(file),continue;end
        data=jsondecode(fileread(file)); if ~isfield(data,'K'),continue;end
        n=data.order; K=reshape(data.K,n,n);G=reshape(data.G,n,n);
        if isempty(data.F),pairs={K,G,'variable'};else
            F=reshape(data.F,n,n);pairs={K,F,'preload';K-F,G,'shiftedDiagnostic'};
        end
        for j=1:size(pairs,1)
            A=pairs{j,1};B=pairs{j,2};stage=pairs{j,3};
            [right,lambda,left]=eig(A,B,'qz','vector');
            [~,cholFlag]=chol((A+A')/2);
            rows(end+1,:)={id,stage,n,cond(A),cond(B),cholFlag,sum(imag(lambda)~=0),max(abs(imag(lambda)))}; %#ok<AGROW>
            save(fullfile(out,id+"-"+stage+".mat"),'A','B','right','lambda','left','-v7');
        end
    end
    writetable(cell2table(rows,'VariableNames',{'id','pencil','order','condA','condB','cholFlag','complexCount','maxAbsImag'}),fullfile(out,'diagnostics.csv'));
end
end