function parametric_length_followup(upstream,parent,doc)
% Extend only the finest-mesh scans whose final two length or value tests failed.
addpath(fullfile(doc,'..','ST170'));
src=fullfile(parent,'paths');
prior=readtable(fullfile(src,'scan.csv'),'TextType','string');
prevInputs=readtable(fullfile(src,'samples-3.csv'),'TextType','string');
out=fullfile(parent,'length-followup');mkdir(fullfile(out,'reference'));
manifest=prevInputs([],:);results={};
for key=unique(prior.load)'
 for t=unique(prior.t)'
  check=prior(prior.pass==3 & prior.t==t & prior.load==key & prior.points>=9,:);
  if isempty(check) || all(check.change<=.005 & check.lengthChange<=.005), continue;end
  grid=unique(prevInputs.halfWave(prevInputs.thickness==t & prevInputs.load==key));
  [~,center]=min(abs(grid-check.a(end)));
  assert(center>1 && center<numel(grid));
  waves=exp(linspace(log(grid(center-1)),log(grid(center+1)),17));
  row=prevInputs(find(prevInputs.thickness==t & prevInputs.load==key & prevInputs.bottom==5,1),:);
  for i=1:17
   row.id=sprintf('%s-t%.5f-%d',key,t,i); row.halfWave=waves(i);
   manifest=[manifest;row]; %#ok<AGROW>
  end
 end
end
file=fullfile(out,'samples.csv');writetable(manifest,file);
parametric_reference(upstream,out,file,"paths",true);
for key=unique(manifest.load)'
 for t=unique(manifest.thickness)'
  sub=manifest(manifest.thickness==t & manifest.load==key,:);if isempty(sub),continue;end
  roots=zeros(1,17);
  for i=1:17
   s=load(fullfile(out,'reference',sub.id(i)+".mat"));roots(i)=s.root;
  end
  last=NaN;lastA=NaN;
  for step=[4 2 1]
   ix=1:step:17;[r,j]=min(roots(ix));i=ix(j);a=sub.halfWave(i);
   results(end+1,:)={key,t,numel(ix),r,a,abs(last/r-1),abs(lastA/a-1),i==1||i==17}; %#ok<AGROW>
   last=r;lastA=a;
  end
 end
end
writetable(cell2table(results,'VariableNames',{'load','t','points','root','a','change','lengthChange','endpoint'}),fullfile(out,'scan.csv'));
end
