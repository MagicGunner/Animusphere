function rotation(work)
% Axis-only counterfactual in a disposable MATLAB path. No matrix cleanup.
work=strrep(work,'/',filesep);
src=fullfile(work,'source','run1','orig_copy');
obs=fullfile(work,'observed');
target=fullfile(work,'axisTest');
assert(~isfolder(target)); mkdir(target)
restoredefaultpath
addpath(fullfile(src,'analysis'),fullfile(src,'helpers')); addpath(obs);
assert(strcmpi(which('stripmain'),fullfile(obs,'stripmain.m')))
s=fileread(fullfile(src,'analysis','trans.m'));
assert(contains(s,'cos(a)') && contains(s,'sin(a)'))
s=strrep(strrep(s,'cos(a)','cospi(a/pi)'),'sin(a)','sinpi(a/pi)');
fid=fopen(fullfile(target,'trans.m'),'w'); assert(fid>0);
fprintf(fid,'%s',s); fclose(fid);
box=jsondecode(fileread('benchmarks/fixtures/derived_small_suite/closed_box.json'));
nd=box.nodePureBending1kNm;
delta=nd(box.elem(:,3),2:3)-nd(box.elem(:,2),2:3);
assert(all(sum(delta~=0,2)==1))
config=struct('local',0,'glob',0,'other',0,'dist',0,'ospace',1,'couple',1,'orth',2,'norm',1);
global N2TRACE
for name=["before","axis","after"]
    if name=="axis", addpath(target); end
    if name=="after", rmpath(target); end
    clear trans stripmain
    assert(strcmpi(which('trans'),fullfile(target,'trans.m'))==(name=="axis"))
    rng(0,'twister')
    stripmain(box.prop(:)',nd,box.elem,3000,0,0,config,'S-S',{1:3},6);
    K=full(N2TRACE.K); G=full(N2TRACE.G);
    save(fullfile(target,name+".mat"),'K','G','-v7')
end
end
