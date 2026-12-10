function parametric_convergence(upstream,folder,doc)
addpath(fullfile(doc,'..','ST170'));
mkdir(fullfile(folder,'reference'));
levels=[2 4;3 6;4 8;5 10;4 6;4 9;4 10;4 11;5 9;6 9];
waves=40*250.^((0:32)/32); waves(end)=10000;
ts=[2 3.14159 4 4.625 6];
rows={};
for t=ts
 for pair=levels'
  p=pair(1); q=pair(2);
  for name=["axial","mx"]
   for i=1:33
    id=sprintf('%s-t%.5f-p%d-q%d-i%d',name,t,p,q,i);
    rows(end+1,:)={id,'mesh',name,t,waves(i),p,q,p,q,p,q,p,q}; %#ok<AGROW>
   end
  end
 end
end
manifest=fullfile(folder,'samples.csv');
fields={'id','batch','load','thickness','halfWave','bottom','br','right','tr','top','tl','left','bl'};
writetable(cell2table(rows,'VariableNames',fields),manifest);
parametric_reference(upstream,folder,manifest,"mesh",true);
meshRows={}; scanRows={};
for t=ts
 for name=["axial","mx"]
  roots=zeros(size(levels,1),33); shapes=cell(size(roots));
  for lev=1:size(levels,1)
   p=levels(lev,1);q=levels(lev,2);
   for i=1:33
    id=sprintf('%s-t%.5f-p%d-q%d-i%d.mat',name,t,p,q,i);
    s=load(fullfile(folder,'reference',id));roots(lev,i)=s.root;shapes{lev,i}=s.basis;
   end
   prior=NaN;priorA=NaN;priorShape=[];
   for step=[8 4 2 1]
    ix=1:step:33; [root,j]=min(roots(lev,ix)); i=ix(j); a=waves(i);
    scanRows(end+1,:)={t,name,p,q,numel(ix),a,root,abs(prior/root-1),abs(priorA/a-1),i==1||i==33,score(priorShape,shapes{lev,i})}; %#ok<AGROW>
    prior=root;priorA=a;priorShape=shapes{lev,i};
   end
  end
  % Joint, fixed straight count and fixed corner count refinement tracks.
  for track={[1 2 3 4],[5 3 6 7 8],[6 9 10]}
   chain=track{1};
   for j=2:numel(chain)
    coarse=chain(j-1);fine=chain(j);
    [~,minimum]=min(roots(fine,:));
    for i=unique([1,17,33,minimum])
     b=shapes{fine,i}; prior=shapes{coarse,i};
     meshRows(end+1,:)={t,name,levels(coarse,1),levels(coarse,2),levels(fine,1),levels(fine,2),waves(i),roots(fine,i),abs(roots(coarse,i)/roots(fine,i)-1),size(prior,2),size(b,2),score(prior,b),i==minimum}; %#ok<AGROW>
    end
   end
  end
 end
end
writetable(cell2table(meshRows,'VariableNames',{'t','load','p0','q0','p','q','a','root','change','priorDim','dim','minCosSquared','atFineMinimum'}),fullfile(folder,'mesh.csv'));
writetable(cell2table(scanRows,'VariableNames',{'t','load','p','q','points','a','root','change','lengthChange','endpoint','minCosSquared'}),fullfile(folder,'scan.csv'));
end

function value=score(a,b)
value=NaN;
if ~isempty(a) && size(a,2)==size(b,2)
 value=min(svd(orth(a)'*orth(b)))^2;
end
end
