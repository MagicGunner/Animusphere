function parametric_stages(folder,actual)
files=dir(fullfile(folder,'all-stages','*.json'));
rows={};
for file=files'
 d=jsondecode(fileread(fullfile(folder,actual,file.name)));
 s=jsondecode(fileread(fullfile(file.folder,file.name)));
 n=d.order; K=reshape(d.K,n,n); F=reshape(d.F,n,n); G=reshape(d.G,n,n);
 [~,pd]=chol((K+K'-F-F')/2); assert(pd==0);
 for label=["preload","shifted"]
  env=s.(label);cert=env.Certification;count=cert.PublishedCount;left=NaN;right=NaN;
  if count>0
   if label=="preload",A=K;B=F;else,A=K-F;B=G;end
   u=reshape(s.(label+"Left"),n,[]);v=reshape(cert.PublishedVectorsColMajor,n,[]);
   lambda=cert.PublishedLambdas(:)';den=norm(A,'fro')+abs(lambda)*norm(B,'fro');
   left=max(vecnorm(A'*u-(B'*u).*lambda)./(den.*vecnorm(u)));
   right=max(vecnorm(A*v-(B*v).*lambda)./(den.*vecnorm(v)));
   assert(all(isfinite([left right])) && max(left,right)<=1e-8);
  end
  work=max([env.Attempts.WorkspaceBytes]); fp64=[env.Attempts([env.Attempts.Tier]==1).ElapsedMilliseconds];
  ms=s.(label+"Ms");
  assert(work<=16*2^20 && cert.WorkerPeakJobCommitBytes<=512*2^20 && ms<=120000 && all(fp64<=10000));
  rows(end+1,:)={file.name,label,n,count,left,right,ms,work,cert.WorkerPeakJobCommitBytes,string(cert.ReasonCode)}; %#ok<AGROW>
 end
end
assert(numel(files)==numel(dir(fullfile(folder,actual,'fixed*.json'))));
writetable(cell2table(rows,'VariableNames',{'id','stage','order','published','maxLeft','maxRight','ms','workspace','jobPeak','reason'}),fullfile(folder,'final','all-stages.csv'));
end
