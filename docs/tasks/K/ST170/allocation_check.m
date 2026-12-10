function allocation_check(folder)
rows={};
for t=[2 4 6]
 for name=["axial","mx"]
  base=[];
  for config={"reference",2,4;"straight-only",3,4;"corner-only",2,6;"reference",3,6}'
   roots=zeros(1,17); groups=zeros(1,17); ranks=zeros(1,17);
   for i=0:16
    d=load(fullfile(folder,config{1},sprintf('%s-t%d-s%d-i%d.mat',name,t,config{2},i)));
    roots(i+1)=d.lambda(1);
    group=abs(d.lambda-roots(i+1))<=1e-6*roots(i+1);
    groups(i+1)=nnz(group); ranks(i+1)=rank(d.V(:,group));
   end
   [minimum,k]=min(roots);
   atMin=load(fullfile(folder,config{1},sprintf('%s-t%d-s%d-i%d.mat',name,t,config{2},k-1)));
   group=abs(atMin.lambda-minimum)<=1e-6*minimum;
   Q=orth(st170_common_field(atMin.xy,atMin.V(:,group),config{2},config{3}));
   assert(size(Q,2)==nnz(group));
   if isempty(base),base=Q;end
   score=NaN;
   if size(Q,2)==size(base,2),score=min(svd(base'*Q))^2;end
   rows(end+1,:)={name,t,config{2},config{3},size(d.K,1),k-1,minimum,groups(k),ranks(k),score,k==1||k==17}; %#ok<AGROW>
  end
 end
end
writetable(cell2table(rows,'VariableNames',{'load','t','straight','corner','order','index','minLambda','multiplicity','rank','minCosSquaredVs2x4','endpoint'}),fullfile(folder,'final','allocation.csv'));
end