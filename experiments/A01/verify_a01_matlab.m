function verify_a01_matlab()
% VERIFY_A01_MATLAB Independent A-01 numerical verification script in MATLAB.
% Evaluates helpers/stresgen.m vs analysis/stresgen.m, yieldMP.m, cutwp_prop2.m,
% grosprop.m, MxxtoM11.m, and stress_to_action.m from read-only upstream cufsm-git
% across asymmetric C, asymmetric Z, shallow-wide Z (Ixx < Izz, Ixz < 0),
% closed square tube, rotated closed rectangular tube, and rigid-rotation invariance.
%
% Read-only upstream repository: D:/00-Code/cufsm-git
% Output artifact:               D:/00-Code/Animusphere-a01/experiments/A01/results_matlab.json

    scriptDir = fileparts(mfilename('fullpath'));
    upstreamRoot = 'D:/00-Code/cufsm-git';
    outPath = fullfile(scriptDir, 'results_matlab.json');

    origPath = path();
    cleanupObj = onCleanup(@() path(origPath)); %#ok<NASGU>

    % ------------------------------------------------------------------
    % 1. Environment, upstream hashes, and MATLAB path shadowing check
    % ------------------------------------------------------------------
    report = struct();
    report.generatedUtc = char(datetime('now', 'TimeZone', 'UTC', 'Format', 'yyyy-MM-dd''T''HH:mm:ss''Z'''));
    report.matlabVersion = version;
    report.architecture = computer('arch');
    report.upstreamRoot = upstreamRoot;

    auditFiles = { ...
        'analysis/stresgen.m', ...
        'helpers/stresgen.m', ...
        'analysis/yieldMP.m', ...
        'helpers/yieldMP.m', ...
        'analysis/cutwp_prop2.m', ...
        'helpers/cutwp_prop2.m', ...
        'helpers/grosprop.m', ...
        'helpers/MxxtoM11.m', ...
        'helpers/stress_to_action.m', ...
        'examples/batchcufsm5.m', ...
        'interface/plasticbuild.m', ...
        'interface/plasticbuild_cb.m' ...
    };
    fileHashes = struct();
    for k = 1:numel(auditFiles)
        rel = auditFiles{k};
        key = regexprep(rel, '[^a-zA-Z0-9]', '_');
        fileHashes.(key) = struct('relativePath', rel, 'sha256', sha256_file(fullfile(upstreamRoot, rel)));
    end
    report.upstreamFileHashes = fileHashes;

    % Check official batchcufsm5 / cufsm5 addpath order (analysis first, then helpers -> helpers prepended)
    restoredefaultpath();
    addpath(fullfile(upstreamRoot, 'analysis'));
    addpath(fullfile(upstreamRoot, 'helpers'));
    report.pathShadowing = struct();
    report.pathShadowing.officialOrder_stresgen = which('-all', 'stresgen');
    report.pathShadowing.officialOrder_yieldMP  = which('-all', 'yieldMP');
    report.pathShadowing.officialOrder_cutwp    = which('-all', 'cutwp_prop2');

    % Check reversed alphabetical order (as produced by addpath(genpath(...)))
    restoredefaultpath();
    addpath(fullfile(upstreamRoot, 'helpers'));
    addpath(fullfile(upstreamRoot, 'analysis'));
    report.pathShadowing.reversedOrder_stresgen = which('-all', 'stresgen');
    report.pathShadowing.reversedOrder_yieldMP  = which('-all', 'yieldMP');

    % Capture explicit function handles for both helpers/ and analysis/ implementations
    fnHelpers  = bind_dir_functions(fullfile(upstreamRoot, 'helpers'), ...
        {'stresgen', 'yieldMP', 'cutwp_prop2', 'grosprop', 'MxxtoM11', 'stress_to_action'});
    fnAnalysis = bind_dir_functions(fullfile(upstreamRoot, 'analysis'), ...
        {'stresgen', 'yieldMP', 'cutwp_prop2'});

    % Restore clean default path so only explicit handles are invoked below
    restoredefaultpath();

    % ------------------------------------------------------------------
    % 2. Build 5 test sections + 1 rigid-body rotated copy (+37 deg)
    % ------------------------------------------------------------------
    sections = build_sections();
    sectionResults = cell(1, numel(sections));

    for sIdx = 1:numel(sections)
        sec = sections{sIdx};
        res = evaluate_section(sec, fnHelpers, fnAnalysis);
        sectionResults{sIdx} = res;
    end
    report.sections = sectionResults;

    % ------------------------------------------------------------------
    % 3. Special diagnostic checks:
    %    (a) Square closed tube 1-ULP perturbation on cutwp_prop2 theta
    %    (b) MxxtoM11 restrained singularity at theta = +90 deg (Ixx < Izz, Ixz = 0)
    % ------------------------------------------------------------------
    report.specialChecks = run_special_checks(fnHelpers);

    % ------------------------------------------------------------------
    % 4. Write JSON output
    % ------------------------------------------------------------------
    jsonText = jsonencode(report, 'PrettyPrint', true);
    fid = fopen(outPath, 'w', 'n', 'UTF-8');
    if fid < 0
        error('Failed to open output file: %s', outPath);
    end
    fprintf(fid, '%s\n', jsonText);
    fclose(fid);
    fprintf('MATLAB A-01 verification complete. Wrote: %s\n', outPath);
end

function handles = bind_dir_functions(dirPath, names)
    prevDir = pwd();
    c = onCleanup(@() cd(prevDir)); %#ok<NASGU>
    cd(dirPath);
    handles = struct();
    for k = 1:numel(names)
        nm = names{k};
        handles.(nm) = str2func(nm);
    end
end

function h = sha256_file(filePath)
    cmd = sprintf('certutil -hashfile "%s" SHA256', strrep(filePath, '/', '\'));
    [status, out] = system(cmd);
    if status ~= 0
        error('certutil SHA256 failed for %s: %s', filePath, out);
    end
    lines = strtrim(splitlines(out));
    hexLine = '';
    for k = 1:numel(lines)
        cand = regexprep(lines{k}, '\s+', '');
        if numel(cand) == 64 && ~isempty(regexp(cand, '^[0-9a-fA-F]{64}$', 'once'))
            hexLine = lower(cand);
            break;
        end
    end
    if isempty(hexLine)
        error('Could not parse SHA-256 from certutil output for %s', filePath);
    end
    h = hexLine;
end

function sections = build_sections()
    % 1) Asymmetric unequal-flange lipped C-section (Ixx > Izz, Ixz > 0, theta < 0)
    %    Bottom lip (50,15)->(50,0), bottom flange (50,0)->(0,0), web (0,0)->(0,200),
    %    top flange (0,200)->(90,200), top lip (90,200)->(90,170), t = 2 mm
    ptsC = [ ...
        50,  15; ...
        50,  7.5; ...
        50,   0; ...
        25,   0; ...
         0,   0; ...
         0, 100; ...
         0, 200; ...
        45, 200; ...
        90, 200; ...
        90, 185; ...
        90, 170 ...
    ];
    secC = make_chain_section('AsymmetricC_200x90x50x2', 'Open', ptsC, 2.0, false);

    % 2) Asymmetric unequal-flange lipped Z-section (exact match to Task C derived_asymmetric_z_a01)
    ptsZ = [ ...
       -60,  20; ...
       -60,  10; ...
       -60,   0; ...
       -30,   0; ...
         0,   0; ...
         0, 100; ...
         0, 200; ...
        40, 200; ...
        80, 200; ...
        80, 187.5; ...
        80, 175 ...
    ];
    secZ = make_chain_section('AsymmetricZ_200x80x60x2', 'Open', ptsZ, 2.0, false);

    % 3) Shallow wide asymmetric Z-section (Ixx < Izz, Ixz < 0 -> theta in (45 deg, 90 deg))
    %    Bottom flange goes to +x (160 mm), top flange goes to -x (-100 mm), web height 80 mm
    ptsShallowZ = [ ...
       160,  20; ...
       160,   0; ...
        80,   0; ...
         0,   0; ...
         0,  40; ...
         0,  80; ...
       -50,  80; ...
      -100,  80; ...
      -100,  65 ...
    ];
    secShallowZ = make_chain_section('ShallowAsymmetricZ_80x160x100x2', 'Open', ptsShallowZ, 2.0, false);

    % 4) Closed square tube 166x166 midline, t = 4 mm (outer 170x170x4, Ixx == Izz, Ixz == 0)
    %    2 elements per side (8 nodes, 8 elements) matching derived_closed_box
    ptsSq = [ ...
         0,   0; ...
        83,   0; ...
       166,   0; ...
       166,  83; ...
       166, 166; ...
        83, 166; ...
         0, 166; ...
         0,  83 ...
    ];
    secSq = make_chain_section('ClosedSquareTube_166x166x4', 'ClosedSingleLoop', ptsSq, 4.0, true);

    % 5) Closed rectangular tube 200 (height) x 100 (width) midline, t = 4 mm, rotated +30 deg CCW
    ptsRect0 = [ ...
       -50, -100; ...
         0, -100; ...
        50, -100; ...
        50,    0; ...
        50,  100; ...
         0,  100; ...
       -50,  100; ...
       -50,    0 ...
    ];
    phiRect = 30 * pi / 180;
    Rrect = [cos(phiRect), -sin(phiRect); sin(phiRect), cos(phiRect)];
    ptsRectRot = (Rrect * ptsRect0')';
    secRectRot = make_chain_section('ClosedRectTube_200x100x4_Rot30deg', 'ClosedSingleLoop', ptsRectRot, 4.0, true);

    % 6) Rigid-body rotation (+37 deg CCW) of AsymmetricC_200x90x50x2
    phiRot = 37 * pi / 180;
    R37 = [cos(phiRot), -sin(phiRot); sin(phiRot), cos(phiRot)];
    ptsCRot = (R37 * ptsC')';
    secCRot = make_chain_section('AsymmetricC_200x90x50x2_Rot37deg', 'Open', ptsCRot, 2.0, false);

    sections = {secC, secZ, secShallowZ, secSq, secRectRot, secCRot};
end

function sec = make_chain_section(name, topo, pts, t, isClosed)
    n = size(pts, 1);
    node = zeros(n, 8);
    node(:, 1) = (1:n)';
    node(:, 2:3) = pts;
    node(:, 4:7) = 1;
    node(:, 8) = 0;

    if isClosed
        ne = n;
        elem = zeros(ne, 5);
        for i = 1:ne
            j = mod(i, n) + 1;
            elem(i, :) = [i, i, j, t, 100];
        end
    else
        ne = n - 1;
        elem = zeros(ne, 5);
        for i = 1:ne
            elem(i, :) = [i, i, i + 1, t, 100];
        end
    end

    sec = struct();
    sec.name = name;
    sec.topology = topo;
    sec.thicknessMm = t;
    sec.node = node;
    sec.elem = elem;
end

function res = evaluate_section(sec, fnHelpers, fnAnalysis)
    node = sec.node;
    elem = sec.elem;

    % Compute properties with helpers/cutwp_prop2, analysis/cutwp_prop2, and helpers/grosprop
    [Ah, xh, zh, Ixxh, Izzh, Ixzh, thh, I11h, I22h, Jh, Xsh, Ysh, Cwh, B1h, B2h, wh] = ...
        fnHelpers.cutwp_prop2(node(:, 2:3), elem(:, 2:4));
    [Aa, xa, za, Ixxa, Izza, Ixza, tha, I11a, I22a, Ja, Xsa, Ysa, Cwa, B1a, B2a, wa] = ...
        fnAnalysis.cutwp_prop2(node(:, 2:3), elem(:, 2:4));
    [Ag, xg, zg, Ixxg, Izzg, Ixzg, thgDeg, I11g, I22g] = fnHelpers.grosprop(node, elem);

    thDeg = thh * 180 / pi;

    res = struct();
    res.name = sec.name;
    res.topology = sec.topology;
    res.node = node;
    res.elem = elem;
    res.propertiesHelpers = pack_props(Ah, xh, zh, Ixxh, Izzh, Ixzh, thh, thDeg, I11h, I22h, Jh, Xsh, Ysh, Cwh, B1h, B2h, wh);
    res.propertiesAnalysis = pack_props(Aa, xa, za, Ixxa, Izza, Ixza, tha, tha*180/pi, I11a, I22a, Ja, Xsa, Ysa, Cwa, B1a, B2a, wa);
    res.propertiesGrosprop = struct( ...
        'A', Ag, 'xcg', xg, 'zcg', zg, 'Ixx', Ixxg, 'Izz', Izzg, 'Ixz', Ixzg, ...
        'thetaDeg', thgDeg, 'I11', I11g, 'I22', I22g);

    % Yield moments (fy = 345 MPa): helpers vs analysis (deg) and helpers (raw rad bug)
    fy = 345.0;
    [Py_h, Mxx_yh, Mzz_yh, M11_yh, M22_yh] = fnHelpers.yieldMP(node, fy, Ah, xh, zh, Ixxh, Izzh, Ixzh, thDeg, I11h, I22h, 1);
    [Py_a, Mxx_ya, Mzz_ya, M11_ya, M22_ya] = fnAnalysis.yieldMP(node, fy, Ah, xh, zh, Ixxh, Izzh, Ixzh, thDeg, I11h, I22h, 1);
    [Py_r, Mxx_yr, Mzz_yr, M11_yr, M22_yr] = fnHelpers.yieldMP(node, fy, Ah, xh, zh, Ixxh, Izzh, Ixzh, thh,   I11h, I22h, 1);
    res.yieldMP = struct( ...
        'fy', fy, ...
        'helpersDeg', struct('Py', Py_h, 'Mxx_y', Mxx_yh, 'Mzz_y', Mzz_yh, 'M11_y', M11_yh, 'M22_y', M22_yh), ...
        'analysisDeg', struct('Py', Py_a, 'Mxx_y', Mxx_ya, 'Mzz_y', Mzz_ya, 'M11_y', M11_ya, 'M22_y', M22_ya), ...
        'helpersRawRadBug', struct('Py', Py_r, 'Mxx_y', Mxx_yr, 'Mzz_y', Mzz_yr, 'M11_y', M11_yr, 'M22_y', M22_yr));

    % MxxtoM11 conversion for biaxial load (Mxx=+1.2e6, Mzz=-0.5e6)
    MxxB = 1.2e6;
    MzzB = -0.5e6;
    [M11B_unr, M22B_unr] = fnHelpers.MxxtoM11(MxxB, MzzB, Ixxh, Izzh, Ixzh, thDeg, I11h, I22h, 0);
    [M11B_res, M22B_res] = fnHelpers.MxxtoM11(MxxB, MzzB, Ixxh, Izzh, Ixzh, thDeg, I11h, I22h, 1);
    res.mxxToM11Biaxial = struct( ...
        'Mxx', MxxB, 'Mzz', MzzB, ...
        'unrestrained', struct('M11', M11B_unr, 'M22', M22B_unr), ...
        'restrained',   struct('M11', M11B_res, 'M22', M22B_res));

    % Define load cases
    cases = { ...
        struct('id', 'axial_N',               'P', 1.0e5, 'Mxx', 0,     'Mzz', 0,      'M11', 0,        'M22', 0,        'unsymm', 1, 'thArg', thDeg, 'thUnit', 'deg'), ...
        struct('id', 'geom_Mxx_unrestrained', 'P', 0,     'Mxx', 1.0e6, 'Mzz', 0,      'M11', 0,        'M22', 0,        'unsymm', 1, 'thArg', thDeg, 'thUnit', 'deg'), ...
        struct('id', 'geom_Mxx_restrained',   'P', 0,     'Mxx', 1.0e6, 'Mzz', 0,      'M11', 0,        'M22', 0,        'unsymm', 0, 'thArg', thDeg, 'thUnit', 'deg'), ...
        struct('id', 'geom_Mzz_unrestrained', 'P', 0,     'Mxx', 0,     'Mzz', 1.0e6,  'M11', 0,        'M22', 0,        'unsymm', 1, 'thArg', thDeg, 'thUnit', 'deg'), ...
        struct('id', 'geom_Mzz_restrained',   'P', 0,     'Mxx', 0,     'Mzz', 1.0e6,  'M11', 0,        'M22', 0,        'unsymm', 0, 'thArg', thDeg, 'thUnit', 'deg'), ...
        struct('id', 'prin_M11_deg',          'P', 0,     'Mxx', 0,     'Mzz', 0,      'M11', 1.0e6,    'M22', 0,        'unsymm', 1, 'thArg', thDeg, 'thUnit', 'deg'), ...
        struct('id', 'prin_M22_deg',          'P', 0,     'Mxx', 0,     'Mzz', 0,      'M11', 0,        'M22', 1.0e6,    'unsymm', 1, 'thArg', thDeg, 'thUnit', 'deg'), ...
        struct('id', 'prin_M11_rawRadBug',    'P', 0,     'Mxx', 0,     'Mzz', 0,      'M11', 1.0e6,    'M22', 0,        'unsymm', 1, 'thArg', thh,   'thUnit', 'rad_as_deg'), ...
        struct('id', 'biaxial_geom',          'P', 0,     'Mxx', MxxB,  'Mzz', MzzB,   'M11', 0,        'M22', 0,        'unsymm', 1, 'thArg', thDeg, 'thUnit', 'deg'), ...
        struct('id', 'biaxial_prin_equiv',    'P', 0,     'Mxx', 0,     'Mzz', 0,      'M11', M11B_unr, 'M22', M22B_unr, 'unsymm', 1, 'thArg', thDeg, 'thUnit', 'deg'), ...
        struct('id', 'combined_geom',         'P', 8.0e4, 'Mxx', MxxB,  'Mzz', MzzB,   'M11', 0,        'M22', 0,        'unsymm', 1, 'thArg', thDeg, 'thUnit', 'deg'), ...
        struct('id', 'combined_prin_equiv',   'P', 8.0e4, 'Mxx', 0,     'Mzz', 0,      'M11', M11B_unr, 'M22', M22B_unr, 'unsymm', 1, 'thArg', thDeg, 'thUnit', 'deg') ...
    };

    caseResults = cell(1, numel(cases));
    for cIdx = 1:numel(cases)
        lc = cases{cIdx};
        nH = fnHelpers.stresgen(node, lc.P, lc.Mxx, lc.Mzz, lc.M11, lc.M22, Ah, xh, zh, Ixxh, Izzh, Ixzh, lc.thArg, I11h, I22h, lc.unsymm);
        nA = fnAnalysis.stresgen(node, lc.P, lc.Mxx, lc.Mzz, lc.M11, lc.M22, Ah, xh, zh, Ixxh, Izzh, Ixzh, lc.thArg, I11h, I22h, lc.unsymm);

        sH = nH(:, 8);
        sA = nA(:, 8);

        backH = integrate_gauss5_midline(node, elem, sH, xh, zh, thh);
        backA = integrate_gauss5_midline(node, elem, sA, xh, zh, thh);

        item = struct();
        item.caseId = lc.id;
        item.applied = struct('P', lc.P, 'Mxx', lc.Mxx, 'Mzz', lc.Mzz, 'M11', lc.M11, 'M22', lc.M22, 'unsymm', lc.unsymm, 'thetapArg', lc.thArg, 'thetapUnit', lc.thUnit);
        item.helpersStress = sH';
        item.analysisStress = sA';
        item.maxAbsDiffHelpersVsAnalysis = max(abs(sH - sA));
        item.helpersBackCalcGauss5 = backH;
        item.analysisBackCalcGauss5 = backA;

        % For open sections (finite Cw), also check helpers/stress_to_action
        if isfinite(Cwh) && Cwh > 0 && ~any(isnan(wh))
            [~, P_sh, M11_sh, M22_sh, B_sh, err_sh] = evalc('fnHelpers.stress_to_action(nH, xh, zh, thDeg, Ah, I11h, I22h, wh, Cwh)');
            [~, P_sa, M11_sa, M22_sa, B_sa, err_sa] = evalc('fnHelpers.stress_to_action(nA, xh, zh, thDeg, Ah, I11h, I22h, wh, Cwh)');
            item.stressToActionHelpers  = struct('P', P_sh, 'M11', M11_sh, 'M22', M22_sh, 'B', B_sh, 'err', err_sh);
            item.stressToActionAnalysis = struct('P', P_sa, 'M11', M11_sa, 'M22', M22_sa, 'B', B_sa, 'err', err_sa);
        end

        caseResults{cIdx} = item;
    end
    res.loadCases = caseResults;
end

function p = pack_props(A, xc, zc, Ixx, Izz, Ixz, thRad, thDeg, I11, I22, J, Xs, Ys, Cw, B1, B2, w)
    p = struct();
    p.A = A;
    p.xcg = xc;
    p.zcg = zc;
    p.Ixx = Ixx;
    p.Izz = Izz;
    p.Ixz = Ixz;
    p.thetaRad = thRad;
    p.thetaDeg = thDeg;
    p.I11 = I11;
    p.I22 = I22;
    p.J = J;
    p.XsIsNaN = isnan(Xs);
    p.YsIsNaN = isnan(Ys);
    p.CwIsNaN = isnan(Cw);
    if ~isnan(Xs), p.Xs = Xs; end
    if ~isnan(Ys), p.Ys = Ys; end
    if ~isnan(Cw), p.Cw = Cw; end
    if ~isnan(B1), p.B1 = B1; end
    if ~isnan(B2), p.B2 = B2; end
    p.wHasNaN = any(isnan(w));
end

function back = integrate_gauss5_midline(node, elem, stress, xc, zc, thRad)
    % 5-point Gauss-Legendre on [0, 1]
    xi = 0.5 * (1 + [-0.9061798459386640, -0.5384693101056831, 0.0, 0.5384693101056831, 0.9061798459386640]);
    wi = 0.5 * [0.2369268850561891, 0.4786286704993665, 0.5688888888888889, 0.4786286704993665, 0.2369268850561891];

    c = cos(thRad);
    s = sin(thRad);
    P = 0; Mxx = 0; Mzz = 0; M11 = 0; M22 = 0;

    for e = 1:size(elem, 1)
        u = elem(e, 2);
        v = elem(e, 3);
        t = elem(e, 4);
        x1 = node(u, 2) - xc; z1 = node(u, 3) - zc; s1 = stress(u);
        x2 = node(v, 2) - xc; z2 = node(v, 3) - zc; s2 = stress(v);
        L = hypot(x2 - x1, z2 - z1);
        dA_tot = L * t;

        for q = 1:numel(xi)
            rq = xi(q);
            wq = wi(q) * dA_tot;
            xq = (1 - rq) * x1 + rq * x2;
            zq = (1 - rq) * z1 + rq * z2;
            sq = (1 - rq) * s1 + rq * s2;

            x1p =  c * xq + s * zq;
            z2p = -s * xq + c * zq;

            P   = P   + sq * wq;
            Mxx = Mxx + sq * zq * wq;
            Mzz = Mzz - sq * xq * wq;
            M11 = M11 + sq * z2p * wq;
            M22 = M22 - sq * x1p * wq;
        end
    end

    back = struct('P', P, 'Mxx', Mxx, 'Mzz', Mzz, 'M11', M11, 'M22', M22);
end

function sc = run_special_checks(fnHelpers)
    sc = struct();

    % (a) Square closed tube 1-ULP perturbation sensitivity on theta
    ptsSqBase = [0 0; 83 0; 166 0; 166 83; 166 166; 83 166; 0 166; 0 83];
    elemSq = [(1:8)', (1:8)', [2:8, 1]', 4.0*ones(8,1)];

    [~, ~, ~, Ixx0, Izz0, Ixz0, th0] = fnHelpers.cutwp_prop2(ptsSqBase, elemSq(:, 2:4));

    ptsSqPertX = ptsSqBase;
    ptsSqPertX(3:5, 1) = ptsSqPertX(3:5, 1) + 1e-12; % +1e-12 mm wider in x -> Izz slightly > Ixx
    [~, ~, ~, Ixx1, Izz1, Ixz1, th1] = fnHelpers.cutwp_prop2(ptsSqPertX, elemSq(:, 2:4));

    ptsSqPertZ = ptsSqBase;
    ptsSqPertZ(5:7, 2) = ptsSqPertZ(5:7, 2) + 1e-12; % +1e-12 mm taller in z -> Ixx slightly > Izz
    [~, ~, ~, Ixx2, Izz2, Ixz2, th2] = fnHelpers.cutwp_prop2(ptsSqPertZ, elemSq(:, 2:4));

    sc.squareTubeThetaSensitivity = struct( ...
        'exact',  struct('Ixx', Ixx0, 'Izz', Izz0, 'Ixz', Ixz0, 'thetaDeg', th0*180/pi), ...
        'plus1e12mmX', struct('Ixx', Ixx1, 'Izz', Izz1, 'Ixz', Ixz1, 'thetaDeg', th1*180/pi), ...
        'plus1e12mmZ', struct('Ixx', Ixx2, 'Izz', Izz2, 'Ixz', Ixz2, 'thetaDeg', th2*180/pi));

    % (b) MxxtoM11 restrained branch singularity at theta = 90 deg (wide flat symmetric box: Ixx < Izz, Ixz = 0)
    %     Width 200 mm, height 100 mm, t = 4 mm -> Ixx < Izz, Ixz = 0, theta = +90 deg
    ptsWide = [-100 -50; 0 -50; 100 -50; 100 0; 100 50; 0 50; -100 50; -100 0];
    [~, ~, ~, IxxW, IzzW, IxzW, thW, I11W, I22W] = fnHelpers.cutwp_prop2(ptsWide, elemSq(:, 2:4));
    [M11_unr, M22_unr] = fnHelpers.MxxtoM11(1e6, 0, IxxW, IzzW, IxzW, thW*180/pi, I11W, I22W, 0);
    [M11_res, M22_res] = fnHelpers.MxxtoM11(1e6, 0, IxxW, IzzW, IxzW, thW*180/pi, I11W, I22W, 1);
    sc.mxxToM11At90Deg = struct( ...
        'Ixx', IxxW, 'Izz', IzzW, 'Ixz', IxzW, 'thetaDeg', thW*180/pi, 'I11', I11W, 'I22', I22W, ...
        'unrestrainedMxx1e6', struct('M11', M11_unr, 'M22', M22_unr), ...
        'restrainedMxx1e6',   struct('M11', M11_res, 'M22', M22_res));
end
