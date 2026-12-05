function matpaths(work)
disp(version); disp(version('-lapack'));
out = fullfile(work,'matlab');
assert(~isfolder(out)); mkdir(out)
for f = dir(fullfile(work,'in','*.mat'))'
    d = load(fullfile(f.folder,f.name));
    K = d.K; G = d.G; count = double(d.count);
    % Force QZ even when G is positive definite.
    t = tic;
    [R,D,W] = eig(K,G,'qz');
    ms = toc(t)*1000; q = diag(D);
    errorID = ''; sm = []; v = []; idx = []; flag = -1;
    rng(0,'twister'); t = tic;
    try
        [v,D,flag] = eigs(K,(G+G')/2,min(2*count,size(K,1)),'SM','Display',0);
        sm = diag(D);
        % Reproduce the upstream filter, including its ineffective imag test.
        j = find(sm>0 & imag(abs(sm))<1e-5);
        [~,order] = sort(sm(j));
        idx = j(order(1:min(count,numel(order))));
    catch err
        errorID = err.identifier;
    end
    smMs = toc(t)*1000;
    usage = memory; bytes = usage.MemUsedMATLAB;
    save(fullfile(out,f.name),'R','W','q','ms','v','sm','idx','smMs','flag','errorID','bytes','-v7')
end
end
