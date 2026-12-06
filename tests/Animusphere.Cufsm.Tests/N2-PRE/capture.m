function capture(work, archive)
% Only write to a fresh temporary directory beside the two C-R replays.
work=strrep(work,'/',filesep);
src = fullfile(work,'source','run1','orig_copy');
out = fullfile(work,'observed');
assert(~isfolder(out)); mkdir(out)
folder = fileparts(mfilename('fullpath'));
restoredefaultpath
addpath(genpath(fullfile(src,'analysis')),fullfile(src,'helpers'),fullfile(src,'cutwp'));
orig = which('stripmain');
assert(strcmpi(orig,fullfile(src,'analysis','stripmain.m')))
s = fileread(orig);
anchor = 'lf=real(lf);';
assert(count(s,anchor)==1)
s = strrep(s,anchor,['global N2TRACE; N2TRACE=struct(''z'',lf,''v'',modes,' ...
    '''K'',Kff,''G'',Kgff); ' anchor]);
writefile(fullfile(out,'stripmain.m'),s);
addpath(out); clear stripmain
assert(strcmpi(which('stripmain'), fullfile(out,'stripmain.m')))
config = struct('local',0,'glob',0,'other',0,'dist',0,'ospace',1,'couple',1,'orth',2,'norm',1);
global N2TRACE
names = readtable('docs/tasks/G2/rank.csv','TextType','string','VariableNamingRule','preserve');
for id = names.name'
    d = load(fullfile(archive,'samples',id+".mat"));
    parts = split(id,'_');
    rng(0,'twister');
    [cv,sh] = stripmain(d.prop,d.node,d.elem,d.L,0,0,config,char(parts(4)),{d.m},8);
    trace = N2TRACE;
    trace.final = sh{1}; trace.roots = cv{1}(:,2);
    save(fullfile(out,id+".mat"),'-struct','trace','-v7')
end
% Reuse only the published input/assembly functions, never their eigensolver
% or projection. The numerical checks are performed separately in Python.
s = fileread('benchmarks/matlab/FC-B/export_fcb_candidates.m');
first = strfind(s,'function [node, elem, cornerStrips] = build_closed_tube_mesh');
last = strfind(s,'function proj = cholesky_fcfsm_project');
assert(isscalar(first) && isscalar(last) && last>first)
body = fileread(fullfile(folder,'n2_endpoints.m.in'));
writefile(fullfile(out,'n2_endpoints.m'),[body newline s(first:last-1)]);
rehash
n2_endpoints(out)
end

function writefile(path,s)
fid=fopen(path,'w'); assert(fid>0)
cleanup=onCleanup(@()fclose(fid));
fprintf(fid,'%s',s);
end
