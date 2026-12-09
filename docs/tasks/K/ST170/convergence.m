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
    shapes{i+1}=sample(s.xy,s.V(:,group),density);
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

function field=sample(xy,v,d)
% Common translation field at 48 quadrature midpoints per straight or corner region.
n=size(xy,1); U=v(1:2:2*n,:); V=v(2:2:2*n,:); W=v(2*n+1:2:end,:); R=v(2*n+2:2:end,:);
field=zeros(8*48*3,size(v,2)); base=0;
for region=0:7
 count=d*(1+mod(region,2));
 for q=1:48
    s=(q-.5)*count/48; i=base+floor(s)+1;j=mod(i,n)+1;eta=s-floor(s);
    delta=xy(j,:)-xy(i,:);width=norm(delta);c=delta(1)/width;sn=delta(2)/width;
    ids=[i,j];ut=c*U(ids,:)+sn*W(ids,:);wn=-sn*U(ids,:)+c*W(ids,:);
    tang=[1-eta,eta]*ut;axial=[1-eta,eta]*V(ids,:);
    normal=[1-3*eta^2+2*eta^3,3*eta^2-2*eta^3]*wn+width*[eta-2*eta^2+eta^3,eta^3-eta^2]*R(ids,:);
    field(3*(region*48+q-1)+(1:3),:)=sqrt(width*count/48)*[c*tang-sn*normal;axial;sn*tang+c*normal];
 end
 base=base+count;
end
end
