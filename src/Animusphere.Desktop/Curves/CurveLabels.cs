using System.ComponentModel;
using System.Globalization;
using Animusphere.Cufsm.Contracts;
using Animusphere.Desktop.Curves.Model;
using Animusphere.Desktop.Localization;
using Animusphere.Desktop.Workspace;

namespace Animusphere.Desktop.Curves;

/// <summary>
/// Localized text of the curves module. Strings are looked up lazily, so a language switch only has to raise
/// <see cref="PropertyChanged"/>: it never touches zoom, pan, hidden series or the selection.
/// Without a localization service the English resources are used (tests, standalone previews).
/// </summary>
public sealed class CurveLabels : INotifyPropertyChanged, IDisposable
{
    private readonly ILocalizationService? _service;
    private readonly IReadOnlyDictionary<string, string> _englishFallback = CurveCatalog.Create().Entries(AppLanguage.En);
    private bool _disposed;

    public CurveLabels(ILocalizationService? service)
    {
        _service = service;
        if (_service is not null)
        {
            _service.LanguageChanged += OnLanguageChanged;
            _service.CatalogsChanged += OnCatalogsChanged;
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Text(string key)
    {
        if (_service is not null)
        {
            return _service.Get(key);
        }

        return _englishFallback.TryGetValue(key, out string? text) ? text : $"[!{key}]";
    }

    public string Format(string key, params object?[] args)
    {
        if (_service is not null)
        {
            return _service.Format(key, args);
        }

        return string.Format(CultureInfo.InvariantCulture, Text(key), args);
    }

    public string Title => Text(CurveKeys.ViewTitle);
    public string Hint => Text(CurveKeys.ViewHint);
    public string ResetView => Text(CurveKeys.ToolbarResetView);
    public string ClearSelection => Text(CurveKeys.ToolbarClearSelection);
    public string LogX => Text(CurveKeys.ToolbarLogX);
    public string LogY => Text(CurveKeys.ToolbarLogY);
    public string ShowMarkers => Text(CurveKeys.ToolbarShowMarkers);
    public string ShowMinima => Text(CurveKeys.ToolbarShowMinima);
    public string SignatureFull => Text(CurveKeys.SignatureFull);
    public string SignatureLocal => Text(CurveKeys.SignatureLocal);
    public string SignatureRefine => Text(CurveKeys.SignatureRefine);
    public string SignatureOnly => Text(CurveKeys.SignatureOnly);
    public string PlotStress => Text(CurveKeys.AxisCriticalStress);
    public string PlotLoadFactor => "λ";
    public string PlotMoment => Text(CurveKeys.ToolbarPlotMoment);
    public string ExportCsv => Text(CurveKeys.ToolbarExportCsv);
    public string ExportJson => Text(CurveKeys.ToolbarExportJson);
    public string ExportPng => Text(CurveKeys.ToolbarExportPng);
    public string ProvenanceHeading => Text(CurveKeys.ProvenanceHeading);
    public string ProvenanceSource => Text(CurveKeys.ProvenanceSource);
    public string ProvenanceDataset => Text(CurveKeys.ProvenanceDataset);
    public string ProvenanceModel => Text(CurveKeys.ProvenanceModel);
    public string ProvenanceDigest => Text(CurveKeys.ProvenanceDigest);
    public string ProvenanceUnits => Text(CurveKeys.ProvenanceUnits);
    public string ProvenanceLengthKind => Text(CurveKeys.ProvenanceLengthKind);
    public string ProvenanceVersion => Text(CurveKeys.ProvenanceVersion);
    public string SelectionHint => Text(CurveKeys.SelectionHint);
    public string K2OpenMode3D => Text(CurveKeys.K2OpenMode3D);
    public string K2CancelRun => Text(CurveKeys.K2CancelRun);
    public string K2SelectedModesHeading => Text(CurveKeys.K2SelectedModesHeading);
    public string K2LengthPointsHeading => Text(CurveKeys.K2LengthPointsHeading);
    public string K2PointDiagnosticsHeading => Text(CurveKeys.K2PointDiagnosticsHeading);
    public string LongWaveMinimaHeading => Text(CurveKeys.LongWaveMinimaHeading);
    public string LongWaveBoundaryMinimaHeading => Text(CurveKeys.LongWaveBoundaryMinimaHeading);
    public string LongWaveInteriorValleysHeading => Text(CurveKeys.LongWaveInteriorValleysHeading);
    public string LongWaveBranchesHeading => Text(CurveKeys.LongWaveBranchesHeading);
    public string LongWaveClassificationDisclaimer => Text(CurveKeys.LongWaveClassificationDisclaimer);
    public string CfsmComputedHeading => Text(CurveKeys.CfsmComputedHeading);
    public string CfsmClusterMembersHeading => Text(CurveKeys.CfsmClusterMembersHeading);
    public string CfsmContributionsHeading => Text(CurveKeys.CfsmContributionsHeading);
    public string CfsmProjectionHeading => Text(CurveKeys.CfsmProjectionHeading);
    public string CfsmDiagnosticsHeading => Text(CurveKeys.CfsmDiagnosticsHeading);
    public string CfsmManualHeading => Text(CurveKeys.CfsmManualHeading);
    public string CfsmManualJudgmentLabel => Text(CurveKeys.CfsmManualJudgmentLabel);
    public string CfsmManualReasonLabel => Text(CurveKeys.CfsmManualReasonLabel);
    public string CfsmManualReasonWatermark => Text(CurveKeys.CfsmManualReasonWatermark);
    public string CfsmManualSaveButton => Text(CurveKeys.CfsmManualSaveButton);

    public string VerticalAxisTitle(CurveVerticalAxisKind axisKind) => Text(axisKind switch
    {
        CurveVerticalAxisKind.CriticalMomentMagnitudeKnm => CurveKeys.AxisCriticalMomentMag,
        CurveVerticalAxisKind.CriticalCompressiveStressMpa => CurveKeys.AxisCriticalStress,
        _ => CurveKeys.AxisLoadFactor
    });

    public string AxisTitle(LengthParameterKind kind) => Text(kind == LengthParameterKind.HalfWavelength
        ? CurveKeys.AxisHalfWavelength
        : CurveKeys.AxisMemberLength);

    public string LengthKindName(LengthParameterKind kind) => Text(kind == LengthParameterKind.HalfWavelength
        ? CurveKeys.LengthKindHalfWavelength
        : CurveKeys.LengthKindMemberLength);

    public string SourceKindName(ResultSourceKind kind) => Text(kind switch
    {
        ResultSourceKind.FrozenMatlab => CurveKeys.SourceFrozenMatlab,
        ResultSourceKind.ExternalImport => CurveKeys.SourceExternalImport,
        ResultSourceKind.Synthetic => CurveKeys.SourceSynthetic,
        ResultSourceKind.Autonomous => CurveKeys.SourceAutonomous,
        ResultSourceKind.InternalMatlabExperiment => CurveKeys.SourceInternalMatlab,
        _ => CurveKeys.SourceNone
    });

    public string StatusName(CurveSampleStatus status) => Text(status switch
    {
        CurveSampleStatus.Valid => CurveKeys.StatusValid,
        CurveSampleStatus.Failed => CurveKeys.StatusFailed,
        CurveSampleStatus.NotConverged => CurveKeys.StatusNotConverged,
        _ => CurveKeys.StatusMissing
    });

    public string PointBucklingStatusName(FsmBucklingPointStatus status) => Text(status switch
    {
        FsmBucklingPointStatus.CertifiedModes => CurveKeys.StatusValid,
        FsmBucklingPointStatus.InitialCritical => CurveKeys.StatusInitialCritical,
        FsmBucklingPointStatus.InitialUnstable => CurveKeys.StatusInitialUnstable,
        FsmBucklingPointStatus.InitialIndeterminate => CurveKeys.StatusInitialIndeterminate,
        FsmBucklingPointStatus.NoPositiveRoot => CurveKeys.StatusNoPositiveRoot,
        FsmBucklingPointStatus.Uncertified => CurveKeys.StatusUncertified,
        _ => CurveKeys.StatusFailed
    });

    public string SampleStatusName(CurveSample sample) =>
        sample.PointBucklingStatus is { } pbs && pbs != FsmBucklingPointStatus.CertifiedModes
            ? PointBucklingStatusName(pbs)
            : StatusName(sample.Status);

    public string RegionStateName(SignatureRegionState state) => Text(state switch
    {
        SignatureRegionState.Converged => CurveKeys.SignatureConverged,
        SignatureRegionState.Incomplete => CurveKeys.SignatureIncomplete,
        _ => CurveKeys.SignatureBudgetLimited
    });

    public string BranchBehaviorName(LongWavelengthBranchBehavior behavior) => Text(behavior switch
    {
        LongWavelengthBranchBehavior.Flexural => CurveKeys.LongWaveBehaviorFlexural,
        LongWavelengthBranchBehavior.Torsional => CurveKeys.LongWaveBehaviorTorsional,
        LongWavelengthBranchBehavior.FlexuralTorsional => CurveKeys.LongWaveBehaviorFlexuralTorsional,
        _ => CurveKeys.LongWaveBehaviorUndetermined
    });

    public string BranchContinuityName(SignatureBranchContinuity continuity) => Text(continuity switch
    {
        SignatureBranchContinuity.Matched => CurveKeys.LongWaveContinuityMatched,
        _ => CurveKeys.LongWaveContinuityAmbiguous
    });

    public string AvailabilityText(CurveAvailability availability) => availability switch
    {
        CurveAvailability.Ready => string.Empty,
        CurveAvailability.NoResult => Text(CurveKeys.StateNoResult),
        CurveAvailability.Stale => Text(CurveKeys.StateStale),
        CurveAvailability.SyntheticBlocked => Text(CurveKeys.StateSyntheticBlocked),
        CurveAvailability.NoAnalysisPoints => Text(CurveKeys.StateNoPoints),
        CurveAvailability.MixedLengthKinds => Text(CurveKeys.StateMixedKinds),
        CurveAvailability.NoPlottableSamples => Text(CurveKeys.StateNoPlottable),
        _ => string.Empty
    };

    /// <summary>Re-raises every property so bindings pull the text of the current language.</summary>
    public void Refresh() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_service is not null)
        {
            _service.LanguageChanged -= OnLanguageChanged;
            _service.CatalogsChanged -= OnCatalogsChanged;
        }
    }

    private void OnLanguageChanged(object? sender, LanguageChangedEventArgs e) => Refresh();

    private void OnCatalogsChanged(object? sender, EventArgs e) => Refresh();
}
