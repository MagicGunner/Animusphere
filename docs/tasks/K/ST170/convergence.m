function convergence(reference,report,levels)
if nargin<3, levels=3; end
rows={}; cross={};
for t=[2 4 6]
 for name=["axial","mx"]
  for density=1:levels
   first=zeros(1,17); shapes=cell(1,17);
   for i=0:16
    s=load(fullfile(reference,sprintf('%s-t%d-s%d-i%d.mat',name,t,density,i)));
    first(i+1)=s.lambda(1);
    group=find(abs(s.lambda-s.lambda(1))<=1e-6*s.lambda(1));
    shapes{i+1}=st170_common_field(s.xy,s.V(:,group),density,2*density);
   end
   previous=NaN; prior=[];
   for step=[4 2 1]
    ix=1:step:17; [root,k]=min(first(ix)); index=ix(k); basis=shapes{index};
    rows(end+1,:)={name,t,density,numel(ix),index-1,40*250^((index-1)/16),root,abs(previous/root-1),size(basis,2),overlap(prior,basis),index==1||index==17}; %#ok<AGROW>
    previous=root;prior=basis;
   end
   if density>1
    cross(end+1,:)={name,t,density-1,density,lastRoot,root,abs(lastRoot/root-1),lastIndex-1,index-1,overlap(lastShape,basis)}; %#ok<AGROW>
   end
   lastShape=basis;lastIndex=index;lastRoot=root;
  end
 end
end
writetable(cell2table(rows,'VariableNames',{'name','t','density','points','i','a','first','change','multiplicity','minCosSquared','endpoint'}),fullfile(report,'sampling.csv'));
writetable(cell2table(cross,'VariableNames',{'name','t','coarse','fine','coarseRoot','fineRoot','change','coarseIndex','fineIndex','minCosSquared'}),fullfile(report,'meshes.csv'));
end

function score=overlap(a,b)
if isempty(a)||size(a,2)~=size(b,2),score=NaN;return;end
score=min(svd(orth(a)'*orth(b)))^2;
end
