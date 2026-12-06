using System.Collections.ObjectModel;
using System.Globalization;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;

namespace Animusphere.Desktop.Editor;

/// <summary>
/// Read-only display item for diagnostics rendered in the desktop editor panel.
/// </summary>
public sealed record EditorDiagnosticDisplayItem(
    DiagnosticSeverity Severity,
    string Code,
    AnalysisStage Stage,
    string Reason,
    string? EntityId)
{
    public string Badge => Severity switch
    {
        DiagnosticSeverity.Error => "ERROR",
        DiagnosticSeverity.Warning => "WARN",
        _ => "INFO"
    };

    public string SummaryLine => string.IsNullOrWhiteSpace(EntityId)
        ? $"[{Badge}] {Code}: {Reason}"
        : $"[{Badge}] {Code} ({EntityId}): {Reason}";
}

/// <summary>
/// Root ViewModel for Task H desktop input editing.
/// Coordinates material, four preset section templates, mesh discretization, mutually exclusive loading,
/// and strictly separated Signature Curve (half-wavelength) vs General Boundary Member (physical length) specs.
/// Invalidates stale results on canonical input change and keeps A-01 and unverified solver entrypoints locked.
/// </summary>
public sealed class DesktopEditorViewModel : ObservableEditorObject
{
    private static readonly IReadOnlyList<CaseOriginKind> SupportedCaseOrigins = Array.AsReadOnly([
        CaseOriginKind.Standardized,
        CaseOriginKind.Derived,
        CaseOriginKind.Official,
        CaseOriginKind.RealProject
    ]);

    private readonly EditorResultStateTracker _resultTracker;

    private string _caseId = "ST170-T40-L6000-SS-MX1";
    private CaseOriginKind _caseOrigin = CaseOriginKind.Standardized;
    private string _inputSource = "DesktopEditor";

    private EditorValidationSummary _validationSummary;
    private EditorResultLifecycleSnapshot _resultLifecycle;
    private FrozenEditorInputSnapshot? _lastFrozenSnapshot;

    private const string NeedsFreeze = "Freeze current input to preview section properties and reference stress.";
    public string SectionPreview { get; private set; } = NeedsFreeze;

    private static string PreviewSection(FrozenEditorInputSnapshot snapshot)
    {
        var input = snapshot.AnalysisInput;
        var properties = Animusphere.Cufsm.Section.SectionPropertiesCalculator.ComputeProperties(input.Mesh);
        if (!properties.IsSuccess || properties.Value is not { } p)
            return "Section properties unavailable.";
        var summary = $"E · mesh preview (no FSM)\nA = {p.AreaMm2:G8} mm²\nIxx = {p.IxxMm4:G8} mm⁴\nIzz = {p.IzzMm4:G8} mm⁴";
        var stress = Animusphere.Cufsm.Loading.ReferenceStressBuilder.BuildReferenceStress(input.Mesh, input.Loading, p);
        if (!stress.IsSuccess || stress.Value is not { } result)
            return summary + "\nReference stress unavailable.";
        var values = result.NodalStresses.Select(n => n.LongitudinalStressMpa);
        return summary + $"\nNode σ (+ compression)\n{values.Min():G7} … {values.Max():G7} MPa";
    }

    public DesktopEditorViewModel(
        MaterialEditorViewModel materialEditor,
        PresetSectionEditorViewModel sectionEditor,
        LoadingEditorViewModel loadingEditor,
        AnalysisModeEditorViewModel analysisModeEditor,
        EditorResultStateTracker resultTracker)
    {
        ArgumentNullException.ThrowIfNull(materialEditor);
        ArgumentNullException.ThrowIfNull(sectionEditor);
        ArgumentNullException.ThrowIfNull(loadingEditor);
        ArgumentNullException.ThrowIfNull(analysisModeEditor);
        ArgumentNullException.ThrowIfNull(resultTracker);

        Material = materialEditor;
        Section = sectionEditor;
        Loading = loadingEditor;
        AnalysisMode = analysisModeEditor;
        _resultTracker = resultTracker;

        FreezeInputCommand = new EditorRelayCommand(FreezeCurrentInput, () => ValidationSummary.IsValid);
        RunSingleAnalysisCommand = new EditorRelayCommand(ExecuteLockedSolverStub, () => IsSolverExecutionUnlocked);
        RunBatchAnalysisCommand = new EditorRelayCommand(ExecuteLockedSolverStub, () => IsSolverExecutionUnlocked);
        ClearAttachedResultCommand = new EditorRelayCommand(ClearAttachedResult, () => ResultLifecycle.Freshness != EditorResultFreshness.None);

        Material.InputChanged += OnMaterialChanged;
        Section.InputChanged += OnSectionChanged;
        Loading.InputChanged += OnLoadingChanged;
        AnalysisMode.InputChanged += OnAnalysisModeChanged;

        // Initial cross-section sync
        Section.UpdateMaterialId(Material.MaterialId);
        Loading.SyncWithMesh(Section.BuiltMesh);

        _validationSummary = new EditorValidationSummary(false, null, []);
        _resultLifecycle = _resultTracker.GetSnapshot();
        EvaluateAll(changeReason: null);
    }

    public MaterialEditorViewModel Material { get; }

    public PresetSectionEditorViewModel Section { get; }

    public LoadingEditorViewModel Loading { get; }

    public AnalysisModeEditorViewModel AnalysisMode { get; }

    public IReadOnlyList<CaseOriginKind> AvailableCaseOrigins => SupportedCaseOrigins;

    public ObservableCollection<EditorDiagnosticDisplayItem> DiagnosticItems { get; } = [];

    public ObservableCollection<string> InvalidationReasonItems { get; } = [];

    public EditorRelayCommand FreezeInputCommand { get; }

    /// <summary>Locked in Task H; CanExecute is permanently false until verified Task K/N acceptance.</summary>
    public EditorRelayCommand RunSingleAnalysisCommand { get; }

    /// <summary>Locked in Task H; CanExecute is permanently false until verified Task K/N/M acceptance.</summary>
    public EditorRelayCommand RunBatchAnalysisCommand { get; }

    public EditorRelayCommand ClearAttachedResultCommand { get; }

    public bool IsSolverExecutionUnlocked => false;

    public bool IsPrincipalAxisLocked => EditorDiagnosticCodes.IsPrincipalAxisLocked;

    public string SolverLockNotice => EditorDiagnosticCodes.SolverLockNotice;

    public string A01LockNotice => EditorDiagnosticCodes.A01LockNotice;

    public string ContractSchemaVersion => ContractMetadata.ContractSchemaVersion;

    public string PinnedUpstreamCommit => ContractMetadata.PinnedUpstreamCommit;

    public string CaseId
    {
        get => _caseId;
        set
        {
            if (SetProperty(ref _caseId, value ?? string.Empty))
            {
                EvaluateAll("Case ID changed.");
            }
        }
    }

    public CaseOriginKind CaseOrigin
    {
        get => _caseOrigin;
        set
        {
            if (SetProperty(ref _caseOrigin, value))
            {
                EvaluateAll($"Case origin changed to {value}.");
            }
        }
    }

    public string InputSource
    {
        get => _inputSource;
        set
        {
            if (SetProperty(ref _inputSource, value ?? string.Empty))
            {
                EvaluateAll("Input source note changed.");
            }
        }
    }

    public EditorValidationSummary ValidationSummary => _validationSummary;

    public EditorResultLifecycleSnapshot ResultLifecycle => _resultLifecycle;

    public FrozenEditorInputSnapshot? LastFrozenSnapshot => _lastFrozenSnapshot;

    public bool IsInputValid => _validationSummary.IsValid;

    public string InputValidationBanner => _validationSummary.IsValid
        ? $"INPUT VALID · Canonical Hash: {ShortHash(_validationSummary.FrozenSnapshot!.CanonicalInputHash)} " +
          $"({_validationSummary.WarningCount} warnings)"
        : $"INPUT INVALID · {_validationSummary.ErrorCount} error(s), {_validationSummary.WarningCount} warning(s)";

    public string MatrixSizeEstimateSummary
    {
        get
        {
            if (_validationSummary.FrozenSnapshot is not { } snap)
            {
                return "Unreduced DOF / dense pair memory estimate unavailable until mesh and terms are valid.";
            }

            double mb = snap.EstimatedDensePairBytes / (1024.0 * 1024.0);
            return $"Unreduced DOFs n = 4 × {snap.AnalysisInput.Mesh.Nodes.Count} nodes × {AnalysisMode.ActiveTermCount} term(s) = {snap.UnreducedDofCount} | " +
                   $"Dense K & Kg pair (16 n² bytes): {mb.ToString("F2", CultureInfo.InvariantCulture)} MiB";
        }
    }

    public string LastFrozenSummary => _lastFrozenSnapshot is null
        ? "No frozen input snapshot captured yet."
        : $"Frozen Case '{_lastFrozenSnapshot.AnalysisInput.CaseId}' ({_lastFrozenSnapshot.AnalysisInput.AnalysisType}, " +
          $"hash {ShortHash(_lastFrozenSnapshot.CanonicalInputHash)}, schema {_lastFrozenSnapshot.AnalysisInput.SchemaVersion}).";

    public string ResultFreshnessLabel => _resultLifecycle.Freshness switch
    {
        EditorResultFreshness.None => "Result State: None",
        EditorResultFreshness.Current => "Result State: Current",
        EditorResultFreshness.Stale => "Result State: STALE (Recalculation Required)",
        _ => "Result State: Unknown"
    };

    /// <summary>
    /// Explicitly rejects any solver execution request while solver verification (Tasks E/G-R/J/K/N) is incomplete.
    /// </summary>
    public OperationResult<AnalysisResult> TryRequestSolverExecution()
    {
        return OperationResult<AnalysisResult>.Failed([
            Diagnostic.Create(
                EditorDiagnosticCodes.SolverEntryLocked,
                DiagnosticSeverity.Error,
                AnalysisStage.EigenSolve,
                SolverLockNotice,
                caseId: string.IsNullOrWhiteSpace(_caseId) ? null : _caseId.Trim())
        ]);
    }

    /// <summary>
    /// Validates and freezes the current editor state into an immutable <see cref="FrozenEditorInputSnapshot"/>.
    /// Does not invoke any solver.
    /// </summary>
    public EditorValidationSummary ValidateAndFreeze()
    {
        EvaluateAll(changeReason: null);
        if (_validationSummary.IsValid && _validationSummary.FrozenSnapshot is not null)
        {
            _lastFrozenSnapshot = _validationSummary.FrozenSnapshot;
            OnPropertyChanged(nameof(LastFrozenSnapshot));
            OnPropertyChanged(nameof(LastFrozenSummary));
            SectionPreview = PreviewSection(_lastFrozenSnapshot);
            OnPropertyChanged(nameof(SectionPreview));
        }

        return _validationSummary;
    }

    /// <summary>
    /// Attaches an externally loaded result (e.g., from a saved project package) so subsequent
    /// edits can mark it stale and prevent stale verification badges from carrying forward.
    /// </summary>
    public EditorResultLifecycleSnapshot AttachResult(AnalysisResult result, string resultInputHash)
    {
        _resultLifecycle = _resultTracker.AttachResult(result, resultInputHash);
        SyncResultLifecycleToUi();
        return _resultLifecycle;
    }

    public void ClearAttachedResult()
    {
        _resultLifecycle = _resultTracker.ClearResult();
        SyncResultLifecycleToUi();
    }

    private void FreezeCurrentInput() => _ = ValidateAndFreeze();

    private void ExecuteLockedSolverStub()
    {
        // Permanently locked in Task H; CanExecute is false and TryRequestSolverExecution returns structured failure.
    }

    private void OnMaterialChanged(object? sender, string reason)
    {
        Section.UpdateMaterialId(Material.MaterialId);
        Loading.SyncWithMesh(Section.BuiltMesh);
        EvaluateAll(string.IsNullOrWhiteSpace(reason) ? null : reason);
    }

    private void OnSectionChanged(object? sender, string reason)
    {
        Loading.SyncWithMesh(Section.BuiltMesh);
        EvaluateAll(string.IsNullOrWhiteSpace(reason) ? null : reason);
    }

    private void OnLoadingChanged(object? sender, string reason)
    {
        EvaluateAll(string.IsNullOrWhiteSpace(reason) ? null : reason);
    }

    private void OnAnalysisModeChanged(object? sender, string reason)
    {
        EvaluateAll(string.IsNullOrWhiteSpace(reason) ? null : reason);
    }

    private void EvaluateAll(string? changeReason)
    {
        var allDiagnostics = new List<Diagnostic>();
        var fieldErrors = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);

        if (string.IsNullOrWhiteSpace(_caseId))
        {
            var err = Diagnostic.Create(
                EditorDiagnosticCodes.InputRequired,
                DiagnosticSeverity.Error,
                AnalysisStage.InputValidation,
                "Case ID must be non-empty.");
            allDiagnostics.Add(err);
            fieldErrors[nameof(CaseId)] = [err.Reason];
        }

        if (string.IsNullOrWhiteSpace(_inputSource))
        {
            var err = Diagnostic.Create(
                EditorDiagnosticCodes.InputRequired,
                DiagnosticSeverity.Error,
                AnalysisStage.InputValidation,
                "Input source must be non-empty.");
            allDiagnostics.Add(err);
            fieldErrors[nameof(InputSource)] = [err.Reason];
        }

        allDiagnostics.AddRange(Material.Diagnostics);
        allDiagnostics.AddRange(Section.Diagnostics);
        allDiagnostics.AddRange(Loading.Diagnostics);
        allDiagnostics.AddRange(AnalysisMode.Diagnostics);

        FrozenEditorInputSnapshot? frozenSnapshot = null;
        if (!allDiagnostics.Any(d => d.Severity == DiagnosticSeverity.Error) &&
            Material.ValidatedMaterial is { } material &&
            Section.ValidatedSectionDefinition is { } sectionDef &&
            Section.BuiltMesh is { } mesh &&
            Section.TopologyReport is { } topologyReport &&
            Loading.ValidatedLoading is { } loading &&
            AnalysisMode.ValidatedPrecision is { } precision)
        {
            try
            {
                string trimmedCaseId = _caseId.Trim();
                string trimmedSource = _inputSource.Trim();

                string inputHash = EditorInputFingerprint.Compute(
                    caseId: trimmedCaseId,
                    caseOrigin: _caseOrigin,
                    material: material,
                    mesh: mesh,
                    loading: loading,
                    analysisType: AnalysisMode.SelectedAnalysisType,
                    signatureSweep: AnalysisMode.SelectedAnalysisType == AnalysisType.SignatureCurve
                        ? AnalysisMode.ValidatedSignatureSweep
                        : null,
                    memberAnalysis: AnalysisMode.SelectedAnalysisType == AnalysisType.GeneralBoundaryMember
                        ? AnalysisMode.ValidatedMemberAnalysis
                        : null,
                    precision: precision,
                    source: trimmedSource);

                AnalysisInput analysisInput = AnalysisMode.SelectedAnalysisType == AnalysisType.SignatureCurve
                    ? AnalysisInput.CreateSignatureSweep(
                        caseId: trimmedCaseId,
                        caseOrigin: _caseOrigin,
                        material: material,
                        mesh: mesh,
                        loading: loading,
                        signatureSweep: AnalysisMode.ValidatedSignatureSweep!,
                        precision: precision,
                        source: trimmedSource,
                        inputHash: inputHash)
                    : AnalysisInput.CreateMemberAnalysis(
                        caseId: trimmedCaseId,
                        caseOrigin: _caseOrigin,
                        material: material,
                        mesh: mesh,
                        loading: loading,
                        memberAnalysis: AnalysisMode.ValidatedMemberAnalysis!,
                        precision: precision,
                        source: trimmedSource,
                        inputHash: inputHash);

                int termsCount = AnalysisMode.SelectedAnalysisType == AnalysisType.SignatureCurve
                    ? 1
                    : AnalysisMode.ValidatedMemberAnalysis!.LongitudinalTerms.Count;

                long unreducedDofLong = 4L * mesh.Nodes.Count * termsCount;
                if (unreducedDofLong > int.MaxValue)
                {
                    allDiagnostics.Add(Diagnostic.Create(
                        EditorDiagnosticCodes.OutOfRangeValue,
                        DiagnosticSeverity.Error,
                        AnalysisStage.InputValidation,
                        "Unreduced DOF count exceeds 32-bit integer bounds."));
                }
                else
                {
                    int unreducedDofs = (int)unreducedDofLong;
                    long densePairBytes = checked(16L * unreducedDofLong * unreducedDofLong);
                    Diagnostic[] warnings = allDiagnostics
                        .Where(d => d.Severity == DiagnosticSeverity.Warning)
                        .ToArray();

                    frozenSnapshot = new FrozenEditorInputSnapshot(
                        AnalysisInput: analysisInput,
                        SectionDefinition: sectionDef,
                        TopologyReport: topologyReport,
                        CanonicalInputHash: inputHash,
                        UnreducedDofCount: unreducedDofs,
                        EstimatedDensePairBytes: densePairBytes,
                        Warnings: Array.AsReadOnly(warnings));
                }
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or OverflowException)
            {
                allDiagnostics.Add(Diagnostic.Create(
                    EditorDiagnosticCodes.PresetParameterInvalid,
                    DiagnosticSeverity.Error,
                    AnalysisStage.InputValidation,
                    ex.Message));
            }
        }

        _validationSummary = new EditorValidationSummary(
            IsValid: frozenSnapshot is not null && !allDiagnostics.Any(d => d.Severity == DiagnosticSeverity.Error),
            FrozenSnapshot: frozenSnapshot,
            Diagnostics: Array.AsReadOnly(allDiagnostics.ToArray()));

        _resultLifecycle = _resultTracker.EvaluateInputChange(
            currentInputHash: frozenSnapshot?.CanonicalInputHash,
            changeReason: changeReason);

        ReplaceErrors(fieldErrors);

        DiagnosticItems.Clear();
        foreach (Diagnostic d in _validationSummary.Diagnostics)
        {
            DiagnosticItems.Add(new EditorDiagnosticDisplayItem(d.Severity, d.Code, d.Stage, d.Reason, d.EntityId));
        }

        SyncResultLifecycleToUi();

        SectionPreview = NeedsFreeze;
        OnPropertyChanged(nameof(SectionPreview));
        OnPropertyChanged(nameof(ValidationSummary));
        OnPropertyChanged(nameof(IsInputValid));
        OnPropertyChanged(nameof(InputValidationBanner));
        OnPropertyChanged(nameof(MatrixSizeEstimateSummary));
        FreezeInputCommand.RaiseCanExecuteChanged();
        RunSingleAnalysisCommand.RaiseCanExecuteChanged();
        RunBatchAnalysisCommand.RaiseCanExecuteChanged();
    }

    private void SyncResultLifecycleToUi()
    {
        InvalidationReasonItems.Clear();
        foreach (string reason in _resultLifecycle.InvalidationReasons)
        {
            InvalidationReasonItems.Add(reason);
        }

        OnPropertyChanged(nameof(ResultLifecycle));
        OnPropertyChanged(nameof(ResultFreshnessLabel));
        ClearAttachedResultCommand.RaiseCanExecuteChanged();
    }

    private static string ShortHash(string hash) => hash.Length <= 12 ? hash : hash[..12];
}
