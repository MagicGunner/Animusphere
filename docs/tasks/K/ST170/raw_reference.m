function raw_reference(folder)
% Retain unmodified CUFSM pencils and full complex QZ output, including left columns.
out=fullfile(folder,'raw-qz');if ~isfolder(out),mkdir(out);end
files=dir(fullfile(folder,'reference','*.mat'));rows=cell(numel(files),7);
for i=1:numel(files)
 s=load(fullfile(files(i).folder,files(i).name)); E=s.K-s.F;
 [right,lambda,left]=eig(E,s.G,'qz','vector');
 [~,id]=fileparts(files(i).name);
 save(fullfile(out,files(i).name),'lambda','right','left','-v7');
 candidates=find(isfinite(lambda) & real(lambda)>1e-12);
 [~,order]=sort(real(lambda(candidates))); candidates=candidates(order);
 count=min([10,numel(candidates),numel(s.lambda)]);
 while count>0 && count<numel(s.lambda) && count<numel(candidates) && abs(s.lambda(count+1)-s.lambda(count))<=1e-6*s.lambda(count+1),count=count+1;end
 ix=candidates(1:count); err=NaN; rr=NaN;lr=NaN;imagRatio=NaN;
 if count>0
   l=lambda(ix).'; v=right(:,ix);u=left(:,ix); denom=norm(E,'fro')+abs(l)*norm(s.G,'fro');
   rr=max(vecnorm(E*v-(s.G*v).*l)./(denom.*vecnorm(v)));
   lr=max(vecnorm(E'*u-(s.G'*u).*conj(l))./(denom.*vecnorm(u)));
   err=max(abs(l.'./s.lambda(1:count)-1));imagRatio=max(abs(imag(l)./l));
 end
 rows(i,:)={id,count,sum(imag(lambda(ix))~=0),err,rr,lr,imagRatio};
end
writetable(cell2table(rows,'VariableNames',{'id','prefix','complexQzInPrefix','difference','rawRight','rawLeft','imaginaryRatio'}),fullfile(folder,'final','raw-qz.csv'));
end
