function parametric_paths(upstream,parent,doc)
% Re-use each true minimum sample to define the next bracket. Never interpolate a root.
addpath(fullfile(doc,'..','ST170'));
out=fullfile(parent,'paths'); mkdir(fullfile(out,'reference'));
ts=[2 3.14159 4 4.625 6];
loads=["axial","mx","fixedPlus","fixedMinus","propPlus","propMinus"];
meshes=[3 8;4 9;5 10];
fields={'id','batch','load','thickness','halfWave','bottom','br','right','tr','top','tl','left','bl'};
grids=cell(numel(ts),numel(loads));
for k=1:numel(grids),grids{k}=40*250.^((0:32)/32);end
scans={};changes={};
for pass=1:3
 rows={};
 for ti=1:numel(ts)
  for li=1:numel(loads)
   a=grids{ti,li};if isempty(a),continue;end
   for lev=1:3
    p=meshes(lev,1);q=meshes(lev,2);
    for i=1:numel(a)
     id=sprintf('%s-%d-p%d-m%d-i%d',loads(li),ti,pass,lev,i);
     rows(end+1,:)={id,'paths',loads(li),ts(ti),a(i),p,q,p,q,p,q,p,q}; %#ok<AGROW>
    end
   end
  end
 end
 manifest=fullfile(out,sprintf('samples-%d.csv',pass));
 writetable(cell2table(rows,'VariableNames',fields),manifest);
 parametric_reference(upstream,out,manifest,"paths",true);
 for ti=1:numel(ts)
  for li=1:numel(loads)
   a=grids{ti,li};if isempty(a),continue;end
   roots=zeros(3,numel(a));fieldsByPoint=cell(size(roots));
   for lev=1:3
    for i=1:numel(a)
     file=sprintf('%s-%d-p%d-m%d-i%d.mat',loads(li),ti,pass,lev,i);
     s=load(fullfile(out,'reference',file));roots(lev,i)=s.root;fieldsByPoint{lev,i}=s.basis;
    end
   end
   prev=NaN;prevA=NaN;
   for step=[4 2 1]
    ix=1:step:numel(a);[r,j]=min(roots(3,ix));i=ix(j);
    endpoint=i==1||i==numel(a);
    scans(end+1,:)={ts(ti),loads(li),pass,numel(ix),a(i),r,abs(prev/r-1),abs(prevA/a(i)-1),endpoint}; %#ok<AGROW>
    prev=r;prevA=a(i);
   end
   stations=i;
   if pass==1,stations=unique([1,17,33,i]);end
   for station=stations
    for lev=2:3
     x=fieldsByPoint{lev-1,station};y=fieldsByPoint{lev,station};cosine=NaN;
     if size(x,2)==size(y,2),cosine=min(svd(orth(x)'*orth(y)))^2;end
     changes(end+1,:)={ts(ti),loads(li),pass,lev,a(station),roots(lev,station),abs(roots(lev-1,station)/roots(lev,station)-1),size(x,2),size(y,2),cosine,station==i}; %#ok<AGROW>
    end
   end
   if endpoint,grids{ti,li}=[];else,grids{ti,li}=exp(linspace(log(a(i-1)),log(a(i+1)),17));end
  end
 end
end
writetable(cell2table(scans,'VariableNames',{'t','load','pass','points','a','root','change','lengthChange','endpoint'}),fullfile(out,'scan.csv'));
writetable(cell2table(changes,'VariableNames',{'t','load','pass','level','a','root','change','priorDim','dim','minCosSquared','atFineMinimum'}),fullfile(out,'mesh.csv'));
end
