function parametric_valleys(upstream,parent,doc)
% Refine the two neighbouring 33-point stations around the interior bending minimum.
addpath(fullfile(doc,'..','ST170'));
base=readtable(fullfile(parent,'convergence','scan.csv'),'TextType','string');
base=base(base.load=="mx" & base.p==5 & base.q==10 & base.points==33,:);
out=fullfile(parent,'valleys');mkdir(fullfile(out,'reference'));
rows={}; meshes=[3 8;4 9;5 10];
for k=1:height(base)
 t=base.t(k); mid=base.a(k); assert(~base.endpoint(k));
 for level=1:3
  p=meshes(level,1); q=meshes(level,2);
  for i=0:32
   a=mid*250^((i-16)/(16*32));id=sprintf('mx-t%.5f-s%d-i%d',t,level,i);
   rows(end+1,:)={id,'valley','mx',t,a,p,q,p,q,p,q,p,q}; %#ok<AGROW>
  end
 end
end
manifest=fullfile(out,'samples.csv');
writetable(cell2table(rows,'VariableNames',{'id','batch','load','thickness','halfWave','bottom','br','right','tr','top','tl','left','bl'}),manifest);
parametric_reference(upstream,out,manifest,"valley",true);
scan={}; joint={};
for t=base.t'
 roots=zeros(3,33); shapes=cell(size(roots)); wavelengths=zeros(1,33);
 for level=1:3
  for i=0:32
   id=sprintf('mx-t%.5f-s%d-i%d.mat',t,level,i);
   s=load(fullfile(out,'reference',id)); roots(level,i+1)=s.root; shapes{level,i+1}=s.basis; wavelengths(i+1)=s.a;
  end
  prior=NaN;priorA=NaN;
  for step=[8 4 2 1]
   ix=1:step:33;[root,j]=min(roots(level,ix));i=ix(j);a=wavelengths(i);
   scan(end+1,:)={t,level,numel(ix),a,root,abs(prior/root-1),abs(priorA/a-1),i==1||i==33}; %#ok<AGROW>
   prior=root;priorA=a;
  end
 end
 [~,i]=min(roots(3,:));
 for level=2:3
  b=shapes{level,i};c=shapes{level-1,i};overlap=NaN;
  if size(b,2)==size(c,2),overlap=min(svd(orth(b)'*orth(c)))^2;end
  joint(end+1,:)={t,level,wavelengths(i),roots(level,i),abs(roots(level-1,i)/roots(level,i)-1),size(b,2),overlap}; %#ok<AGROW>
 end
end
writetable(cell2table(scan,'VariableNames',{'t','level','points','a','root','change','lengthChange','endpoint'}),fullfile(out,'scan.csv'));
writetable(cell2table(joint,'VariableNames',{'t','level','a','root','change','dim','minCosSquared'}),fullfile(out,'joint.csv'));
end
