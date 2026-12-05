function samples(work)
root = fullfile(work,'copy','obs_copy');
addpath(fullfile(root,'analysis'),fullfile(root,'helpers'));
assert(strcmp(which('stripmain'),fullfile(root,'analysis','stripmain.m')));
disp(version); disp(version('-lapack')); disp(which('stripmain'));
out = fullfile(work,'samples');
assert(isempty(dir(fullfile(out,'*.mat')))); if ~isfolder(out), mkdir(out); end
config = struct('local',0,'glob',0,'other',0,'dist',0,'ospace',1,'couple',1,'orth',2,'norm',1);
global ANIMUSPHERE_OBS
prop = [100 210000 210000 .3 .3 210000/2.6];
m = 1:3;
loads = {'Mx','P','R05','R10','R20'};
for chords = [2 4]
 for t = [2 4 6]
    a = (0:chords)'*90/chords;
    c = 45+(40-t/2)*cosd(a);
    s = flipud(c);
    xy = [c s;-s c;-c -s;s -c];
    n = size(xy,1);
    i = (1:n)';
    j = [2:n 1]';
    node = [i xy ones(n,5)];
    elem = [i i j repmat([t 100],n,1)];
    w = t*vecnorm(xy-xy(j,:),2,2);
    z = xy(:,2);
    Ixx = sum(w.*(z.^2+z.*z(j)+z(j).^2))/3;
    b = z*(1e6/Ixx);
    stress = [b ones(n,1) b+0.5*max(b) b+max(b) b+2*max(b)];
    for L = [3000 6000 9000]
     for bc = ["S-S","C-C","S-C"]
      for load = 1:5
        if chords==4 && ~(t==2 && L==9000 && bc=="S-C" && load==1)
            continue
        end
        node(:,8) = stress(:,load);
        f = node(:,8);
        P = sum(w.*(f+f(j)))/2;
        Mxx = sum(w.*((2*f+f(j)).*z+(2*f(j)+f).*z(j)))/6;
        assert(abs(Mxx-1e6*(load~=2))<1e-6)
        ANIMUSPHERE_OBS = struct('enabled',true,'probe_indices',1,'probe_elems',1);
        rng(0,'twister');
        [cv,~] = stripmain(prop,node,elem,L,0,0,config,char(bc),{m},8);
        p = ANIMUSPHERE_OBS.probes(1);
        K = p.Kff; G = p.Kgff; R = p.R;
        assert(isequal(R,eye(size(K))));
        eight = cv{1}(:,2); modes = p.mode_final;
        name = sprintf('R40_%d_%d_%s_%s_%d',10*t,L,bc,loads{load},chords);
        save(fullfile(out,name),'K','G','R','prop','node','elem','m','L','P','Mxx','Ixx','eight','modes','-v7')
      end
     end
    end
 end
end
end
