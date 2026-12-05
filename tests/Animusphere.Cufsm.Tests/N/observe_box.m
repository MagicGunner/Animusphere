function observe_box(work)
% Diagnostic only. Read isolated C inputs, save outside the repository.
root = fullfile(work,'copy','obs_copy');
addpath(fullfile(root,'analysis'),fullfile(root,'helpers'));
assert(strcmp(which('stripmain'),fullfile(root,'analysis','stripmain.m')));
d = jsondecode(fileread(fullfile(work,'export','derived_small_suite','closed_box.json')));
config = struct('local',0,'glob',0,'other',0,'dist',0,'ospace',1,'couple',1,'orth',2,'norm',1);
global ANIMUSPHERE_OBS
names = {'ssUniformCompressionA200mm','ccUniformCompressionL3000mmM123','ssPureBending1kNmL3000mmM123'};
bcs = {'S-S','C-C','S-S'};
for i = 1:3
    file = fullfile(work,[names{i},'.mat']);
    assert(~isfile(file));
    L = 3000;
    m = 1:3;
    node = d.nodeUniform1MPa;
    if i == 1
        L = 200;
        m = 1;
    elseif i == 3
        node = d.nodePureBending1kNm;
    end
    ANIMUSPHERE_OBS = struct('enabled',true,'probe_indices',1,'probe_elems',1);
    rng(0,'twister');
    [cv,~] = stripmain(d.prop(:)',node,d.elem,L,0,0,config,bcs{i},{m},6);
    p = ANIMUSPHERE_OBS.probes(1);
    assert(isequal(p.R,eye(size(p.R))));
    K = p.Kff;
    G = p.Kgff;
    six = cv{1}(:,2);
    rng(0,'twister');
    [cv,~] = stripmain(d.prop(:)',node,d.elem,L,0,0,config,bcs{i},{m},8);
    p = ANIMUSPHERE_OBS.probes(1);
    assert(isequal(K,p.Kff) && isequal(G,p.Kgff));
    eight = cv{1}(:,2);
    modes = p.mode_final;
    save(file,'K','G','six','eight','modes','-v7');
end
end
