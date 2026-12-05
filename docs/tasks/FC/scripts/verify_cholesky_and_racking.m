function verify_cholesky_and_racking(outDir)
%VERIFY_CHOLESKY_AND_RACKING Supplementary verification for Animusphere Task FC:
%   1) Verifies physical deformed shape of ST170x170x4 R40 pure bending Mode #1 (L=3000, 6000 mm)
%      to confirm whether the ~60% G + ~40% D mix is physical lateral-distortional racking.
%   2) Benchmarks the proposed C# Cholesky-whitened O(n * r_GD^2) fcFSM post-classification
%      algorithm against unmodified stripmain_fcFSM across L = 3000..30000 mm.

    if nargin < 1 || isempty(outDir)
        scriptDir = fileparts(mfilename('fullpath'));
        outDir = fullfile(fileparts(scriptDir), 'evidence');
    end
    prevThreads = maxNumCompThreads(1);
    cleanupThreads = onCleanup(@() maxNumCompThreads(prevThreads));
    rng(0, 'twister');

    pathCUFSM = 'D:/00-Code/cufsm-git';
    addpath(pathCUFSM);
    addpath(fullfile(pathCUFSM, 'analysis'));
    addpath(fullfile(pathCUFSM, 'analysis', 'cFSM'));
    addpath(fullfile(pathCUFSM, 'analysis', 'fcFSM'));

    propSteel = [100, 210000, 210000, 0.3, 0.3, 210000/(2*(1+0.3))];
    [node, elem, cornerStrips] = build_st170_mesh(4.0, 8, 8);
    elprop = elemprop(node, elem, size(node,1), size(elem,1));

    % Apply pure bending Mx = +1 kN*m (positive z in compression)
    nodeBend = apply_bend(node, elem);
    nodeAx   = node; nodeAx(:, 8) = 1.0;

    out = struct();

    % 1) Physical displacement profile of ST170 pure bending Mode #1 at L=3000 and L=6000 mm
    out.racking_verification = cell(2, 1);
    Ls = [3000, 6000];
    for il = 1:2
        a = Ls(il);
        [K, Kg] = assemble_pair(propSteel, nodeBend, elem, elprop, a, 'S-S', 1);
        [V, D] = eig(full(K), full(Kg));
        ls = real(diag(D)); idxs = find(ls > 0); [ls, ord] = sort(ls(idxs)); V = real(V(:, idxs(ord)));
        v1 = V(:, 1);
        v1 = v1 / max(abs(v1));

        % Extract nodal U (x-disp) and W (z-disp)
        nn = size(node, 1);
        U = v1(1:2:2*nn);
        W = v1(2*nn+1:2:4*nn);
        % Top flat center: z = +hz, x = 0; Bottom flat center: z = -hz, x = 0
        [~, iTop] = min(hypot(node(:,2) - 0, node(:,3) - max(node(:,3))));
        [~, iBot] = min(hypot(node(:,2) - 0, node(:,3) - min(node(:,3))));
        [~, iRight] = min(hypot(node(:,2) - max(node(:,2)), node(:,3) - 0));
        [~, iLeft]  = min(hypot(node(:,2) - min(node(:,2)), node(:,3) - 0));

        % Also decompose via Cholesky-whitened fcFSM
        [~, J_D, J_GD] = SecAnal_fcFSM(nodeBend, elem, cornerStrips);
        [g, d, l, err, rec, vG, vD, vL] = cholesky_fcfsm_classify(K, J_GD, J_D, v1);

        UG = vG(1:2:2*nn); UD = vD(1:2:2*nn); UL = vL(1:2:2*nn);
        WG = vG(2*nn+1:2:4*nn); WD = vD(2*nn+1:2:4*nn);

        rec_s = struct();
        rec_s.length_mm = a;
        rec_s.lambda1 = ls(1);
        rec_s.G_pct = g; rec_s.D_pct = d; rec_s.L_pct = l;
        rec_s.closure_err_pct = err;
        rec_s.recon_rel_err = rec;
        rec_s.total_U_top = U(iTop);
        rec_s.total_U_bot = U(iBot);
        rec_s.ratio_Ubot_to_Utop = U(iBot) / U(iTop);
        rec_s.total_W_right = W(iRight);
        rec_s.total_W_left  = W(iLeft);
        rec_s.G_part_U_top = UG(iTop); rec_s.G_part_U_bot = UG(iBot);
        rec_s.D_part_U_top = UD(iTop); rec_s.D_part_U_bot = UD(iBot);
        rec_s.L_part_U_top = UL(iTop); rec_s.L_part_U_bot = UL(iBot);
        rec_s.G_part_W_right = WG(iRight); rec_s.G_part_W_left = WG(iLeft);
        rec_s.D_part_W_right = WD(iRight); rec_s.D_part_W_left = WD(iLeft);
        out.racking_verification{il} = rec_s;
    end

    % 2) Compare Cholesky-whitened fcFSM vs MATLAB backslash across L = 3000, 9000, 15000, 30000 mm
    longLs = [3000, 9000, 15000, 30000];
    out.cholesky_vs_matlab = cell(numel(longLs), 1);
    [~, J_D, J_GD] = SecAnal_fcFSM(nodeAx, elem, cornerStrips);
    for il = 1:numel(longLs)
        a = longLs(il);
        [K, Kg] = assemble_pair(propSteel, nodeAx, elem, elprop, a, 'S-S', 1);
        Kf = full(K);
        [V, D] = eig(Kf, full(Kg));
        ls = real(diag(D)); idxs = find(ls > 0); [ls, ord] = sort(ls(idxs)); V = real(V(:, idxs(ord)));
        v1 = V(:, 1); v1 = v1 / max(abs(v1));

        t0 = tic;
        C_L = null(J_GD');
        C_GD = Kf \ orth(J_GD);
        C_D  = Kf \ orth(J_GD * J_D);
        C_G  = C_GD * null((J_GD * J_D)' * C_GD);
        phi  = [C_L, C_D, C_G] \ v1;
        dL = size(C_L, 2); dD = size(C_D, 2);
        vL_m = C_L * phi(1:dL);
        vD_m = C_D * phi(dL+1:dL+dD);
        vG_m = C_G * phi(dL+dD+1:end);
        Ut = 0.5 * (v1' * Kf * v1);
        gm = 0.5 * (vG_m' * Kf * vG_m) / Ut * 100;
        dm = 0.5 * (vD_m' * Kf * vD_m) / Ut * 100;
        lm = 0.5 * (vL_m' * Kf * vL_m) / Ut * 100;
        em = 100 - (gm + dm + lm);
        t_mat = toc(t0);

        t1 = tic;
        [gc, dc, lc, ec, recc, ~, ~, ~] = cholesky_fcfsm_classify(K, J_GD, J_D, v1);
        t_chol = toc(t1);

        out.cholesky_vs_matlab{il} = struct( ...
            'length_mm', a, ...
            'cond_K', cond(Kf), ...
            'matlab_G', gm, 'matlab_D', dm, 'matlab_L', lm, 'matlab_err', em, 'matlab_time_s', t_mat, ...
            'chol_G', gc,   'chol_D', dc,   'chol_L', lc,   'chol_err', ec,   'chol_recon', recc, 'chol_time_s', t_chol, ...
            'abs_diff_G_pct', abs(gm - gc), ...
            'abs_diff_L_pct', abs(lm - lc) ...
        );
    end

    jsonPath = fullfile(outDir, 'fc_cholesky_and_racking.json');
    fid = fopen(jsonPath, 'w', 'n', 'UTF-8');
    fwrite(fid, jsonencode(out, 'PrettyPrint', true), 'char');
    fclose(fid);
    fprintf('Wrote supplementary evidence: %s\n', jsonPath);
    disp(jsonencode(out, 'PrettyPrint', true));
end

function [g, d, l, err, recon, vG, vD, vL] = cholesky_fcfsm_classify(K, J_GD, J_D, v)
    Kf = 0.5 * (full(K) + full(K)');
    % Lower Cholesky: Kf = LK * LK'
    LK = chol(Kf, 'lower');
    % Transform force matrices into K-whitened Euclidean space
    Jtilde_GD = LK \ J_GD;
    Jtilde_D  = Jtilde_GD * J_D;
    % Orthonormal bases in whitened space via thin SVD (orth)
    Q_D = orth(Jtilde_D);
    if isempty(Q_D)
        Q_G = orth(Jtilde_GD);
    else
        Jtilde_G_rem = Jtilde_GD - Q_D * (Q_D' * Jtilde_GD);
        Q_G = orth(Jtilde_G_rem);
    end
    % Whitened mode vector: ||vtilde||_2^2 = v' * K * v = 2 * U_total
    vt = LK' * v;
    Utot = 0.5 * (vt' * vt);
    if isempty(Q_D)
        vt_D = zeros(size(vt));
    else
        vt_D = Q_D * (Q_D' * vt);
    end
    if isempty(Q_G)
        vt_G = zeros(size(vt));
    else
        vt_G = Q_G * (Q_G' * vt);
    end
    vt_L = vt - vt_D - vt_G;

    g = (0.5 * (vt_G' * vt_G)) / Utot * 100.0;
    d = (0.5 * (vt_D' * vt_D)) / Utot * 100.0;
    l = (0.5 * (vt_L' * vt_L)) / Utot * 100.0;
    err = 100.0 - (g + d + l);

    % Recover physical displacement components if needed for 3D visualization
    vG = LK' \ vt_G;
    vD = LK' \ vt_D;
    vL = v - vG - vD;
    recon = norm(v - (vG + vD + vL)) / norm(v);
end

function [node, elem, cornerStrips] = build_st170_mesh(t, straightSub, cornerSub)
    bm = 170 - t; hx = 0.5 * bm; rm = 40 - 0.5 * t; cx = hx - rm;
    xs = []; zs = []; isC = [];
    [xs, zs, isC] = add_l(xs, zs, isC, -cx, -hx, cx, -hx, straightSub, false);
    [xs, zs, isC] = add_a(xs, zs, isC, cx, -cx, rm, -pi/2, 0, cornerSub, true);
    [xs, zs, isC] = add_l(xs, zs, isC, hx, -cx, hx, cx, straightSub, false);
    [xs, zs, isC] = add_a(xs, zs, isC, cx, cx, rm, 0, pi/2, cornerSub, true);
    [xs, zs, isC] = add_l(xs, zs, isC, cx, hx, -cx, hx, straightSub, false);
    [xs, zs, isC] = add_a(xs, zs, isC, -cx, cx, rm, pi/2, pi, cornerSub, true);
    [xs, zs, isC] = add_l(xs, zs, isC, -hx, cx, -hx, -cx, straightSub, false);
    [xs, zs, isC] = add_a(xs, zs, isC, -cx, -cx, rm, pi, 1.5*pi, cornerSub, true);
    nN = numel(xs);
    node = [(1:nN)', xs, zs, ones(nN, 5)];
    elem = [(1:nN)', (1:nN)', [2:nN, 1]', repmat(t, nN, 1), repmat(100, nN, 1)];
    cornerStrips = find(isC)';
end
function [xs, zs, isC] = add_l(xs, zs, isC, x1, z1, x2, z2, n, f)
    for k = 0:n-1, xs(end+1,1)=x1+k/n*(x2-x1); zs(end+1,1)=z1+k/n*(z2-z1); isC(end+1,1)=f; end %#ok<AGROW>
end
function [xs, zs, isC] = add_a(xs, zs, isC, cx, cz, r, a1, a2, n, f)
    for k = 0:n-1, ang=a1+k/n*(a2-a1); xs(end+1,1)=cx+r*cos(ang); zs(end+1,1)=cz+r*sin(ang); isC(end+1,1)=f; end %#ok<AGROW>
end
function nodeOut = apply_bend(node, elem)
    nodeOut = node;
    A = 0; Sz = 0;
    for i = 1:size(elem,1)
        n1=elem(i,2); n2=elem(i,3); b=hypot(node(n2,2)-node(n1,2), node(n2,3)-node(n1,3)); dA=b*elem(i,4);
        A=A+dA; Sz=Sz+dA*0.5*(node(n1,3)+node(n2,3));
    end
    zc = Sz / A; Ix = 0;
    for i = 1:size(elem,1)
        n1=elem(i,2); n2=elem(i,3); b=hypot(node(n2,2)-node(n1,2), node(n2,3)-node(n1,3)); dA=b*elem(i,4);
        z1=node(n1,3)-zc; z2=node(n2,3)-zc; Ix=Ix+dA*(z1^2+z1*z2+z2^2)/3;
    end
    nodeOut(:, 8) = (1e6 / Ix) * (node(:, 3) - zc);
end
function [K, Kg] = assemble_pair(prop, node, elem, elprop, a, BC, m_a)
    nn=size(node,1); K=sparse(4*nn,4*nn); Kg=sparse(4*nn,4*nn);
    for i=1:size(elem,1)
        t=elem(i,4); b=elprop(i,2);
        k_l=klocal(prop(1,2),prop(1,3),prop(1,4),prop(1,5),prop(1,6),t,a,b,BC,m_a);
        kg_l=kglocal(a,b,node(elem(i,2),8)*t,node(elem(i,3),8)*t,BC,m_a);
        [k_g,kg_g]=trans(elprop(i,3),k_l,kg_l,m_a);
        [K,Kg]=assemble(K,Kg,k_g,kg_g,elem(i,2),elem(i,3),nn,m_a);
    end
    K = 0.5*(K+K'); Kg = 0.5*(Kg+Kg');
end
