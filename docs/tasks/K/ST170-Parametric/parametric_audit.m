function parametric_audit(folder,doc,manifest,replay)
% Compare each final replay, preserving the first run and all independent MAT files.
if nargin<3,manifest='samples.csv';end
if nargin<4,replay='actual-replay';end
cases=readtable(fullfile(doc,manifest),'TextType','string');
report=fullfile(folder,'final');
points=readtable(fullfile(report,'points.csv'),'TextType','string');
assert(height(points)==sum(cases.batch~="guard") && all(points.status=="Passed"));
assert(isequal(sort(points.id),sort(cases.id(cases.batch~="guard"))));
[~,ix]=ismember(points.id,cases.id);
points.t=cases.thickness(ix);
points.Properties.VariableNames{'density'}='meshIndex';
points.maxLeftReplay=zeros(height(points),1);points.maxRightReplay=points.maxLeftReplay;
for k=1:height(points)
 id=points.id(k); file=id+".json";
 s=load(fullfile(folder,'reference',id+".mat"));
 d=jsondecode(fileread(fullfile(folder,replay,file)));
 first=jsondecode(fileread(fullfile(folder,'actual',file)));
 assert(s.t==points.t(k) && d.t==s.t && d.a==s.a && strcmp(d.status,'CertifiedModes'));
 assert(isequal(d.K,first.K) && isequal(d.F,first.F) && isequal(d.G,first.G));
 n=d.order; K=reshape(d.K,n,n);G=reshape(d.G,n,n);
 if ~isempty(d.F), K=K-reshape(d.F,n,n);end
 m=d.modes; lambda=[m.LoadFactorLambda]; nr=numel(lambda);
 assert(nr==points.count(k) && all(abs(lambda./s.lambda(1:nr)'-1)<=.001));
 u=reshape(d.publishedLeft,n,[]);v=[m.RawEigenvector];
 denom=norm(K,'fro')+abs(lambda)*norm(G,'fro');
 left=vecnorm(K'*u-(G'*u).*lambda)./(denom.*vecnorm(u));
 right=vecnorm(K*v-(G*v).*lambda)./(denom.*vecnorm(v));
 assert(all(isfinite([left,right])) && all([left,right]<=1e-8));
 points.maxLeftReplay(k)=max(left);points.maxRightReplay(k)=max(right);
end
writetable(points,fullfile(report,'qualified-points.csv'));
f=cases(cases.batch=="guard",:);if ~isempty(f),d=jsondecode(fileread(fullfile(folder,'actual-replay',f.id+".json")));
assert(d.order==244 && strcmp(d.status,'MeshRejected') && ~isfield(d,'K'));end
addpath(fullfile(doc,'..','ST170'));
if isfolder(fullfile(folder,'stage-vectors')),prefix_residuals(folder);end
end
