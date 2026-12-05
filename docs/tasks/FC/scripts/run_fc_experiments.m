function run_fc_experiments(outDir)
%RUN_FC_EXPERIMENTS Reproducible MATLAB numerical experiments for Animusphere Task FC.
%   Reads D:/00-Code/cufsm-git (pinned ab449cef8d05bb489df591d2e5b4e74571a793f5) strictly
%   read-only and writes structured JSON/CSV evidence into outDir (under docs/tasks/FC/evidence/).
%
%   Usage (headless):
%       matlab -batch "addpath('D:/00-Code/Animusphere-fc/docs/tasks/FC/scripts'); run_fc_experiments('D:/00-Code/Animusphere-fc/docs/tasks/FC/evidence')"

    if nargin < 1 || isempty(outDir)
        scriptDir = fileparts(mfilename('fullpath'));
        outDir = fullfile(fileparts(scriptDir), 'evidence');
    end
    if ~exist(outDir, 'dir')
        mkdir(outDir);
    end

    % Deterministic environment settings
    prevThreads = maxNumCompThreads(1);
    cleanupThreads = onCleanup(@() maxNumCompThreads(prevThreads));
    rng(0, 'twister');

    pathCUFSM = 'D:/00-Code/cufsm-git';
    addpath(pathCUFSM);
    addpath(fullfile(pathCUFSM, 'analysis'));
    addpath(fullfile(pathCUFSM, 'analysis', 'cFSM'));
    addpath(fullfile(pathCUFSM, 'analysis', 'vectorized'));
    addpath(fullfile(pathCUFSM, 'analysis', 'fcFSM'));
    addpath(fullfile(pathCUFSM, 'cutwp'));
    addpath(fullfile(pathCUFSM, 'helpers'));

    fprintf('=== Animusphere Task FC MATLAB Experiment Suite ===\n');
    fprintf('MATLAB Version : %s\n', version);
    fprintf('Computer       : %s\n', computer);
    fprintf('Threads        : %d\n', maxNumCompThreads);
    fprintf('Output Dir     : %s\n\n', outDir);

    meta = struct();
    meta.timestamp_utc = char(datetime('now', 'TimeZone', 'UTC', 'Format', 'yyyy-MM-dd''T''HH:mm:ss''Z'''));
    meta.matlab_version = version;
    meta.computer = computer;
    meta.max_num_comp_threads = maxNumCompThreads;
    meta.rng_seed = 0;
    meta.cufsm_root = pathCUFSM;
    meta.upstream_hashes = struct( ...
        'stripmain_fcFSM', sha256_file(fullfile(pathCUFSM, 'analysis', 'fcFSM', 'stripmain_fcFSM.m')), ...
        'SecAnal_fcFSM',   sha256_file(fullfile(pathCUFSM, 'analysis', 'fcFSM', 'SecAnal_fcFSM.m')), ...
        'base_column',     sha256_file(fullfile(pathCUFSM, 'analysis', 'cFSM', 'base_column.m')), ...
        'classify',        sha256_file(fullfile(pathCUFSM, 'analysis', 'cFSM', 'classify.m')), ...
        'mode_class',      sha256_file(fullfile(pathCUFSM, 'analysis', 'cFSM', 'mode_class.m')) ...
    );

    results = struct();
    results.metadata = meta;

    %% ========================================================================
    %  GROUP A: Official MATLAB fcFSM Examples (read-only load + direct call)
    %  ========================================================================
    fprintf('--- Group A: Official fcFSM Reference Examples ---\n');
    results.groupA = struct();

    % A1: Open sharp-corner lipped channel C_120X80X15X1 (compare fcFSM vs traditional cFSM)
    [prop, node, elem, ~, BC, ~, springs, constraints, neigs, cornerStrips] = load_official_example(pathCUFSM, 'C_120X80X15X1');
    a1_lengths = [60, 100, 300, 600, 1200, 3000, 6000];
    a1_m = repmat({1}, 1, numel(a1_lengths));
    results.groupA.A1_C120_sharp_fcfsm = run_direct_and_diag('A1_C120_sharp', prop, node, elem, a1_lengths, springs, constraints, BC, a1_m, 6, cornerStrips, true);

    % A2: Open rounded-corner lipped channel C_120X80X15X1_CurvedConer (cornerStrips vs empty)
    [prop2, node2, elem2, ~, BC2, ~, springs2, constraints2, ~, cornerStrips2] = load_official_example(pathCUFSM, 'C_120X80X15X1_CurvedConer');
    a2_lengths = [100, 600, 3000];
    a2_m = repmat({1}, 1, numel(a2_lengths));
    results.groupA.A2_C120_curved_with_corners = run_direct_and_diag('A2_C120_curved_with_corners', prop2, node2, elem2, a2_lengths, springs2, constraints2, BC2, a2_m, 6, cornerStrips2, false);
    results.groupA.A2_C120_curved_no_corners   = run_direct_and_diag('A2_C120_curved_no_corners',   prop2, node2, elem2, a2_lengths, springs2, constraints2, BC2, a2_m, 6, [], false);

    % A3: Official S-C example C_120X80X15X1_B.C.=S-C (m=1 official vs m=1:5 multi-term)
    [prop3, node3, elem3, ~, BC3, ~, springs3, constraints3, ~, cornerStrips3] = load_official_example(pathCUFSM, 'C_120X80X15X1_B.C.=S-C');
    results.groupA.A3_C120_SC_m1   = run_direct_and_diag('A3_C120_SC_m1',   prop3, node3, elem3, [600, 3000], springs3, constraints3, BC3, {1, 1}, 6, cornerStrips3, false);
    results.groupA.A3_C120_SC_m1_5 = run_direct_and_diag('A3_C120_SC_m1_5', prop3, node3, elem3, [600, 3000], springs3, constraints3, BC3, {1:5, 1:5}, 6, cornerStrips3, false);

    % A4: Official closed circular tube CircularTube_D100X1
    [prop4, node4, elem4, ~, BC4, ~, springs4, constraints4, ~, cornerStrips4] = load_official_example(pathCUFSM, 'CircularTube_D100X1');
    a4_lengths = [20, 100, 500, 1500, 3000];
    a4_m = repmat({1}, 1, numel(a4_lengths));
    results.groupA.A4_CircularTube_D100X1 = run_direct_and_diag('A4_CircularTube_D100X1', prop4, node4, elem4, a4_lengths, springs4, constraints4, BC4, a4_m, 6, cornerStrips4, false);

    % A5: Official constrained + multi-term example C_120X80X15X1_m=1to5_N5Uz=0_N7Ux=N15Uz
    [prop5, node5, elem5, ~, BC5, ~, springs5, constraints5, ~, cornerStrips5] = load_official_example(pathCUFSM, 'C_120X80X15X1_m=1to5_N5Uz=0_N7Ux=N15Uz');
    results.groupA.A5_C120_constrained_m1_5 = run_direct_and_diag('A5_C120_constrained_m1_5', prop5, node5, elem5, [600, 3000], springs5, constraints5, BC5, {1:5, 1:5}, 6, cornerStrips5, false);

    %% ========================================================================
    %  GROUP B: Sharp-Corner Closed Rectangular & Square Hollow Sections
    %  ========================================================================
    fprintf('\n--- Group B: Sharp-Corner Closed RHS/SHS ---\n');
    results.groupB = struct();
    propSteel = [100, 210000, 210000, 0.3, 0.3, 210000/(2*(1+0.3))];

    % B1: Square box 170x170x4 mm (4 strips/side -> 16 nodes, 16 strips, nPlate=4)
    [nodeSq, elemSq, ~] = build_closed_tube_mesh(170, 170, 4.0, 0.0, 4, 0);
    nodeSqAx = apply_centroidal_stress(nodeSq, elemSq, 'axial_1mpa');
    nodeSqMx = apply_centroidal_stress(nodeSq, elemSq, 'pure_bending_1knm');
    b_lengths = [50, 100, 170, 300, 600, 1500, 3000, 6000, 9000];
    b_m = repmat({1}, 1, numel(b_lengths));
    results.groupB.B1_SHS170x170x4_axial = run_direct_and_diag('B1_SHS170x170x4_axial', propSteel, nodeSqAx, elemSq, b_lengths, 0, 0, 'S-S', b_m, 6, [], false);
    results.groupB.B1_SHS170x170x4_bend  = run_direct_and_diag('B1_SHS170x170x4_bend',  propSteel, nodeSqMx, elemSq, b_lengths, 0, 0, 'S-S', b_m, 6, [], false);

    % B2: Rectangular box 200x100x4 mm (4 strips/side -> 16 nodes, 16 strips, nPlate=4)
    [nodeRect, elemRect, ~] = build_closed_tube_mesh(100, 200, 4.0, 0.0, 4, 0);
    nodeRectAx = apply_centroidal_stress(nodeRect, elemRect, 'axial_1mpa');
    nodeRectMx = apply_centroidal_stress(nodeRect, elemRect, 'pure_bending_1knm');
    results.groupB.B2_RHS100x200x4_axial = run_direct_and_diag('B2_RHS100x200x4_axial', propSteel, nodeRectAx, elemRect, b_lengths, 0, 0, 'S-S', b_m, 6, [], false);
    results.groupB.B2_RHS100x200x4_bend  = run_direct_and_diag('B2_RHS100x200x4_bend',  propSteel, nodeRectMx, elemRect, b_lengths, 0, 0, 'S-S', b_m, 6, [], false);

    %% ========================================================================
    %  GROUP C: ST170x170 R40 (Animusphere PresetSectionMeshGenerator midline mesh)
    %  ========================================================================
    fprintf('\n--- Group C: ST170x170 R40 Large-Corner-Radius Square Tube ---\n');
    results.groupC = struct();
    st_lengths = [50, 100, 170, 250, 400, 600, 1000, 2000, 3000, 6000, 9000];
    st_m = repmat({1}, 1, numel(st_lengths));

    % Default ST170 mesh: t=4.0 mm, straightSub=8, cornerSub=8 (64 nodes, 64 strips, 32 corner strips)
    [nodeST4, elemST4, cornerST4] = build_closed_tube_mesh(170, 170, 4.0, 40.0, 8, 8);
    nodeST4_ax   = apply_centroidal_stress(nodeST4, elemST4, 'axial_1mpa');
    nodeST4_mx   = apply_centroidal_stress(nodeST4, elemST4, 'pure_bending_1knm');
    nodeST4_comb = apply_centroidal_stress(nodeST4, elemST4, 'combined_r1');

    % C1: cornerStrips = cornerST4 (excluded from plates -> nPlate = 4)
    results.groupC.C1_ST170_t4_cornersExcl_axial = run_direct_and_diag('C1_ST170_t4_cornersExcl_axial', propSteel, nodeST4_ax,   elemST4, st_lengths, 0, 0, 'S-S', st_m, 6, cornerST4, false);
    results.groupC.C1_ST170_t4_cornersExcl_bend  = run_direct_and_diag('C1_ST170_t4_cornersExcl_bend',  propSteel, nodeST4_mx,   elemST4, st_lengths, 0, 0, 'S-S', st_m, 6, cornerST4, false);
    results.groupC.C1_ST170_t4_cornersExcl_comb  = run_direct_and_diag('C1_ST170_t4_cornersExcl_comb',  propSteel, nodeST4_comb, elemST4, st_lengths, 0, 0, 'S-S', st_m, 6, cornerST4, false);

    % C2: cornerStrips = [] (unexcluded -> nPlate = 36, dim(D) = 33!)
    results.groupC.C2_ST170_t4_cornersIncl_axial = run_direct_and_diag('C2_ST170_t4_cornersIncl_axial', propSteel, nodeST4_ax, elemST4, st_lengths, 0, 0, 'S-S', st_m, 6, [], false);
    results.groupC.C2_ST170_t4_cornersIncl_bend  = run_direct_and_diag('C2_ST170_t4_cornersIncl_bend',  propSteel, nodeST4_mx, elemST4, st_lengths, 0, 0, 'S-S', st_m, 6, [], false);

    % C3: Thickness range check (t=2.0 and t=6.0 mm) + corner refinement (4x4, 8x8, 12x12) at representative lengths
    rep_lengths = [100, 170, 600, 3000, 9000];
    rep_m = repmat({1}, 1, numel(rep_lengths));
    [nodeST2, elemST2, cornerST2] = build_closed_tube_mesh(170, 170, 2.0, 40.0, 8, 8);
    [nodeST6, elemST6, cornerST6] = build_closed_tube_mesh(170, 170, 6.0, 40.0, 8, 8);
    results.groupC.C3_ST170_t2_bend  = run_direct_and_diag('C3_ST170_t2_bend',  propSteel, apply_centroidal_stress(nodeST2, elemST2, 'pure_bending_1knm'), elemST2, rep_lengths, 0, 0, 'S-S', rep_m, 6, cornerST2, false);
    results.groupC.C3_ST170_t6_bend  = run_direct_and_diag('C3_ST170_t6_bend',  propSteel, apply_centroidal_stress(nodeST6, elemST6, 'pure_bending_1knm'), elemST6, rep_lengths, 0, 0, 'S-S', rep_m, 6, cornerST6, false);

    [nodeST4_4,  elemST4_4,  cornerST4_4]  = build_closed_tube_mesh(170, 170, 4.0, 40.0, 4, 4);
    [nodeST4_12, elemST4_12, cornerST4_12] = build_closed_tube_mesh(170, 170, 4.0, 40.0, 12, 12);
    results.groupC.C3_ST170_t4_mesh4x4_excl   = run_direct_and_diag('C3_ST170_t4_mesh4x4_excl',   propSteel, apply_centroidal_stress(nodeST4_4,  elemST4_4,  'axial_1mpa'), elemST4_4,  [170, 3000, 9000], 0, 0, 'S-S', {1,1,1}, 6, cornerST4_4,  false);
    results.groupC.C3_ST170_t4_mesh4x4_incl   = run_direct_and_diag('C3_ST170_t4_mesh4x4_incl',   propSteel, apply_centroidal_stress(nodeST4_4,  elemST4_4,  'axial_1mpa'), elemST4_4,  [170, 3000, 9000], 0, 0, 'S-S', {1,1,1}, 6, [],           false);
    results.groupC.C3_ST170_t4_mesh12x12_excl = run_direct_and_diag('C3_ST170_t4_mesh12x12_excl', propSteel, apply_centroidal_stress(nodeST4_12, elemST4_12, 'axial_1mpa'), elemST4_12, [170, 3000, 9000], 0, 0, 'S-S', {1,1,1}, 6, cornerST4_12, false);
    results.groupC.C3_ST170_t4_mesh12x12_incl = run_direct_and_diag('C3_ST170_t4_mesh12x12_incl', propSteel, apply_centroidal_stress(nodeST4_12, elemST4_12, 'axial_1mpa'), elemST4_12, [170, 3000, 9000], 0, 0, 'S-S', {1,1,1}, 6, [],           false);

    %% ========================================================================
    %  GROUP D: Boundary Conditions (S-S, C-C, S-C) & Longitudinal Coupling on ST170
    %  ========================================================================
    fprintf('\n--- Group D: S-S / C-C / S-C & Longitudinal Coupling on ST170 ---\n');
    results.groupD = struct();
    % Use 4x4 mesh (32 nodes -> 128 DOF per term, so m=1:6 is 768 DOF - fast & exact!)
    nodeST4_4_ax = apply_centroidal_stress(nodeST4_4, elemST4_4, 'axial_1mpa');
    nodeST4_4_mx = apply_centroidal_stress(nodeST4_4, elemST4_4, 'pure_bending_1knm');
    bcList = {'S-S', 'C-C', 'S-C'};
    bcNames = {'SS', 'CC', 'SC'};
    for ib = 1:numel(bcList)
        bc = bcList{ib};
        bn = bcNames{ib};
        results.groupD.(sprintf('D_ST170_t4_%s_axial_m1_6', bn)) = run_direct_and_diag(sprintf('D_ST170_t4_%s_axial_m1_6', bn), propSteel, nodeST4_4_ax, elemST4_4, [3000, 6000, 9000], 0, 0, bc, {1:6, 1:6, 1:6}, 6, cornerST4_4, false);
        results.groupD.(sprintf('D_ST170_t4_%s_bend_m1_6',  bn)) = run_direct_and_diag(sprintf('D_ST170_t4_%s_bend_m1_6',  bn), propSteel, nodeST4_4_mx, elemST4_4, [3000, 6000, 9000], 0, 0, bc, {1:6, 1:6, 1:6}, 6, cornerST4_4, false);
    end
    % Also compare m=1:3 vs m=1:6 vs m=1:10 at L=3000 C-C & S-C axial
    results.groupD.D_ST170_t4_CC_L3000_m1_3  = run_direct_and_diag('D_ST170_t4_CC_L3000_m1_3',  propSteel, nodeST4_4_ax, elemST4_4, 3000, 0, 0, 'C-C', {1:3},  6, cornerST4_4, false);
    results.groupD.D_ST170_t4_CC_L3000_m1_10 = run_direct_and_diag('D_ST170_t4_CC_L3000_m1_10', propSteel, nodeST4_4_ax, elemST4_4, 3000, 0, 0, 'C-C', {1:10}, 6, cornerST4_4, false);
    results.groupD.D_ST170_t4_SC_L3000_m1_10 = run_direct_and_diag('D_ST170_t4_SC_L3000_m1_10', propSteel, nodeST4_4_ax, elemST4_4, 3000, 0, 0, 'S-C', {1:10}, 6, cornerST4_4, false);

    %% ========================================================================
    %  GROUP E: Pathological Probes & Counterexamples
    %  ========================================================================
    fprintf('\n--- Group E: Counterexamples & Edge-Case Probes ---\n');
    results.groupE = struct();

    % E1: Degenerate cluster rotation test (same-class vs mixed-class rotation invariance)
    results.groupE.E1_cluster_rotation = probe_cluster_rotation(propSteel, nodeST4_4_ax, elemST4_4, cornerST4_4);

    % E2: Traditional cFSM failure on closed square tube
    results.groupE.E2_traditional_cfsm_closed_failure = probe_traditional_cfsm_closed(propSteel, nodeSqAx, elemSq);

    % E3: Subspace degeneration (nPlate = 3 triangular closed tube -> dim(J_D) = 0 -> stripmain_fcFSM crash!)
    results.groupE.E3_triangle_dimD_zero = probe_triangle_dimD_zero(propSteel);

    % E4: Long-length conditioning degradation of MATLAB backslash vs exact K-projection (L = 3000, 9000, 15000, 30000 mm)
    results.groupE.E4_long_length_conditioning = run_direct_and_diag('E4_ST170_long_cond', propSteel, nodeST4_ax, elemST4, [3000, 9000, 15000, 30000], 0, 0, 'S-S', {1,1,1,1}, 6, cornerST4, false);

    % E5: Corner radius transition sweep (R = 0, 10, 20, 40, 60, 80 mm on 170x170x4 mm at a=170 and a=6000 mm)
    results.groupE.E5_radius_sweep = probe_radius_sweep(propSteel);

    %% ========================================================================
    %  Save JSON & Summary TSV
    %  ========================================================================
    jsonPath = fullfile(outDir, 'fc_experiments_results.json');
    resultsClean = sanitize_for_json(results);
    fid = fopen(jsonPath, 'w', 'n', 'UTF-8');
    fwrite(fid, jsonencode(resultsClean, 'PrettyPrint', true), 'char');
    fclose(fid);
    fprintf('\nWrote JSON evidence: %s\n', jsonPath);

    write_summary_tsv(resultsClean, fullfile(outDir, 'fc_experiments_summary.tsv'));
    fprintf('=== All FC experiments completed cleanly ===\n');
end

%% ============================================================================
%  Helper: Load official fcFSM example without writing anything to cufsm-git
%  ============================================================================
function [prop, node, elem, lengths, BC, m_all, springs, constraints, neigs, cornerStrips] = load_official_example(pathCUFSM, nameExample)
    curDir = pwd;
    exDir = fullfile(pathCUFSM, 'examples', 'fcFSM_examples', nameExample);
    cd(exDir);
    try
        [prop, node, elem, lengths, BC, m_all, springs, constraints, neigs, cornerStrips] = modelData(pathCUFSM);
    catch ME
        cd(curDir);
        rethrow(ME);
    end
    cd(curDir);
end

%% ============================================================================
%  Helper: Build closed tube midline mesh matching Animusphere PresetSectionMeshGenerator.cs
%  ============================================================================
function [node, elem, cornerStrips] = build_closed_tube_mesh(outerB, outerH, t, outerR, straightSub, cornerSub)
    bm = outerB - t;
    hm = outerH - t;
    hx = 0.5 * bm;
    hz = 0.5 * hm;

    xs = [];
    zs = [];
    isCorner = [];

    if outerR <= 0
        pts = [-hx, -hz; hx, -hz; hx, hz; -hx, hz];
        for seg = 1:4
            p1 = pts(seg, :);
            p2 = pts(mod(seg, 4) + 1, :);
            for k = 0:(straightSub - 1)
                frac = k / straightSub;
                xs(end+1, 1) = p1(1) + frac * (p2(1) - p1(1)); %#ok<AGROW>
                zs(end+1, 1) = p1(2) + frac * (p2(2) - p1(2)); %#ok<AGROW>
                isCorner(end+1, 1) = false; %#ok<AGROW>
            end
        end
    else
        rm = outerR - 0.5 * t;
        cx = hx - rm;
        cz = hz - rm;
        % 8 segments matching GenerateClosedTube CCW order
        % 1: flat-bottom (-cx,-hz)->(cx,-hz)
        [xs, zs, isCorner] = append_line(xs, zs, isCorner, -cx, -hz, cx, -hz, straightSub, false);
        % 2: corner-bottom-right
        [xs, zs, isCorner] = append_arc(xs, zs, isCorner, cx, -cz, rm, -pi/2, 0, cornerSub, true);
        % 3: flat-right (hx,-cz)->(hx,cz)
        [xs, zs, isCorner] = append_line(xs, zs, isCorner, hx, -cz, hx, cz, straightSub, false);
        % 4: corner-top-right
        [xs, zs, isCorner] = append_arc(xs, zs, isCorner, cx, cz, rm, 0, pi/2, cornerSub, true);
        % 5: flat-top (cx,hz)->(-cx,hz)
        [xs, zs, isCorner] = append_line(xs, zs, isCorner, cx, hz, -cx, hz, straightSub, false);
        % 6: corner-top-left
        [xs, zs, isCorner] = append_arc(xs, zs, isCorner, -cx, cz, rm, pi/2, pi, cornerSub, true);
        % 7: flat-left (-hx,cz)->(-hx,-cz)
        [xs, zs, isCorner] = append_line(xs, zs, isCorner, -hx, cz, -hx, -cz, straightSub, false);
        % 8: corner-bottom-left
        [xs, zs, isCorner] = append_arc(xs, zs, isCorner, -cx, -cz, rm, pi, 1.5*pi, cornerSub, true);
    end

    nNodes = numel(xs);
    node = [(1:nNodes)', xs, zs, ones(nNodes, 4), ones(nNodes, 1)];
    elem = [(1:nNodes)', (1:nNodes)', [2:nNodes, 1]', repmat(t, nNodes, 1), repmat(100, nNodes, 1)];
    cornerStrips = find(isCorner)';
end

function [xs, zs, isCorner] = append_line(xs, zs, isCorner, x1, z1, x2, z2, nSub, cornerFlag)
    for k = 0:(nSub - 1)
        frac = k / nSub;
        xs(end+1, 1) = x1 + frac * (x2 - x1); %#ok<AGROW>
        zs(end+1, 1) = z1 + frac * (z2 - z1); %#ok<AGROW>
        isCorner(end+1, 1) = cornerFlag; %#ok<AGROW>
    end
end

function [xs, zs, isCorner] = append_arc(xs, zs, isCorner, cx, cz, r, a1, a2, nSub, cornerFlag)
    for k = 0:(nSub - 1)
        ang = a1 + (k / nSub) * (a2 - a1);
        xs(end+1, 1) = cx + r * cos(ang); %#ok<AGROW>
        zs(end+1, 1) = cz + r * sin(ang); %#ok<AGROW>
        isCorner(end+1, 1) = cornerFlag; %#ok<AGROW>
    end
end

%% ============================================================================
%  Helper: Exact same-mesh centroidal geometric axis stress (matching Animusphere E)
%  ============================================================================
function nodeOut = apply_centroidal_stress(node, elem, modeName)
    nodeOut = node;
    nElem = size(elem, 1);
    A = 0; Sx = 0; Sz = 0;
    for i = 1:nElem
        n1 = elem(i, 2); n2 = elem(i, 3); t = elem(i, 4);
        x1 = node(n1, 2); z1 = node(n1, 3);
        x2 = node(n2, 2); z2 = node(n2, 3);
        b = hypot(x2 - x1, z2 - z1);
        dA = b * t;
        A = A + dA;
        Sx = Sx + dA * 0.5 * (x1 + x2);
        Sz = Sz + dA * 0.5 * (z1 + z2);
    end
    xc = Sx / A;
    zc = Sz / A;
    Ix = 0;
    for i = 1:nElem
        n1 = elem(i, 2); n2 = elem(i, 3); t = elem(i, 4);
        z1 = node(n1, 3) - zc;
        z2 = node(n2, 3) - zc;
        b = hypot(node(n2, 2) - node(n1, 2), node(n2, 3) - node(n1, 3));
        dA = b * t;
        Ix = Ix + dA * (z1^2 + z1*z2 + z2^2) / 3.0;
    end
    zRel = node(:, 3) - zc;
    if strcmp(modeName, 'axial_1mpa')
        nodeOut(:, 8) = 1.0;
    elseif strcmp(modeName, 'pure_bending_1knm')
        Mx = 1e6; % +1 kN*m = 1e6 N*mm, positive z in compression
        nodeOut(:, 8) = (Mx / Ix) * zRel;
    elseif strcmp(modeName, 'combined_r1')
        Mx = 1e6;
        sigBend = (Mx / Ix) * zRel;
        sigPeak = max(sigBend);
        nodeOut(:, 8) = sigBend + sigPeak; % r = 1.0 uniform compression + pure bending
    else
        error('Unknown stress mode: %s', modeName);
    end
end

%% ============================================================================
%  Core: Run unmodified stripmain_fcFSM AND full mathematical diagnostics
%  ============================================================================
function out = run_direct_and_diag(caseName, prop, node, elem, lengths, springs, constraints, BC, m_all, neigs, cornerStrips, runTraditionalCfsm)
    fprintf('  Running %-34s (nNd=%d, nEl=%d, nCorner=%d, BC=%s, nLen=%d)...\n', ...
        caseName, size(node,1), size(elem,1), numel(cornerStrips), BC, numel(lengths));

    out = struct();
    out.case_name = caseName;
    out.n_nodes = size(node, 1);
    out.n_elems = size(elem, 1);
    out.n_corner_strips = numel(cornerStrips);
    out.BC = BC;
    out.neigs = neigs;

    % Geometry stats from SecAnal_fcFSM
    [C_L_1, J_D_1, J_GD_1] = SecAnal_fcFSM(node, elem, cornerStrips);
    out.n_plates = size(J_GD_1, 2);
    out.one_term_dims = struct( ...
        'dof_per_term', 4 * size(node, 1), ...
        'cols_J_GD', size(J_GD_1, 2), ...
        'cols_J_D',  size(J_D_1, 2), ...
        'cols_C_L',  size(C_L_1, 2) ...
    );

    % 1) Direct unmodified call to stripmain_fcFSM
    GBTcon = struct('ospace', 1, 'couple', 1, 'orth', 2, 'norm', 2, ...
                    'glob', 0, 'dist', 0, 'local', 0, 'other', 0);
    directStatus = 'OK';
    directError = '';
    curve = []; shapes = []; clas = [];
    curveL = []; curveD = []; curveG = [];
    try
        [curve, shapes, clas, curveL, ~, curveD, ~, curveG, ~] = ...
            stripmain_fcFSM(prop, node, elem, lengths, springs, constraints, GBTcon, BC, m_all, neigs, false, cornerStrips);
    catch ME
        directStatus = 'ERROR';
        directError = [ME.identifier ': ' ME.message];
        fprintf('    [!] Direct stripmain_fcFSM failed: %s\n', directError);
    end
    out.direct_stripmain_status = directStatus;
    out.direct_stripmain_error = directError;

    % Optional traditional cFSM comparison (only for open sections!)
    cfsm_clas_norm2 = [];
    cfsm_clas_norm1 = [];
    if runTraditionalCfsm && strcmp(directStatus, 'OK')
        try
            GBT2 = struct('ospace', 1, 'couple', 1, 'orth', 2, 'norm', 2);
            cfsm_clas_norm2 = classify(prop, node, elem, lengths, shapes, GBT2, BC, m_all);
            GBT1 = struct('ospace', 1, 'couple', 1, 'orth', 2, 'norm', 1);
            cfsm_clas_norm1 = classify(prop, node, elem, lengths, shapes, GBT1, BC, m_all);
        catch ME
            fprintf('    [!] Traditional cFSM classify failed: %s\n', ME.message);
        end
    end

    % 2) Per-length deep mathematical diagnostics
    nnodes = size(node, 1);
    nelems = size(elem, 1);
    elprop = elemprop(node, elem, nnodes, nelems);
    BCFlag = constr_BCFlag(node, constraints);

    pts = cell(numel(lengths), 1);
    for l = 1:numel(lengths)
        a = lengths(l);
        m_a = m_all{l};
        totalm = numel(m_a);

        % Assemble exact K, Kg (scalar path matching stripmain_fcFSM ~ifVec)
        K = sparse(4*nnodes*totalm, 4*nnodes*totalm);
        Kg = sparse(4*nnodes*totalm, 4*nnodes*totalm);
        for i = 1:nelems
            t = elem(i, 4);
            b = elprop(i, 2);
            row = find(elem(i, 5) == prop(:, 1), 1);
            Ex = prop(row, 2); Ey = prop(row, 3); vx = prop(row, 4); vy = prop(row, 5); G = prop(row, 6);
            Ty1 = node(elem(i, 2), 8) * t;
            Ty2 = node(elem(i, 3), 8) * t;
            k_l = klocal(Ex, Ey, vx, vy, G, t, a, b, BC, m_a);
            kg_l = kglocal(a, b, Ty1, Ty2, BC, m_a);
            [k_g, kg_g] = trans(elprop(i, 3), k_l, kg_l, m_a);
            [K, Kg] = assemble(K, Kg, k_g, kg_g, elem(i, 2), elem(i, 3), nnodes, m_a);
        end
        if ~isempty(springs) && size(springs, 2) == 10 && springs(1, 1) ~= 0
            for i = 1:size(springs, 1)
                ks_l = spring_klocal(springs(i,4), springs(i,5), springs(i,6), springs(i,7), a, BC, m_a, springs(i,9), springs(i,10)*a);
                ni = springs(i, 2); nj = springs(i, 3);
                if nj == 0
                    alpha = 0;
                else
                    dx = node(nj,2)-node(ni,2); dz = node(nj,3)-node(ni,3);
                    if hypot(dx,dz) < 1e-10 || springs(i,8) == 0, alpha = 0; else, alpha = atan2(dz,dx); end
                end
                ks = spring_trans(alpha, ks_l, m_a);
                K = spring_assemble(K, ks, ni, nj, nnodes, m_a);
            end
        end

        if BCFlag == 0
            R = speye(4*nnodes*totalm);
        else
            Ruser = constr_user(node, constraints, m_a);
            Ru0 = null(Ruser');
            R = null(Ru0');
        end

        % Build block-diagonal J_GD, J_D across totalm
        J_GD = kron(eye(totalm), J_GD_1);
        J_D  = kron(eye(totalm), J_D_1);

        K_B = full(R' * K * R);
        Kg_B = full(R' * Kg * R);
        K_B_sym = 0.5 * (K_B + K_B');
        Kg_B_sym = 0.5 * (Kg_B + Kg_B');

        J_B_GD = R' * J_GD;
        J_B_D  = J_B_GD * J_D;

        C_B_L  = null(J_B_GD');
        Q_GD   = orth(J_B_GD);
        Q_D    = orth(J_B_D);
        C_B_GD = K_B \ Q_GD;
        if isempty(Q_D)
            C_B_D = zeros(size(K_B, 1), 0);
            C_GD_G = eye(size(C_B_GD, 2));
        else
            C_B_D = K_B \ Q_D;
            C_GD_G = null(J_B_D' * C_B_GD);
        end
        C_B_G = C_B_GD * C_GD_G;

        C_L = R * C_B_L;
        C_D = R * C_B_D;
        C_G = R * C_B_G;

        pt = struct();
        pt.length_mm = a;
        pt.m_terms = m_a;
        pt.n_free = size(K_B, 1);
        pt.rank_J_B_GD = size(Q_GD, 2);
        pt.rank_J_B_D  = size(Q_D, 2);
        pt.dim_L = size(C_L, 2);
        pt.dim_D = size(C_D, 2);
        pt.dim_G = size(C_G, 2);
        pt.dim_sum_equals_nfree = (pt.dim_L + pt.dim_D + pt.dim_G == pt.n_free);
        pt.cond_K_B = cond(K_B_sym);
        pt.cond_C_all_raw = cond([C_B_L, C_B_D, C_B_G]);

        % Check K-orthogonality between subspaces (normalized by K-norms)
        pt.k_orth_LD = normalized_k_cross(C_B_L, C_B_D, K_B_sym);
        pt.k_orth_LG = normalized_k_cross(C_B_L, C_B_G, K_B_sym);
        pt.k_orth_DG = normalized_k_cross(C_B_D, C_B_G, K_B_sym);

        % Constrained sub-problem lowest positive roots (exact full eig vs direct stripmain_fcFSM)
        pt.sub_L_eig_min = min_pos_eig(C_B_L' * K_B_sym * C_B_L, C_B_L' * Kg_B_sym * C_B_L);
        pt.sub_D_eig_min = min_pos_eig(C_B_D' * K_B_sym * C_B_D, C_B_D' * Kg_B_sym * C_B_D);
        pt.sub_G_eig_min = min_pos_eig(C_B_G' * K_B_sym * C_B_G, C_B_G' * Kg_B_sym * C_B_G);

        if strcmp(directStatus, 'OK')
            pt.direct_curveL_first_real = real(first_or_nan(curveL{l}));
            pt.direct_curveL_first_imag = imag(first_or_nan(curveL{l}));
            pt.direct_curveD_first_real = real(first_or_nan(curveD{l}));
            pt.direct_curveD_first_imag = imag(first_or_nan(curveD{l}));
            pt.direct_curveG_first_real = real(first_or_nan(curveG{l}));
            pt.direct_curveG_first_imag = imag(first_or_nan(curveG{l}));
            pt.direct_curveL_has_complex = has_complex_col(curveL{l});
            pt.direct_curveD_has_complex = has_complex_col(curveD{l});
            pt.direct_curveG_has_complex = has_complex_col(curveG{l});
            pt.direct_curveL_sorted = is_sorted_col(curveL{l});
            pt.direct_curveD_sorted = is_sorted_col(curveD{l});
            pt.direct_curveG_sorted = is_sorted_col(curveG{l});

            % Inspect ordinary modes returned by stripmain_fcFSM
            nM = min(neigs, size(shapes{l}, 2));
            modesArr = cell(nM, 1);
            % Precompute K-orthonormal bases for stable K-projection
            [UL_k, ~] = k_orthonormalize(C_B_L, K_B_sym);
            [UD_k, ~] = k_orthonormalize(C_B_D, K_B_sym);
            [UG_k, ~] = k_orthonormalize(C_B_G, K_B_sym);
            normK = norm(K_B_sym, 'fro');
            normKg = norm(Kg_B_sym, 'fro');

            for im = 1:nM
                lam = curve{l}(im, 2);
                v_full = shapes{l}(:, im);
                v_free = R' * v_full; % exact since R has orthonormal columns (or speye)
                if BCFlag ~= 0
                    v_free = R \ v_full;
                end

                resNorm = norm(K_B_sym * v_free - lam * Kg_B_sym * v_free) / ((normK + abs(lam) * normKg) * norm(v_free));

                % 1) Exact MATLAB stripmain_fcFSM backslash result
                g_mat = clas{l}(im, 1);
                d_mat = clas{l}(im, 2);
                l_mat = clas{l}(im, 3);
                e_mat = clas{l}(im, 4);

                % Recompute reconstruction residual of MATLAB backslash
                phi_bs = [C_L, C_D, C_G] \ v_full;
                v_rec_bs = [C_L, C_D, C_G] * phi_bs;
                rec_res_bs = norm(v_full - v_rec_bs) / norm(v_full);

                % 2) Stable K-orthogonal projection in free space
                U_tot = 0.5 * (v_free' * K_B_sym * v_free);
                vL_k = k_project(UL_k, K_B_sym, v_free);
                vD_k = k_project(UD_k, K_B_sym, v_free);
                vG_k = k_project(UG_k, K_B_sym, v_free);

                g_kproj = (0.5 * (vG_k' * K_B_sym * vG_k)) / U_tot * 100.0;
                d_kproj = (0.5 * (vD_k' * K_B_sym * vD_k)) / U_tot * 100.0;
                l_kproj = (0.5 * (vL_k' * K_B_sym * vL_k)) / U_tot * 100.0;
                e_kproj = 100.0 - (g_kproj + d_kproj + l_kproj);
                rec_res_kproj = norm(v_free - (vL_k + vD_k + vG_k)) / norm(v_free);

                mInfo = struct();
                mInfo.mode_index = im;
                mInfo.lambda = lam;
                mInfo.normalized_residual = resNorm;
                mInfo.matlab_G_pct = g_mat;
                mInfo.matlab_D_pct = d_mat;
                mInfo.matlab_L_pct = l_mat;
                mInfo.matlab_err_pct = e_mat;
                mInfo.matlab_recon_rel_err = rec_res_bs;
                mInfo.kproj_G_pct = g_kproj;
                mInfo.kproj_D_pct = d_kproj;
                mInfo.kproj_L_pct = l_kproj;
                mInfo.kproj_err_pct = e_kproj;
                mInfo.kproj_recon_rel_err = rec_res_kproj;

                if ~isempty(cfsm_clas_norm2)
                    mInfo.cfsm_norm2_GDLO = cfsm_clas_norm2{l}(im, 1:4);
                end
                if ~isempty(cfsm_clas_norm1)
                    mInfo.cfsm_norm1_GDLO = cfsm_clas_norm1{l}(im, 1:4);
                end
                modesArr{im} = mInfo;
            end
            pt.modes = modesArr;
        end
        pts{l} = pt;
    end
    out.points = pts;
end

%% ============================================================================
%  Probe E1: Degenerate Cluster Rotation Invariance vs Non-Invariance
%  ============================================================================
function res = probe_cluster_rotation(prop, node, elem, cornerStrips)
    fprintf('  Running E1_cluster_rotation...\n');
    res = struct();
    nnodes = size(node, 1);
    nelems = size(elem, 1);
    elprop = elemprop(node, elem, nnodes, nelems);

    % Case 1: Square tube axial compression at L=6000 mm -> exact doubly degenerate Euler flexural pair (G_x, G_z)
    a_global = 6000;
    [K1, Kg1] = assemble_pair(prop, node, elem, elprop, a_global, 'S-S', 1);
    [C_L1, C_D1, C_G1] = build_fcfsm_bases(node, elem, cornerStrips, K1, 1);
    [V1, D1] = eig(full(K1), full(Kg1));
    lams1 = real(diag(D1));
    idx1 = find(lams1 > 0);
    [lams1, ord1] = sort(lams1(idx1));
    V1 = real(V1(:, idx1(ord1)));
    % Modes 1 & 2 are the doubly symmetric global flexural pair
    v1 = V1(:, 1); v2 = V1(:, 2);
    % Rotate by theta = 0, pi/6, pi/4, pi/3
    thetas = [0, pi/6, pi/4, pi/3];
    sameClassRot = zeros(numel(thetas), 4);
    for it = 1:numel(thetas)
        th = thetas(it);
        vr = cos(th) * v1 + sin(th) * v2;
        [g, d, l, e] = kproj_energy(vr, K1, C_L1, C_D1, C_G1);
        sameClassRot(it, :) = [g, d, l, e];
    end
    res.same_class_global_pair = struct( ...
        'length_mm', a_global, ...
        'lambda_1', lams1(1), ...
        'lambda_2', lams1(2), ...
        'rel_gap', abs(lams1(2) - lams1(1)) / lams1(1), ...
        'thetas_rad', thetas, ...
        'GDL_err_table', sameClassRot, ...
        'max_G_variation_pct', max(sameClassRot(:,1)) - min(sameClassRot(:,1)) ...
    );

    % Case 2: Find a near-crossing length where lowest L mode and lowest G mode nearly coincide!
    % For ST170x170x4 R40 axial S-S m=1: local min is ~170 mm, global drops as 1/a^2 -> crossing around a ~ 1000-2000 mm?
    % Let's scan half-wavelengths from 800 to 4000 mm for closest L-G crossing in mode 1 & mode 2/3
    scanA = linspace(1000, 3500, 51);
    bestGap = inf; bestA = 1500;
    for ia = 1:numel(scanA)
        aa = scanA(ia);
        [Kt, Kgt] = assemble_pair(prop, node, elem, elprop, aa, 'S-S', 1);
        [~, Dt] = eig(full(Kt), full(Kgt));
        lt = sort(real(diag(Dt)));
        lt = lt(lt > 0);
        % Check gap between mode 1 and mode 3 (since mode 1,2 might be degenerate pair, mode 3 is different class)
        if numel(lt) >= 3
            gap12 = abs(lt(2) - lt(1)) / lt(1);
            gap23 = abs(lt(3) - lt(2)) / lt(2);
            if gap23 < bestGap && gap12 < 1e-4
                bestGap = gap23;
                bestA = aa;
            elseif gap12 < bestGap && gap12 > 1e-4
                bestGap = gap12;
                bestA = aa;
            end
        end
    end
    % Refine around bestA with synthetic exact-degeneracy check using actual pure L and pure G eigenvectors at bestA
    [Kc, Kgc] = assemble_pair(prop, node, elem, elprop, bestA, 'S-S', 1);
    [CLc, CDc, CGc] = build_fcfsm_bases(node, elem, cornerStrips, Kc, 1);
    [Vc, Dc] = eig(full(Kc), full(Kgc));
    lc = real(diag(Dc)); idxc = find(lc > 0); [lc, ordc] = sort(lc(idxc)); Vc = real(Vc(:, idxc(ordc)));
    % Identify one G-dominant and one L-dominant eigenvector among first 6 modes
    idxG = 1; idxL = 1;
    bestG = -1; bestL = -1;
    for im = 1:min(6, size(Vc, 2))
        [g, ~, l, ~] = kproj_energy(Vc(:, im), Kc, CLc, CDc, CGc);
        if g > bestG, bestG = g; idxG = im; end
        if l > bestL, bestL = l; idxL = im; end
    end
    % Normalize both to unit K-energy to simulate exact degeneracy eigenspace rotation
    vG = Vc(:, idxG) / sqrt(Vc(:, idxG)' * Kc * Vc(:, idxG));
    vL = Vc(:, idxL) / sqrt(Vc(:, idxL)' * Kc * Vc(:, idxL));
    mixedRot = zeros(numel(thetas), 4);
    for it = 1:numel(thetas)
        th = thetas(it);
        vr = cos(th) * vG + sin(th) * vL;
        [g, d, l, e] = kproj_energy(vr, Kc, CLc, CDc, CGc);
        mixedRot(it, :) = [g, d, l, e];
    end
    res.mixed_class_crossing = struct( ...
        'length_mm', bestA, ...
        'idxG_mode', idxG, 'lambda_G', lc(idxG), ...
        'idxL_mode', idxL, 'lambda_L', lc(idxL), ...
        'rel_gap_at_scan', abs(lc(idxL) - lc(idxG)) / min(lc(idxG), lc(idxL)), ...
        'thetas_rad', thetas, ...
        'GDL_err_table', mixedRot, ...
        'G_range_pct', [min(mixedRot(:,1)), max(mixedRot(:,1))], ...
        'L_range_pct', [min(mixedRot(:,3)), max(mixedRot(:,3))] ...
    );
end

%% ============================================================================
%  Probe E2: Traditional cFSM Failure Mechanism on Closed Square Section
%  ============================================================================
function res = probe_traditional_cfsm_closed(prop, node, elem)
    fprintf('  Running E2_traditional_cfsm_closed_failure...\n');
    res = struct();
    [A, xcg, zcg, Ix, Iy, Ixy, thetap, I1, I2, J, xs, ys, Cw, B1, B2, wn] = cutwp_prop2(node(:,2:3), elem(:,2:4));
    res.cutwp_prop2 = struct('A', A, 'J', J, 'xs_isnan', isnan(xs), 'ys_isnan', isnan(ys), 'Cw_isnan', isnan(Cw), 'wn_all_nan', all(isnan(wn)));

    try
        [elprop, m_node, m_elem, node_prop, nmno, ncno, nsno, ndm, nlm, DOFperm] = base_properties(node, elem);
        res.base_properties = struct('status', 'OK', 'nmno', nmno, 'ncno', ncno, 'nsno', nsno, 'ndm', ndm, 'nlm', nlm);
    catch ME
        res.base_properties = struct('status', 'ERROR', 'error', [ME.identifier ': ' ME.message]);
    end

    try
        [b_v_l, ngm, ndm2, nlm2] = base_column(node, elem, prop, 1000, 'S-S', 1);
        res.base_column = struct( ...
            'status', 'RETURNED_WITH_DEGENERACY', ...
            'ngm', ngm, 'ndm', ndm2, 'nlm', nlm2, ...
            'has_nan', any(isnan(b_v_l(:))), ...
            'has_inf', any(isinf(b_v_l(:))), ...
            'nan_count', sum(isnan(b_v_l(:))), ...
            'matrix_size', size(b_v_l) ...
        );
    catch ME
        res.base_column = struct('status', 'ERROR', 'error', [ME.identifier ': ' ME.message]);
    end
end

%% ============================================================================
%  Probe E3: Triangular Closed Tube (nPlate = 3 -> dim(J_D) = 0 -> stripmain_fcFSM crash!)
%  ============================================================================
function res = probe_triangle_dimD_zero(prop)
    fprintf('  Running E3_triangle_dimD_zero...\n');
    res = struct();
    R = 100;
    angs = [0, 2*pi/3, 4*pi/3];
    vx = R * cos(angs); vz = R * sin(angs);
    nSub = 4;
    xs = []; zs = [];
    for seg = 1:3
        j = mod(seg, 3) + 1;
        for k = 0:(nSub - 1)
            f = k / nSub;
            xs(end+1, 1) = vx(seg) + f * (vx(j) - vx(seg)); %#ok<AGROW>
            zs(end+1, 1) = vz(seg) + f * (vz(j) - vz(seg)); %#ok<AGROW>
        end
    end
    nN = numel(xs);
    nodeTri = [(1:nN)', xs, zs, ones(nN, 5)];
    elemTri = [(1:nN)', (1:nN)', [2:nN, 1]', repmat(3.0, nN, 1), repmat(100, nN, 1)];
    [C_L, J_D, J_GD] = SecAnal_fcFSM(nodeTri, elemTri, []);
    res.n_plates = size(J_GD, 2);
    res.dim_J_D = size(J_D, 2);
    res.dim_C_L = size(C_L, 2);
    GBTcon = struct('ospace', 1, 'couple', 1, 'orth', 2, 'norm', 2, 'glob', 0, 'dist', 0, 'local', 0, 'other', 0);
    try
        stripmain_fcFSM(prop, nodeTri, elemTri, 1000, 0, 0, GBTcon, 'S-S', {1}, 6, false, []);
        res.stripmain_fcFSM_status = 'OK';
        res.stripmain_fcFSM_error = '';
    catch ME
        res.stripmain_fcFSM_status = 'CRASHED';
        res.stripmain_fcFSM_error = [ME.identifier ': ' ME.message];
        res.crash_stack = sprintf('%s (line %d)', ME.stack(1).name, ME.stack(1).line);
        fprintf('    [!] Confirmed crash on nPlate=3 (dim_D=0): %s at %s\n', res.stripmain_fcFSM_error, res.crash_stack);
    end
end

%% ============================================================================
%  Probe E5: Corner Radius Sweep on 170x170x4 mm (R = 0, 10, 20, 40, 60, 80 mm)
%  ============================================================================
function res = probe_radius_sweep(prop)
    fprintf('  Running E5_radius_sweep...\n');
    radii = [0, 10, 20, 40, 60, 80];
    rows = cell(numel(radii), 1);
    for ir = 1:numel(radii)
        R = radii(ir);
        if R == 0
            [nd, el, cStrips] = build_closed_tube_mesh(170, 170, 4.0, 0.0, 8, 0);
        else
            [nd, el, cStrips] = build_closed_tube_mesh(170, 170, 4.0, R, 8, 8);
        end
        ndAx = apply_centroidal_stress(nd, el, 'axial_1mpa');
        elprop = elemprop(nd, el, size(nd,1), size(el,1));
        % Perimeter fraction in corners
        totalLen = sum(elprop(:, 2));
        cornerLen = sum(elprop(cStrips, 2));

        row = struct();
        row.outer_radius_mm = R;
        row.corner_perimeter_fraction = cornerLen / totalLen;
        row.flat_width_mm = 170 - 2 * R;

        for al = [170, 6000]
            [K, Kg] = assemble_pair(prop, nd, el, elprop, al, 'S-S', 1);
            [CL, CD, CG] = build_fcfsm_bases(nd, el, cStrips, K, 1);
            [V, D] = eig(full(K), full(Kg));
            ls = real(diag(D)); idxs = find(ls > 0); [ls, ord] = sort(ls(idxs)); V = real(V(:, idxs(ord)));
            [g1, d1, l1, e1] = kproj_energy(V(:,1), K, CL, CD, CG);
            % Also compute with cornerStrips=[]
            [CL0, CD0, CG0] = build_fcfsm_bases(nd, el, [], K, 1);
            [g0, d0, l0, e0] = kproj_energy(V(:,1), K, CL0, CD0, CG0);
            fld = sprintf('a_%dmm', al);
            row.(fld) = struct( ...
                'lambda1', ls(1), ...
                'excl_G_pct', g1, 'excl_D_pct', d1, 'excl_L_pct', l1, 'excl_err_pct', e1, ...
                'incl_G_pct', g0, 'incl_D_pct', d0, 'incl_L_pct', l0, 'incl_err_pct', e0, ...
                'incl_dimD', size(CD0, 2) ...
            );
        end
        rows{ir} = row;
    end
    res = rows;
end

%% ============================================================================
%  Linear Algebra Utilities
%  ============================================================================
function [K, Kg] = assemble_pair(prop, node, elem, elprop, a, BC, m_a)
    nnodes = size(node, 1);
    nelems = size(elem, 1);
    totalm = numel(m_a);
    K = sparse(4*nnodes*totalm, 4*nnodes*totalm);
    Kg = sparse(4*nnodes*totalm, 4*nnodes*totalm);
    for i = 1:nelems
        t = elem(i, 4); b = elprop(i, 2);
        row = find(elem(i, 5) == prop(:, 1), 1);
        k_l = klocal(prop(row,2), prop(row,3), prop(row,4), prop(row,5), prop(row,6), t, a, b, BC, m_a);
        kg_l = kglocal(a, b, node(elem(i,2),8)*t, node(elem(i,3),8)*t, BC, m_a);
        [k_g, kg_g] = trans(elprop(i, 3), k_l, kg_l, m_a);
        [K, Kg] = assemble(K, Kg, k_g, kg_g, elem(i,2), elem(i,3), nnodes, m_a);
    end
    K = 0.5 * (K + K');
    Kg = 0.5 * (Kg + Kg');
end

function [C_L, C_D, C_G] = build_fcfsm_bases(node, elem, cornerStrips, K, totalm)
    [~, J_D_1, J_GD_1] = SecAnal_fcFSM(node, elem, cornerStrips);
    J_GD = kron(eye(totalm), J_GD_1);
    J_D  = kron(eye(totalm), J_D_1);
    Kf = full(K);
    C_L = null(J_GD');
    Q_GD = orth(J_GD);
    Q_D  = orth(J_GD * J_D);
    C_GD = Kf \ Q_GD;
    if isempty(Q_D)
        C_D = zeros(size(Kf, 1), 0);
        C_G = C_GD;
    else
        C_D = Kf \ Q_D;
        C_G = C_GD * null((J_GD * J_D)' * C_GD);
    end
end

function [U, r] = k_orthonormalize(C, K)
    if isempty(C)
        U = zeros(size(K, 1), 0);
        r = 0;
        return;
    end
    % Column-normalize first for numerical stability
    cn = vecnorm(C, 2, 1);
    cn(cn == 0) = 1;
    Cn = C ./ cn;
    G = 0.5 * (Cn' * K * Cn + (Cn' * K * Cn)');
    [V, D] = eig(G);
    d = real(diag(D));
    tol = max(d) * 1e-13;
    keep = d > tol;
    r = sum(keep);
    U = Cn * V(:, keep) * diag(1 ./ sqrt(d(keep)));
end

function vSub = k_project(U, K, v)
    if isempty(U)
        vSub = zeros(size(v));
    else
        vSub = U * (U' * (K * v));
    end
end

function [g, d, l, e] = kproj_energy(v, K, CL, CD, CG)
    Kf = full(K);
    [UL, ~] = k_orthonormalize(CL, Kf);
    [UD, ~] = k_orthonormalize(CD, Kf);
    [UG, ~] = k_orthonormalize(CG, Kf);
    Utot = 0.5 * (v' * Kf * v);
    vL = k_project(UL, Kf, v);
    vD = k_project(UD, Kf, v);
    vG = k_project(UG, Kf, v);
    g = 0.5 * (vG' * Kf * vG) / Utot * 100.0;
    d = 0.5 * (vD' * Kf * vD) / Utot * 100.0;
    l = 0.5 * (vL' * Kf * vL) / Utot * 100.0;
    e = 100.0 - (g + d + l);
end

function val = normalized_k_cross(A, B, K)
    if isempty(A) || isempty(B)
        val = 0.0;
        return;
    end
    [UA, ~] = k_orthonormalize(A, K);
    [UB, ~] = k_orthonormalize(B, K);
    if isempty(UA) || isempty(UB)
        val = 0.0;
        return;
    end
    val = norm(UA' * K * UB, 'fro');
end

function lamMin = min_pos_eig(A, B)
    if isempty(A)
        lamMin = NaN;
        return;
    end
    A = 0.5 * (A + A');
    B = 0.5 * (B + B');
    ev = eig(A, B);
    ev = ev(isfinite(ev) & abs(imag(ev)) < 1e-6 * max(1, abs(real(ev))) & real(ev) > 1e-10);
    if isempty(ev)
        lamMin = NaN;
    else
        lamMin = min(real(ev));
    end
end

function v = first_or_nan(mat)
    if isempty(mat) || size(mat, 1) < 1 || size(mat, 2) < 2
        v = NaN;
    else
        v = mat(1, 2);
    end
end

function tf = has_complex_col(mat)
    if isempty(mat) || size(mat, 2) < 2
        tf = false;
    else
        tf = any(imag(mat(:, 2)) ~= 0);
    end
end

function tf = is_sorted_col(mat)
    if isempty(mat) || size(mat, 1) <= 1 || size(mat, 2) < 2
        tf = true;
    else
        col = real(mat(:, 2));
        tf = issorted(col);
    end
end

function out = sanitize_for_json(val)
    if isstruct(val)
        flds = fieldnames(val);
        out = struct();
        for i = 1:numel(flds)
            out.(flds{i}) = sanitize_for_json(val.(flds{i}));
        end
    elseif iscell(val)
        out = cell(size(val));
        for i = 1:numel(val)
            out{i} = sanitize_for_json(val{i});
        end
    elseif isnumeric(val) && ~isreal(val)
        out = struct('real', real(val), 'imag', imag(val));
    else
        out = val;
    end
end

function hex = sha256_file(fpath)
    [st, out] = system(['certutil -hashfile "', fpath, '" SHA256']);
    if st ~= 0
        hex = 'UNAVAILABLE';
        return;
    end
    lines = regexp(strtrim(out), '\r?\n', 'split');
    if numel(lines) >= 2
        hex = lower(regexprep(lines{2}, '\s+', ''));
    else
        hex = 'UNAVAILABLE';
    end
end

function write_summary_tsv(results, tsvPath)
    fid = fopen(tsvPath, 'w', 'n', 'UTF-8');
    fprintf(fid, 'group\tcase\tBC\tn_plates\tlength_mm\tm_count\tdim_L\tdim_D\tdim_G\tcond_KB\tcond_C_raw\tmode1_lambda\tmat_G\tmat_D\tmat_L\tmat_err\tkproj_G\tkproj_D\tkproj_L\tkproj_err\tmat_recon\tkproj_recon\n');
    groups = {'groupA', 'groupB', 'groupC', 'groupD'};
    for ig = 1:numel(groups)
        gName = groups{ig};
        gStruct = results.(gName);
        cNames = fieldnames(gStruct);
        for ic = 1:numel(cNames)
            cs = gStruct.(cNames{ic});
            if ~isfield(cs, 'points'), continue; end
            for ip = 1:numel(cs.points)
                pt = cs.points{ip};
                if ~isfield(pt, 'modes') || isempty(pt.modes), continue; end
                m1 = pt.modes{1};
                fprintf(fid, '%s\t%s\t%s\t%d\t%.1f\t%d\t%d\t%d\t%d\t%.3e\t%.3e\t%.6g\t%.4f\t%.4f\t%.4f\t%.3e\t%.4f\t%.4f\t%.4f\t%.3e\t%.3e\t%.3e\n', ...
                    gName, cs.case_name, cs.BC, cs.n_plates, pt.length_mm, numel(pt.m_terms), ...
                    pt.dim_L, pt.dim_D, pt.dim_G, pt.cond_K_B, pt.cond_C_all_raw, ...
                    m1.lambda, m1.matlab_G_pct, m1.matlab_D_pct, m1.matlab_L_pct, m1.matlab_err_pct, ...
                    m1.kproj_G_pct, m1.kproj_D_pct, m1.kproj_L_pct, m1.kproj_err_pct, ...
                    m1.matlab_recon_rel_err, m1.kproj_recon_rel_err);
            end
        end
    end
    fclose(fid);
    fprintf('Wrote TSV summary: %s\n', tsvPath);
end
