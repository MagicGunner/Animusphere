using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Localization;
using Animusphere.Desktop.Workspace;

namespace Animusphere.Desktop.ReferenceData;

public sealed class ReferenceAsyncCommand : ICommand
{
    private readonly Func<object?, Task> _executeAsync;
    private readonly Func<object?, bool>? _canExecute;

    public ReferenceAsyncCommand(Func<object?, Task> executeAsync, Func<object?, bool>? canExecute = null)
    {
        ArgumentNullException.ThrowIfNull(executeAsync);
        _executeAsync = executeAsync;
        _canExecute = canExecute;
    }

    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter) => _canExecute?.Invoke(parameter) ?? true;

    public async void Execute(object? parameter)
    {
        if (!CanExecute(parameter))
        {
            return;
        }

        await ExecuteAsync(parameter);
    }

    public Task ExecuteAsync(object? parameter = null) => _executeAsync(parameter);

    public void RaiseCanExecuteChanged() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}

public sealed record ReferenceDigestRow(
    string FileName,
    string ByteLengthText,
    string Sha256Hex);

public sealed record ReferenceStationShortcut(
    string Label,
    int OriginalLengthIndex);

/// <summary>
/// ViewModel for the read-only Official Frozen Reference Inspector hosted in
/// <see cref="ShellModuleSlot.ReferenceInspector"/>.
/// Consumes A1 ports (<see cref="IActiveProjectWorkspace"/>, <see cref="IOfficialFrozenReferenceReader"/>,
/// <see cref="ILocalizationService"/>) without mutating or coupling to the user's editable model.
/// </summary>
public sealed class ReferenceInspectorViewModel : ObservableEditorObject, IDisposable
{
    private readonly IActiveProjectWorkspace _workspace;
    private readonly IOfficialFrozenReferenceReader _referenceReader;
    private readonly ILocalizationService _localization;

    private enum FeedbackStateKind
    {
        None = 0,
        ImportSucceeded = 1,
        ImportRejected = 2
    }

    private string _directoryPathInput;
    private int _selectedModeNumber = 1;
    private int _selectedLengthIndex = 28; // len_029 (local buckling minimum)
    private FeedbackStateKind _lastFeedbackKind = FeedbackStateKind.None;
    private string _lastFeedbackProjectName = string.Empty;
    private long _lastFeedbackVersion;
    private string _lastFeedbackErrorCode = string.Empty;
    private Diagnostic? _lastFeedbackPrimaryDiagnostic;
    private IReadOnlyList<Diagnostic> _rawDiagnostics = [];
    private bool _lastFeedbackIsError;
    private VerifiedFrozenReferenceDataset? _activeVerifiedDataset;
    private ResolvedEigenpair? _resolvedEigenpair;
    private bool _disposed;

    public ReferenceInspectorViewModel(
        IActiveProjectWorkspace workspace,
        IOfficialFrozenReferenceReader referenceReader,
        ILocalizationService localization)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(referenceReader);
        ArgumentNullException.ThrowIfNull(localization);

        _workspace = workspace;
        _referenceReader = referenceReader;
        _localization = localization;
        _directoryPathInput = referenceReader.DefaultOfficialFixtureDirectory ?? string.Empty;

        ImportDirectoryCommand = new ReferenceAsyncCommand(
            _ => ImportFromPathAsync(_directoryPathInput),
            _ => !string.IsNullOrWhiteSpace(_directoryPathInput));
        LoadBundledOfficialCommand = new ReferenceAsyncCommand(
            _ => ImportFromPathAsync(_referenceReader.DefaultOfficialFixtureDirectory ?? string.Empty),
            _ => !string.IsNullOrWhiteSpace(_referenceReader.DefaultOfficialFixtureDirectory));
        ReloadReferenceCommand = new ReferenceAsyncCommand(
            _ => ReloadActiveReferenceAsync(),
            _ => _workspace.IsReadOnlyReference);
        CopyToEditableCommand = new ReferenceAsyncCommand(
            _ => CopyToEditableAsync(),
            _ => _workspace.IsReadOnlyReference);
        SelectStationCommand = new ReferenceAsyncCommand(
            param => SelectStationAsync(param is int idx ? idx : _selectedLengthIndex),
            _ => _activeVerifiedDataset is not null);

        RepresentativeStations = Array.AsReadOnly<ReferenceStationShortcut>([
            new("len_001 (a=25.4 mm)", 0),
            new("len_020 (a=95.6 mm)", 19),
            new("len_029 (Local min)", 28),
            new("len_048 (Mid)", 47),
            new("len_055 (Dist min)", 54),
            new("len_084 (Global)", 83),
            new("len_100 (a=25400 mm)", 99)
        ]);

        AvailableModeNumbers = Array.AsReadOnly(Enumerable.Range(1, TrustedFrozenManifestCatalog.ExpectedModeCount).ToArray());

        _workspace.WorkspaceChanged += OnWorkspaceChanged;
        _workspace.SelectionChanged += OnSelectionChanged;
        _localization.LanguageChanged += OnLanguageChanged;

        SyncFromWorkspace();
    }

    public ObservableCollection<ReferenceDigestRow> VerifiedFileDigests { get; } = [];
    public ObservableCollection<string> DiagnosticLines { get; } = [];
    public IReadOnlyList<ReferenceStationShortcut> RepresentativeStations { get; }
    public IReadOnlyList<int> AvailableModeNumbers { get; }

    public ReferenceAsyncCommand ImportDirectoryCommand { get; }
    public ReferenceAsyncCommand LoadBundledOfficialCommand { get; }
    public ReferenceAsyncCommand ReloadReferenceCommand { get; }
    public ReferenceAsyncCommand CopyToEditableCommand { get; }
    public ReferenceAsyncCommand SelectStationCommand { get; }

    public string DirectoryPathInput
    {
        get => _directoryPathInput;
        set
        {
            if (SetProperty(ref _directoryPathInput, value ?? string.Empty))
            {
                ImportDirectoryCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public int SelectedModeNumber
    {
        get => _selectedModeNumber;
        set
        {
            if (SetProperty(ref _selectedModeNumber, value) && _activeVerifiedDataset is not null)
            {
                _ = SelectStationAsync(_selectedLengthIndex);
            }
        }
    }

    public int SelectedLengthIndex
    {
        get => _selectedLengthIndex;
        private set => SetProperty(ref _selectedLengthIndex, value);
    }

    public bool HasVerifiedDataset => _activeVerifiedDataset is not null;
    public bool HasNoVerifiedDataset => _activeVerifiedDataset is null;
    public bool HasResolvedEigenpair => _resolvedEigenpair is not null;
    public bool HasNoResolvedEigenpair => _resolvedEigenpair is null;
    public bool HasDiagnostics => DiagnosticLines.Count > 0;
    public bool HasNoDiagnostics => DiagnosticLines.Count == 0;
    public bool LastFeedbackIsError => _lastFeedbackIsError;

    public string LastFeedbackText => _lastFeedbackKind switch
    {
        FeedbackStateKind.ImportSucceeded => _localization.Format(
            ReferenceDataKeys.UiImportSucceededFormat,
            _lastFeedbackProjectName,
            _lastFeedbackVersion),
        FeedbackStateKind.ImportRejected => _localization.Format(
            ReferenceDataKeys.UiImportRejectedFormat,
            _lastFeedbackErrorCode,
            ResolveLocalizedDiagnosticMessage(_lastFeedbackPrimaryDiagnostic)),
        _ => string.Empty
    };

    // Localized static labels
    public string TitleText => _localization.Get(ReferenceDataKeys.UiTitle);
    public string SubtitleText => _localization.Get(ReferenceDataKeys.UiSubtitle);
    public string TrustedManifestHeaderText => _localization.Get(ReferenceDataKeys.UiTrustedManifestHeader);
    public string FormatNoticeText => _localization.Get(ReferenceDataKeys.UiFormatNotice);
    public string DirectoryLabelText => _localization.Get(ReferenceDataKeys.UiDirectoryLabel);
    public string DirectoryPlaceholderText => _localization.Get(ReferenceDataKeys.UiDirectoryPlaceholder);
    public string ImportButtonText => _localization.Get(ReferenceDataKeys.UiButtonImport);
    public string LoadBundledButtonText => _localization.Get(ReferenceDataKeys.UiButtonLoadBundled);
    public string ReloadButtonText => _localization.Get(ReferenceDataKeys.UiButtonReload);
    public string CopyEditableButtonText => _localization.Get(ReferenceDataKeys.UiButtonCopyEditable);
    public string ProvenanceHeaderText => _localization.Get(ReferenceDataKeys.UiProvenanceHeader);
    public string NoReferenceLoadedText => _localization.Get(ReferenceDataKeys.UiNoReferenceLoaded);
    public string ModelUnitsHeaderText => _localization.Get(ReferenceDataKeys.UiModelUnitsHeader);
    public string DigestsHeaderText => _localization.Get(ReferenceDataKeys.UiDigestsHeader);
    public string EigenpairHeaderText => _localization.Get(ReferenceDataKeys.UiEigenpairHeader);
    public string QuickStationsLabelText => _localization.Get(ReferenceDataKeys.UiQuickStationsLabel);
    public string ModeLabelText => _localization.Get(ReferenceDataKeys.UiModeLabel);
    public string SelectPairButtonText => _localization.Get(ReferenceDataKeys.UiSelectPairButton);
    public string NoSelectionText => _localization.Get(ReferenceDataKeys.UiNoSelection);
    public string DiagnosticsHeaderText => _localization.Get(ReferenceDataKeys.UiDiagnosticsHeader);
    public string NoDiagnosticsText => _localization.Get(ReferenceDataKeys.UiNoDiagnostics);
    public string ProvenanceIsolationNoticeText => _localization.Get(ReferenceDataKeys.UiProvenanceIsolationNotice);
    public string ModelHalfWaveDisclaimerText => _localization.Get(ReferenceDataKeys.UiModelHalfWaveDisclaimer);
    public string ClusterLimitationNoteText => _localization.Get(ReferenceDataKeys.UiClusterLimitationNote);

    public string TrustedDatasetLine => _localization.Format(
        ReferenceDataKeys.UiTrustedDatasetFormat,
        TrustedFrozenManifestCatalog.OfficialDatasetId,
        TrustedFrozenManifestCatalog.OfficialModelId,
        TrustedFrozenManifestCatalog.OfficialManifestSourceId);

    public string TrustedUpstreamLine => _localization.Format(
        ReferenceDataKeys.UiTrustedUpstreamFormat,
        TrustedFrozenManifestCatalog.PinnedUpstreamRepository,
        TrustedFrozenManifestCatalog.PinnedUpstreamCommit);

    public string TrustedCompositeDigestLine => _localization.Format(
        ReferenceDataKeys.UiTrustedCompositeDigestFormat,
        TrustedFrozenManifestCatalog.ExpectedCompositeResultDigestSha256);

    public string ProvenanceSourceLine
    {
        get
        {
            if (_activeVerifiedDataset is null) return string.Empty;
            ResultProvenanceDescriptor p = _activeVerifiedDataset.Provenance;
            return _localization.Format(
                ReferenceDataKeys.UiProvenanceSourceFormat,
                p.SourceKind,
                p.UnderlyingFrozenSourceKind?.ToString() ?? "None",
                p.IsVerifiedTrustedManifest);
        }
    }

    public string ProvenanceChannelLine
    {
        get
        {
            if (_activeVerifiedDataset is null) return string.Empty;
            return _localization.Format(
                ReferenceDataKeys.UiProvenanceChannelFormat,
                _activeVerifiedDataset.Provenance.ImportChannel ?? "N/A",
                _activeVerifiedDataset.SourceDirectoryPath);
        }
    }

    public string ProvenanceClassificationLine
    {
        get
        {
            if (_activeVerifiedDataset is null) return string.Empty;
            WorkspaceResultDescriptor d = _activeVerifiedDataset.ResultDescriptor;
            return _localization.Format(
                ReferenceDataKeys.UiProvenanceClassificationFormat,
                d.SummaryClassificationStatus,
                d.IsEligibleForDesignCodeInput);
        }
    }

    public string ModelGeometryLine
    {
        get
        {
            if (_activeVerifiedDataset is null) return string.Empty;
            SectionMesh m = _activeVerifiedDataset.SectionMesh;
            string shortHash = string.IsNullOrWhiteSpace(m.ContentHash) ? "none" : m.ContentHash[..Math.Min(16, m.ContentHash.Length)];
            return _localization.Format(ReferenceDataKeys.UiModelGeometryFormat, m.Nodes.Count, m.Strips.Count, shortHash);
        }
    }

    public string ModelMaterialLine
    {
        get
        {
            if (_activeVerifiedDataset is null) return string.Empty;
            FrozenReferenceMaterialSummary mat = _activeVerifiedDataset.Material;
            return _localization.Format(
                ReferenceDataKeys.UiModelMaterialFormat,
                mat.UpstreamMaterialId,
                mat.ExKsi.ToString("G8", CultureInfo.InvariantCulture),
                mat.CanonicalMaterial.ExMpa.ToString("F2", CultureInfo.InvariantCulture),
                mat.NuX.ToString("G4", CultureInfo.InvariantCulture),
                mat.GKsi.ToString("G8", CultureInfo.InvariantCulture),
                mat.CanonicalMaterial.ShearModulusMpa.ToString("F2", CultureInfo.InvariantCulture));
        }
    }

    public string ModelStressLine
    {
        get
        {
            if (_activeVerifiedDataset is null) return string.Empty;
            ReferenceStressResult rs = _activeVerifiedDataset.ReferenceStress;
            double stressMpa = rs.NodalStresses[0].LongitudinalStressMpa;
            return _localization.Format(
                ReferenceDataKeys.UiModelStressFormat,
                stressMpa.ToString("F3", CultureInfo.InvariantCulture),
                rs.ReferenceAxialForceN.ToString("F2", CultureInfo.InvariantCulture),
                rs.AxialForceIntegrationResidualN.ToString("E2", CultureInfo.InvariantCulture));
        }
    }

    public string ModelTensorLine
    {
        get
        {
            if (_activeVerifiedDataset is null) return string.Empty;
            return _localization.Format(
                ReferenceDataKeys.UiModelTensorFormat,
                _activeVerifiedDataset.LengthCount,
                _activeVerifiedDataset.ModeCount,
                _activeVerifiedDataset.DofCount);
        }
    }

    public string SelectedPairSummaryLine
    {
        get
        {
            if (_resolvedEigenpair is null) return string.Empty;
            double lengthIn = _resolvedEigenpair.LengthMm / TrustedFrozenManifestCatalog.InchToMillimeter;
            return _localization.Format(
                ReferenceDataKeys.UiSelectedPairFormat,
                _resolvedEigenpair.Key.DisplayLengthOrdinal.ToString("D3", CultureInfo.InvariantCulture),
                _resolvedEigenpair.Key.OriginalLengthIndex,
                _resolvedEigenpair.Key.OriginalModeNumber,
                _resolvedEigenpair.LengthMm.ToString("F3", CultureInfo.InvariantCulture),
                lengthIn.ToString("F4", CultureInfo.InvariantCulture),
                _resolvedEigenpair.Mode.LoadFactorLambda.ToString("G9", CultureInfo.InvariantCulture),
                _resolvedEigenpair.Mode.CriticalAxialForceN.ToString("F2", CultureInfo.InvariantCulture));
        }
    }

    public string SelectedVectorStatsLine
    {
        get
        {
            if (_resolvedEigenpair is null) return string.Empty;
            ReadOnlySpan<double> vec = _resolvedEigenpair.Mode.RawEigenvector.Span;
            DofMap map = _resolvedEigenpair.Mode.DofMap;
            double maxTrans = 0.0;
            double maxRot = 0.0;
            for (int i = 0; i < vec.Length; i++)
            {
                double abs = Math.Abs(vec[i]);
                if (map.Resolve(i).Kind == DofKind.R)
                {
                    if (abs > maxRot) maxRot = abs;
                }
                else
                {
                    if (abs > maxTrans) maxTrans = abs;
                }
            }

            return _localization.Format(
                ReferenceDataKeys.UiSelectedVectorStatsFormat,
                vec.Length,
                maxTrans.ToString("G6", CultureInfo.InvariantCulture),
                maxRot.ToString("G6", CultureInfo.InvariantCulture));
        }
    }

    public async Task<ProjectTransitionResult> ImportFromPathAsync(string directoryPath)
    {
        ProjectTransitionResult transition = await _workspace.ImportReferenceAsync(directoryPath);
        RecordTransitionFeedback(transition);
        return transition;
    }

    public async Task<ProjectTransitionResult> ReloadActiveReferenceAsync()
    {
        ProjectTransitionResult transition = await _workspace.ReloadReferenceAsync();
        RecordTransitionFeedback(transition);
        return transition;
    }

    public Task<ProjectTransitionResult> CopyToEditableAsync()
    {
        ProjectTransitionResult transition = _workspace.CopyReferenceToEditableProject();
        RecordTransitionFeedback(transition);
        return Task.FromResult(transition);
    }

    public Task<OperationResult<ResolvedEigenpair>> SelectStationAsync(int originalLengthIndex)
    {
        SelectedLengthIndex = originalLengthIndex;
        WorkspaceSnapshot snap = _workspace.CurrentSnapshot;
        if (snap.ActiveResult is null)
        {
            var err = Diagnostic.Create(
                WorkspaceDiagnosticCodes.SelectionNoActiveResult,
                DiagnosticSeverity.Warning,
                AnalysisStage.ModeReconstruction,
                "No verified reference dataset is loaded.");
            SetDiagnostics([err], isError: true);
            return Task.FromResult(OperationResult<ResolvedEigenpair>.Failed([err]));
        }

        ResultProvenanceDescriptor p = snap.ActiveResult.Provenance;
        var key = new ModeSelectionKey(
            sourceKind: p.SourceKind,
            datasetId: p.DatasetId,
            modelId: p.ModelId,
            resultDigestSha256: p.ResultDigestSha256,
            lengthKind: LengthParameterKind.HalfWavelength,
            originalLengthIndex: originalLengthIndex,
            originalModeNumber: _selectedModeNumber,
            clusterOrBasisId: null,
            projectVersion: snap.EditVersion);

        OperationResult<ModeSelectionKey> sel = _workspace.TrySelectMode(key);
        if (!sel.IsSuccess)
        {
            SetDiagnostics(sel.Diagnostics, isError: true);
            return Task.FromResult(OperationResult<ResolvedEigenpair>.Failed(sel.Diagnostics));
        }

        OperationResult<ResolvedEigenpair> resolved = _workspace.TryResolveSelectedEigenpair();
        if (!resolved.IsSuccess)
        {
            SetDiagnostics(resolved.Diagnostics, isError: true);
            return Task.FromResult(resolved);
        }

        _resolvedEigenpair = resolved.Value;
        SetDiagnostics([], isError: false);
        NotifyAll();
        return Task.FromResult(resolved);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _workspace.WorkspaceChanged -= OnWorkspaceChanged;
        _workspace.SelectionChanged -= OnSelectionChanged;
        _localization.LanguageChanged -= OnLanguageChanged;
    }

    private void RecordTransitionFeedback(ProjectTransitionResult transition)
    {
        if (transition.IsSuccess)
        {
            _lastFeedbackIsError = false;
            _lastFeedbackKind = FeedbackStateKind.ImportSucceeded;
            _lastFeedbackProjectName = transition.Snapshot.ProjectName;
            _lastFeedbackVersion = transition.Snapshot.EditVersion;
            _lastFeedbackErrorCode = string.Empty;
            _lastFeedbackPrimaryDiagnostic = null;
            SetDiagnostics(transition.Diagnostics, isError: false);
        }
        else
        {
            Diagnostic? first = transition.Diagnostics.FirstOrDefault();
            _lastFeedbackIsError = true;
            _lastFeedbackKind = FeedbackStateKind.ImportRejected;
            _lastFeedbackErrorCode = first?.Code ?? WorkspaceDiagnosticCodes.TransitionFailedPreserved;
            _lastFeedbackPrimaryDiagnostic = first;
            SetDiagnostics(transition.Diagnostics, isError: true);
        }

        SyncFromWorkspace();
    }

    private string ResolveLocalizedDiagnosticMessage(Diagnostic? diag)
    {
        if (diag is null)
        {
            return string.Empty;
        }

        if (ReferenceDataDiagnosticCodes.AllErrorCodes.Contains(diag.Code, StringComparer.Ordinal))
        {
            string key = ReferenceDataKeys.ForErrorCode(diag.Code);
            return $"{_localization.Get(key)} ({diag.Reason})";
        }

        return diag.Reason;
    }

    private void SetDiagnostics(IReadOnlyList<Diagnostic> diagnostics, bool isError)
    {
        _lastFeedbackIsError = isError && diagnostics.Count > 0;
        _rawDiagnostics = diagnostics;
        RebuildLocalizedDiagnosticLines();
    }

    private void RebuildLocalizedDiagnosticLines()
    {
        DiagnosticLines.Clear();
        foreach (Diagnostic d in _rawDiagnostics)
        {
            DiagnosticLines.Add($"[{d.Severity}] {d.Code}: {ResolveLocalizedDiagnosticMessage(d)}");
        }
    }

    private void SyncFromWorkspace()
    {
        WorkspaceSnapshot snap = _workspace.CurrentSnapshot;
        if (snap.ActiveResult is { IsReadOnlyReference: true } active &&
            _referenceReader.TryGetVerifiedDataset(active.ResultId, out VerifiedFrozenReferenceDataset? verified))
        {
            _activeVerifiedDataset = verified;
        }
        else
        {
            _activeVerifiedDataset = null;
        }

        VerifiedFileDigests.Clear();
        if (_activeVerifiedDataset is not null)
        {
            foreach (FrozenReferenceFileDigest fd in _activeVerifiedDataset.FileDigests)
            {
                VerifiedFileDigests.Add(new ReferenceDigestRow(
                    fd.FileName,
                    $"{fd.ByteLength.ToString(CultureInfo.InvariantCulture)} bytes",
                    fd.Sha256Hex));
            }
        }

        if (_activeVerifiedDataset is not null && snap.ActiveSelection is not null)
        {
            OperationResult<ResolvedEigenpair> resolved = _workspace.TryResolveSelectedEigenpair();
            _resolvedEigenpair = resolved.IsSuccess ? resolved.Value : null;
        }
        else
        {
            _resolvedEigenpair = null;
        }

        ReloadReferenceCommand.RaiseCanExecuteChanged();
        CopyToEditableCommand.RaiseCanExecuteChanged();
        SelectStationCommand.RaiseCanExecuteChanged();
        NotifyAll();
    }

    private void OnWorkspaceChanged(object? sender, WorkspaceChangedEventArgs e) => SyncFromWorkspace();

    private void OnSelectionChanged(object? sender, ModeSelectionChangedEventArgs e) => SyncFromWorkspace();

    private void OnLanguageChanged(object? sender, LanguageChangedEventArgs e)
    {
        RebuildLocalizedDiagnosticLines();
        NotifyAll();
    }

    private void NotifyAll() => OnPropertyChanged(string.Empty);
}
