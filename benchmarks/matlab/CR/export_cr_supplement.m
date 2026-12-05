function export_cr_supplement(orig_root, obs_root, frozen_box_json, out_dir, env_json_path, run_summary_json_path)
%EXPORT_CR_SUPPLEMENT Task C-R isolated MATLAB export for closed-box repeated-root clusters.
%
% Targets:
%   1. ssUniformCompressionA200mm      (S-S, a=200 mm, m=[1], 32 DOFs)
%   2. ccUniformCompressionL3000mmM123 (C-C, L=3000 mm, m=[1,2,3], 96 DOFs)
%
% Procedure:
%   - Reads exact frozen inputs from benchmarks/fixtures/derived_small_suite/closed_box.json.
%   - Uses official batchcufsm5.m path precedence (helpers/ before analysis/).
%   - Replays neigs=6 on both unmodified orig_copy and read-only-instrumented obs_copy.
%   - Escalates neigs incrementally (6, 7, 8, 9, ...) until crossing the root-6/7 cluster
%     with post-cluster gap certification against the full generalized spectrum.
%   - Exports lossless float64 little-endian column-major K, Kg, R and cluster/full-spectrum
%     eigenvectors, original-matrix residuals, D4 90-deg symmetry proof, and subspace angles.
%
% Output is a CANDIDATE supplement (CandidatePendingN2Review); it never modifies frozen fixtures.

    set(0, 'DefaultFigureVisible', 'off');
    mkdir_if_needed(out_dir);

    d = jsondecode(fileread(frozen_box_json));
    prop = double(d.prop(:)');
    node = double(d.nodeUniform1MPa);
    elem = double(d.elem);

    cases = { ...
        struct( ...
            'caseId', 'ssUniformCompressionA200mm', ...
            'legacyCaseId', 'derived_closed_box', ...
            'legacyField', 'ssUniformCompressionA200mm', ...
            'BC', 'S-S', ...
            'length', 200.0, ...
            'lengthKind', 'halfWavelength', ...
            'm_a', [1], ...
            'frozen6', double(d.ssUniformCompressionA200mm(:)) ...
        ), ...
        struct( ...
            'caseId', 'ccUniformCompressionL3000mmM123', ...
            'legacyCaseId', 'derived_closed_box', ...
            'legacyField', 'ccUniformCompressionL3000mmM123', ...
            'BC', 'C-C', ...
            'length', 3000.0, ...
            'lengthKind', 'physicalLength', ...
            'm_a', [1, 2, 3], ...
            'frozen6', double(d.ccUniformCompressionL3000mmM123(:)) ...
        ) ...
    };

    script_dir = fileparts(mfilename('fullpath'));

    % =========================================================================
    % PHASE 1: Unmodified orig_copy replay (k=6 and k=8)
    % =========================================================================
    restoredefaultpath;
    add_cufsm_paths_official_order(orig_root);
    addpath(script_dir, '-end');

    assert_path_resolution(orig_root, 'stripmain', 'analysis/stripmain.m');
    assert_path_resolution(orig_root, 'cutwp_prop2', 'helpers/cutwp_prop2.m');

    orig_env = capture_sanitized_env(orig_root);
    orig_results = cell(numel(cases), 1);
    for idx = 1:numel(cases)
        cfg = cases{idx};
        GBTcon = make_zero_gbtcon(node, elem);

        rng(0, 'twister');
        [cv6, sh6] = stripmain(prop, node, elem, [cfg.length], 0, 0, GBTcon, cfg.BC, {cfg.m_a}, 6);

        rng(0, 'twister');
        [cv7, sh7] = stripmain(prop, node, elem, [cfg.length], 0, 0, GBTcon, cfg.BC, {cfg.m_a}, 7);

        rng(0, 'twister');
        [cv8, sh8] = stripmain(prop, node, elem, [cfg.length], 0, 0, GBTcon, cfg.BC, {cfg.m_a}, 8);

        rng(0, 'twister');
        [cv9, sh9] = stripmain(prop, node, elem, [cfg.length], 0, 0, GBTcon, cfg.BC, {cfg.m_a}, 9);

        orig_results{idx} = struct( ...
            'lf6', cv6{1}(:, 2), ...
            'modes6', sh6{1}, ...
            'lf7', cv7{1}(:, 2), ...
            'modes7', sh7{1}, ...
            'lf8', cv8{1}(:, 2), ...
            'modes8', sh8{1}, ...
            'lf9', cv9{1}(:, 2), ...
            'modes9', sh9{1} ...
        );
    end

    % =========================================================================
    % PHASE 2: Read-only observer obs_copy replay, escalation & full spectrum
    % =========================================================================
    restoredefaultpath;
    add_cufsm_paths_official_order(obs_root);
    addpath(script_dir, '-end');

    assert_path_resolution(obs_root, 'stripmain', 'analysis/stripmain.m');
    assert_path_resolution(obs_root, 'cutwp_prop2', 'helpers/cutwp_prop2.m');

    obs_env = capture_sanitized_env(obs_root);
    env_bundle = struct('origEnv', orig_env, 'obsEnv', obs_env);
    write_json(env_json_path, env_bundle);

    global ANIMUSPHERE_OBS %#ok<GVMIS>
    cluster_gap_tol = 1e-6;
    k_base = 6;
    case_summaries = cell(numel(cases), 1);

    for idx = 1:numel(cases)
        cfg = cases{idx};
        orig_res = orig_results{idx};
        case_dir = fullfile(out_dir, cfg.caseId);
        mkdir_if_needed(case_dir);

        GBTcon = make_zero_gbtcon(node, elem);
        nnodes = size(node, 1);
        nelems = size(elem, 1);
        nM = numel(cfg.m_a);
        ndof_expected = 4 * nnodes * nM;

        fprintf('[C-R] Running case %s (BC=%s, L=%.1f mm, m=[%s], ndof=%d)...\n', ...
            cfg.caseId, cfg.BC, cfg.length, num2str(cfg.m_a), ndof_expected);

        % --- Step 2.1: Incremental escalation k = 6, 7, 8, 9, ... ---
        k_req = k_base;
        max_k = min(ndof_expected, 16);
        steps = {};
        base_K = [];
        base_Kg = [];
        base_R = [];
        base_Kff = [];
        base_Kgff = [];
        base_meta = struct();
        base_elems = [];
        modes_by_k = struct();
        lfs_by_k = struct();
        cluster_end_from_escalation = 0;

        while k_req <= max_k
            ANIMUSPHERE_OBS = struct('enabled', true, 'probe_indices', [1], 'probe_elems', 1:nelems);
            rng(0, 'twister');
            [cv, sh] = stripmain(prop, node, elem, [cfg.length], 0, 0, GBTcon, cfg.BC, {cfg.m_a}, k_req);
            pr = ANIMUSPHERE_OBS.probes(1);
            obs_meta = ANIMUSPHERE_OBS.meta;
            ANIMUSPHERE_OBS.enabled = false;

            lf_k = double(cv{1}(:, 2));
            modes_k = double(sh{1});

            if k_req == k_base
                base_K = double(pr.K);
                base_Kg = double(pr.Kg);
                base_R = double(pr.R);
                base_Kff = double(pr.Kff);
                base_Kgff = double(pr.Kgff);
                base_meta = obs_meta;
                base_elems = pr.elements;
                assert(size(base_K, 1) == ndof_expected && size(base_K, 2) == ndof_expected, 'Unexpected K shape.');
                assert(isequal(base_R, eye(ndof_expected)), 'Expected R == I for unconstrained closed box.');
                assert(isequal(base_Kff, base_K) && isequal(base_Kgff, base_Kg), 'Expected Kff==K and Kgff==Kg.');
            else
                assert(isequal(base_K, double(pr.K)), 'K changed across neigs escalation!');
                assert(isequal(base_Kg, double(pr.Kg)), 'Kg changed across neigs escalation!');
                assert(isequal(base_R, double(pr.R)), 'R changed across neigs escalation!');
            end

            % Compute original-matrix residuals (unsymmetrized K, Kg AND symmetrized Kg_sym)
            Kg_sym = 0.5 * (base_Kg + base_Kg');
            res_raw_fro = compute_residuals(base_K, base_Kg, lf_k, modes_k, 'fro');
            res_raw_2   = compute_residuals(base_K, base_Kg, lf_k, modes_k, 2);
            res_sym_fro = compute_residuals(base_K, Kg_sym, lf_k, modes_k, 'fro');
            res_sym_2   = compute_residuals(base_K, Kg_sym, lf_k, modes_k, 2);

            % Detect clusters in current returned prefix
            cls_k = detect_clusters(lf_k, cluster_gap_tol);
            crossing_end = find_cluster_stop_for_k(cls_k, k_base);
            post_cluster_count = numel(lf_k) - crossing_end;

            step_rec = struct( ...
                'requestedNeigs', k_req, ...
                'eigsRequestedN', double(pr.N_req), ...
                'numPositiveModes', double(pr.num_pos_modes), ...
                'numModesReturned', double(pr.nummodes), ...
                'rngSeed', 0, ...
                'rngType', 'twister', ...
                'rawEigenvaluesReal', double(real(pr.lf_raw(:))), ...
                'rawEigenvaluesImag', double(imag(pr.lf_raw(:))), ...
                'keptIndex1Based', double(pr.kept_index(:)), ...
                'loadFactors', lf_k(:), ...
                'normPivotIndex1Based', double(pr.norm_pivot_index(:)), ...
                'rawMatrixResidualsFroNorm', res_raw_fro(:), ...
                'rawMatrixResiduals2Norm', res_raw_2(:), ...
                'symKgResidualsFroNorm', res_sym_fro(:), ...
                'symKgResiduals2Norm', res_sym_2(:), ...
                'maxRawMatrixResidualFroNorm', max(res_raw_fro), ...
                'maxRawMatrixResidual2Norm', max(res_raw_2), ...
                'maxSymKgResidualFroNorm', max(res_sym_fro), ...
                'maxSymKgResidual2Norm', max(res_sym_2), ...
                'kBaseClusterEnd1Based', crossing_end, ...
                'postClusterRootsCaptured', post_cluster_count ...
            );
            steps{end+1, 1} = step_rec; %#ok<AGROW>

            fname_k = sprintf('k%d', k_req);
            modes_by_k.(fname_k) = modes_k;
            lfs_by_k.(fname_k) = lf_k;

            % Save modes_eigs_k{k_req}.bin
            write_f64_bin(fullfile(case_dir, sprintf('modes_eigs_k%d.bin', k_req)), modes_k);

            if post_cluster_count >= 2 && k_req >= 9
                cluster_end_from_escalation = crossing_end;
                break;
            end
            k_req = k_req + 1;
        end

        assert(cluster_end_from_escalation > 0, 'Escalation did not close cluster with post-cluster gap.');
        k_closed = cluster_end_from_escalation;
        k_confirm = k_closed + 1;

        fprintf('[C-R]   %s: cluster crossing k=6 closes at rank %d (escalated up to k=%d).\n', ...
            cfg.caseId, k_closed, k_req);

        % --- Step 2.2: Replay comparisons (orig vs obs, obs vs frozen 6) ---
        replay_k6_vs_orig = compare_eig_prefixes(orig_res.lf6, orig_res.modes6, lfs_by_k.k6, modes_by_k.k6, cluster_gap_tol);
        replay_k7_vs_orig = compare_eig_prefixes(orig_res.lf7, orig_res.modes7, lfs_by_k.k7, modes_by_k.k7, cluster_gap_tol);
        replay_k8_vs_orig = compare_eig_prefixes(orig_res.lf8, orig_res.modes8, lfs_by_k.k8, modes_by_k.k8, cluster_gap_tol);
        replay_k9_vs_orig = compare_eig_prefixes(orig_res.lf9, orig_res.modes9, lfs_by_k.k9, modes_by_k.k9, cluster_gap_tol);

        frozen_abs_diff = abs(lfs_by_k.k6(:) - cfg.frozen6(:));
        frozen_rel_diff = frozen_abs_diff ./ abs(cfg.frozen6(:));

        % --- Step 2.3: Matrix checks & lossless binary export ---
        K_sym = 0.5 * (base_K + base_K');
        Kg_sym = 0.5 * (base_Kg + base_Kg');
        [~, chol_K_flag] = chol(K_sym);
        [~, chol_Kg_flag] = chol(Kg_sym);
        assert(chol_K_flag == 0, 'Expected SPD K.');
        assert(chol_Kg_flag == 0, 'Expected SPD Kg for uniform compression.');

        write_f64_bin(fullfile(case_dir, 'K.bin'), base_K);
        write_f64_bin(fullfile(case_dir, 'Kg.bin'), base_Kg);
        write_f64_bin(fullfile(case_dir, 'R.bin'), base_R);

        matrix_checks = struct( ...
            'dofCount', ndof_expected, ...
            'KShape', size(base_K), ...
            'KgShape', size(base_Kg), ...
            'RShape', size(base_R), ...
            'RIsIdentity', isequal(base_R, eye(ndof_expected)), ...
            'maxRDevFromIdentity', max(abs(base_R - eye(ndof_expected)), [], 'all'), ...
            'KffEqualsKExact', isequal(base_Kff, base_K), ...
            'KgffEqualsKgExact', isequal(base_Kgff, base_Kg), ...
            'KMaxAsymmetry', max(abs(base_K - base_K'), [], 'all'), ...
            'KRelFroAsymmetry', norm(base_K - base_K', 'fro') / norm(base_K, 'fro'), ...
            'KgMaxAsymmetry', max(abs(base_Kg - base_Kg'), [], 'all'), ...
            'KgRelFroAsymmetry', norm(base_Kg - base_Kg', 'fro') / norm(base_Kg, 'fro'), ...
            'KFrobeniusNorm', norm(base_K, 'fro'), ...
            'KgFrobeniusNorm', norm(base_Kg, 'fro'), ...
            'K2Norm', norm(base_K, 2), ...
            'Kg2Norm', norm(base_Kg, 2), ...
            'KCond2', cond(K_sym), ...
            'KgCond2', cond(Kg_sym), ...
            'KCholeskyPositiveDefinite', (chol_K_flag == 0), ...
            'KgSymCholeskyPositiveDefinite', (chol_Kg_flag == 0) ...
        );

        % --- Step 2.4: Full-spectrum MATLAB verification (Cholesky + QZ + Raw QZ) ---
        [V_chol_raw, D_chol_raw] = eig(K_sym, Kg_sym, 'chol');
        [lam_chol, p_chol] = sort(real(diag(D_chol_raw)), 'ascend');
        V_chol = real(V_chol_raw(:, p_chol));
        % Normalize columns to max-abs = 1 (CUFSM convention)
        for j = 1:size(V_chol, 2)
            [~, p_idx] = max(abs(V_chol(:, j)));
            if V_chol(p_idx, j) ~= 0
                V_chol(:, j) = V_chol(:, j) / V_chol(p_idx, j);
            end
        end
        write_f64_bin(fullfile(case_dir, 'modes_full_chol.bin'), V_chol);

        res_chol_raw_fro = compute_residuals(base_K, base_Kg, lam_chol, V_chol, 'fro');
        res_chol_sym_fro = compute_residuals(base_K, Kg_sym, lam_chol, V_chol, 'fro');

        % QZ on (Kff, Kgff_sym) and raw QZ diagnostic on (K, Kg)
        lam_qz_sym = eig(base_Kff, Kg_sym, 'qz');
        lam_qz_raw = eig(base_K, base_Kg, 'qz');
        qz_sym_nonreal = sum(imag(lam_qz_sym) ~= 0);
        qz_sym_max_imag = max(abs(imag(lam_qz_sym)));
        qz_raw_nonreal = sum(imag(lam_qz_raw) ~= 0);
        qz_raw_max_imag = max(abs(imag(lam_qz_raw)));

        qz_sym_real_sorted = sort(real(lam_qz_sym(isfinite(lam_qz_sym))), 'ascend');
        qz_vs_chol_max_rel = max(abs(qz_sym_real_sorted - lam_chol) ./ abs(lam_chol));

        full_cls = detect_clusters(lam_chol, cluster_gap_tol);
        full_k6_end = find_cluster_stop_for_k(full_cls, k_base);
        assert(full_k6_end == k_closed, 'Full spectrum cluster boundary disagrees with eigs escalation!');

        % --- Step 2.5: Analytical D4 90-degree rotation symmetry certification ---
        P90 = build_square_box_d4_rotation(nnodes, nM);
        Sx  = build_square_box_d4_reflection_x(nnodes, nM);
        d4_cert = struct( ...
            'group', 'D4 (dihedral group of square 166x166 mm centerline closed box)', ...
            'rotationOrderCheckMaxErr', max(abs(P90^4 - eye(ndof_expected)), [], 'all'), ...
            'rotationOrthogonalityMaxErr', max(abs(P90' * P90 - eye(ndof_expected)), [], 'all'), ...
            'reflectionOrderCheckMaxErr', max(abs(Sx^2 - eye(ndof_expected)), [], 'all'), ...
            'KRotationRelCommutator', norm(P90' * base_K * P90 - base_K, 'fro') / norm(base_K, 'fro'), ...
            'KgRotationRelCommutator', norm(P90' * base_Kg * P90 - base_Kg, 'fro') / norm(base_Kg, 'fro'), ...
            'KReflectionRelCommutator', norm(Sx' * base_K * Sx - base_K, 'fro') / norm(base_K, 'fro'), ...
            'KgReflectionRelCommutator', norm(Sx' * base_Kg * Sx - base_Kg, 'fro') / norm(base_Kg, 'fro'), ...
            'mathematicalBasis', 'Exact D4 symmetry of the uniform square closed box implies any buckling mode transforming in the 2-D irreducible representation E has exact multiplicity 2 (C4 rotation eigenvalues +/-i on the 2-D eigenspace).' ...
        );

        % Build detailed cluster table for ranks 1..min(12, ndof)
        n_inspect = min(12, ndof_expected);
        inspect_cls = detect_clusters(lam_chol(1:n_inspect), cluster_gap_tol);
        cluster_records = cell(numel(inspect_cls), 1);
        k_confirm_modes = modes_by_k.(sprintf('k%d', k_confirm));
        k_confirm_lfs = lfs_by_k.(sprintf('k%d', k_confirm));

        for ci = 1:numel(inspect_cls)
            c = inspect_cls{ci};
            s1 = c.start1;
            e1 = c.end1;
            dim_c = e1 - s1 + 1;
            vals_full = lam_chol(s1:e1);
            if dim_c > 1
                spread_rel = (max(vals_full) - min(vals_full)) / max(abs(vals_full));
            else
                spread_rel = 0.0;
            end
            if s1 > 1
                gap_prev = abs(lam_chol(s1) - lam_chol(s1 - 1)) / max(abs(lam_chol(s1)), abs(lam_chol(s1 - 1)));
            else
                gap_prev = -1.0;
            end
            if e1 < ndof_expected
                gap_next = abs(lam_chol(e1 + 1) - lam_chol(e1)) / max(abs(lam_chol(e1 + 1)), abs(lam_chol(e1)));
            else
                gap_next = -1.0;
            end

            % D4 irrep analysis on full_chol subspace
            Q_c = orth(V_chol(:, s1:e1));
            inv_err_p90 = norm((eye(ndof_expected) - Q_c * Q_c') * (P90 * Q_c), 'fro');
            M_p90 = Q_c' * P90 * Q_c;
            ev_p90 = eig(M_p90);
            if dim_c == 2
                irrep_label = 'E (2-D irrep, C4 eigenvalues +/-i)';
                sq_plus_I_err = norm(M_p90 * M_p90 + eye(2), 'fro');
            else
                tr_val = trace(M_p90);
                if tr_val > 0
                    irrep_label = 'A1 or A2 (1-D irrep, C4 eigenvalue +1)';
                else
                    irrep_label = 'B1 or B2 (1-D irrep, C4 eigenvalue -1)';
                end
                sq_plus_I_err = -1.0;
            end

            rec = struct( ...
                'clusterIndex1Based', ci, ...
                'startRank1Based', s1, ...
                'endRank1Based', e1, ...
                'multiplicity', dim_c, ...
                'crossesK6Boundary', (s1 <= k_base && e1 > k_base), ...
                'fullCholEigenvalues', vals_full(:), ...
                'intraClusterMaxRelSpread', spread_rel, ...
                'relGapToPreviousCluster', gap_prev, ...
                'relGapToNextCluster', gap_next, ...
                'd4RotationSubspaceInvarianceErr', inv_err_p90, ...
                'd4RotationProjectedTrace', trace(M_p90), ...
                'd4RotationProjectedDet', det(M_p90), ...
                'd4RotationEigenvaluesReal', real(ev_p90(:)), ...
                'd4RotationEigenvaluesImag', imag(ev_p90(:)), ...
                'd4RotationSqPlusIErrForDoublet', sq_plus_I_err, ...
                'd4IrrepClassification', irrep_label ...
            );
            cluster_records{ci} = rec;
        end

        % --- Step 2.6: Subspace comparisons (k7 vs k8, k8 vs full_chol, k7 vs full_chol, k9 next cluster-complete) ---
        k_next_complete = find_cluster_stop_for_k(full_cls, k_closed + 1);
        cmp_k7_vs_k8 = compare_eig_prefixes( ...
            lfs_by_k.k7(1:k_closed), modes_by_k.k7(:, 1:k_closed), ...
            k_confirm_lfs(1:k_closed), k_confirm_modes(:, 1:k_closed), cluster_gap_tol);
        cmp_k8_vs_chol_k7 = compare_eig_prefixes( ...
            lam_chol(1:k_closed), V_chol(:, 1:k_closed), ...
            k_confirm_lfs(1:k_closed), k_confirm_modes(:, 1:k_closed), cluster_gap_tol);
        cmp_k7_vs_chol_k7 = compare_eig_prefixes( ...
            lam_chol(1:k_closed), V_chol(:, 1:k_closed), ...
            lfs_by_k.k7(1:k_closed), modes_by_k.k7(:, 1:k_closed), cluster_gap_tol);
        cmp_k9_vs_chol_next = compare_eig_prefixes( ...
            lam_chol(1:k_next_complete), V_chol(:, 1:k_next_complete), ...
            lfs_by_k.k9(1:k_next_complete), modes_by_k.k9(:, 1:k_next_complete), cluster_gap_tol);

        % --- Step 2.7: Explicit DOF mapping table ---
        dof_map = build_dof_mapping(node(:, 1), cfg.m_a);

        % --- Step 2.8: Assemble case.json ---
        case_doc = struct();
        case_doc.schemaVersion = '1.0.0';
        case_doc.supplementVersion = 'CR-v1';
        case_doc.candidateStatus = 'CandidatePendingN2Review';
        case_doc.caseId = cfg.caseId;
        case_doc.legacyFrozenCaseId = cfg.legacyCaseId;
        case_doc.legacyFrozenField = cfg.legacyField;
        case_doc.units = struct('length', 'mm', 'force', 'N', 'stress', 'MPa', 'moment', 'N*mm', 'rotation', 'rad');
        case_doc.inputs = struct( ...
            'prop', prop, ...
            'node', node, ...
            'elem', elem, ...
            'BC', cfg.BC, ...
            'length', cfg.length, ...
            'lengthKind', cfg.lengthKind, ...
            'm_a', cfg.m_a, ...
            'springs', 0, ...
            'constraints', 0, ...
            'GBTcon', GBTcon, ...
            'elprop', base_meta.elprop, ...
            'BCFlag', base_meta.BCFlag ...
        );
        case_doc.dofMapping = dof_map;
        case_doc.matrixChecks = matrix_checks;
        case_doc.binaryFiles = struct( ...
            'format', struct('dataType', 'float64', 'byteOrder', 'little-endian', 'storageOrder', 'column-major'), ...
            'K', struct('file', 'K.bin', 'shape', size(base_K)), ...
            'Kg', struct('file', 'Kg.bin', 'shape', size(base_Kg)), ...
            'R', struct('file', 'R.bin', 'shape', size(base_R)), ...
            'modesEigsK6', struct('file', 'modes_eigs_k6.bin', 'shape', size(modes_by_k.k6)), ...
            'modesEigsK7', struct('file', 'modes_eigs_k7.bin', 'shape', size(modes_by_k.k7)), ...
            'modesEigsK8', struct('file', 'modes_eigs_k8.bin', 'shape', size(modes_by_k.k8)), ...
            'modesEigsK9', struct('file', 'modes_eigs_k9.bin', 'shape', size(modes_by_k.k9)), ...
            'modesFullChol', struct('file', 'modes_full_chol.bin', 'shape', size(V_chol)) ...
        );
        case_doc.replayK6Verification = struct( ...
            'frozen6LoadFactors', cfg.frozen6(:), ...
            'replayedObsK6LoadFactors', lfs_by_k.k6(:), ...
            'replayedOrigK6LoadFactors', orig_res.lf6(:), ...
            'obsVsFrozenMaxAbsDiff', max(frozen_abs_diff), ...
            'obsVsFrozenMaxRelDiff', max(frozen_rel_diff), ...
            'obsVsOrigK6', replay_k6_vs_orig, ...
            'obsVsOrigK7', replay_k7_vs_orig, ...
            'obsVsOrigK8', replay_k8_vs_orig, ...
            'obsVsOrigK9', replay_k9_vs_orig ...
        );
        case_doc.escalationSteps = steps;
        case_doc.completedClusterRecommendation = struct( ...
            'requestedBaseK', k_base, ...
            'completedPrefixCount', k_closed, ...
            'confirmationEscalationK', k_confirm, ...
            'nextClusterCompletePrefixCount', k_next_complete, ...
            'primarySourceStep', sprintf('modes_eigs_k%d.bin (columns 1..%d)', k_confirm, k_closed), ...
            'exactClosureStep', sprintf('modes_eigs_k%d.bin (columns 1..%d)', k_closed, k_closed), ...
            'completedLoadFactorsFromK8', k_confirm_lfs(1:k_closed), ...
            'completedLoadFactorsFromK7', lfs_by_k.k7(1:k_closed), ...
            'nextPostClusterRootRank1Based', k_closed + 1, ...
            'nextPostClusterRootFromK8', k_confirm_lfs(k_closed + 1), ...
            'nextPostClusterRelGapFromK8', abs(k_confirm_lfs(k_closed + 1) - k_confirm_lfs(k_closed)) / max(abs(k_confirm_lfs(k_closed + 1)), abs(k_confirm_lfs(k_closed))) ...
        );
        case_doc.fullSpectrum = struct( ...
            'dofCount', ndof_expected, ...
            'positiveFiniteCount', sum(lam_chol > 1e-12 & isfinite(lam_chol)), ...
            'negativeFiniteCount', sum(lam_chol < 0 & isfinite(lam_chol)), ...
            'infiniteCount', sum(~isfinite(lam_chol)), ...
            'cholSortedEigenvalues', lam_chol(:), ...
            'cholMaxRawMatrixResidualFroNorm', max(res_chol_raw_fro), ...
            'cholMaxSymKgResidualFroNorm', max(res_chol_sym_fro), ...
            'cholPrefix7RawMatrixResidualsFroNorm', res_chol_raw_fro(1:k_closed), ...
            'qzSymNonRealCount', qz_sym_nonreal, ...
            'qzSymMaxImag', qz_sym_max_imag, ...
            'qzRawNonRealCount', qz_raw_nonreal, ...
            'qzRawMaxImag', qz_raw_max_imag, ...
            'qzSymVsCholMaxRelDiff', qz_vs_chol_max_rel ...
        );
        case_doc.clusterIdentification = struct( ...
            'criterionDescription', 'Adjacent positive sorted eigenvalues belong to the same cluster iff |lam_i - lam_{i-1}| <= gapTol * max(|lam_i|, |lam_{i-1}|), matching docs/NEXT_TASKS.md and tests/Animusphere.Cufsm.Tests/Verification/compare.py.', ...
            'gapTolerance', cluster_gap_tol, ...
            'd4SymmetryCertification', d4_cert, ...
            'clustersFirst12Modes', {cluster_records} ...
        );
        case_doc.subspaceComparisons = struct( ...
            'unifiedDofScalingNote', 'SI mm for U, V, W and rad for R (unit weights w=1 matching Task N compare.py box convention).', ...
            'eigsK7VsEigsK8OnCompleted7', cmp_k7_vs_k8, ...
            'eigsK8VsFullCholOnCompleted7', cmp_k8_vs_chol_k7, ...
            'eigsK7VsFullCholOnCompleted7', cmp_k7_vs_chol_k7, ...
            'eigsK9VsFullCholOnNextClusterComplete', cmp_k9_vs_chol_next ...
        );

        write_json(fullfile(case_dir, 'case.json'), case_doc);

        case_summaries{idx} = struct( ...
            'caseId', cfg.caseId, ...
            'dofCount', ndof_expected, ...
            'requestedBaseK', k_base, ...
            'completedPrefixCount', k_closed, ...
            'root6', k_confirm_lfs(6), ...
            'root7', k_confirm_lfs(7), ...
            'root8', k_confirm_lfs(8), ...
            'cluster67RelSpread', abs(k_confirm_lfs(7) - k_confirm_lfs(6)) / max(abs(k_confirm_lfs(7)), abs(k_confirm_lfs(6))), ...
            'gap7To8Rel', abs(k_confirm_lfs(8) - k_confirm_lfs(7)) / max(abs(k_confirm_lfs(8)), abs(k_confirm_lfs(7))), ...
            'obsVsFrozenK6MaxRelDiff', max(frozen_rel_diff), ...
            'obsVsOrigK8MaxRelDiff', replay_k8_vs_orig.maxEigenvalueRelDiff, ...
            'maxRawResidualFroCompleted7', max(steps{3}.rawMatrixResidualsFroNorm(1:k_closed)), ...
            'eigsK8VsFullCholMaxPrincipalAngleRad', cmp_k8_vs_chol_k7.maxClusterPrincipalAngleRad, ...
            'eigsK8VsFullCholMaxIsolatedMacLoss', cmp_k8_vs_chol_k7.maxIsolatedMacLoss, ...
            'qzRawNonRealCount', qz_raw_nonreal, ...
            'qzRawMaxImag', qz_raw_max_imag ...
        );
    end

    run_summary = struct( ...
        'schemaVersion', '1.0.0', ...
        'supplementVersion', 'CR-v1', ...
        'candidateStatus', 'CandidatePendingN2Review', ...
        'cases', {case_summaries} ...
    );
    write_json(run_summary_json_path, run_summary);
    fprintf('[C-R] MATLAB supplement export completed cleanly.\n');
end

% =============================================================================
% HELPERS
% =============================================================================
function add_cufsm_paths_official_order(cufsm_root)
    % Exact addpath order of examples/batchcufsm5.m (default prepend -> helpers shadows analysis)
    addpath(cufsm_root);
    addpath(fullfile(cufsm_root, 'analysis'));
    addpath(fullfile(cufsm_root, 'analysis', 'cFSM'));
    addpath(fullfile(cufsm_root, 'cutwp'));
    addpath(fullfile(cufsm_root, 'helpers'));
    addpath(fullfile(cufsm_root, 'interface'));
    addpath(fullfile(cufsm_root, 'plotters'));
end

function assert_path_resolution(root_dir, fn_name, expected_rel)
    resolved = strrep(which(fn_name), '\', '/');
    expected = strrep(fullfile(root_dir, expected_rel), '\', '/');
    if ~strcmpi(resolved, expected)
        error('Unexpected resolution for %s: got %s, expected %s', fn_name, resolved, expected);
    end
end

function info = capture_sanitized_env(isolated_root)
    info = struct();
    info.matlabVersion = version;
    info.matlabRelease = version('-release');
    info.architecture = computer('arch');
    info.maxNumCompThreads = maxNumCompThreads;
    info.rngState = rng;

    v = ver;
    tb = cell(numel(v), 1);
    for k = 1:numel(v)
        tb{k} = struct('name', v(k).Name, 'version', v(k).Version, 'release', v(k).Release);
    end
    info.toolboxes = tb;

    iso_norm = strrep(char(isolated_root), '\', '/');
    if endsWith(iso_norm, '/')
        iso_norm = iso_norm(1:end-1);
    end
    raw_paths = strsplit(path, pathsep);
    cufsm_paths = {};
    for k = 1:numel(raw_paths)
        p = strrep(raw_paths{k}, '\', '/');
        if startsWith(lower(p), lower(iso_norm))
            rel = p(length(iso_norm)+1:end);
            if isempty(rel)
                rel = '/';
            end
            cufsm_paths{end+1, 1} = ['<ISOLATED_CUFSM_ROOT>' rel]; %#ok<AGROW>
        end
    end
    info.cufsmSearchPathOrder = cufsm_paths;
    info.totalSearchPathEntries = numel(raw_paths);

    audited = { ...
        'doubler', 'cutwp_prop2', 'yieldMP', 'stresgen', ...
        'base_properties', 'stripmain', 'msort', 'constr_BCFlag', 'elemprop', ...
        'BC_I1_5', 'klocal', 'kglocal', 'trans', 'assemble', 'shapef' ...
    };
    which_map = struct();
    for k = 1:numel(audited)
        fname = audited{k};
        hits = which('-all', fname);
        if ischar(hits)
            hits = {hits};
        end
        sanitized_hits = cell(numel(hits), 1);
        rel_hits = cell(numel(hits), 1);
        for h = 1:numel(hits)
            hp = strrep(hits{h}, '\', '/');
            if startsWith(lower(hp), lower(iso_norm))
                rel = hp(length(iso_norm)+2:end);
                sanitized_hits{h} = ['<ISOLATED_CUFSM_ROOT>/' rel];
                rel_hits{h} = rel;
            else
                sanitized_hits{h} = '<MATLAB_OR_EXTERNAL>';
                rel_hits{h} = '';
            end
        end
        if isempty(sanitized_hits)
            active_str = '';
            active_rel = '';
        else
            active_str = sanitized_hits{1};
            active_rel = rel_hits{1};
        end
        which_map.(fname) = struct( ...
            'active', active_str, ...
            'activeRelative', active_rel, ...
            'allMatches', {sanitized_hits}, ...
            'allRelative', {rel_hits}, ...
            'shadowedCount', max(0, numel(hits) - 1) ...
        );
    end
    info.whichAll = which_map;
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

function res = compute_residuals(K, Kg, lfs, modes, mat_norm_kind)
    n_modes = numel(lfs);
    normK = norm(K, mat_norm_kind);
    normKg = norm(Kg, mat_norm_kind);
    res = zeros(n_modes, 1);
    for j = 1:n_modes
        lam = lfs(j);
        phi = modes(:, j);
        denom = (normK + abs(lam) * normKg) * norm(phi, 2);
        res(j) = norm(K * phi - lam * (Kg * phi), 2) / denom;
    end
end

function cls = detect_clusters(roots, gap_tol)
    n = numel(roots);
    cls = {};
    if n == 0
        return;
    end
    s = 1;
    for i = 2:n
        a = roots(i - 1);
        b = roots(i);
        if abs(b - a) > gap_tol * max(abs(a), abs(b))
            cls{end+1, 1} = struct('start1', s, 'end1', i - 1); %#ok<AGROW>
            s = i;
        end
    end
    cls{end+1, 1} = struct('start1', s, 'end1', n);
end

function stop_idx = find_cluster_stop_for_k(cls, k_base)
    stop_idx = 0;
    for i = 1:numel(cls)
        if cls{i}.end1 >= k_base
            stop_idx = cls{i}.end1;
            return;
        end
    end
end

function cmp = compare_eig_prefixes(ref_lfs, ref_modes, cand_lfs, cand_modes, gap_tol)
    ref_lfs = ref_lfs(:);
    cand_lfs = cand_lfs(:);
    assert(numel(ref_lfs) == numel(cand_lfs), 'Eigenvalue count mismatch.');
    assert(isequal(size(ref_modes), size(cand_modes)), 'Eigenvector matrix shape mismatch.');

    abs_diff = abs(cand_lfs - ref_lfs);
    rel_diff = abs_diff ./ max(abs(ref_lfs), eps);

    cls = detect_clusters(ref_lfs, gap_tol);
    max_mac_loss = 0.0;
    max_angle = 0.0;
    cluster_results = cell(numel(cls), 1);

    for ci = 1:numel(cls)
        s1 = cls{ci}.start1;
        e1 = cls{ci}.end1;
        d = e1 - s1 + 1;
        A = ref_modes(:, s1:e1);
        B = cand_modes(:, s1:e1);
        % Column normalize (unit 2-norm) in unified SI (mm/rad) scaling
        for j = 1:d
            A(:, j) = A(:, j) / norm(A(:, j), 2);
            B(:, j) = B(:, j) / norm(B(:, j), 2);
        end
        if d == 1
            mac = (A' * B)^2;
            mac_loss = max(0.0, 1.0 - mac);
            max_mac_loss = max(max_mac_loss, mac_loss);
            cluster_results{ci} = struct( ...
                'startRank1Based', s1, 'endRank1Based', e1, 'dimension', 1, ...
                'refSubspaceDim', 1, 'candSubspaceDim', 1, ...
                'mac', mac, 'macLoss', mac_loss, 'maxPrincipalAngleRad', 0.0 ...
            );
        else
            U = orth(A);
            V = orth(B);
            dim_u = size(U, 2);
            dim_v = size(V, 2);
            assert(dim_u == d && dim_v == d, 'Subspace rank loss detected!');
            % High-precision principal angle via sine of residual (avoids acos cancellation)
            sin_vals = svd(U - V * (V' * U));
            theta_max = asin(min(1.0, max(sin_vals)));
            max_angle = max(max_angle, theta_max);
            cluster_results{ci} = struct( ...
                'startRank1Based', s1, 'endRank1Based', e1, 'dimension', d, ...
                'refSubspaceDim', dim_u, 'candSubspaceDim', dim_v, ...
                'mac', -1.0, 'macLoss', -1.0, 'maxPrincipalAngleRad', theta_max ...
            );
        end
    end

    cmp = struct( ...
        'countCompared', numel(ref_lfs), ...
        'maxEigenvalueAbsDiff', max(abs_diff), ...
        'maxEigenvalueRelDiff', max(rel_diff), ...
        'maxIsolatedMacLoss', max_mac_loss, ...
        'minIsolatedMac', 1.0 - max_mac_loss, ...
        'maxClusterPrincipalAngleRad', max_angle, ...
        'clusters', {cluster_results} ...
    );
end

function P = build_square_box_d4_rotation(nnodes, nM)
    % 90-deg CCW rotation (x,z) -> (-z,x) on 8-node closed square box:
    % node i -> node mod(i-1+2, 8)+1; U'=-W, V'=+V, W'=+U, R'=+R
    assert(nnodes == 8, 'D4 square box helper assumes 8 nodes.');
    ndof_term = 4 * nnodes;
    P1 = zeros(ndof_term, ndof_term);
    for i = 1:nnodes
        j = mod(i - 1 + 2, nnodes) + 1;
        % Per-term DOF layout: [U1,V1,...,Un,Vn, W1,R1,...,Wn,Rn]
        u_i = 2*i - 1; v_i = 2*i; w_i = 2*nnodes + 2*i - 1; r_i = 2*nnodes + 2*i;
        u_j = 2*j - 1; v_j = 2*j; w_j = 2*nnodes + 2*j - 1; r_j = 2*nnodes + 2*j;
        P1(u_j, w_i) = -1.0;
        P1(v_j, v_i) =  1.0;
        P1(w_j, u_i) =  1.0;
        P1(r_j, r_i) =  1.0;
    end
    P = kron(eye(nM), P1);
end

function S = build_square_box_d4_reflection_x(nnodes, nM)
    % Reflection across z-axis (x,z) -> (-x,z) on 8-node square box:
    % node map: [3, 2, 1, 8, 7, 6, 5, 4]; U'=-U, V'=+V, W'=+W, R'=-R
    assert(nnodes == 8, 'D4 square box helper assumes 8 nodes.');
    node_map = [3, 2, 1, 8, 7, 6, 5, 4];
    ndof_term = 4 * nnodes;
    S1 = zeros(ndof_term, ndof_term);
    for i = 1:nnodes
        j = node_map(i);
        u_i = 2*i - 1; v_i = 2*i; w_i = 2*nnodes + 2*i - 1; r_i = 2*nnodes + 2*i;
        u_j = 2*j - 1; v_j = 2*j; w_j = 2*nnodes + 2*j - 1; r_j = 2*nnodes + 2*j;
        S1(u_j, u_i) = -1.0;
        S1(v_j, v_i) =  1.0;
        S1(w_j, w_i) =  1.0;
        S1(r_j, r_i) = -1.0;
    end
    S = kron(eye(nM), S1);
end

function dof_map = build_dof_mapping(node_ids, m_a)
    nnodes = numel(node_ids);
    nM = numel(m_a);
    ndof = 4 * nnodes * nM;
    entries = cell(ndof, 1);
    idx = 0;
    for t = 1:nM
        m_val = m_a(t);
        % Membrane block: U_1, V_1, ..., U_n, V_n
        for i = 1:nnodes
            idx = idx + 1;
            entries{idx} = struct('index1Based', idx, 'index0Based', idx - 1, 'termIndex1Based', t, 'm', m_val, 'nodeId', node_ids(i), 'component', 'U', 'unit', 'mm');
            idx = idx + 1;
            entries{idx} = struct('index1Based', idx, 'index0Based', idx - 1, 'termIndex1Based', t, 'm', m_val, 'nodeId', node_ids(i), 'component', 'V', 'unit', 'mm');
        end
        % Bending block: W_1, R_1, ..., W_n, R_n
        for i = 1:nnodes
            idx = idx + 1;
            entries{idx} = struct('index1Based', idx, 'index0Based', idx - 1, 'termIndex1Based', t, 'm', m_val, 'nodeId', node_ids(i), 'component', 'W', 'unit', 'mm');
            idx = idx + 1;
            entries{idx} = struct('index1Based', idx, 'index0Based', idx - 1, 'termIndex1Based', t, 'm', m_val, 'nodeId', node_ids(i), 'component', 'R', 'unit', 'rad');
        end
    end
    dof_map = struct( ...
        'nodeIds', node_ids(:)', ...
        'longitudinalTerms', m_a(:)', ...
        'totalDofCount', ndof, ...
        'dofOrderPerTerm', '[U_1, V_1, ..., U_n, V_n, W_1, R_1, ..., W_n, R_n]', ...
        'entries', {entries} ...
    );
end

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
