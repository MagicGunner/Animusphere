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
    private readonly EditorLabels _labels;

    private string _caseId = "ST170-T40-L6000-SS-MX1";
    private CaseOriginKind _caseOrigin = CaseOriginKind.Standardized;
    private string _inputSource = "DesktopEditor";

    private EditorValidationSummary _validationSummary;
    private EditorResultLifecycleSnapshot _resultLifecycle;
    private FrozenEditorInputSnapshot? _lastFrozenSnapshot;
    private SectionPreviewData? _sectionPreviewData;

    private sealed record SectionPreviewData(
        bool HasProperties,
        double AreaMm2,
        double IxxMm4,
        double IzzMm4,
        bool HasStress,
        double MinStressMpa,
        double MaxStressMpa);

    public string SectionPreview => FormatSectionPreview(_sectionPreviewData);

    private static SectionPreviewData ComputeSectionPreview(FrozenEditorInputSnapshot snapshot)
    {
        var input = snapshot.AnalysisInput;
        var properties = Animusphere.Cufsm.Section.SectionPropertiesCalculator.ComputeProperties(input.Mesh);
        if (!properties.IsSuccess || properties.Value is not { } p)
        {
            return new SectionPreviewData(false, 0, 0, 0, false, 0, 0);
        }

        var stress = Animusphere.Cufsm.Loading.ReferenceStressBuilder.BuildReferenceStress(input.Mesh, input.Loading, p);
        if (!stress.IsSuccess || stress.Value is not { } result)
        {
            return new SectionPreviewData(true, p.AreaMm2, p.IxxMm4, p.IzzMm4, false, 0, 0);
        }

        double minSigma = result.NodalStresses.Min(n => n.LongitudinalStressMpa);
        double maxSigma = result.NodalStresses.Max(n => n.LongitudinalStressMpa);
        return new SectionPreviewData(true, p.AreaMm2, p.IxxMm4, p.IzzMm4, true, minSigma, maxSigma);
    }

    private string FormatSectionPreview(SectionPreviewData? data)
    {
        if (data is null)
        {
            return _labels.Text(EditorKeys.PreviewNeedsFreeze);
        }

        if (!data.HasProperties)
        {
            return _labels.Text(EditorKeys.PreviewPropsUnavailable);
        }

        string summary = _labels.Format(
            EditorKeys.PreviewPropsSummary,
            data.AreaMm2.ToString("G8", CultureInfo.InvariantCulture),
            data.IxxMm4.ToString("G8", CultureInfo.InvariantCulture),
            data.IzzMm4.ToString("G8", CultureInfo.InvariantCulture));
        if (!data.HasStress)
        {
            return summary + "\n" + _labels.Text(EditorKeys.PreviewStressUnavailable);
        }

        return summary + "\n" + _labels.Format(
            EditorKeys.PreviewStressSummary,
            data.MinStressMpa.ToString("G7", CultureInfo.InvariantCulture),
            data.MaxStressMpa.ToString("G7", CultureInfo.InvariantCulture));
    }

    public DesktopEditorViewModel(
        MaterialEditorViewModel materialEditor,
        PresetSectionEditorViewModel sectionEditor,
        LoadingEditorViewModel loadingEditor,
        AnalysisModeEditorViewModel analysisModeEditor,
        EditorResultStateTracker resultTracker,
        EditorLabels? labels = null)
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
        _labels = labels ?? new EditorLabels();
        _labels.PropertyChanged += OnLabelsChanged;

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

    public EditorLabels Labels => _labels;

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

    public string SolverLockNotice => _labels.Text(EditorKeys.NoticeSolverLock);

    public string A01LockNotice => _labels.Text(EditorKeys.NoticeA01Lock);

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
        ? _labels.Format(
            EditorKeys.StatusInputValid,
            ShortHash(_validationSummary.FrozenSnapshot!.CanonicalInputHash),
            _validationSummary.WarningCount)
        : _labels.Format(
            EditorKeys.StatusInputInvalid,
            _validationSummary.ErrorCount,
            _validationSummary.WarningCount);

    public string MatrixSizeEstimateSummary
    {
        get
        {
            if (_validationSummary.FrozenSnapshot is not { } snap)
            {
                return _labels.Text(EditorKeys.StatusMatrixUnavailable);
            }

            double mb = snap.EstimatedDensePairBytes / (1024.0 * 1024.0);
            return _labels.Format(
                EditorKeys.StatusMatrixEstimate,
                snap.AnalysisInput.Mesh.Nodes.Count,
                AnalysisMode.ActiveTermCount,
                snap.UnreducedDofCount,
                mb.ToString("F2", CultureInfo.InvariantCulture));
        }
    }

    public string LastFrozenSummary => _lastFrozenSnapshot is null
        ? _labels.Text(EditorKeys.StatusNoFrozenSnapshot)
        : _labels.Format(
            EditorKeys.StatusFrozenSnapshot,
            _lastFrozenSnapshot.AnalysisInput.CaseId,
            _lastFrozenSnapshot.AnalysisInput.AnalysisType,
            ShortHash(_lastFrozenSnapshot.CanonicalInputHash),
            _lastFrozenSnapshot.AnalysisInput.SchemaVersion);

    public string ResultFreshnessLabel => _resultLifecycle.Freshness switch
    {
        EditorResultFreshness.None => _labels.Text(EditorKeys.ResultStateNone),
        EditorResultFreshness.Current => _labels.Text(EditorKeys.ResultStateCurrent),
        EditorResultFreshness.Stale => _labels.Text(EditorKeys.ResultStateStale),
        _ => _labels.Text(EditorKeys.ResultStateUnknown)
    };

    public string ResultLifecycleSummary => _resultLifecycle.Freshness switch
    {
        EditorResultFreshness.None => _labels.Text(EditorKeys.ResultSummaryNone),
        EditorResultFreshness.Current => _labels.Format(
            EditorKeys.ResultSummaryCurrent,
            _resultLifecycle.AttachedCaseId ?? string.Empty,
            ShortHash(_resultLifecycle.ResultInputHash ?? string.Empty)),
        EditorResultFreshness.Stale => _labels.Format(
            EditorKeys.ResultSummaryStale,
            _resultLifecycle.AttachedCaseId ?? string.Empty,
            ShortHash(_resultLifecycle.ResultInputHash ?? string.Empty),
            string.IsNullOrEmpty(_resultLifecycle.CurrentInputHash) ? "<invalid>" : ShortHash(_resultLifecycle.CurrentInputHash)),
        _ => _resultLifecycle.StatusSummary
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
            _sectionPreviewData = ComputeSectionPreview(_lastFrozenSnapshot);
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

        _sectionPreviewData = null;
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
        OnPropertyChanged(nameof(ResultLifecycleSummary));
        ClearAttachedResultCommand.RaiseCanExecuteChanged();
    }

    private void OnLabelsChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        // Language switches refresh display labels only; never re-validate, mutate drafts, or touch dirty/hash state.
        OnPropertyChanged(nameof(SolverLockNotice));
        OnPropertyChanged(nameof(A01LockNotice));
        OnPropertyChanged(nameof(InputValidationBanner));
        OnPropertyChanged(nameof(MatrixSizeEstimateSummary));
        OnPropertyChanged(nameof(LastFrozenSummary));
        OnPropertyChanged(nameof(ResultFreshnessLabel));
        OnPropertyChanged(nameof(ResultLifecycleSummary));
        OnPropertyChanged(nameof(SectionPreview));
    }

    private static string ShortHash(string hash) => hash.Length <= 12 ? hash : hash[..12];
}
