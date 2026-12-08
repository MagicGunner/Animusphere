using System.ComponentModel;
using System.Globalization;
using Animusphere.Cufsm.Contracts;
using Animusphere.Desktop.Curves.Model;
using Animusphere.Desktop.Curves.Plot;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Workspace;

namespace Animusphere.Desktop.Curves;

public readonly record struct ProvenanceRow(string Label, string Value);

/// <summary>
/// Selectable eigenpair row bound to one original length index and original mode number of the active run.
/// Never looks up by load factor lambda.
/// </summary>
public sealed record CurveEigenpairOption(
    int OriginalLengthIndex,
    int DisplayLengthOrdinal,
    int OriginalModeNumber,
    double LengthMm,
    LengthParameterKind LengthKind,
    double LoadFactorLambda,
    double CriticalAxialForceN,
    double? CriticalStressMpa,
    double NormalizedResidual,
    string? ClusterOrBasisId,
    bool IsSelected)
{
    public string PrimaryLine => LengthKind == LengthParameterKind.HalfWavelength
        ? string.Create(CultureInfo.InvariantCulture, $"#{DisplayLengthOrdinal} a={LengthMm:G6} mm · M{OriginalModeNumber} · λ={LoadFactorLambda:G6}")
        : string.Create(CultureInfo.InvariantCulture, $"#{DisplayLengthOrdinal} L={LengthMm:G6} mm · M{OriginalModeNumber} · λ={LoadFactorLambda:G6}");

    public string SecondaryLine
    {
        get
        {
            string stress = CriticalStressMpa is { } s
                ? string.Create(CultureInfo.InvariantCulture, $" · σcr={s:G6} MPa")
                : string.Empty;
            string cluster = string.IsNullOrWhiteSpace(ClusterOrBasisId) ? "cluster —" : $"cluster {ClusterOrBasisId}";
            return string.Create(CultureInfo.InvariantCulture, $"Ncr={CriticalAxialForceN:G6} N{stress} · res={NormalizedResidual:E2} · {cluster}");
        }
    }
}

/// <summary>
/// View model of the buckling-curve module. It reads the active result only through
/// <see cref="IWorkspaceResultAccessor"/>, keeps all view state (zoom/pan window, axis scales, hidden series)
/// outside of any control, and selects points only through <see cref="IWorkspaceResultAccessor.TrySelectMode"/>
/// with a key built from the sample's ORIGINAL length index and ORIGINAL mode number.
/// </summary>
public sealed class CurveWorkspaceViewModel : INotifyPropertyChanged, IDisposable
{
    private readonly IWorkspaceResultAccessor _accessor;
    private readonly IFsmAnalysisService? _analysis;
    private readonly K2InternalAnalysisViewModel? _internalAnalysis;
    private readonly HashSet<int> _hiddenModes = [];
    private readonly PlotView _view = new();
    private CurveBuildResult _build = new(CurveAvailability.NoResult, null, null);
    private CurveDatasetIdentity? _identity;
    private IReadOnlyList<CurveLocalMinimum> _minima = [];
    private IReadOnlyList<CurveEigenpairOption> _selectedLengthModes = [];
    private IReadOnlyList<CurveEigenpairOption> _governingLengthPoints = [];
    private bool _logX = true;
    private bool _logY;
    private bool _showMarkers = true;
    private bool _showMinima;
    private CurveSample? _selected;
    private string? _lastRejection;
    private (string Key, object?[] Args)? _exportStatus;
    private bool _disposed;

    public CurveWorkspaceViewModel(
        IWorkspaceResultAccessor accessor,
        CurveLabels labels,
        IFsmAnalysisService? analysis = null,
        K2InternalAnalysisViewModel? internalAnalysis = null)
    {
        ArgumentNullException.ThrowIfNull(accessor);
        ArgumentNullException.ThrowIfNull(labels);
        _accessor = accessor;
        Labels = labels;
        _analysis = analysis;
        _internalAnalysis = internalAnalysis;
        _accessor.WorkspaceChanged += OnWorkspaceChanged;
        _accessor.SelectionChanged += OnSelectionChanged;
        Labels.PropertyChanged += OnLabelsChanged;
        if (_internalAnalysis is not null)
        {
            _internalAnalysis.StateChanged += OnInternalAnalysisStateChanged;
        }

        Rebuild();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Raised after any state change that needs a redraw (data, view window, scales, selection, text).</summary>
    public event EventHandler? Changed;

    public CurveLabels Labels { get; }

    public PlotView View => _view;

    public ISet<int> HiddenModes => _hiddenModes;

    public CurveDataset? Dataset => _build.Dataset;

    public CurveAvailability Availability => _build.Availability;

    public bool IsReady => _build.IsReady;

    public IReadOnlyList<CurveLocalMinimum> LocalMinima => _minima;

    public CurveSample? SelectedSample => _selected;

    public bool HasSelection => _selected is not null;

    public bool LogX
    {
        get => _logX;
        set => SetScales(value, _logY);
    }

    public bool LogY
    {
        get => _logY;
        set => SetScales(_logX, value);
    }

    public bool ShowMarkers
    {
        get => _showMarkers;
        set
        {
            if (_showMarkers != value)
            {
                _showMarkers = value;
                NotifyAll();
            }
        }
    }

    public bool ShowMinima
    {
        get => _showMinima;
        set
        {
            if (_showMinima != value)
            {
                _showMinima = value;
                NotifyAll();
            }
        }
    }

    public string AvailabilityText => Labels.AvailabilityText(_build.Availability);

    public string? AvailabilityDetail => _build.Detail;

    public bool HasAvailabilityText => !_build.IsReady;

    public bool IsSyntheticBannerVisible => _build.Dataset?.IsSynthetic == true;

    public string SyntheticBanner => Labels.Text(CurveKeys.BannerSynthetic);

    public bool IsAutonomousBannerVisible => _build.IsReady && _build.Dataset?.Provenance.SourceKind == ResultSourceKind.Autonomous;

    public string AutonomousBanner => Labels.Text(CurveKeys.BannerAutonomous);

    public bool IsInternalRunBannerVisible => _internalAnalysis is not null &&
        (_internalAnalysis.IsRunning ||
         _internalAnalysis.RunState is K2RunLifecycleState.Failed or K2RunLifecycleState.Cancelled or K2RunLifecycleState.Stale);

    public bool IsInternalRunRunning => _internalAnalysis?.IsRunning == true;

    public double InternalRunProgressPercent => _internalAnalysis?.ProgressPercent ?? 0.0;

    public string InternalRunBannerText => _internalAnalysis is null
        ? string.Empty
        : $"{_internalAnalysis.RunStateBadgeText} · {_internalAnalysis.ProgressSummaryText}";

    public IReadOnlyList<CurveEigenpairOption> SelectedLengthModes => _selectedLengthModes;

    public bool HasSelectedLengthModes => _selectedLengthModes.Count > 0;

    public IReadOnlyList<CurveEigenpairOption> GoverningLengthPoints => _governingLengthPoints;

    public bool HasGoverningLengthPoints => _governingLengthPoints.Count > 0;

    public bool HasSelectedEigenpairDetails => _selected is not null && !string.IsNullOrWhiteSpace(SelectedEigenpairDetailsText);

    public string SelectedEigenpairDetailsText
    {
        get
        {
            if (_selected is not { } s || !_build.IsReady || _accessor.ActiveResult?.AnalysisResult is not { } ar ||
                s.OriginalLengthIndex < 0 || s.OriginalLengthIndex >= ar.Points.Count)
            {
                return string.Empty;
            }

            LengthAnalysisPointResult pt = ar.Points[s.OriginalLengthIndex];
            BucklingMode? mode = pt.Modes.FirstOrDefault(m => m.ModeIndex == s.OriginalModeNumber);
            if (mode is null)
            {
                return string.Empty;
            }

            double? uniformSigmaRef = TryGetUniformReferenceStressMpa(ar);
            string stressSegment = uniformSigmaRef is { } sr
                ? string.Create(CultureInfo.InvariantCulture, $" · σcr = {(mode.LoadFactorLambda * sr):G6} MPa")
                : string.Empty;
            string lengthSym = pt.LengthKind == LengthParameterKind.HalfWavelength ? "a" : "L";
            string cluster = mode.ClusterId > 0 ? mode.ClusterId.ToString(CultureInfo.InvariantCulture) : "—";

            return Labels.Format(
                CurveKeys.K2EigenpairDetailFormat,
                lengthSym,
                pt.LengthMm.ToString("G6", CultureInfo.InvariantCulture),
                mode.ModeIndex,
                mode.LoadFactorLambda.ToString("G6", CultureInfo.InvariantCulture),
                mode.CriticalAxialForceN.ToString("G6", CultureInfo.InvariantCulture),
                stressSegment,
                mode.NormalizedResidual.ToString("E2", CultureInfo.InvariantCulture),
                cluster);
        }
    }

    public void CancelInternalRun() => _internalAnalysis?.CancelInternalAnalysis();

    public bool TrySelectByOriginalIndices(int originalLengthIndex, int originalModeNumber)
    {
        if (_build.Dataset?.FindSample(originalLengthIndex, originalModeNumber) is not { } sample)
        {
            return false;
        }

        return TrySelect(sample);
    }

    public bool IsUnclassifiedBannerVisible => _build.IsReady;

    public string UnclassifiedBanner => Labels.Text(CurveKeys.BannerUnclassified);

    public string? ResultNotice => _build.Dataset?.ClassificationNotice;

    public bool HasResultNotice => !string.IsNullOrWhiteSpace(ResultNotice);

    public string ResultNoticeHeading => Labels.Text(CurveKeys.BannerResultNotesHeading);

    public bool IsSolverLockedBannerVisible => _analysis is not null && !_analysis.GetCapabilityReport().IsRunnable;

    public string SolverLockedBanner
    {
        get
        {
            if (_analysis is null)
            {
                return string.Empty;
            }

            AnalysisCapabilityReport report = _analysis.GetCapabilityReport();
            return report.IsRunnable
                ? string.Empty
                : Labels.Text(CurveKeys.BannerSolverLocked) + " " + Labels.Format(CurveKeys.BannerSolverLockedCode, report.LockCode);
        }
    }

    public string FixedUnits => Labels.Text(CurveKeys.UnitsFixed);

    public IReadOnlyList<ProvenanceRow> ProvenanceRows
    {
        get
        {
            CurveDataset? dataset = _build.Dataset;
            if (dataset is null)
            {
                return [];
            }

            var rows = new List<ProvenanceRow>(11)
            {
                new(Labels.ProvenanceSource, Labels.SourceKindName(dataset.Provenance.SourceKind))
            };
            if (dataset.Provenance.UnderlyingFrozenSourceKind is { } underlying)
            {
                rows.Add(new(Labels.Text(CurveKeys.ProvenanceUnderlyingFrozen), Labels.SourceKindName(underlying)));
            }

            if (!string.IsNullOrWhiteSpace(dataset.Provenance.ImportChannel))
            {
                rows.Add(new(Labels.Text(CurveKeys.ProvenanceImportChannel), dataset.Provenance.ImportChannel));
            }

            if (dataset.Provenance.IsReadOnlyReference || dataset.Provenance.IsVerifiedTrustedManifest)
            {
                rows.Add(new(
                    Labels.Text(CurveKeys.ProvenanceManifestVerified),
                    Labels.Text(dataset.Provenance.IsVerifiedTrustedManifest ? CurveKeys.ProvenanceVerifiedYes : CurveKeys.ProvenanceVerifiedNo)));
            }

            rows.Add(new(Labels.ProvenanceDataset, dataset.Identity.DatasetId));
            rows.Add(new(Labels.ProvenanceModel, dataset.Identity.ModelId));
            rows.Add(new(Labels.ProvenanceDigest, dataset.Identity.ResultDigestSha256));
            rows.Add(new(Labels.ProvenanceUnits, dataset.Provenance.UnitsSummary));
            rows.Add(new(Labels.ProvenanceLengthKind, Labels.LengthKindName(dataset.LengthKind)));
            rows.Add(new(
                Labels.Text(CurveKeys.ProvenanceHeading),
                Labels.Text(dataset.Provenance.IsReadOnlyReference ? CurveKeys.ProvenanceReadOnly : CurveKeys.ProvenanceEditable)));
            rows.Add(new(Labels.ProvenanceVersion, dataset.BoundProjectVersion.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            return rows;
        }
    }

    public bool CanSelect => _build.IsReady;

    public bool CanExport => _build.IsReady;

    public string SelectionText
    {
        get
        {
            if (_selected is { } s)
            {
                return Labels.Format(CurveKeys.SelectionSelected, s.OriginalLengthIndex + 1, s.OriginalLengthIndex, s.OriginalModeNumber);
            }

            return _lastRejection is { } reason
                ? Labels.Format(CurveKeys.SelectionRejected, reason)
                : Labels.Text(CurveKeys.SelectionNone);
        }
    }

    public string ExportStatusText => _exportStatus is { } e ? Labels.Format(e.Key, e.Args) : string.Empty;

    public void ReportExport(bool success, string detail)
    {
        _exportStatus = success
            ? (CurveKeys.ExportDone, [detail])
            : (CurveKeys.ExportFailed, [detail]);
        NotifyAll();
    }

    public void ReportExportUnavailable()
    {
        _exportStatus = (CurveKeys.ExportUnavailable, []);
        NotifyAll();
    }

    public string? BuildCsv() => _build.Dataset is { } d && _build.IsReady ? CurveExporter.ToCsv(d) : null;

    public string? BuildJson() => _build.Dataset is { } d && _build.IsReady ? CurveExporter.ToJson(d) : null;

    public void ResetView()
    {
        FitToData();
        NotifyAll();
    }

    public void NotifyViewChanged() => RaiseChanged();

    public void ToggleSeries(int originalModeNumber)
    {
        if (!_hiddenModes.Remove(originalModeNumber))
        {
            _hiddenModes.Add(originalModeNumber);
        }

        NotifyAll();
    }

    /// <summary>
    /// Selects a drawn sample through the workspace port. The key carries the sample's original indices and the
    /// project version the dataset was bound to; a workspace rejection is surfaced and never retried with a
    /// refreshed version or a nearest-value lookup.
    /// </summary>
    public bool TrySelect(CurveSample sample)
    {
        ArgumentNullException.ThrowIfNull(sample);
        CurveDataset? dataset = _build.Dataset;
        if (dataset is null || !_build.IsReady)
        {
            _lastRejection = Labels.AvailabilityText(_build.Availability);
            NotifyAll();
            return false;
        }

        if (!sample.IsValid)
        {
            _lastRejection = Labels.Format(CurveKeys.SelectionNotSelectable, Labels.StatusName(sample.Status));
            NotifyAll();
            return false;
        }

        var key = new ModeSelectionKey(
            dataset.Provenance.SourceKind,
            dataset.Provenance.DatasetId,
            dataset.Provenance.ModelId,
            dataset.Provenance.ResultDigestSha256,
            dataset.LengthKind,
            sample.OriginalLengthIndex,
            sample.OriginalModeNumber,
            sample.ClusterOrBasisId,
            dataset.BoundProjectVersion);

        var outcome = _accessor.TrySelectMode(key);
        if (!outcome.IsSuccess)
        {
            _lastRejection = outcome.Diagnostics.Count > 0
                ? string.Join("; ", outcome.Diagnostics.Select(d => d.Code + ": " + d.Reason))
                : "rejected";
            SyncSelectionFromAccessor();
            NotifyAll();
            return false;
        }

        _lastRejection = null;
        SyncSelectionFromAccessor();
        NotifyAll();
        return true;
    }

    public void ClearSelection()
    {
        _accessor.ClearSelection("curves.user_clear");
        _lastRejection = null;
        SyncSelectionFromAccessor();
        NotifyAll();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _accessor.WorkspaceChanged -= OnWorkspaceChanged;
        _accessor.SelectionChanged -= OnSelectionChanged;
        Labels.PropertyChanged -= OnLabelsChanged;
        if (_internalAnalysis is not null)
        {
            _internalAnalysis.StateChanged -= OnInternalAnalysisStateChanged;
        }
    }

    private void OnInternalAnalysisStateChanged(object? sender, EventArgs e) => NotifyAll();

    private void OnWorkspaceChanged(object? sender, WorkspaceChangedEventArgs e)
    {
        Rebuild();
        NotifyAll();
    }

    private void OnSelectionChanged(object? sender, ModeSelectionChangedEventArgs e)
    {
        SyncSelectionFromAccessor();
        NotifyAll();
    }

    private void OnLabelsChanged(object? sender, PropertyChangedEventArgs e) => NotifyAll();

    private void Rebuild()
    {
        CurveBuildResult build = CurveDatasetBuilder.Build(
            _accessor.ActiveResult,
            _accessor.CurrentSnapshot.ResultStaleness,
            _accessor.IsSyntheticDevelopmentModeEnabled);
        _build = build;

        CurveDatasetIdentity? identity = build.IsReady ? build.Dataset!.Identity : null;
        if (identity is null)
        {
            _identity = null;
            _minima = [];
            _selectedLengthModes = [];
            _governingLengthPoints = [];
            _hiddenModes.Clear();
            _selected = null;
            return;
        }

        if (!identity.Equals(_identity))
        {
            // New result: only now do zoom/pan, hidden series and local selection restart.
            _identity = identity;
            _hiddenModes.Clear();
            FitToData();
        }

        _minima = CurveLocalMinimumFinder.Find(build.Dataset!);
        SyncSelectionFromAccessor();
    }

    private void SyncSelectionFromAccessor()
    {
        _selected = null;
        CurveDataset? dataset = _build.Dataset;
        ModeSelectionKey? key = _accessor.ActiveSelection;
        if (dataset is null || !_build.IsReady)
        {
            _selectedLengthModes = [];
            _governingLengthPoints = [];
            return;
        }

        if (key is not null)
        {
            bool sameResult = key.SourceKind == dataset.Provenance.SourceKind
                && key.DatasetId == dataset.Provenance.DatasetId
                && key.ModelId == dataset.Provenance.ModelId
                && key.ResultDigestSha256 == dataset.Provenance.ResultDigestSha256
                && key.LengthKind == dataset.LengthKind
                && key.ProjectVersion == dataset.BoundProjectVersion;
            if (sameResult)
            {
                // Original indices only; the lambda value plays no role.
                _selected = dataset.FindSample(key.OriginalLengthIndex, key.OriginalModeNumber);
            }
        }

        RebuildEigenpairOptions();
    }

    private void RebuildEigenpairOptions()
    {
        if (!_build.IsReady || _accessor.ActiveResult is not { AnalysisResult: { } ar })
        {
            _selectedLengthModes = [];
            _governingLengthPoints = [];
            return;
        }

        double? uniformSigmaRef = TryGetUniformReferenceStressMpa(ar);
        var governingList = new List<CurveEigenpairOption>(ar.Points.Count);

        for (int i = 0; i < ar.Points.Count; i++)
        {
            LengthAnalysisPointResult pt = ar.Points[i];
            BucklingMode? governing = pt.Modes
                .Where(m => double.IsFinite(m.LoadFactorLambda) && m.LoadFactorLambda > 0 && !m.RawEigenvector.IsEmpty)
                .OrderBy(m => m.ModeIndex == 1 ? 0 : 1)
                .ThenBy(m => m.LoadFactorLambda)
                .FirstOrDefault();

            if (governing is null)
            {
                continue;
            }

            bool isSelected = _selected is not null &&
                              _selected.OriginalLengthIndex == i &&
                              _selected.OriginalModeNumber == governing.ModeIndex;
            governingList.Add(BuildEigenpairOption(i, pt, governing, uniformSigmaRef, isSelected));
        }

        _governingLengthPoints = governingList;

        if (_selected is { } sel && sel.OriginalLengthIndex >= 0 && sel.OriginalLengthIndex < ar.Points.Count)
        {
            LengthAnalysisPointResult selPt = ar.Points[sel.OriginalLengthIndex];
            var modesList = new List<CurveEigenpairOption>(selPt.Modes.Count);
            foreach (BucklingMode mode in selPt.Modes.OrderBy(m => m.ModeIndex))
            {
                if (!double.IsFinite(mode.LoadFactorLambda) || mode.LoadFactorLambda <= 0 || mode.RawEigenvector.IsEmpty)
                {
                    continue;
                }

                modesList.Add(BuildEigenpairOption(
                    sel.OriginalLengthIndex,
                    selPt,
                    mode,
                    uniformSigmaRef,
                    mode.ModeIndex == sel.OriginalModeNumber));
            }

            _selectedLengthModes = modesList;
        }
        else
        {
            _selectedLengthModes = [];
        }
    }

    private static CurveEigenpairOption BuildEigenpairOption(
        int originalLengthIndex,
        LengthAnalysisPointResult pt,
        BucklingMode mode,
        double? uniformSigmaRef,
        bool isSelected)
    {
        return new CurveEigenpairOption(
            OriginalLengthIndex: originalLengthIndex,
            DisplayLengthOrdinal: originalLengthIndex + 1,
            OriginalModeNumber: mode.ModeIndex,
            LengthMm: pt.LengthMm,
            LengthKind: pt.LengthKind,
            LoadFactorLambda: mode.LoadFactorLambda,
            CriticalAxialForceN: mode.CriticalAxialForceN,
            CriticalStressMpa: uniformSigmaRef is { } sr ? mode.LoadFactorLambda * sr : null,
            NormalizedResidual: mode.NormalizedResidual,
            ClusterOrBasisId: mode.ClusterId > 0 ? mode.ClusterId.ToString(CultureInfo.InvariantCulture) : null,
            IsSelected: isSelected);
    }

    private static double? TryGetUniformReferenceStressMpa(AnalysisResult ar)
    {
        if (ar.ReferenceStress is not { NodalStresses.Count: > 0 } rs)
        {
            return null;
        }

        double first = rs.NodalStresses[0].LongitudinalStressMpa;
        if (!double.IsFinite(first))
        {
            return null;
        }

        for (int i = 1; i < rs.NodalStresses.Count; i++)
        {
            double s = rs.NodalStresses[i].LongitudinalStressMpa;
            if (!double.IsFinite(s) || Math.Abs(s - first) > 1e-6 * Math.Max(1.0, Math.Abs(first)))
            {
                return null;
            }
        }

        return first;
    }

    private void SetScales(bool logX, bool logY)
    {
        if (logX == _logX && logY == _logY)
        {
            return;
        }

        _logX = logX;
        _logY = logY;
        if (_build.Dataset?.ValidBounds() is { } bounds)
        {
            _view.Rescale(logX ? AxisScale.Log : AxisScale.Linear, logY ? AxisScale.Log : AxisScale.Linear, bounds);
        }

        NotifyAll();
    }

    private void FitToData()
    {
        if (_build.Dataset?.ValidBounds() is { } b)
        {
            _view.Fit(_logX ? AxisScale.Log : AxisScale.Linear, _logY ? AxisScale.Log : AxisScale.Linear, b.XMin, b.XMax, b.YMin, b.YMax);
        }
    }

    private void NotifyAll()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
        RaiseChanged();
    }

    private void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);
}
