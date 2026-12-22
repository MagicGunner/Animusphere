using System.ComponentModel;
using System.Globalization;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Curves.Model;
using Animusphere.Desktop.Curves.Plot;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Workspace;

namespace Animusphere.Desktop.Curves;

public readonly record struct ProvenanceRow(string Label, string Value);

public sealed record CurvePointStatusRow(
    int OriginalLengthIndex,
    int DisplayLengthOrdinal,
    double LengthMm,
    LengthParameterKind LengthKind,
    FsmBucklingPointStatus? BucklingStatus,
    string StatusLabel,
    string? DiagnosticSummary,
    bool IsSelectable)
{
    public string PrimaryLine => LengthKind == LengthParameterKind.HalfWavelength
        ? string.Create(CultureInfo.InvariantCulture, $"#{DisplayLengthOrdinal} (idx {OriginalLengthIndex}) · a = {LengthMm:G6} mm · {StatusLabel}")
        : string.Create(CultureInfo.InvariantCulture, $"#{DisplayLengthOrdinal} (idx {OriginalLengthIndex}) · L = {LengthMm:G6} mm · {StatusLabel}");

    public string SecondaryLine => string.IsNullOrWhiteSpace(DiagnosticSummary)
        ? StatusLabel
        : DiagnosticSummary;
}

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
    bool IsSelected,
    string? CriticalLoadsDisplay = null)
{
    public string PrimaryLine => LengthKind == LengthParameterKind.HalfWavelength
        ? string.Create(CultureInfo.InvariantCulture, $"#{DisplayLengthOrdinal} a={LengthMm:G6} mm · M{OriginalModeNumber} · λ={LoadFactorLambda:G6}")
        : string.Create(CultureInfo.InvariantCulture, $"#{DisplayLengthOrdinal} L={LengthMm:G6} mm · M{OriginalModeNumber} · λ={LoadFactorLambda:G6}");

    public string CleanSecondaryLine
    {
        get
        {
            if (!string.IsNullOrWhiteSpace(CriticalLoadsDisplay))
            {
                return CriticalLoadsDisplay;
            }

            string stress = CriticalStressMpa is { } s
                ? string.Create(CultureInfo.InvariantCulture, $" · σcr={s:G6} MPa")
                : string.Empty;
            double absN = Math.Abs(CriticalAxialForceN);
            string axial = absN >= 1000.0
                ? string.Create(CultureInfo.InvariantCulture, $"Ncr={CriticalAxialForceN / 1000.0:G6} kN")
                : string.Create(CultureInfo.InvariantCulture, $"Ncr={CriticalAxialForceN:G6} N");
            return $"{axial}{stress}";
        }
    }

    public string SecondaryLine
    {
        get
        {
            string cluster = string.IsNullOrWhiteSpace(ClusterOrBasisId) ? "cluster —" : $"cluster {ClusterOrBasisId}";
            if (!string.IsNullOrWhiteSpace(CriticalLoadsDisplay))
            {
                return string.Create(CultureInfo.InvariantCulture, $"{CriticalLoadsDisplay} · res={NormalizedResidual:E2} · {cluster}");
            }

            string stress = CriticalStressMpa is { } s
                ? string.Create(CultureInfo.InvariantCulture, $" · σcr={s:G6} MPa")
                : string.Empty;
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
    private readonly CurveCfsmEvidenceViewModel _cfsmEvidence;
    private readonly HashSet<int> _hiddenModes = [];
    private readonly PlotView _view = new();
    private CurveBuildResult _build = new(CurveAvailability.NoResult, null, null);
    private CurveDatasetIdentity? _identity;
    private IReadOnlyList<CurveLocalMinimum> _minima = [];
    private CurveLongWavelengthProjection _longWavelength = CurveLongWavelengthProjection.Empty;
    private IReadOnlyList<CurveEigenpairOption> _selectedLengthModes = [];
    private IReadOnlyList<CurveEigenpairOption> _governingLengthPoints = [];
    private IReadOnlyList<CurvePointStatusRow> _pointStatusItems = [];
    private CurveVerticalAxisKind _activeVerticalAxis = CurveVerticalAxisKind.LoadFactor;
    private bool _signatureOnly;
    private (double Lower, double Upper)? _localWindow;
    private double? _refiningLength;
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
        K2InternalAnalysisViewModel? internalAnalysis = null,
        ICfsmModeEvidenceWorkspace? cfsmEvidenceWorkspace = null)
    {
        ArgumentNullException.ThrowIfNull(accessor);
        ArgumentNullException.ThrowIfNull(labels);
        _accessor = accessor;
        Labels = labels;
        _analysis = analysis;
        _internalAnalysis = internalAnalysis;
        _cfsmEvidence = new CurveCfsmEvidenceViewModel(
            accessor,
            labels,
            cfsmEvidenceWorkspace,
            TrySelectByOriginalIndices);
        _cfsmEvidence.PropertyChanged += OnCfsmEvidencePropertyChanged;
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

    public CurveCfsmEvidenceViewModel CfsmEvidence => _cfsmEvidence;

    public PlotView View => _view;

    public ISet<int> HiddenModes => _hiddenModes;

    public CurveDataset? Dataset => _build.Dataset;

    public CurveAvailability Availability => _build.Availability;

    public bool IsReady => _build.IsReady;

    public IReadOnlyList<CurveLocalMinimum> LocalMinima => _minima;

    public CurveLongWavelengthProjection LongWavelength => _longWavelength;

    public bool HasLongWavelengthTrace => _longWavelength.HasLongWavelengthTrace;

    public IReadOnlyList<CurveLongWavelengthMinimumItem> LongWavelengthBoundaryMinima => _longWavelength.BoundaryMinima;

    public bool HasLongWavelengthBoundaryMinima => _longWavelength.HasBoundaryMinima;

    public IReadOnlyList<CurveLongWavelengthMinimumItem> LongWavelengthInteriorMinima => _longWavelength.InteriorMinima;

    public bool HasLongWavelengthInteriorMinima => _longWavelength.HasInteriorMinima;

    public string LongWavelengthNoInteriorValleyNotice => _longWavelength.NoInteriorValleyNotice;

    public bool HasLongWavelengthNoInteriorValleyNotice => _longWavelength.HasLongWavelengthTrace && !_longWavelength.HasInteriorMinima;

    public IReadOnlyList<CurveLongWavelengthEndpointStatusItem> LongWavelengthEndpointNotices => _longWavelength.EndpointNotices;

    public bool HasLongWavelengthEndpointNotices => _longWavelength.HasEndpointNotices;

    public IReadOnlyList<CurveLongWavelengthBranchItem> LongWavelengthBranches => _longWavelength.Branches;

    public bool HasLongWavelengthBranches => _longWavelength.HasBranches;

    public bool HasSelectedLongWavelengthStatus => _longWavelength.HasLongWavelengthTrace && _selected is not null;

    public string SelectedLongWavelengthStatusText
    {
        get
        {
            if (!_longWavelength.HasLongWavelengthTrace || _selected is not { } sel)
            {
                return string.Empty;
            }

            if (_longWavelength.FindMinimum(sel.OriginalLengthIndex, sel.OriginalModeNumber) is { } minItem)
            {
                string summary = minItem.IsBoundaryMinimum
                    ? $"{minItem.StatusLabel} ({minItem.DetailLine})"
                    : $"{minItem.DetailLine}";
                return Labels.Format(CurveKeys.LongWaveSelectedMinimumFormat, summary);
            }

            return Labels.Text(CurveKeys.LongWaveSelectedPointOrdinary);
        }
    }

    public string SelectedLongWavelengthBranchText
    {
        get
        {
            if (!_longWavelength.HasLongWavelengthTrace || _selected is not { } sel)
            {
                return string.Empty;
            }

            IReadOnlyList<(CurveLongWavelengthBranchItem Branch, CurveLongWavelengthObservationItem Observation)> matches =
                _longWavelength.FindBranchesForSample(sel.OriginalLengthIndex, sel.OriginalModeNumber);
            if (matches.Count == 0)
            {
                return Labels.Text(CurveKeys.LongWaveSelectedBranchUnassigned);
            }

            return string.Join(
                "\n",
                matches.Select(m => Labels.Format(
                    CurveKeys.LongWaveSelectedBranchFormat,
                    m.Branch.TrackId,
                    m.Branch.BehaviorLabel,
                    $"{m.Observation.ContinuityLabel} ({m.Observation.MetricLine})",
                    string.IsNullOrWhiteSpace(m.Branch.EvidenceReference) ? "—" : m.Branch.EvidenceReference)));
        }
    }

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

    public CurveVerticalAxisKind ActiveVerticalAxis => _activeVerticalAxis;

    public bool CanShowSignature => _build.Dataset?.SignatureSeries.Count > 0;
    public bool CanChangeVerticalScale => !CanShowSignature;
    public bool IsLocalView => _localWindow.HasValue;
    public bool CanZoomValley => CanShowSignature && SelectedValley() is not null;
    public bool CanRefineValley => CanZoomValley && _internalAnalysis?.CanRefine == true &&
        _build.Dataset!.SignatureSeries[0].Samples.Count < SignatureScanPlanner.MaximumPoints;

    public string ShortWaveWarning => Labels.Text(CurveKeys.ShortWaveWarning);

    public bool HasShortWaveWarning => _build.IsReady && _accessor.ActiveResult?.AnalysisResult is { } result &&
        SignatureScanPlanner.LowestAtLowerBoundary(result);

    public string SignaturePassSummary
    {
        get
        {
            if (_build.Dataset?.Scan is not { } scan)
                return string.Empty;
            return Labels.Format(CurveKeys.SignaturePassSummary, scan.Passes[0].HalfWavelengthsMm.Count,
                scan.Passes.Skip(1).Sum(p => p.HalfWavelengthsMm.Count), scan.Passes.Count - 1);
        }
    }

    public IReadOnlyList<string> SignatureRegionSummaries =>
        _build.Dataset?.Scan?.Regions.Where(r => r.IsMinimum).Select(r =>
            Labels.Format(CurveKeys.SignatureRegionSummary, r.SampleMm.ToString("G6", CultureInfo.InvariantCulture),
                r.LowerMm.ToString("G6", CultureInfo.InvariantCulture), r.UpperMm.ToString("G6", CultureInfo.InvariantCulture),
                Labels.Text(r.State switch
                {
                    SignatureRegionState.Converged => CurveKeys.SignatureConverged,
                    SignatureRegionState.Incomplete => CurveKeys.SignatureIncomplete,
                    _ => CurveKeys.SignatureBudgetLimited
                }))).ToArray() ?? [];

    public void ZoomValley()
    {
        if (SelectedValley() is not { } valley)
            return;
        _localWindow = (valley.Lower, valley.Upper);
        FitToData();
        NotifyAll();
    }

    public async Task RefineValleyAsync()
    {
        if (!CanRefineValley || SelectedValley() is not { } valley || _internalAnalysis is null)
            return;
        _refiningLength = valley.Length;
        try
        {
            if (await _internalAnalysis.RefineInternalAnalysisAsync(valley.Length) != ExecutionStatus.Completed)
                return;
            var region = _build.Dataset?.Scan?.Regions.Where(r => r.IsMinimum)
                .MinBy(r => Math.Abs(Math.Log(r.SampleMm / valley.Length)));
            var sample = region is null ? null : _build.Dataset?.SignatureSeries
                .SelectMany(x => x.Samples).FirstOrDefault(p => p.LengthMm == region.SampleMm);
            if (sample is { IsValid: true })
                TrySelect(sample);
        }
        finally { _refiningLength = null; }
    }

    private (double Lower, double Upper, double Length)? SelectedValley()
    {
        if (!CanShowSignature || _selected is not { } selected || _build.Dataset is not { } dataset)
            return null;

        if (_longWavelength.HasLongWavelengthTrace)
        {
            CurveLongWavelengthMinimumItem? matchedMin = _longWavelength.FindMinimum(selected.OriginalLengthIndex, selected.OriginalModeNumber);
            if (matchedMin is { IsBoundaryMinimum: true })
            {
                return null;
            }

            CurveLongWavelengthMinimumItem? lwInterior = _longWavelength.InteriorMinima.FirstOrDefault(m =>
                m.IsValidContractRecord &&
                m.BracketLowerLengthIndex is { } lo &&
                m.BracketUpperLengthIndex is { } hi &&
                selected.OriginalLengthIndex >= lo &&
                selected.OriginalLengthIndex <= hi &&
                m.BracketLowerMm is { } loMm &&
                m.BracketUpperMm is { } hiMm);
            if (lwInterior is not null)
            {
                return (lwInterior.BracketLowerMm!.Value, lwInterior.BracketUpperMm!.Value, lwInterior.LengthMm);
            }
        }

        var region = dataset.Scan?.Regions.FirstOrDefault(r => r.IsMinimum &&
            selected.LengthMm >= r.LowerMm && selected.LengthMm <= r.UpperMm);
        if (region is not null)
            return (region.LowerMm, region.UpperMm, region.SampleMm);

        var points = dataset.SignatureSeries[0].Samples;
        int i = points.ToList().FindIndex(p => p.OriginalLengthIndex == selected.OriginalLengthIndex);
        if (i <= 0 || i >= points.Count - 1 || points[i].LoadFactor is not double root ||
            points[i - 1].LoadFactor is not double left || points[i + 1].LoadFactor is not double right || root >= left || root >= right)
            return null;
        return (points[i - 1].LengthMm, points[i + 1].LengthMm, points[i].LengthMm);
    }

    public string SignatureSweepSummary
    {
        get
        {
            if (!CanShowSignature || _build.Dataset!.SignatureSeries[0].Samples is not { Count: > 0 } lengths)
                return string.Empty;
            string rangeScale = Labels.Text(LogX ? CurveKeys.AxisLog : CurveKeys.AxisLinear);
            return Labels.Format(CurveKeys.SignatureSweepSummary,
                lengths.Min(s => s.LengthMm).ToString("G6", CultureInfo.InvariantCulture),
                lengths.Max(s => s.LengthMm).ToString("G6", CultureInfo.InvariantCulture), lengths.Count, rangeScale);
        }
    }

    public bool SignatureOnly
    {
        get => _signatureOnly;
        set
        {
            if (_signatureOnly == value)
                return;
            _signatureOnly = value;
            RefreshCurveAxes();
            NotifyAll();
        }
    }

    private bool SupportsAxis(CurveVerticalAxisKind axis) =>
        _build.Dataset?.ValidBounds(axis, SignatureOnly) is not null;

    public bool CanPlotCriticalStress => SupportsAxis(CurveVerticalAxisKind.CriticalCompressiveStressMpa);

    public bool PlotCriticalStressAxis
    {
        get => ActiveVerticalAxis == CurveVerticalAxisKind.CriticalCompressiveStressMpa;
        set { if (value) SetVerticalAxis(CurveVerticalAxisKind.CriticalCompressiveStressMpa); }
    }

    public bool PlotLoadFactorAxis
    {
        get => ActiveVerticalAxis == CurveVerticalAxisKind.LoadFactor;
        set { if (value) SetVerticalAxis(CurveVerticalAxisKind.LoadFactor); }
    }

    public bool CanToggleVerticalAxis => SupportsAxis(CurveVerticalAxisKind.CriticalMomentMagnitudeKnm);

    public bool PlotCriticalMomentAxis
    {
        get => _activeVerticalAxis == CurveVerticalAxisKind.CriticalMomentMagnitudeKnm;
        set { if (value) SetVerticalAxis(CurveVerticalAxisKind.CriticalMomentMagnitudeKnm); }
    }

    private void SetVerticalAxis(CurveVerticalAxisKind axis)
    {
        if (_activeVerticalAxis == axis || !SupportsAxis(axis))
            return;
        _activeVerticalAxis = axis;
        RefreshCurveAxes();
        NotifyAll();
    }

    private void RefreshCurveAxes()
    {
        if (_build.Dataset is not { } dataset)
            return;
        if (!SupportsAxis(_activeVerticalAxis))
            _activeVerticalAxis = CurveVerticalAxisKind.LoadFactor;
        _minima = CurveLocalMinimumFinder.Find(dataset, _activeVerticalAxis, SignatureOnly);
        RebuildLongWavelengthProjection();
        FitToData();
    }

    public IReadOnlyList<CurvePointStatusRow> PointStatusItems => _pointStatusItems;

    public bool HasPointStatusItems => _pointStatusItems.Count > 0;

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

    public bool HasSelectedBucklingSummary => IsAutonomousBannerVisible &&
        _selected is { IsValid: true, PointBucklingStatus: FsmBucklingPointStatus.CertifiedModes };

    public string SelectedBucklingSummaryHeading => Labels.Text(CurveKeys.SelectedBucklingSummaryHeading);

    public string SelectedBucklingContextText
    {
        get
        {
            if (!HasSelectedBucklingSummary ||
                !TryGetSelectedMode(out _, out LengthAnalysisPointResult? point, out _))
            {
                return string.Empty;
            }

            string ends = point!.EndCondition switch
            {
                EndConditionKind.SimplySupported => "S–S",
                EndConditionKind.ClampedClamped => "C–C",
                EndConditionKind.SimplySupportedClamped => "S–C",
                _ => "—"
            };
            return Labels.Format(
                CurveKeys.SelectedBucklingContextFormat,
                Labels.LengthKindName(point.LengthKind),
                ends,
                string.Join(", ", point.LongitudinalTerms));
        }
    }

    public string SelectedBucklingConvergenceText
    {
        get
        {
            if (!HasSelectedBucklingSummary ||
                _accessor.ActiveResult?.AnalysisResult is not { } result)
            {
                return string.Empty;
            }

            string convergenceKey = result.ConvergenceStatus switch
            {
                ConvergenceStatus.Converged => CurveKeys.SignatureConverged,
                ConvergenceStatus.NotConverged => CurveKeys.StatusNotConverged,
                ConvergenceStatus.BudgetExhausted => CurveKeys.SignatureBudgetLimited,
                _ => CurveKeys.SelectedBucklingConvergenceNotEvaluated
            };
            return Labels.Format(CurveKeys.SelectedBucklingConvergenceFormat, Labels.Text(convergenceKey));
        }
    }

    public string SelectedBucklingFamiliesText
    {
        get
        {
            const string unidentified = CurveKeys.SelectedBucklingFamilyUnidentifiedFormat;
            string globalFormat = _build.Dataset?.LengthKind == LengthParameterKind.PhysicalMemberLength
                ? unidentified
                : CurveKeys.SelectedBucklingGlobalNeedsMemberLengthFormat;

            return string.Join("\n",
                Labels.Format(unidentified, Labels.Text(CurveKeys.CfsmGroupLocal)),
                Labels.Format(unidentified, Labels.Text(CurveKeys.CfsmGroupDistortional)),
                Labels.Format(globalFormat, Labels.Text(CurveKeys.CfsmGroupGlobal)));
        }
    }

    public string SelectedBucklingFamilyCriticalBasis => Labels.Text(CurveKeys.SelectedBucklingFamilyCriticalBasis);

    public bool HasSelectedEigenpairDetails => _selected is not null && !string.IsNullOrWhiteSpace(SelectedEigenpairDetailsText);

    public string SelectedHalfWavelengthValueText => _selected is { } s
        ? $"{CurveDataset.FormatNumber(Math.Round(s.LengthMm, 3))} mm" : "—";

    public string SelectedModeOrderValueText => _selected is { } s
        ? $"#{s.OriginalModeNumber}" : "—";

    public string SelectedLoadFactorValueText => _selected?.LoadFactor is { } lam
        ? lam.ToString("G6", CultureInfo.InvariantCulture) : "—";

    public bool HasSelectedCriticalAxialForce =>
        TryGetSelectedMode(out _, out _, out BucklingMode? mode) && Math.Abs(mode!.CriticalAxialForceN) > 1e-6;

    public string SelectedCriticalAxialForceValueText =>
        TryGetSelectedMode(out _, out _, out BucklingMode? mode) && Math.Abs(mode!.CriticalAxialForceN) > 1e-6
            ? (Math.Abs(mode.CriticalAxialForceN) >= 1000.0
                ? string.Create(CultureInfo.InvariantCulture, $"{mode.CriticalAxialForceN / 1000.0:+0.##;-0.##;0} kN")
                : string.Create(CultureInfo.InvariantCulture, $"{mode.CriticalAxialForceN:+0.##;-0.##;0} N"))
            : "—";

    public bool HasSelectedCriticalMomentX =>
        TryGetSelectedMode(out _, out _, out BucklingMode? mode) && Math.Abs(mode!.CriticalMomentXMxNmm) > 1e-3;

    public string SelectedCriticalMomentXValueText =>
        TryGetSelectedMode(out _, out _, out BucklingMode? mode) && Math.Abs(mode!.CriticalMomentXMxNmm) > 1e-3
            ? string.Create(CultureInfo.InvariantCulture, $"{mode.CriticalMomentXMxNmm / 1_000_000.0:+0.####;-0.####;0} kN·m")
            : "—";

    public bool HasSelectedCriticalMomentZ =>
        TryGetSelectedMode(out _, out _, out BucklingMode? mode) && Math.Abs(mode!.CriticalMomentZMzNmm) > 1e-3;

    public string SelectedCriticalMomentZValueText =>
        TryGetSelectedMode(out _, out _, out BucklingMode? mode) && Math.Abs(mode!.CriticalMomentZMzNmm) > 1e-3
            ? string.Create(CultureInfo.InvariantCulture, $"{mode.CriticalMomentZMzNmm / 1_000_000.0:+0.####;-0.####;0} kN·m")
            : "—";

    public bool HasSelectedCriticalStress => _selected?.CriticalCompressiveStressMpa is not null;

    public string SelectedCriticalStressValueText => _selected?.CriticalCompressiveStressMpa is { } sigma
        ? string.Create(CultureInfo.InvariantCulture, $"{sigma:G6} MPa")
        : "—";

    public string SelectedEigenpairDetailsText
    {
        get
        {
            if (!TryGetSelectedMode(out AnalysisResult? ar, out LengthAnalysisPointResult? pt, out BucklingMode? mode))
            {
                return string.Empty;
            }

            K2ResultLoadContext ctx = K2StressSummaryHelper.AnalyzeResultLoadContext(ar!);
            string lengthSym = pt!.LengthKind == LengthParameterKind.HalfWavelength ? "a" : "L";
            string cluster = mode!.ClusterId > 0 ? mode.ClusterId.ToString(CultureInfo.InvariantCulture) : "—";
            string loadsText = K2StressSummaryHelper.FormatSignedCriticalLoadsCompact(mode, ctx);

            if (!ctx.HasBendingMoment && !ctx.IsFixedAxialPath)
            {
                double? uniformSigmaRef = ctx.UniformVariableReferenceStressMpa;
                string stressSegment = uniformSigmaRef is { } sr
                    ? string.Create(CultureInfo.InvariantCulture, $" · σcr = {(mode.LoadFactorLambda * sr):G6} MPa")
                    : string.Empty;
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

            return string.Create(
                CultureInfo.InvariantCulture,
                $"{lengthSym} = {pt.LengthMm:G6} mm · M{mode.ModeIndex} · λ = {mode.LoadFactorLambda:G6} · {loadsText} · res = {mode.NormalizedResidual:E2} · cluster = {cluster}");
        }
    }

    public bool HasSelectedStressBreakdown => TryGetSelectedMode(out AnalysisResult? ar, out _, out _) && ar!.ReferenceStress is not null;

    public string SelectedLoadPathText
    {
        get
        {
            if (!TryGetSelectedMode(out AnalysisResult? ar, out _, out _))
            {
                return string.Empty;
            }

            K2ResultLoadContext ctx = K2StressSummaryHelper.AnalyzeResultLoadContext(ar!);
            string varSummary = FormatReferenceLoadSummary(ctx);
            return ctx.IsFixedAxialPath && ctx.FixedAxialForceN is { } n0
                ? Labels.Format(CurveKeys.K2LoadPathFixedFormat, K2StressSummaryHelper.FormatSignedForce(n0), varSummary)
                : Labels.Format(CurveKeys.K2LoadPathProportionalFormat, varSummary);
        }
    }

    public string SelectedFixedStressText
    {
        get
        {
            if (!TryGetSelectedMode(out AnalysisResult? ar, out _, out _))
            {
                return string.Empty;
            }

            K2StressFieldExtrema? fixedExt = K2StressSummaryHelper.SummarizeStressResult(ar!.FixedStress);
            return fixedExt is { } f
                ? Labels.Format(CurveKeys.K2StressFixedFormat, f.FormatRangeCompact())
                : Labels.Text(CurveKeys.K2StressFixedNone);
        }
    }

    public string SelectedVariableStressText
    {
        get
        {
            if (!TryGetSelectedMode(out AnalysisResult? ar, out _, out _))
            {
                return string.Empty;
            }

            K2StressFieldExtrema? varExt = K2StressSummaryHelper.SummarizeStressResult(ar!.ReferenceStress);
            return varExt is { } v
                ? Labels.Format(CurveKeys.K2StressVariableFormat, v.FormatRangeCompact())
                : string.Empty;
        }
    }

    public string NodalStressHeading => Labels.Text(CurveKeys.NodalStress);

    public string SelectedNodalStressText
    {
        get
        {
            if (!TryGetSelectedMode(out var result, out _, out var mode))
                return string.Empty;

            var stressField = K2StressSummaryHelper.CriticalStressField(result!.FixedStress, result.ReferenceStress,
                mode!.LoadFactorLambda);
            return string.Join(Environment.NewLine, stressField.Select(n =>
                string.Create(CultureInfo.InvariantCulture, $"#{n.NodeId,-5} {n.LongitudinalStressMpa,13:G8}")));
        }
    }

    public string SelectedTotalCriticalStressText
    {
        get
        {
            if (!TryGetSelectedMode(out AnalysisResult? ar, out _, out BucklingMode? mode))
            {
                return string.Empty;
            }

            K2StressFieldExtrema? totalExt = K2StressSummaryHelper.ComputeCriticalTotalStress(
                ar!.FixedStress,
                ar.ReferenceStress,
                mode!.LoadFactorLambda);
            return totalExt is { } t
                ? Labels.Format(CurveKeys.K2StressTotalCriticalFormat, t.FormatRangeCompact())
                : string.Empty;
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

    public bool CanExport => _build.IsReady ||
        (_build.Availability == CurveAvailability.NoPlottableSamples &&
         _build.Dataset?.Scan?.LongWavelength is not null);

    public bool CanExportWithSelectionEvidence => CanExport && !_cfsmEvidence.IsLoading;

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

    public string? BuildCsv() => _build.Dataset is { } d && CanExport ? CurveExporter.ToCsv(d, CurrentCfsmExport()) : null;

    public string? BuildJson() => _build.Dataset is { } d && CanExport ? CurveExporter.ToJson(d, CurrentCfsmExport()) : null;

    private CfsmModeEvidenceView? CurrentCfsmExport()
    {
        if (!_accessor.HasCurrentUsableResult || _cfsmEvidence.LoadedView is not { } evidence ||
            !Equals(evidence.Selection, _accessor.ActiveSelection))
            return null;

        // A judgment may have been entered on the 3D panel after the curve loaded this selection.
        return _accessor is ActiveProjectWorkspace workspace
            ? evidence with { ManualAnnotation = workspace.GetCurrentCfsmAnnotation(evidence.Selection) }
            : evidence;
    }

    public void ResetView()
    {
        _localWindow = null;
        if (CanShowSignature)
        {
            _logX = true;
            _logY = false;
        }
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
            _lastRejection = Labels.Format(CurveKeys.SelectionNotSelectable, Labels.SampleStatusName(sample));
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

        _cfsmEvidence.PropertyChanged -= OnCfsmEvidencePropertyChanged;
        _cfsmEvidence.Dispose();
    }

    private void OnCfsmEvidencePropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(CurveCfsmEvidenceViewModel.IsLoading))
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CanExportWithSelectionEvidence)));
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

    private void OnLabelsChanged(object? sender, PropertyChangedEventArgs e)
    {
        RebuildPointStatusItems();
        RebuildLongWavelengthProjection();
        NotifyAll();
    }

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
            _activeVerticalAxis = CurveVerticalAxisKind.LoadFactor;
            RebuildPointStatusItems();
            RebuildLongWavelengthProjection();
            _cfsmEvidence.SynchronizeFromWorkspace();
            return;
        }

        if (!identity.Equals(_identity))
        {
            // New result: only now do zoom/pan, vertical axis default, hidden series and local selection restart.
            _identity = identity;
            _signatureOnly = CanShowSignature;
            if (_signatureOnly)
            {
                _logX = true;
                _logY = false;
                _showMinima = true;
            }
            _localWindow = null;
            if (_refiningLength is double focus)
            {
                var region = build.Dataset?.Scan?.Regions.Where(r => r.IsMinimum)
                    .MinBy(r => Math.Abs(Math.Log(r.SampleMm / focus)));
                if (region is not null)
                    _localWindow = (region.LowerMm, region.UpperMm);
            }
            _activeVerticalAxis = build.Dataset!.DefaultVerticalAxis;
            if (!SupportsAxis(_activeVerticalAxis))
                _activeVerticalAxis = CurveVerticalAxisKind.LoadFactor;
            _hiddenModes.Clear();
            FitToData();
        }

        _minima = CurveLocalMinimumFinder.Find(build.Dataset!, _activeVerticalAxis, SignatureOnly);
        RebuildPointStatusItems();
        SyncSelectionFromAccessor();
        RebuildLongWavelengthProjection();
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
        RebuildLongWavelengthProjection();
        _cfsmEvidence.SynchronizeFromWorkspace();
    }

    private void RebuildLongWavelengthProjection()
    {
        if (_accessor.ActiveResult is not { AnalysisResult: { } ar } ||
            _build.Availability is CurveAvailability.NoResult or CurveAvailability.Stale or CurveAvailability.SyntheticBlocked)
        {
            _longWavelength = CurveLongWavelengthProjection.Empty;
            return;
        }

        _longWavelength = CurveLongWavelengthProjection.Build(
            ar,
            _build.Dataset,
            _activeVerticalAxis,
            _selected,
            Labels);
    }

    private void RebuildEigenpairOptions()
    {
        if (!_build.IsReady || _accessor.ActiveResult is not { AnalysisResult: { } ar })
        {
            _selectedLengthModes = [];
            _governingLengthPoints = [];
            return;
        }

        K2ResultLoadContext loadContext = K2StressSummaryHelper.AnalyzeResultLoadContext(ar);
        double? uniformSigmaRef = loadContext.UniformVariableReferenceStressMpa;
        var governingList = new List<CurveEigenpairOption>(ar.Points.Count);

        for (int i = 0; i < ar.Points.Count; i++)
        {
            LengthAnalysisPointResult pt = ar.Points[i];
            if (!K2StressSummaryHelper.IsPointCertified(pt))
            {
                continue;
            }

            BucklingMode? governing = pt.Modes
                .Where(m => K2StressSummaryHelper.IsModeSelectable(pt, m))
                .OrderBy(m => m.LoadFactorLambda)
                .ThenBy(m => m.ModeIndex)
                .FirstOrDefault();

            if (governing is null)
            {
                continue;
            }

            bool isSelected = _selected is not null &&
                              _selected.OriginalLengthIndex == i &&
                              _selected.OriginalModeNumber == governing.ModeIndex;
            governingList.Add(BuildEigenpairOption(i, pt, governing, loadContext, uniformSigmaRef, isSelected));
        }

        _governingLengthPoints = governingList;

        if (_selected is { } sel && sel.OriginalLengthIndex >= 0 && sel.OriginalLengthIndex < ar.Points.Count)
        {
            LengthAnalysisPointResult selPt = ar.Points[sel.OriginalLengthIndex];
            if (!K2StressSummaryHelper.IsPointCertified(selPt))
            {
                _selectedLengthModes = [];
                return;
            }

            var modesList = new List<CurveEigenpairOption>(selPt.Modes.Count);
            foreach (BucklingMode mode in selPt.Modes.OrderBy(m => m.ModeIndex))
            {
                if (!K2StressSummaryHelper.IsModeSelectable(selPt, mode))
                {
                    continue;
                }

                modesList.Add(BuildEigenpairOption(
                    sel.OriginalLengthIndex,
                    selPt,
                    mode,
                    loadContext,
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

    private void RebuildPointStatusItems()
    {
        if (_accessor.ActiveResult is not { AnalysisResult: { } ar } ||
            _build.Availability is CurveAvailability.NoResult or CurveAvailability.Stale or CurveAvailability.SyntheticBlocked)
        {
            _pointStatusItems = [];
            return;
        }

        bool includeAllPoints = _build.Availability == CurveAvailability.NoPlottableSamples;
        var rows = new List<CurvePointStatusRow>();

        for (int i = 0; i < ar.Points.Count; i++)
        {
            LengthAnalysisPointResult pt = ar.Points[i];
            bool certified = K2StressSummaryHelper.IsPointCertified(pt);
            bool hasSelectable = certified && pt.Modes.Any(m => K2StressSummaryHelper.IsModeSelectable(pt, m));
            bool hasNonCertifiedOrDiag = !hasSelectable || pt.Diagnostics.Count > 0;

            if (!includeAllPoints && !hasNonCertifiedOrDiag)
            {
                continue;
            }

            string statusLabel = pt.BucklingStatus is { } pbs
                ? Labels.PointBucklingStatusName(pbs)
                : (hasSelectable ? Labels.StatusName(CurveSampleStatus.Valid) : Labels.StatusName(CurveSampleStatus.Missing));
            string? diagSummary = pt.Diagnostics.Count > 0
                ? string.Join("; ", pt.Diagnostics.Select(d => $"{d.Code}: {d.Reason}"))
                : null;

            rows.Add(new CurvePointStatusRow(
                OriginalLengthIndex: i,
                DisplayLengthOrdinal: i + 1,
                LengthMm: pt.LengthMm,
                LengthKind: pt.LengthKind,
                BucklingStatus: pt.BucklingStatus,
                StatusLabel: statusLabel,
                DiagnosticSummary: diagSummary,
                IsSelectable: hasSelectable));
        }

        _pointStatusItems = rows;
    }

    private bool TryGetSelectedMode(
        out AnalysisResult? analysisResult,
        out LengthAnalysisPointResult? point,
        out BucklingMode? mode)
    {
        analysisResult = null;
        point = null;
        mode = null;

        if (_selected is not { } s || !_build.IsReady || _accessor.ActiveResult?.AnalysisResult is not { } ar ||
            s.OriginalLengthIndex < 0 || s.OriginalLengthIndex >= ar.Points.Count)
        {
            return false;
        }

        LengthAnalysisPointResult pt = ar.Points[s.OriginalLengthIndex];
        BucklingMode? m = pt.Modes.FirstOrDefault(x => x.ModeIndex == s.OriginalModeNumber);
        if (!K2StressSummaryHelper.IsModeSelectable(pt, m))
        {
            return false;
        }

        analysisResult = ar;
        point = pt;
        mode = m;
        return true;
    }

    private static string FormatReferenceLoadSummary(K2ResultLoadContext ctx)
    {
        var parts = new List<string>(3);
        if (Math.Abs(ctx.ReferenceAxialForceN) > 1e-12 || !ctx.HasBendingMoment)
        {
            parts.Add($"Nref = {K2StressSummaryHelper.FormatSignedForce(ctx.ReferenceAxialForceN)}");
        }

        if (Math.Abs(ctx.ReferenceMomentXMxNmm) > 1e-12)
        {
            parts.Add($"Mx,ref = {K2StressSummaryHelper.FormatSignedMomentShort(ctx.ReferenceMomentXMxNmm)}");
        }

        if (Math.Abs(ctx.ReferenceMomentZMzNmm) > 1e-12)
        {
            parts.Add($"Mz,ref = {K2StressSummaryHelper.FormatSignedMomentShort(ctx.ReferenceMomentZMzNmm)}");
        }

        return parts.Count > 0 ? string.Join(", ", parts) : "—";
    }

    private static CurveEigenpairOption BuildEigenpairOption(
        int originalLengthIndex,
        LengthAnalysisPointResult pt,
        BucklingMode mode,
        K2ResultLoadContext loadContext,
        double? uniformSigmaRef,
        bool isSelected)
    {
        string? loadsDisplay = loadContext.HasBendingMoment || loadContext.IsFixedAxialPath
            ? K2StressSummaryHelper.FormatSignedCriticalLoadsCompact(mode, loadContext)
            : null;
        return new CurveEigenpairOption(
            OriginalLengthIndex: originalLengthIndex,
            DisplayLengthOrdinal: originalLengthIndex + 1,
            OriginalModeNumber: mode.ModeIndex,
            LengthMm: pt.LengthMm,
            LengthKind: pt.LengthKind,
            LoadFactorLambda: mode.LoadFactorLambda,
            CriticalAxialForceN: mode.CriticalAxialForceN,
            CriticalStressMpa: uniformSigmaRef is { } sr && !loadContext.HasBendingMoment && !loadContext.IsFixedAxialPath
                ? mode.LoadFactorLambda * sr
                : null,
            NormalizedResidual: mode.NormalizedResidual,
            ClusterOrBasisId: mode.ClusterId > 0 ? mode.ClusterId.ToString(CultureInfo.InvariantCulture) : null,
            IsSelected: isSelected,
            CriticalLoadsDisplay: loadsDisplay);
    }

    private void SetScales(bool logX, bool logY)
    {
        if (logX == _logX && logY == _logY)
        {
            return;
        }

        _logX = logX;
        _logY = logY && CanChangeVerticalScale;
        if (_build.Dataset?.ValidBounds(_activeVerticalAxis, SignatureOnly) is { } bounds)
        {
            _view.Rescale(logX ? AxisScale.Log : AxisScale.Linear, _logY ? AxisScale.Log : AxisScale.Linear, bounds);
        }

        NotifyAll();
    }

    private void FitToData()
    {
        if (_build.Dataset?.ValidBounds(_activeVerticalAxis, SignatureOnly, _localWindow) is { } b)
        {
            _view.Fit(_logX ? AxisScale.Log : AxisScale.Linear, _logY ? AxisScale.Log : AxisScale.Linear,
                b.XMin, b.XMax, b.YMin, b.YMax, padX: !CanShowSignature);
        }
    }

    private void NotifyAll()
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));
        RaiseChanged();
    }

    private void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);
}
