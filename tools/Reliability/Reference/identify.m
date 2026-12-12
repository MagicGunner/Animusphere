function identify(folder)
% Optional screen of 192-DOF candidates, not proof of historical input identity.
doc=fullfile(fileparts(mfilename('fullpath')),'..','..','..','docs','tasks','K','ST170-Parametric');
addpath(doc);
out=fullfile(folder,'identify');
if isfolder(out), error('Use a fresh output directory'); end
mkdir(fullfile(out,'reference'));
a=40*150^(19/47);
rows={};
for t10=20:60
    for p=1:11
        counts=repmat([p,12-p],1,4);
        for loadName=["axial","mx"]
            id=loadName+t10+"p"+p;
            rows(end+1,:)=[{id,"A",loadName,t10/10,a},num2cell(counts)]; %#ok<AGROW>
        end
    end
end
cases=cell2table(rows,'VariableNames',{'id','batch','load','thickness','halfWave', ...
    'bottom','br','right','tr','top','tl','left','bl'});
file=fullfile(out,'cases.csv');
writetable(cases,file);
parametric_reference(fullfile(folder,'upstream'),out,file,"A");
cases.difference=zeros(height(cases),1);cases.mode=cases.difference;cases.root=cases.difference;
for i=1:height(cases)
    s=load(fullfile(out,'reference',cases.id(i)+".mat"),'lambda');
    [cases.difference(i),cases.mode(i)]=min(abs(s.lambda(1:10)-1222.15));
    cases.root(i)=s.lambda(cases.mode(i));
end
cases=sortrows(cases,'difference');
writetable(cases,fullfile(out,'matches.csv'));
disp(cases(1:3,{'id','mode','root','difference'}));
end
