function general_audit(folder,report,manifest)
cases=readtable(manifest,'TextType','string');
files=dir(fullfile(folder,'reference','*.mat'));
hashes=strings(numel(files),4);
rows=cell(numel(files),1); fileIndex=0; rootRows=[];
for f=files'
 [~,id]=fileparts(f.name);
 s=load(fullfile(f.folder,f.name));
 sample=cases(cases.id==string(id),:); assert(height(sample)==1);
 row=struct('id',string(id),'name',sample.shape,'t',s.t,'density',sample.flat,'corner',sample.corner,...
    'a',s.a,'refMin',NaN,'status',"NotRun",'reason',"",'order',size(s.K,1),'area',s.A,'Ixx',s.H(2,2),'Izz',s.H(3,3),...
    'dk',NaN,'dg',NaN,'df',NaN,'count',0,'maxRootError',NaN,'maxResidual',NaN,'minMAC',NaN,'maxAngle',NaN,'ms',NaN,'workerJob',NaN,'workingSet',NaN,'workspace',NaN);
 if ~isempty(s.lambda), row.refMin=s.lambda(1); end
 file=fullfile(folder,'actual',[id '.json']);
 if isfile(file)
   try
     d=jsondecode(fileread(file)); row.status=string(d.status);
     if ~strcmp(d.status,'ScanDeadline')
       assert(strcmp(d.storage,'ColumnMajor') && d.order==row.order && abs(d.a-s.a)<1e-9);
       n=size(s.xy,1); assert(norm([[d.Nodes.XMm]' [d.Nodes.ZMm]']-s.xy,inf)<1e-10);
       assert(isequal([d.Strips.StartNodeId]',s.external(s.elem(:,2))) && isequal([d.Strips.EndNodeId]',s.external(s.elem(:,3))));
       assert(abs(d.AreaMm2/s.A-1)<1e-12 && max(abs([d.VariableStress.NodalStresses.LongitudinalStressMpa]'-s.sigma))<1e-10);
       assert(isequal([d.Nodes.Id]',s.external));
       assert(max(abs([d.Strips.ThicknessMm]'-s.elem(:,4)))<1e-12);
       loads=[d.VariableStress.BackCalculatedAxialForceN d.VariableStress.BackCalculatedMomentXMxNmm d.VariableStress.BackCalculatedMomentZMzNmm];
       assert(all(abs(loads-[s.loads(2:3),0])<1e-10*max(1,max(abs(s.sigma)))*s.A*[1,170,170]));
       if ~isempty(d.FixedAxialForceN)
          assert(abs(d.FixedAxialForceN-s.loads(1))<=1e-10*s.A && max(abs([d.FixedStress.NodalStresses.LongitudinalStressMpa]'-s.loads(1)/s.A))<1e-10);
       end
       metric=@(x,y)norm(reshape(x,size(y))-y,'fro')/max(1,norm(y,'fro'));
       row.dk=metric(d.K,s.K);row.dg=metric(d.G,s.G);row.df=0;
       if ~isempty(d.F),row.df=metric(d.F,s.F);end
       assert(max([row.dk row.dg row.df])<=1e-12,'CUFSM matrix discrepancy');
       cert=d.env.Certification; row.reason=string(cert.ReasonCode);
       row.ms=d.elapsedMs; row.workerJob=cert.WorkerPeakJobCommitBytes; row.workingSet=cert.WorkerPeakWorkingSetBytes;
       if ~isempty(d.env.Attempts),row.workspace=max([d.env.Attempts.WorkspaceBytes]);end
       assert(row.workerJob<=512*2^20 && (isnan(row.workspace) || row.workspace<=16*2^20));
       if strcmp(d.status,'CertifiedModes')
         m=d.modes; count=cert.RequestedCount;
         while count<numel(s.lambda) && abs(s.lambda(count+1)-s.lambda(count))<=1e-6*s.lambda(count+1),count=count+1;end
         assert(numel(m)==count,'Incomplete boundary cluster');
         E=s.K-s.F; stats=nan(count,5);
         for k=1:count
           v=m(k).RawEigenvector;l=m(k).LoadFactorLambda;
           group=find(abs(s.lambda-s.lambda(k))<=1e-6*s.lambda(k));
           assert(isequal(group,find([m.ClusterId]'==m(k).ClusterId)),'Cluster membership discrepancy');
           stats(k,1)=abs(l/s.lambda(k)-1);
           if numel(group)==1
             target=s.V(:,k);stats(k,2)=abs(target'*v)^2/(norm(target)^2*norm(v)^2);
           else
             target=s.V(:,group); actual=[m(group).RawEigenvector];
             assert(min(rank(target),rank(actual))==numel(group),'Deficient cluster basis');
             Q=orth(target); B=orth(actual);stats(k,3)=asin(min(1,norm(B-Q*(Q'*B),2)));
           end
           stats(k,4)=norm(E*v-l*s.G*v)/((norm(E,'fro')+abs(l)*norm(s.G,'fro'))*norm(v));
           stats(k,5)=m(k).NormalizedResidual;
           published=[m(k).CriticalAxialForceN,m(k).CriticalMomentXMxNmm,m(k).CriticalMomentZMzNmm];
           assert(all(abs(published-[s.loads(1)+l*s.loads(2),l*s.loads(3),0])<=1e-10*s.A*max(1,norm(l*s.sigma+s.loads(1)/s.A,inf))*[1,170,170]));
         end
         left=reshape(d.publishedLeft,d.order,[]);
         actualK=reshape(d.K,d.order,[]); actualG=reshape(d.G,d.order,[]);
         if ~isempty(d.F), actualK=actualK-reshape(d.F,d.order,[]); end
         lambda=[m.LoadFactorLambda];
         denom=norm(actualK,'fro')+abs(lambda)*norm(actualG,'fro');
         leftResidual=vecnorm(actualK'*left-(actualG'*left).*lambda)./(denom.*vecnorm(left));
         assert(all(isfinite(leftResidual)) && all(leftResidual<=1e-8));
         row.count=count;row.maxRootError=max(stats(:,1));row.minMAC=min(stats(:,2),[],'omitnan');
         row.maxAngle=max(stats(:,3),[],'omitnan');row.maxResidual=max([stats(:,4);stats(:,5);cert.MaxOriginalLeftResidual;cert.MaxOriginalRightResidual;cert.MaxPublishedLeftResidual;cert.MaxPublishedResidual]);
         assert(row.maxRootError<=.001 && row.maxResidual<=1e-8 && (isnan(row.minMAC)||row.minMAC>=.999) && (isnan(row.maxAngle)||row.maxAngle<=1e-6),'Root or modal tolerance exceeded');
         rootRows=[rootRows;[repmat(string(id),count,1),string((1:count)'),string(stats)]]; %#ok<AGROW>
         row.status="Passed";
       elseif strcmp(d.status,'Uncertified') && numel(s.lambda)==cert.PositiveCount && ...
           cert.PositiveCount<cert.RequestedCount && isempty(d.modes) && contains(cert.ReasonCode,'InsufficientRoots')
         row.status="VerifiedInsufficient";
       elseif strcmp(d.status,'InitialIndeterminate') && strcmp(d.name,'near')
         [R,flag]=chol((s.K+s.K')/2); assert(flag==0);
         shifted=R'\s.F/R; initial=1/max(eig((shifted+shifted')/2));
         pos=cert.Components(strcmp({cert.Components.Kind},'pos'));
         [~,idx]=min([pos.LambdaLo]); first=pos(idx);
         assert(abs(initial-1)<1e-9 && first.LambdaLo<=1 && first.LambdaHi>=1 && isempty(d.modes));
         row.status="VerifiedIndeterminate";
       elseif strcmp(d.status,'Failed') && strcmp(cert.ReasonCode,'Timeout')
         assert(isempty(d.modes) && any(strcmp({d.Diagnostics.Code},'G3.RefusedTimeout')));
         row.status="VerifiedTimeout";
       elseif strcmp(d.status,'InitialUnstable') && strcmp(d.name,'above')
         assert(min(eig((s.K+s.K'-s.F-s.F')/2))<0 && isempty(d.modes));row.status="VerifiedUnstable";
       elseif strcmp(d.status,'NoPositiveRoot')
         assert(isempty(s.lambda) && isempty(d.modes));row.status="VerifiedNoPositiveRoot";
       else
         assert(isempty(d.modes),'Rejected point published modes');
       end
     end
   catch problem
     row.status="Failed";row.reason=string(problem.message);
   end
 end
 fileIndex=fileIndex+1; rows{fileIndex}=row;
 hashes(fileIndex,:)=[string(id),matrixHash(s.K),matrixHash(s.F),matrixHash(s.G)];
end
if ~isfolder(report),mkdir(report);end
writetable(array2table(hashes,'VariableNames',{'id','K','KgFixed','KgVariable'}),fullfile(report,'reference-matrix-sha256.csv'));
writetable(struct2table(vertcat(rows{:})),fullfile(report,'points.csv'));
if ~isempty(rootRows)
 writetable(array2table(rootRows,'VariableNames',{'id','mode','relativeError','MAC','angle','rightResidual','publishedResidual'}),fullfile(report,'roots.csv'));
end
expected=cases(cases.expected~="Order",:);
results=struct2table(vertcat(rows{:}));
assert(isequal(sort(results.id),sort(expected.id)),'Missing independent reference or unexpected case');
for k=find(cases.expected=="Order")'
  d=jsondecode(fileread(fullfile(folder,'actual',cases.id(k)+".json")));
  assert(d.order>240 && strcmp(d.status,'Rejected') && strcmp(d.problems(1).Code,'K2.General.Order') && ~isfield(d,'K'));
end
[~,order]=ismember(results.id,expected.id);
wanted=expected.expected(order);
wanted(wanted=="Solve")="Passed";
optionalTimeout=wanted=="SolveOrTimeout" & (results.status=="VerifiedTimeout" | results.status=="Passed");
assert(all(results.status==wanted | optionalTimeout),'See points.csv for rejected points or discrepancies');
end
function hash=matrixHash(matrix)
% MATLAB on the signed Windows x64 platform uses little-endian column-major binary64.
persistent digest
if isempty(digest),digest=System.Security.Cryptography.SHA256.Create();end
bytes=uint8(digest.ComputeHash(typecast(full(matrix(:)),'uint8')));
hash=string(lower(reshape(dec2hex(bytes,2)',1,[])));
end
