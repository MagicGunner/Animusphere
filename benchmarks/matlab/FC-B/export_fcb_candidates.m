function export_fcb_candidates(cufsmCopyRoot, outDir, timingOutPath)
%EXPORT_FCB_CANDIDATES Reproducible MATLAB candidate benchmark & numerical
%   experiment suite for Animusphere FC-B preliminary preparation.
%
%   Reads an isolated git-archive copy of cufsm-git (pinned commit
%   ab449cef8d05bb489df591d2e5b4e74571a793f5) strictly read-only and exports:
%     - outDir/cases/*.json        (deterministic numerical candidate cases)
%     - outDir/binaries/*.bin      (lossless IEEE-754 little-endian double matrices)
%     - outDir/binaries/*.meta.json (shapes, layout, DOF maps, governance tags)
%     - timingOutPath              (non-deterministic wall-clock benchmarks)
%
%   GOVERNANCE NOTICE:
%     - Candidate preliminary data only (FC pending Codex independent review).
%     - Does NOT approve any production classification algorithm.
%     - ST170 remains Unclassified (isEligibleForDesignCodeInput = false).
%     - Never modifies frozen benchmarks/fixtures/ or production src/.

    if nargin < 2 || isempty(cufsmCopyRoot) || isempty(outDir)
        error('Usage: export_fcb_candidates(cufsmCopyRoot, outDir [, timingOutPath])');
    end
    if nargin < 3 || isempty(timingOutPath)
        timingOutPath = fullfile(outDir, 'logs', 'timing_benchmark.json');
    end

    casesDir = fullfile(outDir, 'cases');
    binDir   = fullfile(outDir, 'binaries');
    logsDir  = fileparts(timingOutPath);
    if ~exist(outDir,   'dir'), mkdir(outDir);   end
    if ~exist(casesDir, 'dir'), mkdir(casesDir); end
    if ~exist(binDir,   'dir'), mkdir(binDir);   end
    if ~exist(logsDir,  'dir'), mkdir(logsDir);  end

    % Deterministic MATLAB execution environment
    prevThreads = maxNumCompThreads(1);
    cleanupThreads = onCleanup(@() maxNumCompThreads(prevThreads));
    rng(0, 'twister');

    % Add isolated cufsm-git paths (read-only)
    addpath(cufsmCopyRoot);
    addpath(fullfile(cufsmCopyRoot, 'analysis'));
    addpath(fullfile(cufsmCopyRoot, 'analysis', 'cFSM'));
    addpath(fullfile(cufsmCopyRoot, 'analysis', 'vectorized'));
    addpath(fullfile(cufsmCopyRoot, 'analysis', 'fcFSM'));
    addpath(fullfile(cufsmCopyRoot, 'cutwp'));
    addpath(fullfile(cufsmCopyRoot, 'helpers'));

    fprintf('=== Animusphere FC-B Candidate Benchmark Export ===\n');
    fprintf('MATLAB Version : %s\n', version);
    fprintf('Computer       : %s\n', computer);
    fprintf('Threads        : %d\n', maxNumCompThreads);
    fprintf('CUFSM Copy     : %s\n', cufsmCopyRoot);
    fprintf('Output Dir     : %s\n\n', outDir);

    propSteel = [100, 210000, 210000, 0.3, 0.3, 210000 / (2 * (1 + 0.3))];

    %% ========================================================================
    %  GROUP 1: Open-Section Local, Distortional, Global Modes
    %  ========================================================================
    fprintf('[1/8] Open-section L/D/G modes & permutation invariance...\n');
    g1 = struct();
    g1.groupId = 'G1_open_section_ldg';
    g1.status  = 'CandidatePreliminaryPendingFcReview';

    % 1A: Official sharp-corner lipped channel C_120X80X15X1 (fcFSM vs cFSM norm=1/2)
    [prop, node, elem, ~, BC, ~, springs, constraints, ~, cornerStrips] = ...
        load_official_example(cufsmCopyRoot, 'C_120X80X15X1');
    g1.official_C120_sharp = run_suite_case( ...
        'G1_A_Official_C120X80X15X1', 'Official', 'Open', ...
        prop, node, elem, [60, 100, 300, 600, 1200, 3000, 6000], ...
        springs, constraints, BC, repmat({1}, 1, 7), 6, cornerStrips, true, false);

    % 1B: Official rounded-corner lipped channel (with vs without cornerStrips)
    [prop2, node2, elem2, ~, BC2, ~, springs2, constraints2, ~, cornerStrips2] = ...
        load_official_example(cufsmCopyRoot, 'C_120X80X15X1_CurvedConer');
    g1.official_C120_curved_with_corners = run_suite_case( ...
        'G1_B1_Official_C120_Curved_Excl', 'Official', 'Open', ...
        prop2, node2, elem2, [100, 600, 3000], ...
        springs2, constraints2, BC2, {1, 1, 1}, 6, cornerStrips2, false, false);
    g1.official_C120_curved_without_corners = run_suite_case( ...
        'G1_B2_Official_C120_Curved_Incl_Counterexample', 'Derived', 'Open', ...
        prop2, node2, elem2, [100, 600, 3000], ...
        springs2, constraints2, BC2, {1, 1, 1}, 6, [], false, false);

    % 1C: Derived Animusphere canonical N/mm/MPa lipped channel (sharp & rounded R=3)
    [nodeLC_s, elemLC_s, cornerLC_s] = build_lipped_channel_mesh(120, 80, 15, 1.5, 0.0, 4, 0);
    nodeLC_s_ax = apply_centroidal_stress(nodeLC_s, elemLC_s, 'axial_1mpa');
    nodeLC_s_mx = apply_centroidal_stress(nodeLC_s, elemLC_s, 'pure_bending_1knm');
    g1.derived_lipped_channel_sharp_axial = run_suite_case( ...
        'G1_C1_Derived_LippedC120_Sharp_Axial', 'Derived', 'Open', ...
        propSteel, nodeLC_s_ax, elemLC_s, [80, 120, 600, 1200, 3000, 6000], ...
        0, 0, 'S-S', repmat({1}, 1, 6), 6, cornerLC_s, true, false);
    g1.derived_lipped_channel_sharp_bend = run_suite_case( ...
        'G1_C2_Derived_LippedC120_Sharp_Bend', 'Derived', 'Open', ...
        propSteel, nodeLC_s_mx, elemLC_s, [80, 120, 600, 1200, 3000, 6000], ...
        0, 0, 'S-S', repmat({1}, 1, 6), 6, cornerLC_s, true, false);

    [nodeLC_r, elemLC_r, cornerLC_r] = build_lipped_channel_mesh(120, 80, 15, 1.5, 3.0, 4, 4);
    nodeLC_r_ax = apply_centroidal_stress(nodeLC_r, elemLC_r, 'axial_1mpa');
    g1.derived_lipped_channel_rounded_axial = run_suite_case( ...
        'G1_C3_Derived_LippedC120_R3_Axial', 'Derived', 'Open', ...
        propSteel, nodeLC_r_ax, elemLC_r, [100, 600, 3000], ...
        0, 0, 'S-S', {1, 1, 1}, 6, cornerLC_r, false, false);

    % 1D: Node permutation & strip-orientation reversal invariance probe
    g1.permutation_invariance_probe = probe_permutation_invariance( ...
        prop, node, elem, cornerStrips, [100, 600, 3000]);

    % Export lossless binary fixture for G1 open channel (a=600 distortional)
    g1.binary_fixture_ref = export_binary_fixture( ...
        binDir, 'G1_open_C120_a600', prop, node, elem, 600, springs, constraints, BC, 1, 6, cornerStrips, ...
        'Official', 'Open', false);

    write_json_deterministic(fullfile(casesDir, 'G1_open_section_ldg.json'), g1);

    %% ========================================================================
    %  GROUP 2: Right-Angle (Sharp-Corner) Closed Sections
    %  ========================================================================
    fprintf('[2/8] Right-angle closed SHS/RHS, triangular dim(D)=0, and cFSM failure...\n');
    g2 = struct();
    g2.groupId = 'G2_sharp_closed_sections';
    g2.status  = 'CandidatePreliminaryPendingFcReview';

    b_lengths = [50, 100, 170, 300, 600, 1500, 3000, 6000, 9000];
    b_m = repmat({1}, 1, numel(b_lengths));

    % 2A: Sharp Square Hollow Section 170x170x4 mm (4 strips/side -> 16 nodes, 16 strips)
    [nodeSq, elemSq, ~] = build_closed_tube_mesh(170, 170, 4.0, 0.0, 4, 0);
    nodeSq_ax   = apply_centroidal_stress(nodeSq, elemSq, 'axial_1mpa');
    nodeSq_mx   = apply_centroidal_stress(nodeSq, elemSq, 'pure_bending_1knm');
    nodeSq_comb = apply_centroidal_stress(nodeSq, elemSq, 'combined_r1');

    g2.SHS170x170x4_axial = run_suite_case( ...
        'G2_A1_SHS170x170x4_Axial', 'Derived', 'ClosedSingleLoop', ...
        propSteel, nodeSq_ax, elemSq, b_lengths, 0, 0, 'S-S', b_m, 6, [], false, false);
    g2.SHS170x170x4_bend = run_suite_case( ...
        'G2_A2_SHS170x170x4_Bend', 'Derived', 'ClosedSingleLoop', ...
        propSteel, nodeSq_mx, elemSq, b_lengths, 0, 0, 'S-S', b_m, 6, [], false, false);
    g2.SHS170x170x4_comb_r1 = run_suite_case( ...
        'G2_A3_SHS170x170x4_CombR1', 'Derived', 'ClosedSingleLoop', ...
        propSteel, nodeSq_comb, elemSq, [100, 170, 600, 3000, 6000, 9000], ...
        0, 0, 'S-S', repmat({1}, 1, 6), 6, [], false, false);

    % 2B: Sharp Rectangular Hollow Section 100x200x4 mm (breaks x/z degeneracy)
    [nodeRect, elemRect, ~] = build_closed_tube_mesh(100, 200, 4.0, 0.0, 4, 0);
    nodeRect_ax = apply_centroidal_stress(nodeRect, elemRect, 'axial_1mpa');
    nodeRect_mx = apply_centroidal_stress(nodeRect, elemRect, 'pure_bending_1knm');
    r_lengths = [50, 100, 200, 600, 1500, 3000, 6000, 9000];
    r_m = repmat({1}, 1, numel(r_lengths));
    g2.RHS100x200x4_axial = run_suite_case( ...
        'G2_B1_RHS100x200x4_Axial', 'Derived', 'ClosedSingleLoop', ...
        propSteel, nodeRect_ax, elemRect, r_lengths, 0, 0, 'S-S', r_m, 6, [], false, false);
    g2.RHS100x200x4_bend = run_suite_case( ...
        'G2_B2_RHS100x200x4_Bend', 'Derived', 'ClosedSingleLoop', ...
        propSteel, nodeRect_mx, elemRect, r_lengths, 0, 0, 'S-S', r_m, 6, [], false, false);

    % 2C: Triangular closed tube (nPlate = 3 -> dim(D) = 0 degeneration)
    g2.triangular_dimD_zero = probe_triangle_dimD_zero(propSteel);

    % 2D: Traditional cFSM hard-crash counterexample on sharp closed box
    g2.traditional_cfsm_failure_probe = probe_traditional_cfsm_closed(propSteel, nodeSq_ax, elemSq);

    % Export lossless binary fixture for SHS 170x170x4 axial a=200 (matches C-R family)
    g2.binary_fixture_ref = export_binary_fixture( ...
        binDir, 'G2_SHS170x170x4_axial_a200', propSteel, nodeSq_ax, elemSq, 200, 0, 0, 'S-S', 1, 6, [], ...
        'Derived', 'ClosedSingleLoop', false);

    write_json_deterministic(fullfile(casesDir, 'G2_sharp_closed_sections.json'), g2);

    %% ========================================================================
    %  GROUP 3: ST170 R40 Large-Radius Closed Section (Unclassified in Prod!)
    %  ========================================================================
    fprintf('[3/8] ST170x170 R40 standardized thicknesses & load cases (Unclassified)...\n');
    g3 = struct();
    g3.groupId = 'G3_st170_r40';
    g3.status  = 'CandidatePreliminaryPendingFcReview';
    g3.productionClassificationPolicy = 'Unclassified';
    g3.isEligibleForDesignCodeInput   = false;
    g3.unclassifiedReason = 'Preliminary FC-B candidate benchmark only; FC research report pending Codex independent review, and ST170 lacks independent 3D shell FE verification and full 969-case sign-off.';

    st_lengths = [50, 100, 170, 250, 400, 600, 1000, 2000, 3000, 6000, 9000];
    st_m = repmat({1}, 1, numel(st_lengths));
    rep_lengths = [100, 170, 600, 1000, 3000, 6000, 9000];
    rep_m = repmat({1}, 1, numel(rep_lengths));

    % Default pilot mesh: straightSub=8, cornerSub=8 (64 nodes, 64 strips, 32 corner strips)
    [nodeST4, elemST4, cornerST4] = build_closed_tube_mesh(170, 170, 4.0, 40.0, 8, 8);
    [nodeST2, elemST2, cornerST2] = build_closed_tube_mesh(170, 170, 2.0, 40.0, 8, 8);
    [nodeST6, elemST6, cornerST6] = build_closed_tube_mesh(170, 170, 6.0, 40.0, 8, 8);

    g3.t4_axial_1mpa = run_suite_case( ...
        'G3_ST170_t4_Axial_1MPa', 'Standardized', 'ClosedSingleLoop', ...
        propSteel, apply_centroidal_stress(nodeST4, elemST4, 'axial_1mpa'), elemST4, ...
        st_lengths, 0, 0, 'S-S', st_m, 6, cornerST4, false, true);
    g3.t4_pure_bending_1knm = run_suite_case( ...
        'G3_ST170_t4_PureBending_1kNm', 'Standardized', 'ClosedSingleLoop', ...
        propSteel, apply_centroidal_stress(nodeST4, elemST4, 'pure_bending_1knm'), elemST4, ...
        st_lengths, 0, 0, 'S-S', st_m, 6, cornerST4, false, true);
    g3.t4_combined_r05 = run_suite_case( ...
        'G3_ST170_t4_Combined_r0p5', 'Standardized', 'ClosedSingleLoop', ...
        propSteel, apply_centroidal_stress(nodeST4, elemST4, 'combined_r05'), elemST4, ...
        rep_lengths, 0, 0, 'S-S', rep_m, 6, cornerST4, false, true);
    g3.t4_combined_r10 = run_suite_case( ...
        'G3_ST170_t4_Combined_r1p0', 'Standardized', 'ClosedSingleLoop', ...
        propSteel, apply_centroidal_stress(nodeST4, elemST4, 'combined_r1'), elemST4, ...
        rep_lengths, 0, 0, 'S-S', rep_m, 6, cornerST4, false, true);
    g3.t4_combined_r20 = run_suite_case( ...
        'G3_ST170_t4_Combined_r2p0', 'Standardized', 'ClosedSingleLoop', ...
        propSteel, apply_centroidal_stress(nodeST4, elemST4, 'combined_r2'), elemST4, ...
        rep_lengths, 0, 0, 'S-S', rep_m, 6, cornerST4, false, true);

    % t=2.0 mm and t=6.0 mm pilot cases
    g3.t2_axial_1mpa = run_suite_case( ...
        'G3_ST170_t2_Axial_1MPa', 'Standardized', 'ClosedSingleLoop', ...
        propSteel, apply_centroidal_stress(nodeST2, elemST2, 'axial_1mpa'), elemST2, ...
        rep_lengths, 0, 0, 'S-S', rep_m, 6, cornerST2, false, true);
    g3.t2_pure_bending_1knm = run_suite_case( ...
        'G3_ST170_t2_PureBending_1kNm', 'Standardized', 'ClosedSingleLoop', ...
        propSteel, apply_centroidal_stress(nodeST2, elemST2, 'pure_bending_1knm'), elemST2, ...
        rep_lengths, 0, 0, 'S-S', rep_m, 6, cornerST2, false, true);
    g3.t6_axial_1mpa = run_suite_case( ...
        'G3_ST170_t6_Axial_1MPa', 'Standardized', 'ClosedSingleLoop', ...
        propSteel, apply_centroidal_stress(nodeST6, elemST6, 'axial_1mpa'), elemST6, ...
        rep_lengths, 0, 0, 'S-S', rep_m, 6, cornerST6, false, true);
    g3.t6_pure_bending_1knm = run_suite_case( ...
        'G3_ST170_t6_PureBending_1kNm', 'Standardized', 'ClosedSingleLoop', ...
        propSteel, apply_centroidal_stress(nodeST6, elemST6, 'pure_bending_1knm'), elemST6, ...
        rep_lengths, 0, 0, 'S-S', rep_m, 6, cornerST6, false, true);

    % Export lossless binary fixture for ST170 t=4 (4x4 mesh) axial a=1000 (pure D=99.9%)
    [nodeST4_4, elemST4_4, cornerST4_4] = build_closed_tube_mesh(170, 170, 4.0, 40.0, 4, 4);
    nodeST4_4_ax = apply_centroidal_stress(nodeST4_4, elemST4_4, 'axial_1mpa');
    nodeST4_4_mx = apply_centroidal_stress(nodeST4_4, elemST4_4, 'pure_bending_1knm');
    g3.binary_fixture_ref = export_binary_fixture( ...
        binDir, 'G3_ST170_t4_4x4_axial_a1000', propSteel, nodeST4_4_ax, elemST4_4, 1000, ...
        0, 0, 'S-S', 1, 6, cornerST4_4, 'Standardized', 'ClosedSingleLoop', true);

    write_json_deterministic(fullfile(casesDir, 'G3_st170_r40.json'), g3);

    %% ========================================================================
    %  GROUP 4: Corner Strip Identification & Radius Transition Boundary
    %  ========================================================================
    fprintf('[4/8] Corner strip identification, angle heuristics & radius sweep...\n');
    g4 = struct();
    g4.groupId = 'G4_corner_strip_identification';
    g4.status  = 'CandidatePreliminaryPendingFcReview';

    % 4A: Corner radius sweep R = 0..80 mm (finer around 40-60 mm)
    g4.radius_perimeter_sweep = probe_radius_sweep(propSteel, [0, 10, 20, 30, 40, 45, 50, 55, 60, 70, 80]);

    % 4B: Explicit CornerStripIds vs Omitted [] vs Chord-Angle Heuristic across subdivisions
    g4.corner_detection_comparison = probe_corner_detection_methods(propSteel);

    % 4C: Official CircularTube_D100X1 (rho_c = 100%, NotApplicable counterexample)
    [prop4, node4, elem4, ~, BC4, ~, springs4, constraints4, ~, cornerStrips4] = ...
        load_official_example(cufsmCopyRoot, 'CircularTube_D100X1');
    g4.official_circular_tube_D100X1 = run_suite_case( ...
        'G4_C_Official_CircularTube_D100X1', 'Official', 'ClosedSingleLoop', ...
        prop4, node4, elem4, [20, 100, 500, 1500, 3000], ...
        springs4, constraints4, BC4, repmat({1}, 1, 5), 6, cornerStrips4, false, false);

    write_json_deterministic(fullfile(casesDir, 'G4_corner_strip_identification.json'), g4);

    %% ========================================================================
    %  GROUP 5: Mixed G+D Hybrid Modes & Racking Kinematics
    %  ========================================================================
    fprintf('[5/8] Mixed G+D racking kinematics, constrained curveG/curveD pitfalls...\n');
    g5 = struct();
    g5.groupId = 'G5_mixed_gd_modes';
    g5.status  = 'CandidatePreliminaryPendingFcReview';
    g5.productionClassificationPolicy = 'Unclassified';
    g5.isEligibleForDesignCodeInput   = false;

    % Detailed racking kinematics + constrained curveG/curveD diagnostics across t=2,4,6 & L=2000..9000
    g5.st170_racking_kinematics = probe_mixed_gd_racking(propSteel);

    % Export lossless binary fixture for ST170 t=4 4x4 pure bending L=3000 S-S (Mixed G+D)
    g5.binary_fixture_ref = export_binary_fixture( ...
        binDir, 'G5_ST170_t4_4x4_bend_L3000_MixedGD', propSteel, nodeST4_4_mx, elemST4_4, 3000, ...
        0, 0, 'S-S', 1, 6, cornerST4_4, 'Standardized', 'ClosedSingleLoop', true);

    write_json_deterministic(fullfile(casesDir, 'G5_mixed_gd_modes.json'), g5);

    %% ========================================================================
    %  GROUP 6: Mesh & Longitudinal Expansion Term Convergence
    %  ========================================================================
    fprintf('[6/8] Separate straight/corner mesh & S-S/C-C/S-C longitudinal term convergence...\n');
    g6 = struct();
    g6.groupId = 'G6_mesh_and_term_convergence';
    g6.status  = 'CandidatePreliminaryPendingFcReview';
    g6.productionClassificationPolicy = 'Unclassified';
    g6.isEligibleForDesignCodeInput   = false;

    % 6A: Separate straight refinement (cornerSub fixed at 8), separate corner refinement (straightSub fixed at 8),
    %     and simultaneous refinement (4x4, 8x8, 12x12) WITH vs WITHOUT cornerStrips
    g6.mesh_refinement = probe_mesh_refinement(propSteel);

    % 6B: Longitudinal term convergence on ST170 t=4 (4x4 mesh) for S-S, C-C, S-C
    %     Includes L=3000 m=1:3, 1:6, 1:10, 1:16 (shows C-C/S-C mode flip & convergence!)
    %     plus L=6000, 9000 m=1:3, 1:6, 1:10, and sparse term set m=[1, 3, 5]
    g6.longitudinal_term_convergence = probe_longitudinal_convergence(propSteel, nodeST4_4_ax, nodeST4_4_mx, elemST4_4, cornerST4_4);

    % Export lossless binary fixture for ST170 S-C multi-term (m=1:3, L=6000, 384 DOF)
    g6.binary_fixture_ref = export_binary_fixture( ...
        binDir, 'G6_ST170_t4_4x4_SC_L6000_m1_3_bend', propSteel, nodeST4_4_mx, elemST4_4, 6000, ...
        0, 0, 'S-C', 1:3, 6, cornerST4_4, 'Standardized', 'ClosedSingleLoop', true);

    write_json_deterministic(fullfile(casesDir, 'G6_mesh_and_term_convergence.json'), g6);

    %% ========================================================================
    %  GROUP 7: Subspace Invariance Under Degenerate/Repeated-Root Cluster Rotation
    %  ========================================================================
    fprintf('[7/8] Repeated-root cluster rotation & physical mode-crossing bisection...\n');
    g7 = struct();
    g7.groupId = 'G7_cluster_rotation_invariance';
    g7.status  = 'CandidatePreliminaryPendingFcReview';

    g7.same_class_ST170_L6000_axial = probe_cluster_rotation_same_class( ...
        propSteel, nodeST4_4_ax, elemST4_4, cornerST4_4, 6000, 'ST170_t4_4x4_SS_L6000_axial');
    g7.same_class_SHS170_a200_axial = probe_shs_a200_clusters(propSteel, nodeSq_ax, elemSq);
    g7.physical_crossing_mixed_class = probe_physical_mode_crossing_cluster( ...
        propSteel, nodeST4_4_ax, elemST4_4, cornerST4_4);

    % Export lossless binary cluster fixtures (same-class G+G and physical mixed-class L+G)
    g7.binary_fixture_same_class = export_binary_fixture( ...
        binDir, 'G7_ST170_t4_4x4_cluster_GG_L6000', propSteel, nodeST4_4_ax, elemST4_4, 6000, ...
        0, 0, 'S-S', 1, 6, cornerST4_4, 'Standardized', 'ClosedSingleLoop', true);
    aCross = g7.physical_crossing_mixed_class.bisectedCrossingHalfWavelengthMm;
    g7.binary_fixture_mixed_class = export_binary_fixture( ...
        binDir, 'G7_ST170_t4_4x4_cluster_LG_crossing', propSteel, nodeST4_4_ax, elemST4_4, aCross, ...
        0, 0, 'S-S', 1, 6, cornerST4_4, 'Standardized', 'ClosedSingleLoop', true);

    write_json_deterministic(fullfile(casesDir, 'G7_cluster_rotation_invariance.json'), g7);

    %% ========================================================================
    %  GROUP 8: fcFSM Energy Projection & Numerical Closure Error
    %  ========================================================================
    fprintf('[8/8] Energy projection conditioning, closure error & constrained R...\n');
    [g8, timingData] = probe_energy_projection_and_closure( ...
        cufsmCopyRoot, propSteel, nodeST4, elemST4, cornerST4, nodeST4_4_ax, nodeST4_4_mx, elemST4_4, cornerST4_4);
    g8.groupId = 'G8_energy_projection_and_closure';
    g8.status  = 'CandidatePreliminaryPendingFcReview';

    % Export lossless binary fixture for Official A5 constrained multi-term (non-trivial R)
    [prop5, node5, elem5, ~, BC5, ~, springs5, constraints5, ~, cornerStrips5] = ...
        load_official_example(cufsmCopyRoot, 'C_120X80X15X1_m=1to5_N5Uz=0_N7Ux=N15Uz');
    g8.binary_fixture_constrained_R = export_binary_fixture( ...
        binDir, 'G8_Official_A5_constrained_m1_2_L600', prop5, node5, elem5, 600, ...
        springs5, constraints5, BC5, 1:2, 6, cornerStrips5, 'Official', 'Open', false);

    write_json_deterministic(fullfile(casesDir, 'G8_energy_projection_and_closure.json'), g8);

    % Save timing data separately (not subject to byte-identical repeatability check)
    timingPayload = struct();
    timingPayload.note = 'Wall-clock timings vary slightly across runs and are intentionally isolated from deterministic candidate benchmark JSONs.';
    timingPayload.matlabVersion = version;
    timingPayload.computer = computer;
    timingPayload.maxNumCompThreads = maxNumCompThreads;
    timingPayload.benchmarks = timingData;
    write_json_deterministic(timingOutPath, timingPayload);

    fprintf('\n=== FC-B Candidate Benchmark Export Completed Cleanly ===\n');
end

%% ============================================================================
%  Helper: Load official fcFSM example strictly read-only from isolated copy
%  ============================================================================
function [prop, node, elem, lengths, BC, m_all, springs, constraints, neigs, cornerStrips] = ...
        load_official_example(cufsmCopyRoot, nameExample)
    curDir = pwd;
    exDir = fullfile(cufsmCopyRoot, 'examples', 'fcFSM_examples', nameExample);
    cd(exDir);
    try
        [prop, node, elem, lengths, BC, m_all, springs, constraints, neigs, cornerStrips] = modelData(cufsmCopyRoot);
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
        % Segment 1: flat-bottom (-cx,-hz) -> (cx,-hz)
        [xs, zs, isCorner] = append_linear(xs, zs, isCorner, -cx, -hz,  cx, -hz, straightSub, false);
        % Segment 2: corner-bottom-right (-pi/2 -> 0)
        [xs, zs, isCorner] = append_arc(xs, zs, isCorner,  cx, -cz, rm, -0.5*pi, 0.0, cornerSub, true);
        % Segment 3: flat-right (hx,-cz) -> (hx,cz)
        [xs, zs, isCorner] = append_linear(xs, zs, isCorner,  hx, -cz,  hx,  cz, straightSub, false);
        % Segment 4: corner-top-right (0 -> pi/2)
        [xs, zs, isCorner] = append_arc(xs, zs, isCorner,  cx,  cz, rm, 0.0, 0.5*pi, cornerSub, true);
        % Segment 5: flat-top (cx,hz) -> (-cx,hz)
        [xs, zs, isCorner] = append_linear(xs, zs, isCorner,  cx,  hz, -cx,  hz, straightSub, false);
        % Segment 6: corner-top-left (pi/2 -> pi)
        [xs, zs, isCorner] = append_arc(xs, zs, isCorner, -cx,  cz, rm, 0.5*pi, pi, cornerSub, true);
        % Segment 7: flat-left (-hx,cz) -> (-hx,-cz)
        [xs, zs, isCorner] = append_linear(xs, zs, isCorner, -hx,  cz, -hx, -cz, straightSub, false);
        % Segment 8: corner-bottom-left (pi -> 3*pi/2)
        [xs, zs, isCorner] = append_arc(xs, zs, isCorner, -cx, -cz, rm, pi, 1.5*pi, cornerSub, true);
    end

    n = numel(xs);
    node = zeros(n, 8);
    node(:, 1) = (1:n)';
    node(:, 2) = xs;
    node(:, 3) = zs;
    node(:, 4:7) = 1; % all DOFs free

    elem = zeros(n, 5);
    for i = 1:n
        j = mod(i, n) + 1;
        elem(i, :) = [i, i, j, t, 100];
    end
    cornerStrips = find(isCorner)';
end

%% ============================================================================
%  Helper: Build lipped channel midline mesh matching PresetSectionMeshGenerator.cs
%  ============================================================================
function [node, elem, cornerStrips] = build_lipped_channel_mesh(H, B, D, t, outerR, straightSub, cornerSub)
    hm = H - t;
    bm = B - t;
    dm = D - 0.5 * t;
    halfHm = 0.5 * hm;

    xs = [];
    zs = [];
    isCorner = [];

    if outerR <= 0
        pts = [bm, -halfHm + dm; bm, -halfHm; 0, -halfHm; 0, halfHm; bm, halfHm; bm, halfHm - dm];
        for seg = 1:5
            p1 = pts(seg, :);
            p2 = pts(seg+1, :);
            [xs, zs, isCorner] = append_linear(xs, zs, isCorner, p1(1), p1(2), p2(1), p2(2), straightSub, false);
        end
        xs(end+1, 1) = pts(end, 1);
        zs(end+1, 1) = pts(end, 2);
    else
        rm = outerR - 0.5 * t;
        % bottom lip tip -> bottom-right corner -> bottom flange -> bottom-left corner -> web -> top-left corner -> top flange -> top-right corner -> top lip tip
        [xs, zs, isCorner] = append_linear(xs, zs, isCorner, bm, -halfHm + dm, bm, -halfHm + rm, straightSub, false);
        [xs, zs, isCorner] = append_arc(xs, zs, isCorner, bm - rm, -halfHm + rm, rm, 0.0, -0.5*pi, cornerSub, true);
        [xs, zs, isCorner] = append_linear(xs, zs, isCorner, bm - rm, -halfHm, rm, -halfHm, straightSub, false);
        [xs, zs, isCorner] = append_arc(xs, zs, isCorner, rm, -halfHm + rm, rm, -0.5*pi, -pi, cornerSub, true);
        [xs, zs, isCorner] = append_linear(xs, zs, isCorner, 0, -halfHm + rm, 0, halfHm - rm, straightSub, false);
        [xs, zs, isCorner] = append_arc(xs, zs, isCorner, rm, halfHm - rm, rm, pi, 0.5*pi, cornerSub, true);
        [xs, zs, isCorner] = append_linear(xs, zs, isCorner, rm, halfHm, bm - rm, halfHm, straightSub, false);
        [xs, zs, isCorner] = append_arc(xs, zs, isCorner, bm - rm, halfHm - rm, rm, 0.5*pi, 0.0, cornerSub, true);
        [xs, zs, isCorner] = append_linear(xs, zs, isCorner, bm, halfHm - rm, bm, halfHm - dm, straightSub, false);
        xs(end+1, 1) = bm;
        zs(end+1, 1) = halfHm - dm;
    end

    n = numel(xs);
    node = zeros(n, 8);
    node(:, 1) = (1:n)';
    node(:, 2) = xs;
    node(:, 3) = zs;
    node(:, 4:7) = 1;

    ne = n - 1;
    elem = zeros(ne, 5);
    for i = 1:ne
        elem(i, :) = [i, i, i + 1, t, 100];
    end
    cornerStrips = find(isCorner)';
end

function [xs, zs, isCorner] = append_linear(xs, zs, isCorner, x1, z1, x2, z2, nSub, cornerFlag)
    for k = 0:(nSub - 1)
        f = k / nSub;
        xs(end+1, 1) = x1 + f * (x2 - x1); %#ok<AGROW>
        zs(end+1, 1) = z1 + f * (z2 - z1); %#ok<AGROW>
        isCorner(end+1, 1) = cornerFlag; %#ok<AGROW>
    end
end

function [xs, zs, isCorner] = append_arc(xs, zs, isCorner, cx, cz, r, aStart, aEnd, nSub, cornerFlag)
    for k = 0:(nSub - 1)
        ang = aStart + (k / nSub) * (aEnd - aStart);
        xs(end+1, 1) = cx + r * cos(ang); %#ok<AGROW>
        zs(end+1, 1) = cz + r * sin(ang); %#ok<AGROW>
        isCorner(end+1, 1) = cornerFlag; %#ok<AGROW>
    end
end

%% ============================================================================
%  Helper: Compute exact thin-walled midline centroidal stresses (06-validation.md)
%  ============================================================================
function nodeOut = apply_centroidal_stress(node, elem, loadKind)
    nodeOut = node;
    x = node(:, 2);
    z = node(:, 3);
    A = 0; Sx = 0; Sz = 0;
    for e = 1:size(elem, 1)
        i = elem(e, 2); j = elem(e, 3); t = elem(e, 4);
        L = hypot(x(j) - x(i), z(j) - z(i));
        ae = L * t;
        A  = A  + ae;
        Sx = Sx + ae * 0.5 * (x(i) + x(j));
        Sz = Sz + ae * 0.5 * (z(i) + z(j));
    end
    xc = Sx / A;
    zc = Sz / A;

    Ix = 0; Iz = 0; Ixz = 0;
    for e = 1:size(elem, 1)
        i = elem(e, 2); j = elem(e, 3); t = elem(e, 4);
        dx1 = x(i) - xc; dz1 = z(i) - zc;
        dx2 = x(j) - xc; dz2 = z(j) - zc;
        L = hypot(dx2 - dx1, dz2 - dz1);
        ae = L * t;
        Ix  = Ix  + (ae / 3) * (dz1^2 + dz1*dz2 + dz2^2);
        Iz  = Iz  + (ae / 3) * (dx1^2 + dx1*dx2 + dx2^2);
        Ixz = Ixz + (ae / 6) * (2*dx1*dz1 + dx1*dz2 + dx2*dz1 + 2*dx2*dz2);
    end

    % Positive Mx = +1 kN*m = 1e6 N*mm -> top (+z) in compression (+sigma)
    Mx = 1.0e6;
    dz = z - zc;
    dx = x - xc;
    detI = Ix * Iz - Ixz^2;
    sigmaBend = (Mx / detI) * (Iz * dz - Ixz * dx);
    sPeak = max(sigmaBend);

    switch loadKind
        case 'axial_1mpa'
            nodeOut(:, 8) = 1.0;
        case 'pure_bending_1knm'
            nodeOut(:, 8) = sigmaBend;
        case 'combined_r05'
            nodeOut(:, 8) = sigmaBend + 0.5 * sPeak;
        case 'combined_r1'
            nodeOut(:, 8) = sigmaBend + 1.0 * sPeak;
        case 'combined_r2'
            nodeOut(:, 8) = sigmaBend + 2.0 * sPeak;
        otherwise
            error('Unknown loadKind: %s', loadKind);
    end
end

%% ============================================================================
%  Helper: Assemble exact FSM matrices K, Kg, R using upstream cufsm-git
%  ============================================================================
function [K, Kg, R, K_B, Kg_B] = assemble_fsm_system(prop, node, elem, a, springs, constraints, BC, m_a)
    nnodes = size(node, 1);
    nelems = size(elem, 1);
    totalm = numel(m_a);
    elprop = elemprop(node, elem, nnodes, nelems);

    K  = sparse(4*nnodes*totalm, 4*nnodes*totalm);
    Kg = sparse(4*nnodes*totalm, 4*nnodes*totalm);
    for i = 1:nelems
        t = elem(i, 4);
        b = elprop(i, 2);
        row = find(elem(i, 5) == prop(:, 1), 1);
        Ex = prop(row, 2); Ey = prop(row, 3);
        vx = prop(row, 4); vy = prop(row, 5);
        G  = prop(row, 6);
        nodei = elem(i, 2); nodej = elem(i, 3);
        Ty1 = node(nodei, 8) * t;
        Ty2 = node(nodej, 8) * t;
        k_l  = klocal(Ex, Ey, vx, vy, G, t, a, b, BC, m_a);
        kg_l = kglocal(a, b, Ty1, Ty2, BC, m_a);
        alpha = elprop(i, 3);
        [k, kg] = trans(alpha, k_l, kg_l, m_a);
        [K, Kg] = assemble(K, Kg, k, kg, nodei, nodej, nnodes, m_a);
    end

    if ~isempty(springs) && size(springs, 2) == 10 && springs(1, 1) ~= 0
        for i = 1:size(springs, 1)
            ku = springs(i, 4); kv = springs(i, 5);
            kw = springs(i, 6); kq = springs(i, 7);
            discrete = springs(i, 9);
            ys = springs(i, 10) * a;
            ks_l = spring_klocal(ku, kv, kw, kq, a, BC, m_a, discrete, ys);
            nodei = springs(i, 2); nodej = springs(i, 3);
            if nodej == 0
                alpha = 0;
            else
                dx = node(nodej, 2) - node(nodei, 2);
                dz = node(nodej, 3) - node(nodei, 3);
                if hypot(dx, dz) < 1e-10 || springs(i, 8) == 0
                    alpha = 0;
                else
                    alpha = atan2(dz, dx);
                end
            end
            ks = spring_trans(alpha, ks_l, m_a);
            K = spring_assemble(K, ks, nodei, nodej, nnodes, m_a);
        end
    end

    BCFlag = constr_BCFlag(node, constraints);
    if BCFlag == 0
        R = speye(4*nnodes*totalm);
    else
        Ruser = constr_user(node, constraints, m_a);
        Ru0 = null(Ruser');
        R = null(Ru0');
    end

    K_B  = full(R' * K * R);
    K_B  = 0.5 * (K_B + K_B');
    Kg_B = full(R' * Kg * R);
    Kg_B = 0.5 * (Kg_B + Kg_B');
end

%% ============================================================================
%  Helper: Cholesky-whitened K_B-orthogonal fcFSM projection (exact reference)
%  ============================================================================
function proj = cholesky_fcfsm_project(K_B, R, J_GD_one, J_D_one, m_a, modesFull)
    totalm = numel(m_a);
    J_GD = kron(eye(totalm), J_GD_one);
    J_D  = kron(eye(totalm), J_D_one);

    J_B_GD = full(R' * J_GD);
    J_B_D  = J_B_GD * J_D;

    K_sym = 0.5 * (K_B + K_B');
    [L_K, pChol] = chol(K_sym, 'lower');
    if pChol ~= 0
        error('K_B is not symmetric positive definite (chol flag=%d).', pChol);
    end

    % Whitened force matrices
    J_GD_tilde = L_K \ J_B_GD;
    if ~isempty(J_B_D) && size(J_B_D, 2) > 0
        J_D_tilde = J_GD_tilde * J_D;
        Q_D = orth(J_D_tilde);
    else
        Q_D = zeros(size(K_sym, 1), 0);
    end

    % Orthogonal remainder for G (with re-orthogonalization pass)
    if ~isempty(Q_D)
        J_G_rem = J_GD_tilde - Q_D * (Q_D' * J_GD_tilde);
        J_G_rem = J_G_rem - Q_D * (Q_D' * J_G_rem);
    else
        J_G_rem = J_GD_tilde;
    end
    Q_G = orth(J_G_rem);
    if ~isempty(Q_D) && ~isempty(Q_G)
        Q_G = Q_G - Q_D * (Q_D' * Q_G);
        Q_G = orth(Q_G);
    end

    nFree = size(K_sym, 1);
    dimD  = size(Q_D, 2);
    dimG  = size(Q_G, 2);
    dimL  = nFree - dimD - dimG;

    orthErrDG = 0.0;
    if dimD > 0 && dimG > 0
        orthErrDG = norm(Q_D' * Q_G, 'fro');
    end

    % Project all columns of modesFull
    nModes = size(modesFull, 2);
    shares = zeros(nModes, 4); % [G%, D%, L%, signed_closure_error%]
    recErrEuclid = zeros(nModes, 1);
    recErrEnergy = zeros(nModes, 1);
    phiG_all = zeros(size(modesFull));
    phiD_all = zeros(size(modesFull));
    phiL_all = zeros(size(modesFull));

    % Map full modes to free space (R is orthonormal columns)
    modesFree = full(R' * modesFull);

    for k = 1:nModes
        pf = modesFree(:, k);
        pt = L_K' * pf;
        eAll = pt' * pt;

        if dimD > 0
            cD = Q_D' * pt;
            ptD = Q_D * cD;
            eD = cD' * cD;
        else
            ptD = zeros(nFree, 1);
            eD = 0.0;
        end
        if dimG > 0
            cG = Q_G' * pt;
            ptG = Q_G * cG;
            eG = cG' * cG;
        else
            ptG = zeros(nFree, 1);
            eG = 0.0;
        end
        ptL = pt - ptD - ptG;
        eL = ptL' * ptL;

        pG = 100.0 * (eG / eAll);
        pD = 100.0 * (eD / eAll);
        pL = 100.0 * (eL / eAll);
        dE = 100.0 - (pG + pD + pL);
        shares(k, :) = [pG, pD, pL, dE];

        % Physical reconstruction back to full space
        pfG = L_K' \ ptG;
        pfD = L_K' \ ptD;
        pfL = L_K' \ ptL;
        phiG_all(:, k) = full(R * pfG);
        phiD_all(:, k) = full(R * pfD);
        phiL_all(:, k) = full(R * pfL);

        diffFull = modesFull(:, k) - (phiG_all(:, k) + phiD_all(:, k) + phiL_all(:, k));
        recErrEuclid(k) = norm(diffFull) / max(norm(modesFull(:, k)), eps);

        diffTilde = pt - (ptG + ptD + ptL);
        recErrEnergy(k) = norm(diffTilde) / max(norm(pt), eps);
    end

    proj = struct();
    proj.nFree = nFree;
    proj.dimL = dimL;
    proj.dimD = dimD;
    proj.dimG = dimG;
    proj.dimSumEqualsNFree = ((dimL + dimD + dimG) == nFree);
    proj.orthogonalityErrorDG = orthErrDG;
    proj.shares = shares;
    proj.recErrEuclid = recErrEuclid;
    proj.recErrEnergy = recErrEnergy;
    proj.L_K = L_K;
    proj.Q_D = Q_D;
    proj.Q_G = Q_G;
    proj.phiG = phiG_all;
    proj.phiD = phiD_all;
    proj.phiL = phiL_all;
end

%% ============================================================================
%  Helper: Symmetric generalized eigen-certification using Cholesky -> eig
%  ============================================================================
function [lambdasPos, modesFullPos, residuals] = solve_exact_positive_modes(K_B, Kg_B, R, neigs)
    K_sym  = 0.5 * (K_B + K_B');
    Kg_sym = 0.5 * (Kg_B + Kg_B');
    L_K = chol(K_sym, 'lower');

    % Transform K_B * phi = lambda * Kg_B * phi -> (L_K^-1 Kg_B L_K^-T) y = mu * y, mu = 1/lambda
    M = L_K \ (Kg_sym / L_K');
    M = 0.5 * (M + M');
    [Y, D] = eig(M, 'vector');

    % Positive finite lambdas correspond to strictly positive mu = 1/lambda
    muTol = 1e-12 * max(abs(D));
    idxPos = find(D > muTol);
    [muSorted, ord] = sort(D(idxPos), 'descend'); % largest mu -> smallest positive lambda
    idxSorted = idxPos(ord);

    nTake = min(neigs, numel(idxSorted));
    lambdasPos = 1.0 ./ muSorted(1:nTake);
    modesFullPos = zeros(size(R, 1), nTake);
    residuals = zeros(nTake, 1);

    normK  = norm(K_sym, 'fro');
    normKg = norm(Kg_sym, 'fro');
    for k = 1:nTake
        pf = L_K' \ Y(:, idxSorted(k));
        phi = full(R * pf);
        % Deterministic sign & max-abs normalization (matching CUFSM)
        [~, iMax] = max(abs(phi));
        if phi(iMax) < 0
            phi = -phi;
            pf  = -pf;
        end
        sc = max(abs(phi));
        if sc > 0
            phi = phi / sc;
            pf  = pf / sc;
        end
        modesFullPos(:, k) = phi;
        lam = lambdasPos(k);
        residuals(k) = norm(K_sym * pf - lam * (Kg_sym * pf)) / ((normK + abs(lam) * normKg) * norm(pf));
    end
end

%% ============================================================================
%  Helper: Run a complete benchmark case (upstream stripmain_fcFSM + Cholesky cert)
%  ============================================================================
function out = run_suite_case(caseId, sourceKind, topologyKind, prop, node, elem, lengths, ...
        springs, constraints, BC, m_all, neigs, cornerStrips, runTradCfsm, isSt170)

    GBTcon = struct('glob', 0, 'dist', 0, 'local', 0, 'other', 0, ...
                    'o_space', 1, 'couple', 1, 'orth', 2, 'norm', 1);

    % Run upstream stripmain_fcFSM verbatim (read-only copy)
    [curve, shapes, clas, curveL, ~, curveD, ~, curveG, ~] = ...
        stripmain_fcFSM(prop, node, elem, lengths, springs, constraints, GBTcon, BC, m_all, neigs, false, cornerStrips);

    [~, J_D_one, J_GD_one] = SecAnal_fcFSM(node, elem, cornerStrips);
    nPlate = size(J_GD_one, 2);
    dimD1  = size(J_D_one, 2);

    % Compute corner perimeter fraction
    [totPerim, cornerPerim] = compute_perimeter_stats(node, elem, cornerStrips);

    out = struct();
    out.caseId = caseId;
    out.sourceKind = sourceKind;
    out.topologyKind = topologyKind;
    out.bc = BC;
    out.nodeCount = size(node, 1);
    out.stripCount = size(elem, 1);
    out.cornerStripCount = numel(cornerStrips);
    out.cornerStripIds = cornerStrips;
    out.plateCount = nPlate;
    out.singleTermDimD = dimD1;
    out.totalMidlinePerimeterMm = totPerim;
    out.cornerChordLengthMm = cornerPerim;
    out.cornerPerimeterFraction = cornerPerim / max(totPerim, eps);
    out.isSt170 = isSt170;
    if isSt170
        out.productionClassificationPolicy = 'Unclassified';
        out.isEligibleForDesignCodeInput = false;
    else
        out.productionClassificationPolicy = 'CandidateOnlyNotApprovedForProduction';
        out.isEligibleForDesignCodeInput = false;
    end

    nL = numel(lengths);
    points = cell(nL, 1);
    for il = 1:nL
        a = lengths(il);
        m_a = m_all{il};
        [K, Kg, R, K_B, Kg_B] = assemble_fsm_system(prop, node, elem, a, springs, constraints, BC, m_a);

        % Upstream outputs (sanitizing any complex values while recording anomaly flags!)
        lamOrigRaw = curve{il}(:, 2);
        hasComplexOrig = any(abs(imag(lamOrigRaw)) > 0);
        lamOrig = real(lamOrigRaw);
        clasOrig = real(clas{il});
        hasComplexClasOrig = any(abs(imag(clas{il}(:))) > 0);

        % Constrained curves diagnostics
        cL_raw = curveL{il}; cD_raw = curveD{il}; cG_raw = curveG{il};
        lamL1 = NaN; lamD1 = NaN; lamG1 = NaN;
        hasComplexConstrained = false;
        if ~isempty(cL_raw)
            hasComplexConstrained = hasComplexConstrained || any(abs(imag(cL_raw(:, 2))) > 0);
            lamL1 = min(real(cL_raw(:, 2)));
        end
        if ~isempty(cD_raw)
            hasComplexConstrained = hasComplexConstrained || any(abs(imag(cD_raw(:, 2))) > 0);
            lamD1 = min(real(cD_raw(:, 2)));
        end
        if ~isempty(cG_raw)
            hasComplexConstrained = hasComplexConstrained || any(abs(imag(cG_raw(:, 2))) > 0);
            lamG1 = min(real(cG_raw(:, 2)));
        end

        % Exact certified positive modes + Cholesky-whitened fcFSM projection
        [lamExact, modesExact, eigRes] = solve_exact_positive_modes(K_B, Kg_B, R, neigs);
        projExact = cholesky_fcfsm_project(K_B, R, J_GD_one, J_D_one, m_a, modesExact);

        % Also project upstream eigenvectors via Cholesky to isolate projection diff from eigensolver diff
        shapesOrig = real(shapes{il});
        projOnOrig = cholesky_fcfsm_project(K_B, R, J_GD_one, J_D_one, m_a, shapesOrig);

        pt = struct();
        pt.lengthMm = a;
        pt.longitudinalTerms = m_a;
        pt.nFree = projExact.nFree;
        pt.subspaceDims = struct('L', projExact.dimL, 'D', projExact.dimD, 'G', projExact.dimG);
        pt.dimSumEqualsNFree = projExact.dimSumEqualsNFree;
        pt.orthogonalityErrorDG = projExact.orthogonalityErrorDG;
        pt.upstream = struct( ...
            'lambdas', lamOrig, ...
            'sharesGDLAndClosureErr', clasOrig, ...
            'hasComplexOrdinaryLambda', hasComplexOrig, ...
            'hasComplexClas', hasComplexClasOrig, ...
            'hasComplexConstrainedCurves', hasComplexConstrained, ...
            'constrainedCurveLMin', lamL1, ...
            'constrainedCurveDMin', lamD1, ...
            'constrainedCurveGMin', lamG1);
        pt.choleskyCertified = struct( ...
            'lambdas', lamExact, ...
            'normalizedEigenResiduals', eigRes, ...
            'sharesGDLAndClosureErr', projExact.shares, ...
            'maxClosureErrorAbsPct', max(abs(projExact.shares(:, 4))), ...
            'maxRecErrorEuclid', max(projExact.recErrEuclid), ...
            'maxRecErrorEnergy', max(projExact.recErrEnergy), ...
            'sharesOnUpstreamModes', projOnOrig.shares, ...
            'maxShareDiffVsUpstreamBackslashPct', max(abs(projOnOrig.shares(:, 1:3) - clasOrig(:, 1:3)), [], 'all'));

        % Optional traditional cFSM comparison (open sections only!)
        if runTradCfsm
            pt.traditionalCfsm = run_traditional_cfsm_compare(prop, node, elem, a, BC, m_a, modesExact);
        end

        points{il} = pt;
    end
    out.points = points;
end

%% ============================================================================
%  Helper: Traditional cFSM comparison on open sections (norm=1 and norm=2)
%  ============================================================================
function cf = run_traditional_cfsm_compare(prop, node, elem, a, BC, m_a, modesFull)
    cf = struct();
    for normMode = [1, 2]
        GBT = struct('glob', 1, 'dist', 1, 'local', 1, 'other', 1, ...
                     'ospace', 1, 'couple', 1, 'orth', 2, 'norm', normMode);
        [b_v_l, ngm, ndm, nlm] = base_column(node, elem, prop, a, BC, m_a);
        b_v = base_update(GBT.ospace, GBT.norm, b_v_l, a, m_a, node, elem, prop, ngm, ndm, nlm, BC, GBT.couple, GBT.orth);
        nModes = size(modesFull, 2);
        shares = zeros(nModes, 4); % [G, D, L, O]
        for k = 1:nModes
            cl = mode_class(b_v, modesFull(:, k), ngm, ndm, nlm, m_a, 4*size(node,1), GBT.couple);
            shares(k, :) = cl(:)';
        end
        fname = sprintf('norm%d_GDLO_pct', normMode);
        cf.(fname) = shares;
    end
    cf.note = 'Traditional cFSM 4th column is kinematic Other (ST) L2-coefficient share, NOT fcFSM energy closure error.';
end

%% ============================================================================
%  Helper: Group 1D - Node permutation & strip reversal invariance probe
%  ============================================================================
function res = probe_permutation_invariance(prop, node, elem, cornerStrips, testLengths)
    n = size(node, 1);
    ne = size(elem, 1);
    % Deterministic permutation: reverse node order + flip every other strip direction
    perm = n:-1:1;
    invPerm = zeros(n, 1);
    invPerm(perm) = 1:n;

    nodeP = node(perm, :);
    nodeP(:, 1) = (1:n)';
    elemP = elem;
    for e = 1:ne
        ni = invPerm(elem(e, 2));
        nj = invPerm(elem(e, 3));
        if mod(e, 2) == 0
            elemP(e, 2:3) = [nj, ni]; % reverse strip orientation
        else
            elemP(e, 2:3) = [ni, nj];
        end
    end
    % Also permute strip order deterministically
    stripPerm = ne:-1:1;
    elemP = elemP(stripPerm, :);
    elemP(:, 1) = (1:ne)';
    if isempty(cornerStrips)
        cornerP = [];
    else
        cornerP = find(ismember(stripPerm, cornerStrips));
    end

    [~, JD0, JGD0] = SecAnal_fcFSM(node, elem, cornerStrips);
    [~, JD1, JGD1] = SecAnal_fcFSM(nodeP, elemP, cornerP);

    rows = cell(numel(testLengths), 1);
    for i = 1:numel(testLengths)
        a = testLengths(i);
        [~, ~, R0, KB0, KgB0] = assemble_fsm_system(prop, node,  elem,  a, 0, 0, 'S-S', 1);
        [~, ~, R1, KB1, KgB1] = assemble_fsm_system(prop, nodeP, elemP, a, 0, 0, 'S-S', 1);
        [lam0, phi0] = solve_exact_positive_modes(KB0, KgB0, R0, 6);
        [lam1, phi1] = solve_exact_positive_modes(KB1, KgB1, R1, 6);
        pr0 = cholesky_fcfsm_project(KB0, R0, JGD0, JD0, 1, phi0);
        pr1 = cholesky_fcfsm_project(KB1, R1, JGD1, JD1, 1, phi1);

        r = struct();
        r.lengthMm = a;
        r.lambda1Orig = lam0(1);
        r.lambda1Perm = lam1(1);
        r.lambda1RelDiff = abs(lam0(1) - lam1(1)) / abs(lam0(1));
        r.shares1Orig = pr0.shares(1, :);
        r.shares1Perm = pr1.shares(1, :);
        r.maxGDLShareDiffMode1Pct = max(abs(pr0.shares(1, 1:3) - pr1.shares(1, 1:3)));
        r.maxGDLShareDiffAll6Pct  = max(abs(pr0.shares(:, 1:3) - pr1.shares(:, 1:3)), [], 'all');
        rows{i} = r;
    end

    res = struct();
    res.description = 'Reverse node order + reverse strip order + flip alternating strip orientations on C_120X80X15X1.';
    res.plateCountOrig = size(JGD0, 2);
    res.plateCountPerm = size(JGD1, 2);
    res.dimDOrig = size(JD0, 2);
    res.dimDPerm = size(JD1, 2);
    res.results = rows;
end

%% ============================================================================
%  Helper: Group 2C - Triangular closed tube dim(D)=0 degeneration probe
%  ============================================================================
function res = probe_triangle_dimD_zero(propSteel)
    side = 150.0; t = 4.0; nSub = 4;
    h = side * sqrt(3) / 2;
    pts = [-side/2, -h/3; side/2, -h/3; 0, 2*h/3];
    xs = []; zs = [];
    for seg = 1:3
        p1 = pts(seg, :); p2 = pts(mod(seg, 3) + 1, :);
        for k = 0:(nSub - 1)
            f = k / nSub;
            xs(end+1, 1) = p1(1) + f * (p2(1) - p1(1)); %#ok<AGROW>
            zs(end+1, 1) = p1(2) + f * (p2(2) - p1(2)); %#ok<AGROW>
        end
    end
    n = numel(xs);
    node = [(1:n)', xs, zs, ones(n, 4), ones(n, 1)];
    elem = zeros(n, 5);
    for i = 1:n
        elem(i, :) = [i, i, mod(i, n) + 1, t, 100];
    end
    [~, J_D, J_GD] = SecAnal_fcFSM(node, elem, []);

    lens = [150, 3000];
    rows = cell(numel(lens), 1);
    for i = 1:numel(lens)
        a = lens(i);
        [~, ~, R, KB, KgB] = assemble_fsm_system(propSteel, node, elem, a, 0, 0, 'S-S', 1);
        [lam, phi, eigRes] = solve_exact_positive_modes(KB, KgB, R, 6);
        pr = cholesky_fcfsm_project(KB, R, J_GD, J_D, 1, phi);
        r = struct();
        r.lengthMm = a;
        r.lambda1 = lam(1);
        r.residual1 = eigRes(1);
        r.subspaceDims = struct('L', pr.dimL, 'D', pr.dimD, 'G', pr.dimG);
        r.mode1SharesGDLClosure = pr.shares(1, :);
        rows{i} = r;
    end

    res = struct();
    res.description = 'Equilateral triangular closed tube (side=150mm, t=4mm): nPlate=3 forces dim(D)=0.';
    res.plateCount = size(J_GD, 2);
    res.dimD = size(J_D, 2);
    res.results = rows;
end

%% ============================================================================
%  Helper: Group 2D - Traditional cFSM failure on closed square tube
%  ============================================================================
function res = probe_traditional_cfsm_closed(propSteel, nodeSq, elemSq)
    res = struct();
    res.description = 'Direct invocation of traditional open-section cFSM on sharp closed SHS 170x170x4.';
    coord = nodeSq(:, 2:3);
    ends  = [elemSq(:, 2:3), elemSq(:, 4)];
    [~, ~, ~, ~, ~, ~, ~, ~, ~, ~, xs, ys, Cw, ~, ~, wn] = cutwp_prop2(coord, ends);
    res.cutwp_xs_isNaN = isnan(xs);
    res.cutwp_ys_isNaN = isnan(ys);
    res.cutwp_Cw_isNaN = isnan(Cw);
    res.cutwp_wn_isNaN = all(isnan(wn(:)));
    [~, ~, ~, ~, nmno, ncno, nsno, ndm, nlm, ~] = base_properties(nodeSq, elemSq);
    res.base_properties_nmno = nmno;
    res.base_properties_ncno = ncno;
    res.base_properties_nsno = nsno;
    res.base_properties_ndm_erroneous = ndm;
    res.base_properties_nlm = nlm;
    try
        base_column(nodeSq, elemSq, propSteel, 3000, 'S-S', 1);
        res.base_column_crashed = false;
        res.errorIdentifier = '';
        res.errorMessage = '';
    catch ME
        res.base_column_crashed = true;
        res.errorIdentifier = ME.identifier;
        res.errorMessage = ME.message;
    end
end

%% ============================================================================
%  Helper: Group 4A - Corner radius perimeter fraction sweep
%  ============================================================================
function rows = probe_radius_sweep(propSteel, radii)
    rows = cell(numel(radii), 1);
    for ir = 1:numel(radii)
        R_out = radii(ir);
        if R_out == 0
            [nd, el, cIds] = build_closed_tube_mesh(170, 170, 4.0, 0.0, 8, 0);
        else
            [nd, el, cIds] = build_closed_tube_mesh(170, 170, 4.0, R_out, 8, 8);
        end
        ndAx = apply_centroidal_stress(nd, el, 'axial_1mpa');
        [totP, corP] = compute_perimeter_stats(nd, el, cIds);

        [~, JD_ex, JGD_ex] = SecAnal_fcFSM(ndAx, el, cIds);
        [~, JD_in, JGD_in] = SecAnal_fcFSM(ndAx, el, []);

        [~, ~, R170, KB170, KgB170] = assemble_fsm_system(propSteel, ndAx, el, 170, 0, 0, 'S-S', 1);
        [lam170, phi170] = solve_exact_positive_modes(KB170, KgB170, R170, 3);
        pr170_ex = cholesky_fcfsm_project(KB170, R170, JGD_ex, JD_ex, 1, phi170(:, 1));
        pr170_in = cholesky_fcfsm_project(KB170, R170, JGD_in, JD_in, 1, phi170(:, 1));

        [~, ~, R6k, KB6k, KgB6k] = assemble_fsm_system(propSteel, ndAx, el, 6000, 0, 0, 'S-S', 1);
        [lam6k, phi6k] = solve_exact_positive_modes(KB6k, KgB6k, R6k, 3);
        pr6k_ex = cholesky_fcfsm_project(KB6k, R6k, JGD_ex, JD_ex, 1, phi6k(:, 1));
        pr6k_in = cholesky_fcfsm_project(KB6k, R6k, JGD_in, JD_in, 1, phi6k(:, 1));

        r = struct();
        r.outerRadiusMm = R_out;
        r.flatWidthMm = 170 - 2 * R_out;
        r.cornerPerimeterFraction = corP / max(totP, eps);
        r.exclCorners_plateCount = size(JGD_ex, 2);
        r.exclCorners_dimD = size(JD_ex, 2);
        r.exclCorners_a170_lambda1 = lam170(1);
        r.exclCorners_a170_shares = pr170_ex.shares(1, :);
        r.exclCorners_a6000_lambda1 = lam6k(1);
        r.exclCorners_a6000_shares = pr6k_ex.shares(1, :);
        r.inclCorners_plateCount = size(JGD_in, 2);
        r.inclCorners_dimD = size(JD_in, 2);
        r.inclCorners_a170_shares = pr170_in.shares(1, :);
        r.inclCorners_a6000_shares = pr6k_in.shares(1, :);
        rows{ir} = r;
    end
end

%% ============================================================================
%  Helper: Group 4B - Corner detection methods & chord-angle diagnostic
%  ============================================================================
function res = probe_corner_detection_methods(propSteel)
    subsList = [4, 8, 12, 32];
    rows = cell(numel(subsList), 1);
    for i = 1:numel(subsList)
        ns = subsList(i);
        [nd, el, cIds] = build_closed_tube_mesh(170, 170, 4.0, 40.0, 8, ns);
        % Compute adjacent strip turning angles around closed loop
        ne = size(el, 1);
        dirs = zeros(ne, 2);
        for e = 1:ne
            v = nd(el(e, 3), 2:3) - nd(el(e, 2), 2:3);
            dirs(e, :) = v / norm(v);
        end
        turnAnglesDeg = zeros(ne, 1);
        for e = 1:ne
            eNext = mod(e, ne) + 1;
            dp = max(-1.0, min(1.0, dot(dirs(e, :), dirs(eNext, :))));
            turnAnglesDeg(e) = acosd(dp);
        end
        % Identify how many corner strips have turning angle below a naive 5-deg heuristic
        cornerAngleStepDeg = 90.0 / ns;
        naive5DegMisclassifiedAsFlat = (cornerAngleStepDeg < 5.0);

        % Test SecAnal_fcFSM collinearity tolerance sensitivity (explicit cIds vs empty)
        [~, JD_ex, JGD_ex] = SecAnal_fcFSM(nd, el, cIds);
        [~, JD_in, JGD_in] = SecAnal_fcFSM(nd, el, []);

        r = struct();
        r.cornerSubdivisions = ns;
        r.totalStrips = ne;
        r.trueCornerStripCount = numel(cIds);
        r.arcStepAngleDeg = cornerAngleStepDeg;
        r.maxTurnAngleOnFlatDeg = max(turnAnglesDeg(setdiff(1:ne, cIds)));
        r.naive5DegHeuristicFails = naive5DegMisclassifiedAsFlat;
        r.explicitMetadata_plateCount = size(JGD_ex, 2);
        r.explicitMetadata_dimD = size(JD_ex, 2);
        r.omittedCornerStrips_plateCount = size(JGD_in, 2);
        r.omittedCornerStrips_dimD = size(JD_in, 2);
        rows{i} = r;
    end
    res = struct();
    res.description = 'Demonstrates why explicit SectionRegionKind.Corner metadata is mandatory: at cornerSub=32 the arc turn angle drops to 2.8125 deg, defeating fixed-angle heuristics, while omitting cornerStrips inflates dim(D) to 129.';
    res.subdivisionSweep = rows;
end

%% ============================================================================
%  Helper: Group 5 - Mixed G+D racking kinematics & constrained curveG/D pitfalls
%  ============================================================================
function rows = probe_mixed_gd_racking(propSteel)
    configs = {
        struct('label', 'ST170_t2_bend_L3000', 't', 2.0, 'R', 40.0, 'L', 3000);
        struct('label', 'ST170_t4_bend_L2000', 't', 4.0, 'R', 40.0, 'L', 2000);
        struct('label', 'ST170_t4_bend_L3000', 't', 4.0, 'R', 40.0, 'L', 3000);
        struct('label', 'ST170_t4_bend_L6000', 't', 4.0, 'R', 40.0, 'L', 6000);
        struct('label', 'ST170_t4_bend_L9000', 't', 4.0, 'R', 40.0, 'L', 9000);
        struct('label', 'ST170_t6_bend_L3000', 't', 6.0, 'R', 40.0, 'L', 3000);
        struct('label', 'SHS170_t4_bend_L3000', 't', 4.0, 'R', 0.0, 'L', 3000);
    };
    rows = cell(numel(configs), 1);
    for ic = 1:numel(configs)
        cfg = configs{ic};
        if cfg.R > 0
            [nd, el, cIds] = build_closed_tube_mesh(170, 170, cfg.t, cfg.R, 8, 8);
        else
            [nd, el, cIds] = build_closed_tube_mesh(170, 170, cfg.t, 0.0, 8, 0);
        end
        ndMx = apply_centroidal_stress(nd, el, 'pure_bending_1knm');
        [~, J_D, J_GD] = SecAnal_fcFSM(ndMx, el, cIds);
        [~, ~, Rmat, K_B, Kg_B] = assemble_fsm_system(propSteel, ndMx, el, cfg.L, 0, 0, 'S-S', 1);
        [lam, phi, eigRes] = solve_exact_positive_modes(K_B, Kg_B, Rmat, 6);
        pr = cholesky_fcfsm_project(K_B, Rmat, J_GD, J_D, 1, phi);

        % Extract physical displacements at mid-points of top, bottom, right, left flats
        nNd = size(ndMx, 1);
        x = ndMx(:, 2); z = ndMx(:, 3);
        [~, iTop] = min(abs(x) + abs(z - max(z)));
        [~, iBot] = min(abs(x) + abs(z - min(z)));
        [~, iRgt] = min(abs(z) + abs(x - max(x)));
        [~, iLft] = min(abs(z) + abs(x - min(x)));

        % Check diagonal nodes (+45 deg, -45 deg, +135 deg, -135 deg)
        [~, iNE] = max( x + z);
        [~, iSW] = min( x + z);
        [~, iNW] = max(-x + z);
        [~, iSE] = min(-x + z);

        uAll = phi(1:2:2*nNd, 1);
        wAll = phi(2*nNd+1:2:4*nNd, 1);
        uD   = pr.phiD(1:2:2*nNd, 1);
        wD   = pr.phiD(2*nNd+1:2:4*nNd, 1);
        uG   = pr.phiG(1:2:2*nNd, 1);
        wG   = pr.phiG(2*nNd+1:2:4*nNd, 1);

        % Linearized diagonal elongation along NE-SW and NW-SE (unit vectors [1,1]/sqrt(2) and [-1,1]/sqrt(2))
        dDiag1_all = ((uAll(iNE) - uAll(iSW)) + (wAll(iNE) - wAll(iSW))) / sqrt(2);
        dDiag2_all = (-(uAll(iNW) - uAll(iSE)) + (wAll(iNW) - wAll(iSE))) / sqrt(2);
        dDiag1_D   = ((uD(iNE) - uD(iSW)) + (wD(iNE) - wD(iSW))) / sqrt(2);
        dDiag2_D   = (-(uD(iNW) - uD(iSE)) + (wD(iNW) - wD(iSE))) / sqrt(2);

        % Constrained pure-G and pure-D generalized eigenproblems using exact whitened basis
        C_G = pr.L_K' \ pr.Q_G;
        C_D = pr.L_K' \ pr.Q_D;
        KG_c  = 0.5 * (C_G' * K_B * C_G + (C_G' * K_B * C_G)');
        KgG_c = 0.5 * (C_G' * Kg_B * C_G + (C_G' * Kg_B * C_G)');
        [lamG_c, ~] = solve_exact_positive_modes(KG_c, KgG_c, eye(size(KG_c,1)), 3);

        KgD_c = C_D' * Kg_B * C_D;
        kgDNormRatio = norm(KgD_c, 'fro') / (norm(Kg_B, 'fro') * norm(C_D, 'fro')^2);

        r = struct();
        r.label = cfg.label;
        r.thicknessMm = cfg.t;
        r.outerRadiusMm = cfg.R;
        r.lengthMm = cfg.L;
        r.ordinaryLambda1 = lam(1);
        r.ordinaryResidual1 = eigRes(1);
        r.mode1SharesGDLClosure = pr.shares(1, :);
        r.all6ModesLambdas = lam;
        r.all6ModesSharesGDLClosure = pr.shares;
        r.kinematics = struct( ...
            'uTopAll', uAll(iTop), 'uBotAll', uAll(iBot), ...
            'uBotOverUTopRatio', uAll(iBot) / uAll(iTop), ...
            'uTopD', uD(iTop), 'uBotD', uD(iBot), ...
            'wRightD', wD(iRgt), 'wLeftD', wD(iLft), ...
            'uTopG', uG(iTop), 'uBotG', uG(iBot), ...
            'diag1ChangeAll', dDiag1_all, 'diag2ChangeAll', dDiag2_all, ...
            'diag1ChangeD', dDiag1_D, 'diag2ChangeD', dDiag2_D);
        r.constrainedPureG = struct( ...
            'lambdaG1', lamG_c(1), ...
            'overestimationRatio', lamG_c(1) / lam(1));
        r.constrainedPureD = struct( ...
            'relativeKgDNorm', kgDNormRatio, ...
            'isMathematicallySingularZero', (kgDNormRatio < 1e-13));
        rows{ic} = r;
    end
end

%% ============================================================================
%  Helper: Group 6A - Separate straight, corner, and combined mesh refinement
%  ============================================================================
function res = probe_mesh_refinement(propSteel)
    res = struct();
    % Straight subdivision sweep (cornerSub fixed at 8)
    sSubs = [4, 8, 12, 16];
    res.straightRefinement_cornerFixed8 = run_mesh_grid_sweep(propSteel, sSubs, repmat(8, size(sSubs)), true);
    % Corner subdivision sweep (straightSub fixed at 8)
    cSubs = [4, 8, 12, 16];
    res.cornerRefinement_straightFixed8 = run_mesh_grid_sweep(propSteel, repmat(8, size(cSubs)), cSubs, true);
    % Simultaneous refinement WITH vs WITHOUT cornerStrips
    bothSubs = [4, 8, 12];
    res.simultaneousRefinement_exclCorners = run_mesh_grid_sweep(propSteel, bothSubs, bothSubs, true);
    res.simultaneousRefinement_inclCorners_counterexample = run_mesh_grid_sweep(propSteel, bothSubs, bothSubs, false);
end

function rows = run_mesh_grid_sweep(propSteel, sList, cList, exclCorners)
    rows = cell(numel(sList), 1);
    for i = 1:numel(sList)
        ns = sList(i); nc = cList(i);
        [nd, el, cIds] = build_closed_tube_mesh(170, 170, 4.0, 40.0, ns, nc);
        useC = cIds;
        if ~exclCorners, useC = []; end
        ndAx = apply_centroidal_stress(nd, el, 'axial_1mpa');
        ndMx = apply_centroidal_stress(nd, el, 'pure_bending_1knm');
        [~, J_D, J_GD] = SecAnal_fcFSM(ndAx, el, useC);

        % Evaluate axial a=170 (local), axial a=3000 (global), bending a=170 (local), bending a=3000 (Mixed G+D)
        [l_ax170, s_ax170] = eval_single_point(propSteel, ndAx, el, 170,  'S-S', 1, J_GD, J_D);
        [l_ax3k,  s_ax3k]  = eval_single_point(propSteel, ndAx, el, 3000, 'S-S', 1, J_GD, J_D);
        [l_mx170, s_mx170] = eval_single_point(propSteel, ndMx, el, 170,  'S-S', 1, J_GD, J_D);
        [l_mx3k,  s_mx3k]  = eval_single_point(propSteel, ndMx, el, 3000, 'S-S', 1, J_GD, J_D);

        r = struct();
        r.straightSub = ns;
        r.cornerSub = nc;
        r.excludeCorners = exclCorners;
        r.nodeCount = size(nd, 1);
        r.plateCount = size(J_GD, 2);
        r.dimD = size(J_D, 2);
        r.axial_a170 = struct('lambda1', l_ax170, 'shares', s_ax170);
        r.axial_a3000 = struct('lambda1', l_ax3k, 'shares', s_ax3k);
        r.bend_a170 = struct('lambda1', l_mx170, 'shares', s_mx170);
        r.bend_a3000 = struct('lambda1', l_mx3k, 'shares', s_mx3k);
        rows{i} = r;
    end
end

function [lam1, share1] = eval_single_point(prop, node, elem, a, BC, m_a, J_GD, J_D)
    [~, ~, R, K_B, Kg_B] = assemble_fsm_system(prop, node, elem, a, 0, 0, BC, m_a);
    [lam, phi] = solve_exact_positive_modes(K_B, Kg_B, R, 3);
    pr = cholesky_fcfsm_project(K_B, R, J_GD, J_D, m_a, phi(:, 1));
    lam1 = lam(1);
    share1 = pr.shares(1, :);
end

%% ============================================================================
%  Helper: Group 6B - S-S / C-C / S-C longitudinal expansion term convergence
%  ============================================================================
function res = probe_longitudinal_convergence(propSteel, nodeAx, nodeMx, elem, cornerIds)
    [~, J_D, J_GD] = SecAnal_fcFSM(nodeAx, elem, cornerIds);
    bcs = {'S-S', 'C-C', 'S-C'};
    bcKeys = {'SS', 'CC', 'SC'};

    res = struct();
    % L=3000 mm term sweep: m = 1:3, 1:6, 1:10, 1:16 (shows C-C/S-C flip from G to L & approach to ~1201 MPa)
    termSets3000 = {1:3, 1:6, 1:10, 1:16};
    for ib = 1:3
        bc = bcs{ib}; bk = bcKeys{ib};
        rowsAx = cell(numel(termSets3000), 1);
        rowsMx = cell(numel(termSets3000), 1);
        for it = 1:numel(termSets3000)
            m_a = termSets3000{it};
            rowsAx{it} = eval_multiterm_point(propSteel, nodeAx, elem, 3000, bc, m_a, J_GD, J_D);
            rowsMx{it} = eval_multiterm_point(propSteel, nodeMx, elem, 3000, bc, m_a, J_GD, J_D);
        end
        res.(sprintf('L3000_%s_axial', bk)) = rowsAx;
        res.(sprintf('L3000_%s_bend',  bk)) = rowsMx;
    end

    % L=6000 and L=9000 mm term sweep: m = 1:3, 1:6, 1:10
    termSetsLong = {1:3, 1:6, 1:10};
    for Lval = [6000, 9000]
        for ib = 1:3
            bc = bcs{ib}; bk = bcKeys{ib};
            rowsAx = cell(numel(termSetsLong), 1);
            rowsMx = cell(numel(termSetsLong), 1);
            for it = 1:numel(termSetsLong)
                m_a = termSetsLong{it};
                rowsAx{it} = eval_multiterm_point(propSteel, nodeAx, elem, Lval, bc, m_a, J_GD, J_D);
                rowsMx{it} = eval_multiterm_point(propSteel, nodeMx, elem, Lval, bc, m_a, J_GD, J_D);
            end
            res.(sprintf('L%d_%s_axial', Lval, bk)) = rowsAx;
            res.(sprintf('L%d_%s_bend',  Lval, bk)) = rowsMx;
        end
    end

    % Sparse longitudinal term set test: m = [1, 3, 5] vs m = 1:5 on S-S and C-C at L=6000
    res.sparse_term_check_L6000_SS_bend_m135 = eval_multiterm_point(propSteel, nodeMx, elem, 6000, 'S-S', [1, 3, 5], J_GD, J_D);
    res.sparse_term_check_L6000_CC_bend_m135 = eval_multiterm_point(propSteel, nodeMx, elem, 6000, 'C-C', [1, 3, 5], J_GD, J_D);
end

function r = eval_multiterm_point(prop, node, elem, L, bc, m_a, J_GD, J_D)
    [~, ~, R, K_B, Kg_B] = assemble_fsm_system(prop, node, elem, L, 0, 0, bc, m_a);
    nFree = size(K_B, 1);
    % Use exact eig via Cholesky for nFree <= 1500, and shift-invert symmetric eigs for larger nFree
    if nFree <= 1500
        [lam, phi, eigRes] = solve_exact_positive_modes(K_B, Kg_B, R, 6);
    else
        [lam, phi, eigRes] = solve_eigs_cholesky_positive(K_B, Kg_B, R, 6);
    end
    pr = cholesky_fcfsm_project(K_B, R, J_GD, J_D, m_a, phi);
    r = struct();
    r.lengthMm = L;
    r.bc = bc;
    r.longitudinalTerms = m_a;
    r.termCount = numel(m_a);
    r.nFree = nFree;
    r.subspaceDims = struct('L', pr.dimL, 'D', pr.dimD, 'G', pr.dimG);
    r.orthogonalityErrorDG = pr.orthogonalityErrorDG;
    r.lambdas = lam;
    r.residuals = eigRes;
    r.mode1SharesGDLClosure = pr.shares(1, :);
    r.allModesSharesGDLClosure = pr.shares;
    r.maxClosureErrorAbsPct = max(abs(pr.shares(:, 4)));
end

function [lambdasPos, modesFullPos, residuals] = solve_eigs_cholesky_positive(K_B, Kg_B, R, neigs)
    K_sym  = 0.5 * (K_B + K_B');
    Kg_sym = 0.5 * (Kg_B + Kg_B');
    L_K = chol(K_sym, 'lower');
    n = size(K_sym, 1);
    % Matrix-vector product for symmetric operator M = L_K^-1 * Kg_B * L_K^-T
    afun = @(v) (L_K \ (Kg_sym * (L_K' \ v)));
    opts = struct('issym', true, 'isreal', true, 'tol', 1e-12, 'maxit', 500, 'v0', ones(n, 1));
    [Y, D] = eigs(afun, n, min(neigs + 2, n - 2), 'la', opts);
    d = diag(D);
    [muSorted, ord] = sort(d, 'descend');
    idxPos = find(muSorted > 1e-12 * max(abs(muSorted)));
    nTake = min(neigs, numel(idxPos));
    lambdasPos = 1.0 ./ muSorted(idxPos(1:nTake));
    modesFullPos = zeros(size(R, 1), nTake);
    residuals = zeros(nTake, 1);
    normK  = norm(K_sym, 'fro');
    normKg = norm(Kg_sym, 'fro');
    for k = 1:nTake
        pf = L_K' \ Y(:, ord(idxPos(k)));
        phi = full(R * pf);
        [~, iMax] = max(abs(phi));
        if phi(iMax) < 0, phi = -phi; pf = -pf; end
        sc = max(abs(phi));
        if sc > 0, phi = phi / sc; pf = pf / sc; end
        modesFullPos(:, k) = phi;
        lam = lambdasPos(k);
        residuals(k) = norm(K_sym * pf - lam * (Kg_sym * pf)) / ((normK + abs(lam) * normKg) * norm(pf));
    end
end

%% ============================================================================
%  Helper: Group 7 - Cluster rotation invariance probes
%  ============================================================================
function res = probe_cluster_rotation_same_class(propSteel, nodeAx, elem, cornerIds, L, label)
    [~, J_D, J_GD] = SecAnal_fcFSM(nodeAx, elem, cornerIds);
    [~, ~, R, K_B, Kg_B] = assemble_fsm_system(propSteel, nodeAx, elem, L, 0, 0, 'S-S', 1);
    [lam, phi] = solve_exact_positive_modes(K_B, Kg_B, R, 6);
    pr = cholesky_fcfsm_project(K_B, R, J_GD, J_D, 1, phi(:, 1:2));

    % K_B-orthonormalize cluster basis U in whitened space
    U_tilde = pr.L_K' * full(R' * phi(:, 1:2));
    [U_orth, ~] = qr(U_tilde, 0);

    res = analyze_cluster_rotations(label, lam(1:2), U_orth, pr.Q_G, pr.Q_D, pr.L_K, R);
end

function res = probe_shs_a200_clusters(propSteel, nodeSqAx, elemSq)
    [~, J_D, J_GD] = SecAnal_fcFSM(nodeSqAx, elemSq, []);
    [~, ~, R, K_B, Kg_B] = assemble_fsm_system(propSteel, nodeSqAx, elemSq, 200, 0, 0, 'S-S', 1);
    [lam, phi] = solve_exact_positive_modes(K_B, Kg_B, R, 10);
    pr = cholesky_fcfsm_project(K_B, R, J_GD, J_D, 1, phi);

    % Find first degenerate pair among top 10 modes
    relGaps = abs(diff(lam)) ./ lam(1:end-1);
    iPair = find(relGaps < 1e-4, 1);

    res = struct();
    res.description = 'SHS 170x170x4 axial a=200mm S-S top-10 spectrum and first repeated-root cluster rotation test.';
    res.lambdasTop10 = lam;
    res.relGaps = relGaps;
    res.sharesTop10 = pr.shares;
    res.firstDegeneratePairIndices = [iPair, iPair + 1];
    if ~isempty(iPair)
        U_tilde = pr.L_K' * full(R' * phi(:, iPair:iPair+1));
        [U_orth, ~] = qr(U_tilde, 0);
        res.firstClusterRotation = analyze_cluster_rotations( ...
            sprintf('SHS170_a200_modes_%d_%d', iPair, iPair+1), ...
            lam(iPair:iPair+1), U_orth, pr.Q_G, pr.Q_D, pr.L_K, R);
    end
end

function res = probe_physical_mode_crossing_cluster(propSteel, nodeAx, elem, cornerIds)
    % Bisect half-wavelength a in [1000, 2200] mm on ST170 t=4 axial where G and L branches cross!
    % At a=1000: Mode 1 is D/L (actually at a=1200..2000 G drops below L -> find exact crossing where lam_G == lam_L)
    [~, J_D, J_GD] = SecAnal_fcFSM(nodeAx, elem, cornerIds);

    % First bracket the L-to-G crossing for Mode 1 across [1000, 2500]
    aLo = 1000.0; aHi = 2500.0;
    gridA = linspace(aLo, aHi, 31);
    domIsG = false(size(gridA));
    for i = 1:numel(gridA)
        [~, s] = eval_single_point(propSteel, nodeAx, elem, gridA(i), 'S-S', 1, J_GD, J_D);
        domIsG(i) = (s(1) > 50.0);
    end
    idxFlip = find(diff(domIsG) ~= 0, 1);
    lo = gridA(idxFlip);
    hi = gridA(idxFlip + 1);
    for iter = 1:45
        mid = 0.5 * (lo + hi);
        [~, s] = eval_single_point(propSteel, nodeAx, elem, mid, 'S-S', 1, J_GD, J_D);
        if (s(1) > 50.0) == domIsG(idxFlip)
            lo = mid;
        else
            hi = mid;
        end
    end
    aCross = 0.5 * (lo + hi);

    [~, ~, R, K_B, Kg_B] = assemble_fsm_system(propSteel, nodeAx, elem, aCross, 0, 0, 'S-S', 1);
    [lam, phi] = solve_exact_positive_modes(K_B, Kg_B, R, 6);
    pr = cholesky_fcfsm_project(K_B, R, J_GD, J_D, 1, phi);

    % Identify the near-degenerate crossing cluster (Modes 1..3 because G is a double root + non-G is 1 root)
    relGap12 = abs(lam(2) - lam(1)) / lam(1);
    relGap13 = abs(lam(3) - lam(1)) / lam(1);
    if relGap13 < 1e-2
        clusterIdx = 1:3;
    else
        clusterIdx = 1:2;
    end

    U_tilde = pr.L_K' * full(R' * phi(:, clusterIdx));
    [U_orth, ~] = qr(U_tilde, 0);

    % Form explicit 2D cross-class subspace using 1 G-dominant mode + 1 non-G-dominant mode (D or L)
    iG = find(pr.shares(:, 1) > 50, 1);
    iNonG = find(pr.shares(:, 1) < 50, 1);
    if isempty(iG) || isempty(iNonG)
        iG = 1;
        iNonG = min(3, size(phi, 2));
    end
    U2_tilde = pr.L_K' * full(R' * phi(:, [iG, iNonG]));
    [U2_orth, ~] = qr(U2_tilde, 0);

    res = struct();
    res.description = 'Physical cross-class branch crossing located by bisection on ST170 t=4 axial (S-S, m=1): forms a genuine near-degenerate cross-class cluster where individual eigenvector shares swing wildly under O(d) rotation while M_X spectrum is strictly invariant.';
    res.bisectedCrossingHalfWavelengthMm = aCross;
    res.lambdasTop6 = lam;
    res.sharesTop6 = pr.shares;
    res.relGap12 = relGap12;
    res.relGap13 = relGap13;
    res.clusterIndices = clusterIdx;
    res.twoDimCrossClassIndices = [iG, iNonG];
    res.twoDimCrossClassRotation = analyze_cluster_rotations( ...
        'ST170_physical_crossing_2D_cross_class', lam([iG, iNonG]), U2_orth, pr.Q_G, pr.Q_D, pr.L_K, R);
    res.fullCrossingClusterRotation = analyze_general_d_cluster( ...
        'ST170_physical_crossing_cluster', lam(clusterIdx), U_orth, pr.Q_G, pr.Q_D);
end

function out = analyze_cluster_rotations(label, clusterLambdas, U_orth, Q_G, Q_D, ~, ~)
    % Exact cluster-invariant projection matrices M_X = U^T P_X U (in whitened Euclidean inner product)
    MG = U_orth' * (Q_G * (Q_G' * U_orth)); MG = 0.5 * (MG + MG');
    MD = U_orth' * (Q_D * (Q_D' * U_orth)); MD = 0.5 * (MD + MD');
    ML = eye(size(U_orth, 2)) - MG - MD;    ML = 0.5 * (ML + ML');

    eigG = sort(eig(MG)) * 100.0;
    eigD = sort(eig(MD)) * 100.0;
    eigL = sort(eig(ML)) * 100.0;

    anglesDeg = [0, 15, 30, 45, 60, 75, 90];
    sweep = cell(numel(anglesDeg), 1);
    maxSpecDrift = 0.0;
    maxTraceDrift = 0.0;
    vec1G = zeros(numel(anglesDeg), 1);
    vec1L = zeros(numel(anglesDeg), 1);

    for i = 1:numel(anglesDeg)
        th = deg2rad(anglesDeg(i));
        Qrot = [cos(th), -sin(th); sin(th), cos(th)];
        Urot = U_orth * Qrot;
        % Individual mode shares of rotated basis vector 1 & 2
        s1 = whitened_single_shares(Urot(:, 1), Q_G, Q_D);
        s2 = whitened_single_shares(Urot(:, 2), Q_G, Q_D);
        vec1G(i) = s1(1);
        vec1L(i) = s1(3);

        % Verify M_X spectral & trace invariance under Qrot
        MG_r = Urot' * (Q_G * (Q_G' * Urot)); MG_r = 0.5 * (MG_r + MG_r');
        MD_r = Urot' * (Q_D * (Q_D' * Urot)); MD_r = 0.5 * (MD_r + MD_r');
        ML_r = eye(2) - MG_r - MD_r;          ML_r = 0.5 * (ML_r + ML_r');
        driftS = max([norm(sort(eig(MG_r))*100 - eigG, inf), ...
                      norm(sort(eig(MD_r))*100 - eigD, inf), ...
                      norm(sort(eig(ML_r))*100 - eigL, inf)]);
        driftT = max([abs(trace(MG_r) - trace(MG)), ...
                      abs(trace(MD_r) - trace(MD)), ...
                      abs(trace(ML_r) - trace(ML))]) * 100.0;
        maxSpecDrift  = max(maxSpecDrift, driftS);
        maxTraceDrift = max(maxTraceDrift, driftT);

        sw = struct();
        sw.angleDeg = anglesDeg(i);
        sw.rotatedVec1SharesGDLClosure = s1;
        sw.rotatedVec2SharesGDLClosure = s2;
        sweep{i} = sw;
    end

    spreadG = eigG(end) - eigG(1);
    spreadD = eigD(end) - eigD(1);
    spreadL = eigL(end) - eigL(1);
    maxSpread = max([spreadG, spreadD, spreadL]);

    out = struct();
    out.label = label;
    out.clusterDimension = size(U_orth, 2);
    out.clusterLambdas = clusterLambdas;
    out.relativeEigenvalueSpread = (max(clusterLambdas) - min(clusterLambdas)) / min(clusterLambdas);
    out.invariantBoundsPct = struct( ...
        'G_minMax', [eigG(1), eigG(end)], 'G_traceMean', mean(eigG), 'G_spread', spreadG, ...
        'D_minMax', [eigD(1), eigD(end)], 'D_traceMean', mean(eigD), 'D_spread', spreadD, ...
        'L_minMax', [eigL(1), eigL(end)], 'L_traceMean', mean(eigL), 'L_spread', spreadL, ...
        'maxSpreadPct', maxSpread);
    out.triggersClusterBasisAmbiguousGateAt5Pct = (maxSpread > 5.0);
    out.observedVec1GSwingPct = max(vec1G) - min(vec1G);
    out.observedVec1LSwingPct = max(vec1L) - min(vec1L);
    out.maxInvariantSpectrumDriftPct = maxSpecDrift;
    out.maxInvariantTraceDriftPct = maxTraceDrift;
    out.rotationSweep = sweep;
end

function out = analyze_general_d_cluster(label, clusterLambdas, U_orth, Q_G, Q_D)
    d = size(U_orth, 2);
    MG = U_orth' * (Q_G * (Q_G' * U_orth)); MG = 0.5 * (MG + MG');
    MD = U_orth' * (Q_D * (Q_D' * U_orth)); MD = 0.5 * (MD + MD');
    ML = eye(d) - MG - MD;                  ML = 0.5 * (ML + ML');
    eigG = sort(eig(MG)) * 100.0;
    eigD = sort(eig(MD)) * 100.0;
    eigL = sort(eig(ML)) * 100.0;

    % Deterministic seeded random O(d) orthogonal rotations (10 trials)
    rngState = rng;
    rng(20261206, 'twister');
    nTrials = 10;
    maxSpecDrift = 0.0;
    maxTraceDrift = 0.0;
    minVec1G = inf; maxVec1G = -inf;
    minVec1L = inf; maxVec1L = -inf;
    for t = 1:nTrials
        [Qrot, ~] = qr(randn(d, d));
        Urot = U_orth * Qrot;
        s1 = whitened_single_shares(Urot(:, 1), Q_G, Q_D);
        minVec1G = min(minVec1G, s1(1)); maxVec1G = max(maxVec1G, s1(1));
        minVec1L = min(minVec1L, s1(3)); maxVec1L = max(maxVec1L, s1(3));
        MG_r = Urot' * (Q_G * (Q_G' * Urot)); MG_r = 0.5 * (MG_r + MG_r');
        MD_r = Urot' * (Q_D * (Q_D' * Urot)); MD_r = 0.5 * (MD_r + MD_r');
        ML_r = eye(d) - MG_r - MD_r;          ML_r = 0.5 * (ML_r + ML_r');
        driftS = max([norm(sort(eig(MG_r))*100 - eigG, inf), ...
                      norm(sort(eig(MD_r))*100 - eigD, inf), ...
                      norm(sort(eig(ML_r))*100 - eigL, inf)]);
        driftT = max([abs(trace(MG_r) - trace(MG)), ...
                      abs(trace(MD_r) - trace(MD)), ...
                      abs(trace(ML_r) - trace(ML))]) * 100.0;
        maxSpecDrift = max(maxSpecDrift, driftS);
        maxTraceDrift = max(maxTraceDrift, driftT);
    end
    rng(rngState);

    out = struct();
    out.label = label;
    out.clusterDimension = d;
    out.clusterLambdas = clusterLambdas;
    out.relativeEigenvalueSpread = (max(clusterLambdas) - min(clusterLambdas)) / min(clusterLambdas);
    out.eigenvaluesG_pct = eigG;
    out.eigenvaluesD_pct = eigD;
    out.eigenvaluesL_pct = eigL;
    out.traceMeanGDL_pct = [mean(eigG), mean(eigD), mean(eigL)];
    out.maxSpreadPct = max([eigG(end)-eigG(1), eigD(end)-eigD(1), eigL(end)-eigL(1)]);
    out.triggersClusterBasisAmbiguousGateAt5Pct = (out.maxSpreadPct > 5.0);
    out.randomOdTrials = nTrials;
    out.observedVec1G_minMaxPct = [minVec1G, maxVec1G];
    out.observedVec1L_minMaxPct = [minVec1L, maxVec1L];
    out.maxInvariantSpectrumDriftPct = maxSpecDrift;
    out.maxInvariantTraceDriftPct = maxTraceDrift;
end

function s = whitened_single_shares(uTilde, Q_G, Q_D)
    eAll = uTilde' * uTilde;
    eG = sum((Q_G' * uTilde).^2);
    if ~isempty(Q_D)
        eD = sum((Q_D' * uTilde).^2);
        uL = uTilde - Q_G * (Q_G' * uTilde) - Q_D * (Q_D' * uTilde);
    else
        eD = 0.0;
        uL = uTilde - Q_G * (Q_G' * uTilde);
    end
    eL = uL' * uL;
    pG = 100.0 * eG / eAll;
    pD = 100.0 * eD / eAll;
    pL = 100.0 * eL / eAll;
    s = [pG, pD, pL, 100.0 - (pG + pD + pL)];
end

%% ============================================================================
%  Helper: Group 8 - Energy projection conditioning & numerical closure error
%  ============================================================================
function [out, timingRows] = probe_energy_projection_and_closure( ...
        cufsmCopyRoot, propSteel, nodeST4, elemST4, cornerST4, node4x4_ax, node4x4_mx, elem4x4, corner4x4)

    nodeST4_ax = apply_centroidal_stress(nodeST4, elemST4, 'axial_1mpa');
    [~, J_D_8, J_GD_8] = SecAnal_fcFSM(nodeST4_ax, elemST4, cornerST4);

    % 8A: Conditioning sweep across L = [100, 1000, 3000, 9000, 15000, 30000, 60000] mm (S-S, m=1)
    condLengths = [100, 1000, 3000, 9000, 15000, 30000, 60000];
    condRows = cell(numel(condLengths), 1);
    timingRows = cell(numel(condLengths), 1);

    for il = 1:numel(condLengths)
        L = condLengths(il);
        [K, ~, R, K_B, Kg_B] = assemble_fsm_system(propSteel, nodeST4_ax, elemST4, L, 0, 0, 'S-S', 1);
        [lam, phi] = solve_exact_positive_modes(K_B, Kg_B, R, 3);
        phi1 = phi(:, 1);

        % Method 1: Upstream stripmain_fcFSM explicit [C_L, C_D, C_G] \ phi
        t0 = tic;
        J_B_GD = full(R' * J_GD_8);
        J_B_D  = J_B_GD * J_D_8;
        C_B_L  = null(J_B_GD');
        C_B_GD = K_B \ orth(J_B_GD);
        C_B_D  = K_B \ orth(J_B_D);
        C_GD_G = null(J_B_D' * C_B_GD);
        C_B_G  = C_B_GD * C_GD_G;
        C_all  = [C_B_L, C_B_D, C_B_G];
        % Suppress expected near-singular warning on extreme L=60000 while recording cond
        wPrev = warning('off', 'MATLAB:nearlySingularMatrix');
        coeffs = C_all \ full(R' * phi1);
        warning(wPrev);
        nL = size(C_B_L, 2); nD = size(C_B_D, 2); nG = size(C_B_G, 2);
        pfL_orig = C_B_L * coeffs(1:nL);
        pfD_orig = C_B_D * coeffs(nL+1:nL+nD);
        pfG_orig = C_B_G * coeffs(nL+nD+1:end);
        pf1 = full(R' * phi1);
        uAll = 0.5 * (pf1' * K_B * pf1);
        pG_orig = 100.0 * (0.5 * (pfG_orig' * K_B * pfG_orig)) / uAll;
        pD_orig = 100.0 * (0.5 * (pfD_orig' * K_B * pfD_orig)) / uAll;
        pL_orig = 100.0 * (0.5 * (pfL_orig' * K_B * pfL_orig)) / uAll;
        dE_orig = 100.0 - (pG_orig + pD_orig + pL_orig);
        tOrigMs = toc(t0) * 1000.0;

        recOrig = norm(pf1 - (pfL_orig + pfD_orig + pfG_orig)) / norm(pf1);
        orthOrig = max([ ...
            norm(C_B_L' * K_B * C_B_D, 'fro') / (norm(K_B, 'fro') * norm(C_B_L, 'fro') * norm(C_B_D, 'fro')), ...
            norm(C_B_L' * K_B * C_B_G, 'fro') / (norm(K_B, 'fro') * norm(C_B_L, 'fro') * norm(C_B_G, 'fro')), ...
            norm(C_B_D' * K_B * C_B_G, 'fro') / (norm(K_B, 'fro') * norm(C_B_D, 'fro') * norm(C_B_G, 'fro'))]);

        % Method 2: Cholesky-whitened K_B-orthogonal projection
        t1 = tic;
        pr = cholesky_fcfsm_project(K_B, R, J_GD_8, J_D_8, 1, phi1);
        tCholMs = toc(t1) * 1000.0;

        r = struct();
        r.lengthMm = L;
        r.nFree = size(K_B, 1);
        r.lambda1 = lam(1);
        r.condKB = cond(K_B);
        r.condUpstreamCAll = cond(C_all);
        r.upstreamBackslash = struct( ...
            'sharesGDLAndClosureErr', [pG_orig, pD_orig, pL_orig, dE_orig], ...
            'signedClosureErrPct', dE_orig, ...
            'closureErrIsNegative', (dE_orig < 0), ...
            'recErrorEuclid', recOrig, ...
            'maxNormalizedKBOrthErr', orthOrig);
        r.choleskyWhitened = struct( ...
            'sharesGDLAndClosureErr', pr.shares(1, :), ...
            'signedClosureErrPct', pr.shares(1, 4), ...
            'recErrorEuclid', pr.recErrEuclid(1), ...
            'recErrorEnergy', pr.recErrEnergy(1), ...
            'orthogonalityErrorDG', pr.orthogonalityErrorDG);
        r.closureErrorReductionFactor = abs(dE_orig) / max(abs(pr.shares(1, 4)), 1e-16);
        condRows{il} = r;

        tm = struct();
        tm.lengthMm = L;
        tm.nFree = size(K_B, 1);
        tm.upstreamBackslashMs = tOrigMs;
        tm.choleskyWhitenedMs  = tCholMs;
        tm.speedupRatio = tOrigMs / max(tCholMs, 1e-9);
        timingRows{il} = tm;
    end

    % 8B: Multi-term C-C and S-C closure error comparison on ST170 4x4 (m=1:6)
    [~, J_D_4, J_GD_4] = SecAnal_fcFSM(node4x4_ax, elem4x4, corner4x4);
    mtCases = {
        struct('label', 'ST170_CC_L6000_m1_6_axial', 'nd', node4x4_ax, 'L', 6000, 'bc', 'C-C', 'm', 1:6);
        struct('label', 'ST170_SC_L6000_m1_6_axial', 'nd', node4x4_ax, 'L', 6000, 'bc', 'S-C', 'm', 1:6);
        struct('label', 'ST170_CC_L6000_m1_6_bend',  'nd', node4x4_mx, 'L', 6000, 'bc', 'C-C', 'm', 1:6);
        struct('label', 'ST170_SC_L6000_m1_6_bend',  'nd', node4x4_mx, 'L', 6000, 'bc', 'S-C', 'm', 1:6);
    };
    mtRows = cell(numel(mtCases), 1);
    for i = 1:numel(mtCases)
        c = mtCases{i};
        [~, ~, R, K_B, Kg_B] = assemble_fsm_system(propSteel, c.nd, elem4x4, c.L, 0, 0, c.bc, c.m);
        [lam, phi] = solve_exact_positive_modes(K_B, Kg_B, R, 6);
        pr = cholesky_fcfsm_project(K_B, R, J_GD_4, J_D_4, c.m, phi);
        % Compare with upstream backslash on Mode 1
        J_B_GD = full(R' * kron(eye(numel(c.m)), J_GD_4));
        J_B_D  = J_B_GD * kron(eye(numel(c.m)), J_D_4);
        C_B_L  = null(J_B_GD');
        C_B_GD = K_B \ orth(J_B_GD);
        C_B_D  = K_B \ orth(J_B_D);
        C_B_G  = C_B_GD * null(J_B_D' * C_B_GD);
        C_all  = [C_B_L, C_B_D, C_B_G];
        pf1 = full(R' * phi(:, 1));
        coeffs = C_all \ pf1;
        nL = size(C_B_L, 2); nD = size(C_B_D, 2);
        pfL = C_B_L * coeffs(1:nL);
        pfD = C_B_D * coeffs(nL+1:nL+nD);
        pfG = C_B_G * coeffs(nL+nD+1:end);
        uAll = 0.5 * (pf1' * K_B * pf1);
        sOrig = [100*(0.5*pfG'*K_B*pfG)/uAll, 100*(0.5*pfD'*K_B*pfD)/uAll, 100*(0.5*pfL'*K_B*pfL)/uAll];
        sOrig(4) = 100.0 - sum(sOrig(1:3));

        mr = struct();
        mr.label = c.label;
        mr.nFree = size(K_B, 1);
        mr.condKB = cond(K_B);
        mr.condUpstreamCAll = cond(C_all);
        mr.lambda1 = lam(1);
        mr.upstreamMode1Shares = sOrig;
        mr.choleskyMode1Shares = pr.shares(1, :);
        mr.choleskyOrthErrorDG = pr.orthogonalityErrorDG;
        mr.choleskyMaxClosureErrAll6Pct = max(abs(pr.shares(:, 4)));
        mtRows{i} = mr;
    end

    % 8C: Official constrained multi-term A5 (non-trivial nodal fixity + master-slave R)
    [prop5, node5, elem5, ~, BC5, ~, springs5, constraints5, ~, cornerStrips5] = ...
        load_official_example(cufsmCopyRoot, 'C_120X80X15X1_m=1to5_N5Uz=0_N7Ux=N15Uz');
    [~, J_D_5, J_GD_5] = SecAnal_fcFSM(node5, elem5, cornerStrips5);
    [~, ~, R5, KB5, KgB5] = assemble_fsm_system(prop5, node5, elem5, 600, springs5, constraints5, BC5, 1:5);
    [lam5, phi5, res5] = solve_exact_positive_modes(KB5, KgB5, R5, 6);
    pr5 = cholesky_fcfsm_project(KB5, R5, J_GD_5, J_D_5, 1:5, phi5);
    a5Diag = struct();
    a5Diag.label = 'Official_A5_Constrained_m1_5_L600';
    a5Diag.fullDof = size(R5, 1);
    a5Diag.nFree = size(KB5, 1);
    a5Diag.subspaceDims = struct('L', pr5.dimL, 'D', pr5.dimD, 'G', pr5.dimG);
    a5Diag.dimSumEqualsNFree = pr5.dimSumEqualsNFree;
    a5Diag.orthogonalityErrorDG = pr5.orthogonalityErrorDG;
    a5Diag.lambdas = lam5;
    a5Diag.residuals = res5;
    a5Diag.choleskySharesAll6 = pr5.shares;
    a5Diag.maxClosureErrorAbsPct = max(abs(pr5.shares(:, 4)));

    out = struct();
    out.description = 'Comparison of upstream backslash [C_L,C_D,C_G]\phi vs Cholesky-whitened K_B-orthogonal projection; proves 4th column is signed numerical closure error, never an Other mode.';
    out.conditioningSweepSS = condRows;
    out.multitermCCAndSC = mtRows;
    out.officialConstrainedNonTrivialR = a5Diag;
end

%% ============================================================================
%  Helper: Export lossless IEEE-754 little-endian double binary fixture
%  ============================================================================
function ref = export_binary_fixture(binDir, name, prop, node, elem, a, springs, constraints, ...
        BC, m_a, neigs, cornerStrips, sourceKind, topologyKind, isSt170)

    [~, J_D_one, J_GD_one] = SecAnal_fcFSM(node, elem, cornerStrips);
    [~, ~, R, K_B, Kg_B] = assemble_fsm_system(prop, node, elem, a, springs, constraints, BC, m_a);
    [lam, phi, eigRes] = solve_exact_positive_modes(K_B, Kg_B, R, neigs);
    pr = cholesky_fcfsm_project(K_B, R, J_GD_one, J_D_one, m_a, phi);

    totalm = numel(m_a);
    J_B_GD = full(R' * kron(eye(totalm), J_GD_one));
    J_B_D  = J_B_GD * kron(eye(totalm), J_D_one);
    modesFree = full(R' * phi);

    subDir = fullfile(binDir, name);
    if ~exist(subDir, 'dir'), mkdir(subDir); end

    write_f64_colmajor(fullfile(subDir, 'K_B.bin'), K_B);
    write_f64_colmajor(fullfile(subDir, 'Kg_B.bin'), Kg_B);
    write_f64_colmajor(fullfile(subDir, 'J_B_GD.bin'), J_B_GD);
    write_f64_colmajor(fullfile(subDir, 'J_B_D.bin'), J_B_D);
    write_f64_colmajor(fullfile(subDir, 'modes_free.bin'), modesFree);

    meta = struct();
    meta.fixtureName = name;
    meta.status = 'CandidatePreliminaryPendingFcReview';
    meta.sourceKind = sourceKind;
    meta.topologyKind = topologyKind;
    meta.isSt170 = isSt170;
    meta.productionClassificationPolicy = 'Unclassified';
    meta.isEligibleForDesignCodeInput = false;
    meta.binaryFormat = struct('dtype', 'float64', 'endianness', 'little-endian', 'layout', 'column-major');
    meta.bc = BC;
    meta.lengthMm = a;
    meta.longitudinalTerms = m_a;
    meta.nodeCount = size(node, 1);
    meta.stripCount = size(elem, 1);
    meta.cornerStripIds = cornerStrips;
    meta.nFree = size(K_B, 1);
    meta.shapes = struct( ...
        'K_B', size(K_B), ...
        'Kg_B', size(Kg_B), ...
        'J_B_GD', size(J_B_GD), ...
        'J_B_D', size(J_B_D), ...
        'modes_free', size(modesFree));
    meta.subspaceDims = struct('L', pr.dimL, 'D', pr.dimD, 'G', pr.dimG);
    meta.lambdas = lam;
    meta.eigenResiduals = eigRes;
    meta.choleskySharesGDLClosure = pr.shares;
    meta.orthogonalityErrorDG = pr.orthogonalityErrorDG;
    meta.maxRecErrorEuclid = max(pr.recErrEuclid);
    write_json_deterministic(fullfile(subDir, 'meta.json'), meta);

    ref = struct('fixtureName', name, 'relativeDir', ['binaries/' name], 'nFree', size(K_B, 1));
end

function write_f64_colmajor(path, M)
    fid = fopen(path, 'wb', 'ieee-le');
    if fid < 0
        error('Cannot open binary file for writing: %s', path);
    end
    cleanup = onCleanup(@() fclose(fid));
    fwrite(fid, double(M), 'double', 0, 'ieee-le');
end

function [totPerim, cornerPerim] = compute_perimeter_stats(node, elem, cornerStrips)
    totPerim = 0.0;
    cornerPerim = 0.0;
    for e = 1:size(elem, 1)
        ni = elem(e, 2); nj = elem(e, 3);
        L = hypot(node(nj, 2) - node(ni, 2), node(nj, 3) - node(ni, 3));
        totPerim = totPerim + L;
        if ismember(e, cornerStrips)
            cornerPerim = cornerPerim + L;
        end
    end
end

function write_json_deterministic(filePath, data)
    txt = jsonencode(data, 'PrettyPrint', true);
    % Normalize line endings to LF for cross-platform SHA-256 determinism
    txt = strrep(txt, sprintf('\r\n'), sprintf('\n'));
    if ~endsWith(txt, sprintf('\n'))
        txt = [txt, sprintf('\n')];
    end
    fid = fopen(filePath, 'wb');
    if fid < 0
        error('Failed to open JSON file for writing: %s', filePath);
    end
    cleanup = onCleanup(@() fclose(fid));
    fwrite(fid, unicode2native(txt, 'UTF-8'), 'uint8');
end
