function export_benchmarks(obs_root, orig_mat_path, orig_seed42_mat_path, out_dir, obs_env_json_path, summary_json_path)
%EXPORT_BENCHMARKS Reproduce official batchcufsm5 in an instrumented isolated copy,
% verify consistency against unmodified isolated original runs, test SI unit equivalence,
% export derived small reference cases, and run the A-01 asymmetric section audit.

    restoredefaultpath;
    set(0, 'DefaultFigureVisible', 'off');

    % Add paths in the EXACT order of examples/batchcufsm5.m (lines 25-33)
    % Note: addpath prepends by default, so helpers/ shadows analysis/.
    obs_root = char(obs_root);
    addpath(obs_root);
    addpath(fullfile(obs_root, 'abaqusmaker'));
    addpath(fullfile(obs_root, 'analysis'));
    addpath(fullfile(obs_root, 'analysis', 'cFSM'));
    addpath(fullfile(obs_root, 'cutwp'));
    addpath(fullfile(obs_root, 'helpers'));
    addpath(fullfile(obs_root, 'holehelper'));
    addpath(fullfile(obs_root, 'interface'));
    addpath(fullfile(obs_root, 'plotters'));

    % Add our own helper folder at the END so it never shadows any CUFSM file
    this_dir = fileparts(mfilename('fullpath'));
    addpath(this_dir, '-end');

    % Record observation-copy search path & which -all
    capture_orig_env(obs_root, obs_env_json_path);

    % Ensure output directories exist
    out_dir = char(out_dir);
    dir_official = fullfile(out_dir, 'official_batchcufsm5');
    dir_probes = fullfile(dir_official, 'probes');
    dir_a01 = fullfile(out_dir, 'derived_asymmetric_z_a01');
    dir_small = fullfile(out_dir, 'derived_small_suite');
    mkdir_if_needed(dir_official);
    mkdir_if_needed(dir_probes);
    mkdir_if_needed(dir_a01);
    mkdir_if_needed(dir_small);

    summary = struct();

    % =========================================================================
    % PART 1: OFFICIAL examples/batchcufsm5.m INPUTS & OBSERVED SCALAR RUN
    % =========================================================================
    prop = [100 29500.00 29500.00 0.30 0.30 11346.15];
    node_coarse = [ ...
        1  5.00 1.00 1 1 1 1  33.33; ...
        2  5.00 0.00 1 1 1 1  50.00; ...
        3  2.50 0.00 1 1 1 1  50.00; ...
        4  0.00 0.00 1 1 1 1  50.00; ...
        5  0.00 3.00 1 1 1 1  16.67; ...
        6  0.00 6.00 1 1 1 1 -16.67; ...
        7  0.00 9.00 1 1 1 1 -50.00; ...
        8  2.50 9.00 1 1 1 1 -50.00; ...
        9  5.00 9.00 1 1 1 1 -50.00; ...
        10 5.00 8.00 1 1 1 1 -33.33];
    elem_coarse = [ ...
        1 1  2 0.100000 100; ...
        2 2  3 0.100000 100; ...
        3 3  4 0.100000 100; ...
        4 4  5 0.100000 100; ...
        5 5  6 0.100000 100; ...
        6 6  7 0.100000 100; ...
        7 7  8 0.100000 100; ...
        8 8  9 0.100000 100; ...
        9 9 10 0.100000 100];

    [node_doubled, elem_doubled] = doubler(node_coarse, elem_coarse);

    [A, xcg, zcg, Ixx, Izz, Ixz, thetap_rad, I11, I22, J, Xs, Ys, Cw, B1, B2, w] = ...
        cutwp_prop2(node_doubled(:, 2:3), elem_doubled(:, 2:4));
    thetap_deg = thetap_rad * 180 / pi;

    fy = 50;
    unsymmetric = 0;
    [P, Mxx, Mzz, M11, M22] = yieldMP(node_doubled, fy, A, xcg, zcg, Ixx, Izz, Ixz, thetap_deg, I11, I22, unsymmetric);
    node = stresgen(node_doubled, P*1, Mxx*0, Mzz*0, M11*0, M22*0, A, xcg, zcg, Ixx, Izz, Ixz, thetap_deg, I11, I22, unsymmetric);
    elem = elem_doubled;

    % Assert pre-stripmain nodal stress is uniformly +50 (Task A / fsm.md requirement)
    max_stress_dev = max(abs(node(:, 8) - 50.0));
    if max_stress_dev > 1e-12
        error('Pre-stripmain nodal stress deviates from +50 by %.3e', max_stress_dev);
    end

    lengths = logspace(0, 3, 100)';
    BC = 'S-S';
    m_all = cell(1, length(lengths));
    for ii = 1:length(lengths)
        m_all{ii} = [1];
    end
    springs = 0;
    constraints = 0;
    neigs = 10;

    nnodes = size(node, 1);
    GBTcon.ospace = 1; GBTcon.couple = 1; GBTcon.orth = 2; GBTcon.norm = 1;
    [~, ~, ~, ~, ~, ~, ~, ndm, nlm, ~] = base_properties(node, elem);
    ngm = 4; nom = 2 * (nnodes - 1);
    GBTcon.local = zeros(1, nlm);
    GBTcon.dist = zeros(1, ndm);
    GBTcon.glob = zeros(1, ngm);
    GBTcon.other = zeros(1, nom);

    % Load unmodified isolated orig_copy results first to identify signature curve minima
    orig_data = load(orig_mat_path, 'curve', 'shapes', 'node', 'elem', 'prop', 'lengths', 'A', 'xcg', 'zcg', 'Ixx', 'Izz', 'Ixz', 'thetap', 'I11', 'I22', 'J', 'Xs', 'Ys', 'Cw', 'P', 'Mxx', 'Mzz', 'M11', 'M22');
    orig_seed42 = load(orig_seed42_mat_path, 'curve', 'shapes');

    % Find signature curve mode-1 local & distortional minimum indices from orig_data
    lf1_all = zeros(length(lengths), 1);
    for ii = 1:length(lengths)
        lf1_all(ii) = orig_data.curve{ii}(1, 2);
    end
    idx_local_band = find(lengths >= 1.5 & lengths <= 15.0);
    [~, rel_loc] = min(lf1_all(idx_local_band));
    idx_local_min = idx_local_band(rel_loc);

    idx_dist_band = find(lengths >= 15.0 & lengths <= 100.0);
    [~, rel_dist] = min(lf1_all(idx_dist_band));
    idx_dist_min = idx_dist_band(rel_dist);

    probe_indices = unique([1, 20, idx_local_min, idx_dist_min, 100], 'stable');
    probe_elems = [1, 9];

    % Run obs_copy stripmain with identical default RNG seed (0, twister) as fresh MATLAB startup
    global ANIMUSPHERE_OBS
    ANIMUSPHERE_OBS = struct();
    ANIMUSPHERE_OBS.enabled = true;
    ANIMUSPHERE_OBS.probe_indices = probe_indices;
    ANIMUSPHERE_OBS.probe_elems = probe_elems;

    rng(0, 'twister');
    [curve_obs, shapes_obs] = stripmain(prop, node, elem, lengths, springs, constraints, GBTcon, BC, m_all, neigs);
    obs_captured = ANIMUSPHERE_OBS;
    ANIMUSPHERE_OBS.enabled = false;

    % Compare orig_copy vs obs_copy across ALL 100 lengths x 10 modes
    cmp_orig_obs = compare_curve_shapes(orig_data.curve, orig_data.shapes, curve_obs, shapes_obs);
    cmp_orig_seed42 = compare_curve_shapes(orig_data.curve, orig_data.shapes, orig_seed42.curve, orig_seed42.shapes);

    if cmp_orig_obs.maxCurveRelDiff > 1e-12
        error('orig_copy vs obs_copy curve relative difference exceeded 1e-12: %.3e', cmp_orig_obs.maxCurveRelDiff);
    end

    % Compare scalar path (ifVec=false) vs vectorized path (ifVec=true)
    % Vectorized helpers live under analysis/vectorized (added explicitly, as in cufsm5.m)
    addpath(fullfile(obs_root, 'analysis', 'vectorized'));
    rng(0, 'twister');
    [curve_vec, shapes_vec] = stripmain(prop, node, elem, lengths, springs, constraints, GBTcon, BC, m_all, neigs, true);
    rmpath(fullfile(obs_root, 'analysis', 'vectorized'));
    cmp_scalar_vec = compare_curve_shapes(curve_obs, shapes_obs, curve_vec, shapes_vec);

    % =========================================================================
    % PART 2: SI UNIT EQUIVALENCE CHECK (in, kip, ksi -> mm, N, MPa)
    % =========================================================================
    in_to_mm = 25.4;
    kip_to_N = 4448.2216152605;
    ksi_to_MPa = kip_to_N / (in_to_mm^2);

    prop_si = prop;
    prop_si(2) = prop(2) * ksi_to_MPa;
    prop_si(3) = prop(3) * ksi_to_MPa;
    prop_si(6) = prop(6) * ksi_to_MPa; % preserves exact upstream rounded G ratio!

    node_si = node;
    node_si(:, 2:3) = node(:, 2:3) * in_to_mm;
    node_si(:, 8) = node(:, 8) * ksi_to_MPa;

    elem_si = elem;
    elem_si(:, 4) = elem(:, 4) * in_to_mm;

    lengths_si = lengths * in_to_mm;

    rng(0, 'twister');
    [curve_si, shapes_si] = stripmain(prop_si, node_si, elem_si, lengths_si, springs, constraints, GBTcon, BC, m_all, neigs);

    % Check dimensionless load factor invariance AND dimensional scaling of (U,V,W) vs R
    si_check = compare_unit_equivalence(curve_obs, shapes_obs, curve_si, shapes_si, nnodes, in_to_mm);

    % =========================================================================
    % PART 3: EXPORT official_batchcufsm5 FIXTURES (JSON + IEEE-754 FLOAT64 BIN)
    % =========================================================================
    % Export full curve (100 x 10)
    curve_matrix = zeros(length(lengths), neigs);
    for ii = 1:length(lengths)
        curve_matrix(ii, :) = curve_obs{ii}(:, 2)';
    end
    curve_obj = struct();
    curve_obj.caseId = 'official_batchcufsm5';
    curve_obj.caseKind = 'Official';
    curve_obj.lengthUnit = 'in';
    curve_obj.halfWavelengths = lengths;
    curve_obj.neigs = neigs;
    curve_obj.loadFactors = curve_matrix;
    write_json(fullfile(dir_official, 'curve.json'), curve_obj);

    % Export full shapes tensor (76 x 10 x 100) as lossless little-endian float64
    ndof = 4 * nnodes;
    shapes_tensor = zeros(ndof, neigs, length(lengths));
    for ii = 1:length(lengths)
        shapes_tensor(:, :, ii) = shapes_obs{ii};
    end
    write_f64_bin(fullfile(dir_official, 'shapes.bin'), shapes_tensor);
    shapes_meta = struct();
    shapes_meta.file = 'shapes.bin';
    shapes_meta.dataType = 'float64';
    shapes_meta.byteOrder = 'little-endian';
    shapes_meta.storageOrder = 'column-major';
    shapes_meta.shape = [ndof, neigs, length(lengths)];
    shapes_meta.axes = {'dofIndex (0..75)', 'modeIndex (0..9)', 'lengthIndex (0..99)'};
    shapes_meta.dofOrderPerTerm = 'U_1, V_1, ..., U_19, V_19, W_1, R_1, ..., W_19, R_19';
    shapes_meta.byteLength = numel(shapes_tensor) * 8;
    write_json(fullfile(dir_official, 'shapes.meta.json'), shapes_meta);

    % Export each representative probe
    probe_summaries = cell(numel(probe_indices), 1);
    for p = 1:numel(probe_indices)
        pr = obs_captured.probes(p);
        lidx = pr.length_index;
        a_val = pr.a;
        pdir_name = sprintf('len_%03d', lidx);
        pdir = fullfile(dir_probes, pdir_name);
        mkdir_if_needed(pdir);

        % Save full K and Kg (76x76 float64 column-major)
        write_f64_bin(fullfile(pdir, 'K.bin'), pr.K);
        write_f64_bin(fullfile(pdir, 'Kg.bin'), pr.Kg);

        % Save element probe matrices
        elem_meta = cell(numel(pr.elements), 1);
        for e = 1:numel(pr.elements)
            el = pr.elements(e);
            prefix = sprintf('elem%d_', el.elem_index);
            write_f64_bin(fullfile(pdir, [prefix 'k_l.bin']), el.k_l);
            write_f64_bin(fullfile(pdir, [prefix 'kg_l.bin']), el.kg_l);
            write_f64_bin(fullfile(pdir, [prefix 'k.bin']), el.k);
            write_f64_bin(fullfile(pdir, [prefix 'kg.bin']), el.kg);
            elem_meta{e} = struct( ...
                'elemIndex1Based', el.elem_index, ...
                'nodei1Based', el.nodei, ...
                'nodej1Based', el.nodej, ...
                'thickness', el.t, ...
                'width', el.b, ...
                'alphaRad', el.alpha, ...
                'Ty1', el.Ty1, ...
                'Ty2', el.Ty2, ...
                'matrixShape', size(el.k_l), ...
                'files', struct( ...
                    'kLocal', [prefix 'k_l.bin'], ...
                    'kgLocal', [prefix 'kg_l.bin'], ...
                    'kGlobal', [prefix 'k.bin'], ...
                    'kgGlobal', [prefix 'kg.bin'] ...
                ) ...
            );
        end

        % Compute BC_I1_5 for m=1 at this half-wavelength
        [I1, I2, I3, I4, I5] = BC_I1_5(BC, 1, 1, a_val);

        % Compute normalized residuals on Kff, Kgff (both 2-norm and Frobenius norm)
        Kgff_sym = (pr.Kgff + pr.Kgff') / 2;
        K_sym_err = max(max(abs(pr.Kff - pr.Kff')));
        Kg_sym_err = max(max(abs(pr.Kgff - pr.Kgff')));
        normK_2 = norm(pr.Kff, 2);
        normKg_2 = norm(Kgff_sym, 2);
        normK_F = norm(pr.Kff, 'fro');
        normKg_F = norm(Kgff_sym, 'fro');

        res_2 = zeros(pr.nummodes, 1);
        res_F = zeros(pr.nummodes, 1);
        for j = 1:pr.nummodes
            lam = pr.lf_final(j);
            phi = pr.mode_final(:, j);
            rvec = pr.Kff * phi - lam * (Kgff_sym * phi);
            res_2(j) = norm(rvec, 2) / ((normK_2 + abs(lam) * normKg_2) * norm(phi, 2));
            res_F(j) = norm(rvec, 2) / ((normK_F + abs(lam) * normKg_F) * norm(phi, 2));
        end

        % Unamplified 3D mode-1 sampling at xi = [0, 0.25, 0.5, 0.75, 1.0]
        % following dispshp2.m exact nodal + strip-midpoint interpolation
        xi_pts = [0.0, 0.25, 0.5, 0.75, 1.0];
        sample_m1 = sample_mode_3d_unamplified(node, elem, pr.mode_final(:, 1), pr.m_a, BC, a_val, xi_pts);

        % Check if R is exact identity
        r_is_identity = max(max(abs(pr.R - eye(size(pr.R))))) == 0;

        probe_json = struct();
        probe_json.lengthIndex1Based = lidx;
        probe_json.halfWavelength = a_val;
        probe_json.BC = BC;
        probe_json.m_a = pr.m_a;
        probe_json.dofCount = size(pr.K, 1);
        probe_json.RIsIdentity = r_is_identity;
        probe_json.bcIntegralsM1 = struct('I1', I1, 'I2', I2, 'I3', I3, 'I4', I4, 'I5', I5);
        probe_json.symmetryDeviation = struct('KffMaxAbs', K_sym_err, 'KgffMaxAbs', Kg_sym_err);
        probe_json.eigsRequestedN = pr.N_req;
        probe_json.rawEigenvaluesReal = real(pr.lf_raw);
        probe_json.rawEigenvaluesImag = imag(pr.lf_raw);
        probe_json.numPositiveModesFound = pr.num_pos_modes;
        probe_json.numModesReturned = pr.nummodes;
        probe_json.filteredLoadFactors = pr.lf_final;
        probe_json.normPivotIndex1Based = pr.norm_pivot_index;
        probe_json.normalizedResiduals2Norm = res_2;
        probe_json.normalizedResidualsFroNorm = res_F;
        probe_json.matrixFiles = struct('K', 'K.bin', 'Kg', 'Kg.bin', 'shape', size(pr.K), 'dataType', 'float64', 'byteOrder', 'little-endian', 'storageOrder', 'column-major');
        probe_json.elementProbes = elem_meta;
        probe_json.mode1UnamplifiedSamples = sample_m1;
        write_json(fullfile(pdir, 'probe.json'), probe_json);

        probe_summaries{p} = struct( ...
            'probeDir', ['probes/' pdir_name], ...
            'lengthIndex1Based', lidx, ...
            'halfWavelength', a_val, ...
            'mode1LoadFactor', pr.lf_final(1), ...
            'maxNormalizedResidual2Norm', max(res_2), ...
            'maxNormalizedResidualFroNorm', max(res_F) ...
        );
    end

    % Official metadata.json
    meta = struct();
    meta.caseId = 'official_batchcufsm5';
    meta.caseKind = 'Official';
    meta.units = struct('length', 'in', 'force', 'kip', 'stress', 'ksi', 'moment', 'kip*in');
    meta.prop = prop;
    meta.nodeCoarse = node_coarse;
    meta.elemCoarse = elem_coarse;
    meta.nodeAfterDoublerBeforeStresgen = node_doubled;
    meta.nodeBeforeStripmain = node;
    meta.elemAfterDoubler = elem;
    meta.elprop = obs_captured.meta.elprop;
    meta.preStripmainStressAssertion = struct( ...
        'expectedUniformStress', 50.0, ...
        'minStress', min(node(:, 8)), ...
        'maxStress', max(node(:, 8)), ...
        'maxAbsDeviationFrom50', max_stress_dev, ...
        'passed', max_stress_dev <= 1e-12 ...
    );
    meta.sectionProperties = struct( ...
        'A', A, 'xcg', xcg, 'zcg', zcg, 'Ixx', Ixx, 'Izz', Izz, 'Ixz', Ixz, ...
        'thetapRadRaw', thetap_rad, 'thetapDegPassedDownstream', thetap_deg, ...
        'I11', I11, 'I22', I22, 'J', J, 'Xs', Xs, 'Ys', Ys, 'Cw', Cw, 'B1', B1, 'B2', B2 ...
    );
    meta.yieldMPOutputs = struct( ...
        'fy', fy, 'unsymmetric', unsymmetric, ...
        'P', P, 'Mxx', Mxx, 'Mzz', Mzz, 'M11', M11, 'M22', M22 ...
    );
    meta.solverConfig = struct( ...
        'BC', BC, 'nlengths', length(lengths), 'lengthMin', min(lengths), 'lengthMax', max(lengths), ...
        'm_a', [1], 'springs', springs, 'constraints', constraints, 'neigs', neigs, ...
        'ifVec', false, 'cFSMAnalysis', 0, 'dofCount', ndof, ...
        'localMinIndex1Based', idx_local_min, 'localMinHalfWavelength', lengths(idx_local_min), 'localMinLF', lf1_all(idx_local_min), ...
        'distMinIndex1Based', idx_dist_min, 'distMinHalfWavelength', lengths(idx_dist_min), 'distMinLF', lf1_all(idx_dist_min) ...
    );
    meta.consistencyChecks = struct( ...
        'origCopyVsObsCopy', cmp_orig_obs, ...
        'origDefaultSeedVsSeed42', cmp_orig_seed42, ...
        'scalarVsVectorized', cmp_scalar_vec, ...
        'unitEquivalenceKipInVsNMm', si_check ...
    );
    meta.probes = probe_summaries;
    write_json(fullfile(dir_official, 'metadata.json'), meta);

    summary.officialBatchcufsm5 = struct( ...
        'origVsObsMaxCurveRelDiff', cmp_orig_obs.maxCurveRelDiff, ...
        'origVsObsMaxShapeAbsDiffAligned', cmp_orig_obs.maxShapeAbsDiffAligned, ...
        'origVsObsMinMac', cmp_orig_obs.minMac, ...
        'origVsSeed42MaxCurveRelDiff', cmp_orig_seed42.maxCurveRelDiff, ...
        'origVsSeed42MinMac', cmp_orig_seed42.minMac, ...
        'scalarVsVecMaxCurveRelDiff', cmp_scalar_vec.maxCurveRelDiff, ...
        'scalarVsVecMinMac', cmp_scalar_vec.minMac, ...
        'siUnitEquivMaxCurveRelDiff', si_check.maxCurveRelDiff, ...
        'siUnitEquivMinScaledMac', si_check.minLengthScaledMac, ...
        'siUnitEquivUnscaledMinMac', si_check.minUnscaledMac, ...
        'preStripmainMaxStressDevFrom50', max_stress_dev, ...
        'localMinHalfWavelength', lengths(idx_local_min), ...
        'localMinLF', lf1_all(idx_local_min), ...
        'distMinHalfWavelength', lengths(idx_dist_min), ...
        'distMinLF', lf1_all(idx_dist_min) ...
    );

    % =========================================================================
    % PART 4: DERIVED SMALL SUITE (BC MULTI-TERM, PURE BENDING, CLOSED BOX)
    % =========================================================================
    % 4A: Multi-term BC coupling (S-S, C-C, S-C with [1,2,3] and sparse [1,3,5])
    bc_suite = run_derived_bc_multiterm(prop, node_coarse, elem_coarse, dir_small);
    write_json(fullfile(dir_small, 'bc_multiterm.json'), bc_suite);

    % 4B: Pure bending indefinite Kg (eigs vs full QZ eig)
    pb_suite = run_derived_pure_bending(prop, node_coarse, elem_coarse, dir_small);
    write_json(fullfile(dir_small, 'pure_bending_indefinite.json'), pb_suite);

    % 4C: Closed box 170x170x4 mm SI (helpers vs analysis cutwp_prop2 + S-S & C-C)
    box_suite = run_derived_closed_box(obs_root);
    write_json(fullfile(dir_small, 'closed_box.json'), box_suite);

    summary.derivedSmallSuite = struct( ...
        'bcMultitermCases', numel(bc_suite.cases), ...
        'ssSingleTermUnionMaxRelDiff', bc_suite.ssSingleTermUnionCheck.maxRelDiff, ...
        'pureBendingPositiveRootsAtA5', pb_suite.cases{1}.fullQzPositiveFiniteCount, ...
        'pureBendingNegativeRootsAtA5', pb_suite.cases{1}.fullQzNegativeFiniteCount, ...
        'closedBoxJ', box_suite.helpersCutwpProp2.J, ...
        'closedBoxXsIsNaN', box_suite.helpersCutwpProp2.XsIsNaN ...
    );

    % =========================================================================
    % PART 5: A-01 ASYMMETRIC SECTION CHECK (M11 SIGN & THETA UNIT)
    % =========================================================================
    a01_report = run_a01_asymmetric_audit(obs_root);
    write_json(fullfile(dir_a01, 'a01_report.json'), a01_report);

    summary.a01AsymmetricAudit = struct( ...
        'sectionName', a01_report.sectionName, ...
        'Ixz', a01_report.propertiesHelpers.Ixz, ...
        'thetaRad', a01_report.propertiesHelpers.thetaRad, ...
        'thetaDeg', a01_report.propertiesHelpers.thetaDeg, ...
        'helpersVsAnalysisM11MaxAbsDiff', a01_report.keyFindings.helpersVsAnalysisM11MaxAbsDiff, ...
        'helpersVsAnalysisM11SignRatio', a01_report.keyFindings.helpersVsAnalysisM11SignRatio, ...
        'helpersM11BackCalcRelErr', a01_report.keyFindings.helpersM11BackCalcRelErr, ...
        'analysisM11BackCalcRelErr', a01_report.keyFindings.analysisM11BackCalcRelErr, ...
        'thetaDegVsRawRadMaxStressDiff', a01_report.keyFindings.thetaDegVsRawRadMaxStressDiff, ...
        'mxxToM11RoundTripHelpersMaxDiff', a01_report.keyFindings.mxxToM11RoundTripHelpersMaxDiff, ...
        'mxxToM11RoundTripAnalysisMaxDiff', a01_report.keyFindings.mxxToM11RoundTripAnalysisMaxDiff ...
    );

    write_json(summary_json_path, summary);
    fprintf('Task C MATLAB export completed successfully.\n');
end

% =============================================================================
% HELPER FUNCTIONS
% =============================================================================
function mkdir_if_needed(d)
    if ~exist(d, 'dir')
        mkdir(d);
    end
end

function write_json(path_str, obj)
    txt = jsonencode(obj, 'PrettyPrint', true);
    fid = fopen(path_str, 'w', 'n', 'UTF-8');
    if fid < 0
        error('Cannot open %s for writing.', path_str);
    end
    fwrite(fid, txt, 'char');
    fclose(fid);
end

function write_f64_bin(path_str, arr)
    fid = fopen(path_str, 'w', 'ieee-le');
    if fid < 0
        error('Cannot open %s for binary writing.', path_str);
    end
    fwrite(fid, double(arr), 'double', 0, 'ieee-le');
    fclose(fid);
end

function cmp = compare_curve_shapes(c1, s1, c2, s2)
    nL = numel(c1);
    max_curve_abs = 0;
    max_curve_rel = 0;
    max_shape_abs_raw = 0;
    max_shape_abs_aligned = 0;
    min_mac = 1.0;
    sign_flips = 0;
    worst_len = 1;
    worst_mode = 1;

    for l = 1:nL
        lf1 = c1{l}(:, 2);
        lf2 = c2{l}(:, 2);
        ad = abs(lf1 - lf2);
        rd = ad ./ max(abs(lf1), eps);
        [m_ad, ~] = max(ad);
        [m_rd, m_idx] = max(rd);
        if m_ad > max_curve_abs
            max_curve_abs = m_ad;
        end
        if m_rd > max_curve_rel
            max_curve_rel = m_rd;
            worst_len = l;
            worst_mode = m_idx;
        end

        M1 = s1{l};
        M2 = s2{l};
        nm = min(size(M1, 2), size(M2, 2));
        for j = 1:nm
            v1 = M1(:, j);
            v2 = M2(:, j);
            n1 = norm(v1);
            n2 = norm(v2);
            if n1 > 0 && n2 > 0
                mac = (v1' * v2)^2 / ((v1' * v1) * (v2' * v2));
                if mac < min_mac
                    min_mac = mac;
                end
                raw_d = max(abs(v1 - v2));
                if raw_d > max_shape_abs_raw
                    max_shape_abs_raw = raw_d;
                end
                sgn = 1;
                if (v1' * v2) < 0
                    sgn = -1;
                    sign_flips = sign_flips + 1;
                end
                al_d = max(abs(v1 - sgn * v2));
                if al_d > max_shape_abs_aligned
                    max_shape_abs_aligned = al_d;
                end
            end
        end
    end

    cmp = struct( ...
        'lengthsCompared', nL, ...
        'maxCurveAbsDiff', max_curve_abs, ...
        'maxCurveRelDiff', max_curve_rel, ...
        'worstLengthIndex1Based', worst_len, ...
        'worstModeIndex1Based', worst_mode, ...
        'maxShapeAbsDiffRaw', max_shape_abs_raw, ...
        'maxShapeAbsDiffAligned', max_shape_abs_aligned, ...
        'signFlipCount', sign_flips, ...
        'minMac', min_mac ...
    );
end

function res = compare_unit_equivalence(c_us, s_us, c_si, s_si, nnodes, L_scale)
    % Compare dimensionless load factors and verify eigenvector dimensional scaling:
    % U, V, W have length dimension [L], while R = dw/dx is dimensionless.
    % Scaling geometry by L_scale maps [U,V,W,R]_us -> [L_scale*U, L_scale*V, L_scale*W, R]_si
    % (up to overall scalar normalization).
    nL = numel(c_us);
    max_curve_rel = 0;
    min_mac_unscaled = 1.0;
    min_mac_scaled = 1.0;

    % Build diagonal scaling vector for single-term 4*nnodes DOF layout
    % [U1,V1,...,Un,Vn, W1,R1,...,Wn,Rn]
    scale_vec = ones(4 * nnodes, 1);
    scale_vec(1:2*nnodes) = L_scale; % U and V
    scale_vec(2*nnodes+1:2:4*nnodes) = L_scale; % W
    % R indices (2*nnodes+2:2:4*nnodes) remain 1.0 (dimensionless slope)

    for l = 1:nL
        lf1 = c_us{l}(:, 2);
        lf2 = c_si{l}(:, 2);
        rd = max(abs(lf1 - lf2) ./ max(abs(lf1), eps));
        if rd > max_curve_rel
            max_curve_rel = rd;
        end
        M1 = s_us{l};
        M2 = s_si{l};
        for j = 1:size(M1, 2)
            v1 = M1(:, j);
            v2 = M2(:, j);
            mac_un = (v1' * v2)^2 / ((v1' * v1) * (v2' * v2));
            if mac_un < min_mac_unscaled
                min_mac_unscaled = mac_un;
            end
            v1_sc = v1 .* scale_vec;
            mac_sc = (v1_sc' * v2)^2 / ((v1_sc' * v1_sc) * (v2' * v2));
            if mac_sc < min_mac_scaled
                min_mac_scaled = mac_sc;
            end
        end
    end

    res = struct( ...
        'lengthScaleFactor', L_scale, ...
        'maxCurveRelDiff', max_curve_rel, ...
        'minUnscaledMac', min_mac_unscaled, ...
        'minLengthScaledMac', min_mac_scaled, ...
        'dimensionalNote', 'U, V, W scale by L_scale=25.4 relative to dimensionless slope R; unscaled raw vector MAC drops whereas length-scaled MAC is ~1.0.' ...
    );
end

function out = sample_mode_3d_unamplified(node, elem, mode_vec, m_a, BC, L, xi_pts)
    % Exact unamplified 3D displacement sampling matching plotters/dispshp2.m lines 118-166
    nnodes = size(node, 1);
    nelems = size(elem, 1);
    nM = length(m_a);
    nXi = length(xi_pts);

    modeDisp = reshape(mode_vec, 4 * nnodes, nM);
    modeU = modeDisp(1:2:2*nnodes, :);
    modeV = modeDisp(2:2:2*nnodes, :);
    modeW = modeDisp(2*nnodes+1:2:end, :);
    modeR = modeDisp(2*nnodes+2:2:end, :);

    % Longitudinal basis functions at xi_pts (matching dispshp2.m lines 157-166)
    m_col = m_a(:);
    if strcmp(BC, 'S-S')
        funcUWR = sin(pi .* m_col * xi_pts);
        funcV = cos(pi .* m_col * xi_pts);
    elseif strcmp(BC, 'C-C')
        funcUWR = sin(pi .* m_col * xi_pts) .* sin(pi .* xi_pts);
        funcV = cos(pi .* m_col * xi_pts) .* sin(pi .* xi_pts) + (sin(pi .* m_col * xi_pts) .* cos(pi .* xi_pts)) ./ m_col;
    elseif strcmp(BC, 'S-C') || strcmp(BC, 'C-S')
        funcUWR = sin(pi .* (m_col + 1) * xi_pts) + ((m_col + 1) ./ m_col) .* sin(pi .* m_col * xi_pts);
        funcV = ((m_col + 1) ./ m_col) .* (cos(pi .* (m_col + 1) * xi_pts) + cos(pi .* m_col * xi_pts));
    else
        error('Unsupported BC for sampling: %s', BC);
    end

    % Nodal unamplified displacements [nnodes x nXi]
    nodalDx = modeU * funcUWR;
    nodalDy = modeV * funcV;
    nodalDz = modeW * funcUWR;

    % Strip midpoint (xb = 0.5) unamplified displacements [nelems x nXi]
    midDx = zeros(nelems, nXi);
    midDy = zeros(nelems, nXi);
    midDz = zeros(nelems, nXi);
    pt = 0.5;
    N1 = 1 - 3*pt^2 + 2*pt^3;
    N3 = 3*pt^2 - 2*pt^3;
    for e = 1:nelems
        ni = elem(e, 2);
        nj = elem(e, 3);
        dx_e = node(nj, 2) - node(ni, 2);
        dz_e = node(nj, 3) - node(ni, 3);
        b = hypot(dx_e, dz_e);
        c = dx_e / b;
        s = dz_e / b;
        N2 = (pt^3 - 2*pt^2 + pt) * b;
        N4 = (pt^3 - pt^2) * b;

        UWR2uwr = eye(6);
        UWR2uwr(1:2, 1:2) = [c, s; -s, c];
        UWR2uwr(4:5, 4:5) = [c, s; -s, c];
        uwr2uw = [1-pt, 0, 0, pt, 0, 0; 0, N1, N2, 0, N3, N4];
        uw2UW = [c, -s; s, c];

        vec6 = [modeU(ni, :); modeW(ni, :); modeR(ni, :); modeU(nj, :); modeW(nj, :); modeR(nj, :)];
        subUW = uw2UW * uwr2uw * UWR2uwr * vec6; % 2 x nM
        subV = 0.5 * (modeV(ni, :) + modeV(nj, :)); % 1 x nM

        midDx(e, :) = subUW(1, :) * funcUWR;
        midDy(e, :) = subV * funcV;
        midDz(e, :) = subUW(2, :) * funcUWR;
    end

    out = struct();
    out.length = L;
    out.BC = BC;
    out.m_a = m_a;
    out.xiPoints = xi_pts;
    out.funcUWR = funcUWR;
    out.funcV = funcV;
    out.nodalDx = nodalDx;
    out.nodalDy = nodalDy;
    out.nodalDz = nodalDz;
    out.stripMidpointDx = midDx;
    out.stripMidpointDy = midDy;
    out.stripMidpointDz = midDz;
end

function suite = run_derived_bc_multiterm(prop, node_coarse, elem_coarse, dir_small)
    % 10-node un-doubled channel under uniform +50 ksi axial compression
    % Tests S-S, C-C, S-C with consecutive m=[1,2,3] and sparse m=[1,3,5] at L=60 in.
    global ANIMUSPHERE_OBS
    node_u = node_coarse;
    node_u(:, 8) = 50.0;
    L = 60.0;
    neigs = 6;
    springs = 0;
    constraints = 0;
    GBTcon = make_zero_gbtcon(node_u, elem_coarse);

    configs = { ...
        struct('id', 'ss_123',   'BC', 'S-S', 'm_a', [1, 2, 3], 'saveBin', false), ...
        struct('id', 'ss_135',   'BC', 'S-S', 'm_a', [1, 3, 5], 'saveBin', false), ...
        struct('id', 'cc_123',   'BC', 'C-C', 'm_a', [1, 2, 3], 'saveBin', false), ...
        struct('id', 'cc_135',   'BC', 'C-C', 'm_a', [1, 3, 5], 'saveBin', true),  ...
        struct('id', 'sc_123',   'BC', 'S-C', 'm_a', [1, 2, 3], 'saveBin', false), ...
        struct('id', 'sc_135',   'BC', 'S-C', 'm_a', [1, 3, 5], 'saveBin', true)   ...
    };

    cases_out = cell(numel(configs), 1);
    for c = 1:numel(configs)
        cfg = configs{c};
        m_a = cfg.m_a;
        p_len = length(m_a);

        % Compute exact BC_I1_5 p x p matrices for all 5 integrals
        I1m = zeros(p_len, p_len);
        I2m = zeros(p_len, p_len);
        I3m = zeros(p_len, p_len);
        I4m = zeros(p_len, p_len);
        I5m = zeros(p_len, p_len);
        for r = 1:p_len
            for col = 1:p_len
                [I1m(r,col), I2m(r,col), I3m(r,col), I4m(r,col), I5m(r,col)] = BC_I1_5(cfg.BC, m_a(r), m_a(col), L);
            end
        end

        ANIMUSPHERE_OBS = struct('enabled', true, 'probe_indices', [1], 'probe_elems', [1]);
        rng(0, 'twister');
        [cv, sh] = stripmain(prop, node_u, elem_coarse, [L], springs, constraints, GBTcon, cfg.BC, {m_a}, neigs);
        pr = ANIMUSPHERE_OBS.probes(1);
        ANIMUSPHERE_OBS.enabled = false;

        Kgff_sym = (pr.Kgff + pr.Kgff') / 2;
        normK = norm(pr.Kff, 2);
        normKg = norm(Kgff_sym, 2);
        res2 = zeros(pr.nummodes, 1);
        for j = 1:pr.nummodes
            lam = pr.lf_final(j);
            phi = pr.mode_final(:, j);
            res2(j) = norm(pr.Kff * phi - lam * (Kgff_sym * phi), 2) / ((normK + abs(lam) * normKg) * norm(phi, 2));
        end

        bin_files = struct();
        if cfg.saveBin
            k_name = ['bc_' cfg.id '_K.bin'];
            kg_name = ['bc_' cfg.id '_Kg.bin'];
            write_f64_bin(fullfile(dir_small, k_name), pr.K);
            write_f64_bin(fullfile(dir_small, kg_name), pr.Kg);
            bin_files = struct('K', k_name, 'Kg', kg_name, 'shape', size(pr.K));
        end

        sample_m1 = sample_mode_3d_unamplified(node_u, elem_coarse, sh{1}(:, 1), m_a, cfg.BC, L, [0, 0.25, 0.5, 0.75, 1.0]);

        cases_out{c} = struct( ...
            'subcaseId', cfg.id, ...
            'BC', cfg.BC, ...
            'physicalLength', L, ...
            'm_a', m_a, ...
            'dofCount', size(pr.K, 1), ...
            'integrals', struct('I1', I1m, 'I2', I2m, 'I3', I3m, 'I4', I4m, 'I5', I5m), ...
            'loadFactors', cv{1}(:, 2), ...
            'mode1Vector', sh{1}(:, 1), ...
            'normalizedResiduals2Norm', res2, ...
            'matrixFiles', bin_files, ...
            'mode1UnamplifiedSamples', sample_m1 ...
        );
    end

    % Verify S-S multi-term m=[1,2,3] spectrum matches union of single-term S-S at L/1, L/2, L/3
    union_lfs = [];
    for m_val = [1, 2, 3]
        rng(0, 'twister');
        [cv_s, ~] = stripmain(prop, node_u, elem_coarse, [L / m_val], springs, constraints, GBTcon, 'S-S', {[1]}, neigs);
        union_lfs = [union_lfs; cv_s{1}(:, 2)]; %#ok<AGROW>
    end
    union_sorted = sort(union_lfs);
    ss123_lfs = cases_out{1}.loadFactors;
    max_union_rel = max(abs(ss123_lfs - union_sorted(1:neigs)) ./ union_sorted(1:neigs));

    suite = struct();
    suite.caseId = 'derived_bc_multiterm';
    suite.caseKind = 'Derived';
    suite.units = struct('length', 'in', 'force', 'kip', 'stress', 'ksi');
    suite.prop = prop;
    suite.node = node_u;
    suite.elem = elem_coarse;
    suite.cases = cases_out;
    suite.ssSingleTermUnionCheck = struct( ...
        'ss123LoadFactors', ss123_lfs, ...
        'singleTermUnionTop6', union_sorted(1:neigs), ...
        'maxRelDiff', max_union_rel ...
    );
end

function suite = run_derived_pure_bending(prop, node_coarse, elem_coarse, dir_small)
    % 10-node channel under pure Mxx bending (indefinite Kg: +50 to -50 ksi)
    global ANIMUSPHERE_OBS
    [A, xcg, zcg, Ixx, Izz, Ixz, thetap_rad, I11, I22] = cutwp_prop2(node_coarse(:, 2:3), elem_coarse(:, 2:4));
    thetap_deg = thetap_rad * 180 / pi;
    [~, Mxx_y] = yieldMP(node_coarse, 50.0, A, xcg, zcg, Ixx, Izz, Ixz, thetap_deg, I11, I22, 0);
    node_pb = stresgen(node_coarse, 0, Mxx_y, 0, 0, 0, A, xcg, zcg, Ixx, Izz, Ixz, thetap_deg, I11, I22, 0);

    lens = [5.0, 30.0];
    neigs = 10;
    GBTcon = make_zero_gbtcon(node_pb, elem_coarse);
    cases_out = cell(numel(lens), 1);

    for k = 1:numel(lens)
        a_val = lens(k);
        ANIMUSPHERE_OBS = struct('enabled', true, 'probe_indices', [1], 'probe_elems', [1]);
        rng(0, 'twister');
        [cv, sh] = stripmain(prop, node_pb, elem_coarse, [a_val], 0, 0, GBTcon, 'S-S', {[1]}, neigs);
        pr = ANIMUSPHERE_OBS.probes(1);
        ANIMUSPHERE_OBS.enabled = false;

        Kgff_sym = (pr.Kgff + pr.Kgff') / 2;
        % Full generalized QZ spectrum for independent verification of indefinite Kg
        qz_eigs = eig(pr.Kff, Kgff_sym);
        is_fin = isfinite(qz_eigs);
        qz_fin = qz_eigs(is_fin);
        qz_pos = sort(real(qz_fin(real(qz_fin) > 0 & abs(imag(qz_fin)) < 1e-6)));
        qz_neg = sort(real(qz_fin(real(qz_fin) < 0 & abs(imag(qz_fin)) < 1e-6)), 'descend');

        % Check residuals on returned modes
        normK = norm(pr.Kff, 2);
        normKg = norm(Kgff_sym, 2);
        res2 = zeros(pr.nummodes, 1);
        for j = 1:pr.nummodes
            lam = pr.lf_final(j);
            phi = pr.mode_final(:, j);
            res2(j) = norm(pr.Kff * phi - lam * (Kgff_sym * phi), 2) / ((normK + abs(lam) * normKg) * norm(phi, 2));
        end

        % Compare top returned positive roots against QZ full spectrum
        n_cmp = min(pr.nummodes, numel(qz_pos));
        eigs_vs_qz_rel = max(abs(pr.lf_final(1:n_cmp) - qz_pos(1:n_cmp)) ./ qz_pos(1:n_cmp));

        k_name = sprintf('pb_a%d_K.bin', round(a_val));
        kg_name = sprintf('pb_a%d_Kg.bin', round(a_val));
        write_f64_bin(fullfile(dir_small, k_name), pr.K);
        write_f64_bin(fullfile(dir_small, kg_name), pr.Kg);

        cases_out{k} = struct( ...
            'halfWavelength', a_val, ...
            'dofCount', size(pr.K, 1), ...
            'eigsRequestedN', pr.N_req, ...
            'eigsRawReal', real(pr.lf_raw), ...
            'eigsRawImag', imag(pr.lf_raw), ...
            'eigsFilteredPositiveCount', pr.num_pos_modes, ...
            'eigsReturnedCount', pr.nummodes, ...
            'eigsReturnedLoadFactors', pr.lf_final, ...
            'fullQzFiniteCount', sum(is_fin), ...
            'fullQzPositiveFiniteCount', numel(qz_pos), ...
            'fullQzNegativeFiniteCount', numel(qz_neg), ...
            'fullQzTop10Positive', qz_pos(1:min(10, numel(qz_pos))), ...
            'fullQzTop5NegativeClosestToZero', qz_neg(1:min(5, numel(qz_neg))), ...
            'eigsVsQzMaxRelDiff', eigs_vs_qz_rel, ...
            'normalizedResiduals2Norm', res2, ...
            'matrixFiles', struct('K', k_name, 'Kg', kg_name, 'shape', size(pr.K)) ...
        );
    end

    suite = struct();
    suite.caseId = 'derived_pure_bending_indefinite';
    suite.caseKind = 'Derived';
    suite.units = struct('length', 'in', 'force', 'kip', 'stress', 'ksi');
    suite.prop = prop;
    suite.node = node_pb;
    suite.elem = elem_coarse;
    suite.MxxApplied = Mxx_y;
    suite.cases = cases_out;
end

function suite = run_derived_closed_box(obs_root)
    % Single-cell closed rectangular/square box 170x170x4 mm (centerline 166x166 mm, 8 nodes, 8 strips)
    % SI units: N, mm, MPa; E = 210000 MPa, nu = 0.3
    E = 210000.0;
    nu = 0.3;
    G = E / (2 * (1 + nu));
    prop_si = [100, E, E, nu, nu, G];
    t = 4.0;
    w_cl = 166.0; % 170 - 4 midline
    h_cl = 166.0;
    half = w_cl / 2.0;

    % 8-node closed perimeter (2 strips per wall)
    node = [ ...
        1  -half  -half  1 1 1 1 1.0; ...
        2   0.0   -half  1 1 1 1 1.0; ...
        3   half  -half  1 1 1 1 1.0; ...
        4   half   0.0   1 1 1 1 1.0; ...
        5   half   half  1 1 1 1 1.0; ...
        6   0.0    half  1 1 1 1 1.0; ...
        7  -half   half  1 1 1 1 1.0; ...
        8  -half   0.0   1 1 1 1 1.0];
    elem = [ ...
        1 1 2 t 100; ...
        2 2 3 t 100; ...
        3 3 4 t 100; ...
        4 4 5 t 100; ...
        5 5 6 t 100; ...
        6 6 7 t 100; ...
        7 7 8 t 100; ...
        8 8 1 t 100];

    % Evaluate BOTH helpers/cutwp_prop2 and analysis/cutwp_prop2 explicitly
    props_h = call_cutwp_in_dir(fullfile(obs_root, 'helpers'), node(:, 2:3), elem(:, 2:4));
    props_a = call_cutwp_in_dir(fullfile(obs_root, 'analysis'), node(:, 2:3), elem(:, 2:4));

    % Closed-box S-S m=1 (a=200 mm) and C-C m=[1,2,3] (L=3000 mm) under 1 MPa uniform compression
    GBTcon = make_zero_gbtcon(node, elem);
    rng(0, 'twister');
    [cv_ss, ~] = stripmain(prop_si, node, elem, [200.0], 0, 0, GBTcon, 'S-S', {[1]}, 6);
    rng(0, 'twister');
    [cv_cc, ~] = stripmain(prop_si, node, elem, [3000.0], 0, 0, GBTcon, 'C-C', {[1, 2, 3]}, 6);

    % Pure bending Mxx = 1e6 N*mm (1 kN*m) at L=3000 mm S-S m=[1,2,3]
    node_mb = stresgen(node, 0, 1e6, 0, 0, 0, props_h.A, props_h.xcg, props_h.zcg, ...
        props_h.Ixx, props_h.Izz, props_h.Ixz, props_h.thetaDeg, props_h.I11, props_h.I22, 0);
    rng(0, 'twister');
    [cv_mb, ~] = stripmain(prop_si, node_mb, elem, [3000.0], 0, 0, GBTcon, 'S-S', {[1, 2, 3]}, 6);

    suite = struct();
    suite.caseId = 'derived_closed_box';
    suite.caseKind = 'Derived';
    suite.units = struct('length', 'mm', 'force', 'N', 'stress', 'MPa', 'moment', 'N*mm');
    suite.prop = prop_si;
    suite.nodeUniform1MPa = node;
    suite.nodePureBending1kNm = node_mb;
    suite.elem = elem;
    suite.helpersCutwpProp2 = props_h;
    suite.analysisCutwpProp2 = props_a;
    suite.ssUniformCompressionA200mm = cv_ss{1}(:, 2);
    suite.ccUniformCompressionL3000mmM123 = cv_cc{1}(:, 2);
    suite.ssPureBending1kNmL3000mmM123 = cv_mb{1}(:, 2);
end

function report = run_a01_asymmetric_audit(obs_root)
    % Asymmetric unequal-flange lipped Z-section in SI (mm, N, MPa)
    % Designed to have strong Ixz != 0 and principal axis angle well away from 0, 45, 90 deg.
    t = 2.0;
    node_coarse = [ ...
        1  -60.0   20.0  1 1 1 1 0.0; ...
        2  -60.0    0.0  1 1 1 1 0.0; ...
        3    0.0    0.0  1 1 1 1 0.0; ...
        4    0.0  200.0  1 1 1 1 0.0; ...
        5   80.0  200.0  1 1 1 1 0.0; ...
        6   80.0  175.0  1 1 1 1 0.0];
    elem_coarse = [ ...
        1 1 2 t 100; ...
        2 2 3 t 100; ...
        3 3 4 t 100; ...
        4 4 5 t 100; ...
        5 5 6 t 100];
    [node, elem] = doubler(node_coarse, elem_coarse);

    helpers_dir = fullfile(obs_root, 'helpers');
    analysis_dir = fullfile(obs_root, 'analysis');

    props_h = call_cutwp_in_dir(helpers_dir, node(:, 2:3), elem(:, 2:4));
    props_a = call_cutwp_in_dir(analysis_dir, node(:, 2:3), elem(:, 2:4));

    A = props_h.A; xcg = props_h.xcg; zcg = props_h.zcg;
    Ixx = props_h.Ixx; Izz = props_h.Izz; Ixz = props_h.Ixz;
    th_rad = props_h.thetaRad;
    th_deg = props_h.thetaDeg;
    I11 = props_h.I11; I22 = props_h.I22;
    Cw = props_h.Cw; w_sec = props_h.w;

    % Call both yieldMP variants with degrees AND raw radians
    fy = 345.0;
    ymp_h_deg = call_yieldmp_in_dir(helpers_dir, node, fy, A, xcg, zcg, Ixx, Izz, Ixz, th_deg, I11, I22, 1);
    ymp_a_deg = call_yieldmp_in_dir(analysis_dir, node, fy, A, xcg, zcg, Ixx, Izz, Ixz, th_deg, I11, I22, 1);
    ymp_h_rad = call_yieldmp_in_dir(helpers_dir, node, fy, A, xcg, zcg, Ixx, Izz, Ixz, th_rad, I11, I22, 1);

    % Principal moments corresponding to Mxx = +1e6 N*mm (1 kN*m), Mzz = 0 (unrestrained)
    Mref = 1e6;
    [M11_from_Mxx, M22_from_Mxx] = MxxtoM11(Mref, 0, Ixx, Izz, Ixz, th_deg, I11, I22, 0);

    % Evaluate comprehensive scenario matrix
    scenarios = { ...
        eval_stresgen_case('centroidal_Mxx_unrestrained_helpers',   helpers_dir,  node, elem, 0, Mref, 0, 0, 0, props_h, th_deg, 1, 'degrees'), ...
        eval_stresgen_case('centroidal_Mxx_unrestrained_analysis',  analysis_dir, node, elem, 0, Mref, 0, 0, 0, props_h, th_deg, 1, 'degrees'), ...
        eval_stresgen_case('centroidal_Mxx_restrained_helpers',     helpers_dir,  node, elem, 0, Mref, 0, 0, 0, props_h, th_deg, 0, 'degrees'), ...
        eval_stresgen_case('centroidal_Mzz_unrestrained_helpers',   helpers_dir,  node, elem, 0, 0, Mref, 0, 0, props_h, th_deg, 1, 'degrees'), ...
        eval_stresgen_case('principal_M11_deg_helpers',             helpers_dir,  node, elem, 0, 0, 0, Mref, 0, props_h, th_deg, 1, 'degrees'), ...
        eval_stresgen_case('principal_M11_deg_analysis',            analysis_dir, node, elem, 0, 0, 0, Mref, 0, props_h, th_deg, 1, 'degrees'), ...
        eval_stresgen_case('principal_M22_deg_helpers',             helpers_dir,  node, elem, 0, 0, 0, 0, Mref, props_h, th_deg, 1, 'degrees'), ...
        eval_stresgen_case('principal_M22_deg_analysis',            analysis_dir, node, elem, 0, 0, 0, 0, Mref, props_h, th_deg, 1, 'degrees'), ...
        eval_stresgen_case('principal_M11_rawRad_helpers',          helpers_dir,  node, elem, 0, 0, 0, Mref, 0, props_h, th_rad, 1, 'raw_radians_bug_sim'), ...
        eval_stresgen_case('principal_M11_rawRad_analysis',         analysis_dir, node, elem, 0, 0, 0, Mref, 0, props_h, th_rad, 1, 'raw_radians_bug_sim'), ...
        eval_stresgen_case('mxxToM11_roundtrip_helpers',            helpers_dir,  node, elem, 0, 0, 0, M11_from_Mxx, M22_from_Mxx, props_h, th_deg, 1, 'degrees'), ...
        eval_stresgen_case('mxxToM11_roundtrip_analysis',           analysis_dir, node, elem, 0, 0, 0, M11_from_Mxx, M22_from_Mxx, props_h, th_deg, 1, 'degrees') ...
    };

    % Also check helpers/stress_to_action on principal_M11_deg_helpers vs analysis
    node_m11_h = node; node_m11_h(:, 8) = scenarios{5}.nodalStresses;
    node_m11_a = node; node_m11_a(:, 8) = scenarios{6}.nodalStresses;
    [s2a_h_P, s2a_h_M11, s2a_h_M22, s2a_h_B, s2a_h_err] = stress_to_action(node_m11_h, xcg, zcg, th_deg, A, I11, I22, w_sec, Cw);
    [s2a_a_P, s2a_a_M11, s2a_a_M22, s2a_a_B, s2a_a_err] = stress_to_action(node_m11_a, xcg, zcg, th_deg, A, I11, I22, w_sec, Cw);

    % Quantify key discrepancies cleanly (preserving both implementations verbatim)
    s_mxx_h = scenarios{1}.nodalStresses;
    s_m11_h = scenarios{5}.nodalStresses;
    s_m11_a = scenarios{6}.nodalStresses;
    s_m11_rad_h = scenarios{9}.nodalStresses;
    s_rt_h = scenarios{11}.nodalStresses;
    s_rt_a = scenarios{12}.nodalStresses;

    nz = abs(s_m11_h) > 1e-9;
    sign_ratio = mean(s_m11_a(nz) ./ s_m11_h(nz));

    report = struct();
    report.caseId = 'derived_asymmetric_z_a01';
    report.caseKind = 'Derived';
    report.sectionName = 'AsymmetricUnequalLippedZ_200x80x60x2';
    report.units = struct('length', 'mm', 'force', 'N', 'stress', 'MPa', 'moment', 'N*mm');
    report.referenceMomentNmm = Mref;
    report.node = node;
    report.elem = elem;
    report.propertiesHelpers = props_h;
    report.propertiesAnalysis = props_a;
    report.yieldMPComparison = struct( ...
        'fy', fy, ...
        'helpersDegrees', ymp_h_deg, ...
        'analysisDegrees', ymp_a_deg, ...
        'helpersRawRadians', ymp_h_rad ...
    );
    report.mxxToM11Unrestrained = struct( ...
        'inputMxx', Mref, 'inputMzz', 0.0, ...
        'M11', M11_from_Mxx, 'M22', M22_from_Mxx ...
    );
    report.stressToActionCheck = struct( ...
        'onHelpersM11Stress', struct('P', s2a_h_P, 'M11', s2a_h_M11, 'M22', s2a_h_M22, 'B', s2a_h_B, 'err', s2a_h_err), ...
        'onAnalysisM11Stress', struct('P', s2a_a_P, 'M11', s2a_a_M11, 'M22', s2a_a_M22, 'B', s2a_a_B, 'err', s2a_a_err) ...
    );
    report.scenarios = scenarios;
    report.keyFindings = struct( ...
        'helpersVsAnalysisM11MaxAbsDiff', max(abs(s_m11_h - s_m11_a)), ...
        'helpersVsAnalysisM11SignRatio', sign_ratio, ...
        'helpersVsAnalysisM11ExactOppositeMaxErr', max(abs(s_m11_h + s_m11_a)), ...
        'helpersM11BackCalcM11', scenarios{5}.backCalculated.M11, ...
        'helpersM11BackCalcRelErr', abs(scenarios{5}.backCalculated.M11 - Mref) / Mref, ...
        'analysisM11BackCalcM11', scenarios{6}.backCalculated.M11, ...
        'analysisM11BackCalcRelErr', abs(scenarios{6}.backCalculated.M11 - Mref) / Mref, ...
        'thetaDegVsRawRadMaxStressDiff', max(abs(s_m11_h - s_m11_rad_h)), ...
        'mxxToM11RoundTripHelpersMaxDiff', max(abs(s_mxx_h - s_rt_h)), ...
        'mxxToM11RoundTripAnalysisMaxDiff', max(abs(s_mxx_h - s_rt_a)), ...
        'upstreamCallerAudit', struct( ...
            'batchcufsm5Line97ConvertsToDegrees', true, ...
            'loadingLine58ConvertsToDegrees', true, ...
            'plasticbuildLine72To80OmitsConversionPassesRadians', true, ...
            'grospropLine50ReturnsDegreesDirectly', true, ...
            'cutwpProp2ReturnsRadians', true, ...
            'status', 'DiscrepancyPreservedPendingCodexAndEReview' ...
        ) ...
    );
end

function res = eval_stresgen_case(name, fn_dir, node_in, elem, P, Mxx, Mzz, M11, M22, props, thetap_arg, unsymm, thetap_unit_label)
    orig_pwd = pwd;
    cleanup = onCleanup(@() cd(orig_pwd));
    cd(fn_dir);
    node_out = stresgen(node_in, P, Mxx, Mzz, M11, M22, ...
        props.A, props.xcg, props.zcg, props.Ixx, props.Izz, props.Ixz, ...
        thetap_arg, props.I11, props.I22, unsymm);
    clear cleanup;

    s = node_out(:, 8);
    bc = back_integrate_section_actions(node_in, elem, s, props.xcg, props.zcg, props.thetaRad);
    [max_s, idx_max] = max(s);
    [min_s, idx_min] = min(s);

    res = struct( ...
        'scenarioId', name, ...
        'implementation', [char(extractAfter(strrep(fn_dir, '\', '/'), '/')) '/stresgen.m'], ...
        'thetapArgumentPassed', thetap_arg, ...
        'thetapUnitLabel', thetap_unit_label, ...
        'unsymm', unsymm, ...
        'applied', struct('P', P, 'Mxx', Mxx, 'Mzz', Mzz, 'M11', M11, 'M22', M22), ...
        'nodalStresses', s, ...
        'maxCompressionStress', max_s, ...
        'maxCompressionNode1Based', idx_max, ...
        'maxCompressionCoordXZ', node_in(idx_max, 2:3), ...
        'minStress', min_s, ...
        'minStressNode1Based', idx_min, ...
        'minStressCoordXZ', node_in(idx_min, 2:3), ...
        'backCalculated', bc ...
    );
    % Normalize implementation string cleanly
    if endsWith(strrep(fn_dir, '\', '/'), '/helpers')
        res.implementation = 'helpers/stresgen.m';
    elseif endsWith(strrep(fn_dir, '\', '/'), '/analysis')
        res.implementation = 'analysis/stresgen.m';
    end
end

function bc = back_integrate_section_actions(node, elem, s, xcg, zcg, theta_rad)
    % Exact linear-stress midline strip integration matching cutwp_prop2 geometry
    % Conventions:
    %   P   =  int(sigma dA)
    %   Mxx =  int(sigma * (z - zcg) dA)      (+Mxx compresses +z)
    %   Mzz = -int(sigma * (x - xcg) dA)      (+Mzz tensions +x)
    %   [x1; z2] = [cos(th) sin(th); -sin(th) cos(th)] * [x-xcg; z-zcg]
    %   M11 =  int(sigma * z2 dA)             (+M11 compresses +axis2)
    %   M22 = -int(sigma * x1 dA)             (+M22 tensions +axis1)
    dx = node(:, 2) - xcg;
    dz = node(:, 3) - zcg;
    c = cos(theta_rad);
    sn = sin(theta_rad);
    x1 = c * dx + sn * dz;
    z2 = -sn * dx + c * dz;

    P_b = 0; Mxx_b = 0; Mzz_b = 0; M11_b = 0; M22_b = 0;
    for e = 1:size(elem, 1)
        ni = elem(e, 2);
        nj = elem(e, 3);
        t = elem(e, 4);
        Le = hypot(node(nj, 2) - node(ni, 2), node(nj, 3) - node(ni, 3));
        dA = Le * t;
        si = s(ni); sj = s(nj);

        P_b = P_b + dA * 0.5 * (si + sj);
        Mxx_b = Mxx_b + dA * (2*si*dz(ni) + si*dz(nj) + sj*dz(ni) + 2*sj*dz(nj)) / 6.0;
        Mzz_b = Mzz_b - dA * (2*si*dx(ni) + si*dx(nj) + sj*dx(ni) + 2*sj*dx(nj)) / 6.0;
        M11_b = M11_b + dA * (2*si*z2(ni) + si*z2(nj) + sj*z2(ni) + 2*sj*z2(nj)) / 6.0;
        M22_b = M22_b - dA * (2*si*x1(ni) + si*x1(nj) + sj*x1(ni) + 2*sj*x1(nj)) / 6.0;
    end

    bc = struct('P', P_b, 'Mxx', Mxx_b, 'Mzz', Mzz_b, 'M11', M11_b, 'M22', M22_b);
end

function out = call_cutwp_in_dir(fn_dir, coord, ends_mat)
    orig_pwd = pwd;
    cleanup = onCleanup(@() cd(orig_pwd));
    cd(fn_dir);
    [A, xcg, zcg, Ixx, Izz, Ixz, th, I11, I22, J, Xs, Ys, Cw, B1, B2, w] = cutwp_prop2(coord, ends_mat);
    clear cleanup;

    out = struct( ...
        'A', A, 'xcg', xcg, 'zcg', zcg, 'Ixx', Ixx, 'Izz', Izz, 'Ixz', Ixz, ...
        'thetaRad', th, 'thetaDeg', th * 180 / pi, ...
        'I11', I11, 'I22', I22, 'J', J, ...
        'Xs', Xs, 'Ys', Ys, 'Cw', Cw, 'B1', B1, 'B2', B2, 'w', w, ...
        'XsIsNaN', isnan(Xs), 'YsIsNaN', isnan(Ys), 'CwIsNaN', isnan(Cw), ...
        'B1IsNaN', isnan(B1), 'B2IsNaN', isnan(B2), 'wHasNaN', any(isnan(w(:))) ...
    );
end

function out = call_yieldmp_in_dir(fn_dir, node, fy, A, xcg, zcg, Ixx, Izz, Ixz, thetap, I11, I22, unsymm)
    orig_pwd = pwd;
    cleanup = onCleanup(@() cd(orig_pwd));
    cd(fn_dir);
    [Py, Mxx_y, Mzz_y, M11_y, M22_y] = yieldMP(node, fy, A, xcg, zcg, Ixx, Izz, Ixz, thetap, I11, I22, unsymm);
    clear cleanup;
    out = struct('Py', Py, 'Mxx_y', Mxx_y, 'Mzz_y', Mzz_y, 'M11_y', M11_y, 'M22_y', M22_y);
end

function GBTcon = make_zero_gbtcon(node, elem)
    nnodes = size(node, 1);
    GBTcon.ospace = 1; GBTcon.couple = 1; GBTcon.orth = 2; GBTcon.norm = 1;
    [~, ~, ~, ~, ~, ~, ~, ndm, nlm, ~] = base_properties(node, elem);
    GBTcon.local = zeros(1, nlm);
    GBTcon.dist = zeros(1, ndm);
    GBTcon.glob = zeros(1, 4);
    GBTcon.other = zeros(1, 2 * (nnodes - 1));
end
