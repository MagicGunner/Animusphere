using System.ComponentModel;
using System.Globalization;
using Animusphere.Cufsm.Contracts;
using Animusphere.Desktop.Localization;

namespace Animusphere.Desktop.Editor;

/// <summary>
/// Localized static text of the input editor. Values are resolved lazily so a language switch only raises
/// <see cref="PropertyChanged"/>; no editor input, validation state or result lifecycle is touched.
/// Without a localization service the English resources are used.
/// </summary>
public sealed class EditorLabels : INotifyPropertyChanged, IDisposable
{
    private readonly ILocalizationService? _service;
    private readonly IReadOnlyDictionary<string, string> _english = EditorCatalog.Create().Entries(AppLanguage.En);

    public EditorLabels(ILocalizationService? service = null)
    {
        _service = service;
        if (_service is not null)
        {
            _service.LanguageChanged += OnChanged;
            _service.CatalogsChanged += OnChanged;
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public string Text(string key)
    {
        if (_service is not null)
        {
            return _service.Get(key);
        }

        return _english.TryGetValue(key, out string? text) ? text : $"[!{key}]";
    }

    public string Format(string key, params object?[] args) =>
        _service is not null
            ? _service.Format(key, args)
            : string.Format(CultureInfo.InvariantCulture, Text(key), args);

    public void Dispose()
    {
        if (_service is not null)
        {
            _service.LanguageChanged -= OnChanged;
            _service.CatalogsChanged -= OnChanged;
        }
    }

    private void OnChanged(object? sender, EventArgs e) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(string.Empty));

    public string MeshEditMode => Text(EditorKeys.MeshEditMode);
    public string MeshUndo => Text(EditorKeys.MeshUndo);
    public string MeshRedo => Text(EditorKeys.MeshRedo);
    public string MeshRestore => Text(EditorKeys.MeshRestore);
    public string MeshRegionName(string regionId) => regionId.Split('-') switch
    {
        ["flat", var n] when int.TryParse(n, out _) => Format(EditorKeys.OctagonFlatRegion, n),
        ["corner", var n] when int.TryParse(n, out _) => Format(EditorKeys.OctagonArcRegion, n),
        _ => Text("editor.mesh.region." + regionId.Replace('-', '_'))
    };

    public string ViewTitle => Text(EditorKeys.ViewTitle);
    public string ViewContractSchema => Text(EditorKeys.ViewContractSchema);
    public string ViewSectionPreviewTitle => Text(EditorKeys.ViewSectionPreviewTitle);

    public string CaseHeading => Text(EditorKeys.CaseHeading);
    public string CaseId => Text(EditorKeys.CaseId);
    public string CaseOrigin => Text(EditorKeys.CaseOrigin);
    public string CaseInputSource => Text(EditorKeys.CaseInputSource);
    public string CaseFreeze => Text(EditorKeys.CaseFreeze);
    public string CaseRunSingle => Text(EditorKeys.CaseRunSingle);
    public string CaseRunBatch => Text(EditorKeys.CaseRunBatch);
    public string CaseClearResult => Text(EditorKeys.CaseClearResult);

    public string NoticeSolverLock => Text(EditorKeys.NoticeSolverLock);
    public string NoticeA01Lock => Text(EditorKeys.NoticeA01Lock);
    public string NoticePresetOnly => Text(EditorKeys.NoticePresetOnly);
    public string NoticeSt170 => Text(EditorKeys.NoticeSt170);
    public string NoticeHalfWavelength => Text(EditorKeys.NoticeHalfWavelength);
    public string NoticePhysicalMember => Text(EditorKeys.NoticePhysicalMember);
    public string NoticeMaterialModel => Text(EditorKeys.NoticeMaterialModel);
    public string NoticeSignConvention => Text(EditorKeys.NoticeSignConvention);
    public string NoticeMeshConvergence => Text(EditorKeys.NoticeMeshConvergence);

    public string MaterialHeading => Text(EditorKeys.MaterialHeading);
    public string MaterialResetDefault => Text(EditorKeys.MaterialResetDefault);
    public string MaterialId => Text(EditorKeys.MaterialId);
    public string MaterialModulusUnit => Text(EditorKeys.MaterialModulusUnit);
    public string MaterialName => Text(EditorKeys.MaterialName);
    public string MaterialYoungsModulus => Text(EditorKeys.MaterialYoungsModulus);
    public string MaterialPoisson => Text(EditorKeys.MaterialPoisson);
    public string MaterialExplicitGCheck => Text(EditorKeys.MaterialExplicitGCheck);
    public string MaterialExplicitG => Text(EditorKeys.MaterialExplicitG);

    public string SectionRoundedSquareTube => Text(EditorKeys.SectionRoundedSquareTube);
    public string SectionRectangularTube => Text(EditorKeys.SectionRectangularTube);
    public string OctagonRegular => Text(EditorKeys.OctagonRegular);
    public string OctagonChamfered => Text(EditorKeys.OctagonChamfered);
    public string OctagonHorizontal => Text(EditorKeys.OctagonHorizontal);
    public string OctagonVertical => Text(EditorKeys.OctagonVertical);
    public string OctagonLink => Text(EditorKeys.OctagonLink);
    public string OctagonRotation => Text(EditorKeys.OctagonRotation);
    public string OctagonFlat => Text(EditorKeys.OctagonFlat);
    public string OctagonVertex => Text(EditorKeys.OctagonVertex);
    public string OctagonGuide => Text(EditorKeys.OctagonGuide);
    public string OctagonAxes => Text(EditorKeys.OctagonAxes);
    public string SectionHeading => Text(EditorKeys.SectionHeading);
    public string SectionPresetType => Text(EditorKeys.SectionPresetType);
    public string SectionLengthUnit => Text(EditorKeys.SectionLengthUnit);
    public string SectionId => Text(EditorKeys.SectionId);
    public string SectionName => Text(EditorKeys.SectionName);
    public string SectionThickness => Text(EditorKeys.SectionThickness);
    public string SectionLipLength => Text(EditorKeys.SectionLipLength);
    public string SectionCornerRadius => Text(EditorKeys.SectionCornerRadius);
    public string SectionCornerBasis => Text(EditorKeys.SectionCornerBasis);
    public string SectionStraightSubdivisions => Text(EditorKeys.SectionStraightSubdivisions);
    public string SectionCornerSubdivisions => Text(EditorKeys.SectionCornerSubdivisions);
    public string SectionSt170Index => Text(EditorKeys.SectionSt170Index);
    public string SectionSt170Apply => Text(EditorKeys.SectionSt170Apply);
    public string SectionMeshCoarse => Text(EditorKeys.SectionMeshCoarse);
    public string SectionMeshStandard => Text(EditorKeys.SectionMeshStandard);
    public string SectionMeshFine => Text(EditorKeys.SectionMeshFine);

    public string LoadingHeading => Text(EditorKeys.LoadingHeading);
    public string LoadingInputMode => Text(EditorKeys.LoadingInputMode);
    public string LoadingId => Text(EditorKeys.LoadingId);
    public string LoadingSource => Text(EditorKeys.LoadingSource);
    public string LoadingForceUnit => Text(EditorKeys.LoadingForceUnit);
    public string LoadingMomentUnit => Text(EditorKeys.LoadingMomentUnit);
    public string LoadingAxialForce => Text(EditorKeys.LoadingAxialForce);
    public string LoadingMomentAxis => Text(EditorKeys.LoadingMomentAxis);
    public string LoadingMomentAxisValue => Text(EditorKeys.LoadingMomentAxisValue);
    public string LoadingMomentMx => Text(EditorKeys.LoadingMomentMx);
    public string LoadingMomentMz => Text(EditorKeys.LoadingMomentMz);
    public string LoadingApplyAdr06 => Text(EditorKeys.LoadingApplyAdr06);
    public string LoadingUniformFill => Text(EditorKeys.LoadingUniformFill);
    public string LoadingApplyUniform => Text(EditorKeys.LoadingApplyUniform);
    public string LoadingNode => Text(EditorKeys.LoadingNode);

    public string AnalysisHeading => Text(EditorKeys.AnalysisHeading);
    public string AnalysisEntryMode => Text(EditorKeys.AnalysisEntryMode);
    public string AnalysisActiveLengthKind => Text(EditorKeys.AnalysisActiveLengthKind);
    public string AnalysisSignatureHeading => Text(EditorKeys.AnalysisSignatureHeading);
    public string AnalysisMemberHeading => Text(EditorKeys.AnalysisMemberHeading);
    public string AnalysisHalfWavelengthUnit => Text(EditorKeys.AnalysisHalfWavelengthUnit);
    public string AnalysisEndCondition => Text(EditorKeys.AnalysisEndCondition);
    public string AnalysisLongitudinalTerms => Text(EditorKeys.AnalysisLongitudinalTerms);
    public string AnalysisHalfWavelengths => Text(EditorKeys.AnalysisHalfWavelengths);
    public string AnalysisLogSweep => Text(EditorKeys.AnalysisLogSweep);
    public string AnalysisLogSweepStart => Text(EditorKeys.AnalysisLogSweepStart);
    public string AnalysisLogSweepEnd => Text(EditorKeys.AnalysisLogSweepEnd);
    public string AnalysisLogSweepPoints => Text(EditorKeys.AnalysisLogSweepPoints);
    public string AnalysisGenerateLogSweep => Text(EditorKeys.AnalysisGenerateLogSweep);
    public string AnalysisHalfWavelengthMeaning => Text(EditorKeys.AnalysisHalfWavelengthMeaning);
    public string AnalysisMemberLengthUnit => Text(EditorKeys.AnalysisMemberLengthUnit);
    public string AnalysisMemberLength => Text(EditorKeys.AnalysisMemberLength);
    public string AnalysisLongitudinalTermsM => Text(EditorKeys.AnalysisLongitudinalTermsM);
    public string AnalysisSortTerms => Text(EditorKeys.AnalysisSortTerms);
    public string AnalysisRequestedModes => Text(EditorKeys.AnalysisRequestedModes);
    public string AnalysisClusterCompletion => Text(EditorKeys.AnalysisClusterCompletion);
    public string AnalysisTolerances => Text(EditorKeys.AnalysisTolerances);

    public string DiagnosticsHeading => Text(EditorKeys.DiagnosticsHeading);

    // K1-UI Section Editor & Interactive Canvas
    public string K1ModeOpenPreset => Text(EditorKeys.K1ModeOpenPreset);
    public string K1ModeClosedPreset => Text(EditorKeys.K1ModeClosedPreset);
    public string K1ModeCustom => Text(EditorKeys.K1ModeCustom);
    public string K1CopyPresetToCustom => Text(EditorKeys.K1CopyPresetToCustom);

    public string K1ProjectBarLabel => Text(EditorKeys.K1ProjectBarLabel);
    public string K1ProjectNew => Text(EditorKeys.K1ProjectNew);
    public string K1ProjectOpen => Text(EditorKeys.K1ProjectOpen);
    public string K1ProjectSave => Text(EditorKeys.K1ProjectSave);
    public string K1ProjectSaveAs => Text(EditorKeys.K1ProjectSaveAs);
    public string K1PersistencePresetNote => Text(EditorKeys.K1PersistencePresetNote);
    public string K1PersistenceCustomNote => Text(EditorKeys.K1PersistenceCustomNote);

    public string K1TabGeometry => Text(EditorKeys.K1TabGeometry);
    public string K1TabMaterialLoad => Text(EditorKeys.K1TabMaterialLoad);
    public string K1TabBoundaryCase => Text(EditorKeys.K1TabBoundaryCase);
    public string K1TabNodes => Text(EditorKeys.K1TabNodes);
    public string K1TabStrips => Text(EditorKeys.K1TabStrips);
    public string K1TabQualityDiag => Text(EditorKeys.K1TabQualityDiag);

    public string K1ToolSelect => Text(EditorKeys.K1ToolSelect);
    public string K1ToolAddNode => Text(EditorKeys.K1ToolAddNode);
    public string K1ToolAddStrip => Text(EditorKeys.K1ToolAddStrip);
    public string K1ToolDelete => Text(EditorKeys.K1ToolDelete);
    public string K1CanvasFit => Text(EditorKeys.K1CanvasFit);
    public string K1ShowNodeIds => Text(EditorKeys.K1ShowNodeIds);
    public string K1ShowStripIds => Text(EditorKeys.K1ShowStripIds);
    public string K1ShowThickness => Text(EditorKeys.K1ShowThickness);
    public string K1ShowGrid => Text(EditorKeys.K1ShowGrid);
    public string K1ShowCentroidDims => Text(EditorKeys.K1ShowCentroidDims);
    public string K1ShowRestraints => Text(EditorKeys.K1ShowRestraints);
    public string K1CanvasHintPreset => Text(EditorKeys.K1CanvasHintPreset);
    public string K1CanvasHintCustom => Text(EditorKeys.K1CanvasHintCustom);

    public string K1CustomHeading => Text(EditorKeys.K1CustomHeading);
    public string K1CustomDeclaredTopology => Text(EditorKeys.K1CustomDeclaredTopology);
    public string K1CustomSnapStep => Text(EditorKeys.K1CustomSnapStep);
    public string K1CustomDefaultThickness => Text(EditorKeys.K1CustomDefaultThickness);
    public string K1CustomDefaultRegion => Text(EditorKeys.K1CustomDefaultRegion);
    public string K1CustomUniformThickness => Text(EditorKeys.K1CustomUniformThickness);
    public string K1CustomApplyUniformThickness => Text(EditorKeys.K1CustomApplyUniformThickness);
    public string K1CustomSubdivide => Text(EditorKeys.K1CustomSubdivide);
    public string K1CustomCloseLoop => Text(EditorKeys.K1CustomCloseLoop);
    public string K1CustomClearAll => Text(EditorKeys.K1CustomClearAll);
    public string K1CustomStartersHeading => Text(EditorKeys.K1CustomStartersHeading);
    public string K1StarterOpenC => Text(EditorKeys.K1StarterOpenC);
    public string K1StarterClosedBox => Text(EditorKeys.K1StarterClosedBox);
    public string K1StarterZ => Text(EditorKeys.K1StarterZ);
    public string K1StarterHat => Text(EditorKeys.K1StarterHat);
    public string K1StarterInvalidDemo => Text(EditorKeys.K1StarterInvalidDemo);

    public string K1NodesHeading => Text(EditorKeys.K1NodesHeading);
    public string K1StripsHeading => Text(EditorKeys.K1StripsHeading);
    public string K1AddNode => Text(EditorKeys.K1AddNode);
    public string K1RemoveNode => Text(EditorKeys.K1RemoveNode);
    public string K1AddStrip => Text(EditorKeys.K1AddStrip);
    public string K1RemoveStrip => Text(EditorKeys.K1RemoveStrip);
    public string K1PresetReadonlyListNote => Text(EditorKeys.K1PresetReadonlyListNote);

    public string K1CoreTopologyHeading => Text(EditorKeys.K1CoreTopologyHeading);
    public string K1CoreLivePreviewHeading => Text(EditorKeys.K1CoreLivePreviewHeading);
    public string K1DiagnosticNone => Text(EditorKeys.K1DiagnosticNone);
    public string K1CoreContractBanner => Text(EditorKeys.K1CoreContractBanner);

    // K2-UI Scoped Internal FSM Verification
    public string K2BarLabel => Text(EditorKeys.K2BarLabel);
    public string K2TabRunStatus => Text(EditorKeys.K2TabRunStatus);
    public string K2RunInternalBtn => Text(EditorKeys.K2RunInternalBtn);
    public string K2CancelInternalBtn => Text(EditorKeys.K2CancelInternalBtn);
    public string K2LoadBaseline100Btn => Text(EditorKeys.K2LoadBaseline100Btn);
    public string K2LoadBaseline125Btn => Text(EditorKeys.K2LoadBaseline125Btn);
    public string K2SyncUnitStressBtn => Text(EditorKeys.K2SyncUnitStressBtn);
    public string K2OpenCurvesBtn => Text(EditorKeys.K2OpenCurvesBtn);
    public string K2OpenMode3DBtn => Text(EditorKeys.K2OpenMode3DBtn);
    public string K2ProductionLockNotice => Text(EditorKeys.K2ProductionLockNotice);
    public string K2AdmissionHeading => Text(EditorKeys.K2AdmissionHeading);
    public string K2RunProgressHeading => Text(EditorKeys.K2RunProgressHeading);
    public string K2RunDiagnosticsHeading => Text(EditorKeys.K2RunDiagnosticsHeading);
    public string K2SameRunPointsHeading => Text(EditorKeys.K2SameRunPointsHeading);
    public string K2SameRunPointsHint => Text(EditorKeys.K2SameRunPointsHint);
    public string K2NoRunDiagnostics => Text(EditorKeys.K2NoRunDiagnostics);
    public string K2NoSameRunPoints => Text(EditorKeys.K2NoSameRunPoints);
    public string K2R2ScopeHeading => Text(EditorKeys.K2R2ScopeHeading);
    public string K2R2ScopeSectionLine => Text(EditorKeys.K2R2ScopeSectionLine);
    public string K2R2ScopeMeshLine => Text(EditorKeys.K2R2ScopeMeshLine);
    public string K2R2ScopeCaseLine => Text(EditorKeys.K2R2ScopeCaseLine);
    public string K2R2ScopeSweepLine => Text(EditorKeys.K2R2ScopeSweepLine);
    public string K2R2ScopeCompactHint => Text(EditorKeys.K2R2ScopeCompactHint);
    public string K2ApplyLogSweepBtn => Text(EditorKeys.K2ApplyLogSweepBtn);

    // K2-R3 Four Load Cases, Combined Paths, Sign Prompts & Reference Stress Preview
    public string K2R3LoadModeStructured => Text(EditorKeys.K2R3LoadModeStructured);
    public string K2R3LoadModeLegacy => Text(EditorKeys.K2R3LoadModeLegacy);
    public string K2R3LoadCaseLabel => Text(EditorKeys.K2R3LoadCaseLabel);
    public string K2R3LoadCasePureCompression => Text(EditorKeys.K2R3LoadCasePureCompression);
    public string K2R3LoadCasePureBending => Text(EditorKeys.K2R3LoadCasePureBending);
    public string K2R3LoadCaseCompressionBending => Text(EditorKeys.K2R3LoadCaseCompressionBending);
    public string K2R3LoadCaseTensionBending => Text(EditorKeys.K2R3LoadCaseTensionBending);
    public string K2R3LoadingPathLabel => Text(EditorKeys.K2R3LoadingPathLabel);
    public string K2R3PathFixedAxial => Text(EditorKeys.K2R3PathFixedAxial);
    public string K2R3PathProportional => Text(EditorKeys.K2R3PathProportional);
    public string K2R3PathFixedHint => Text(EditorKeys.K2R3PathFixedHint);
    public string K2R3PathProportionalHint => Text(EditorKeys.K2R3PathProportionalHint);
    public string K2R3BendingAxisLabel => Text(EditorKeys.K2R3BendingAxisLabel);
    public string K2R3AxisHorizontalX => Text(EditorKeys.K2R3AxisHorizontalX);
    public string K2R3AxisVerticalZ => Text(EditorKeys.K2R3AxisVerticalZ);
    public string K2R3BendingDirectionLabel => Text(EditorKeys.K2R3BendingDirectionLabel);
    public string K2R3DirPositive => Text(EditorKeys.K2R3DirPositive);
    public string K2R3DirNegative => Text(EditorKeys.K2R3DirNegative);
    public string K2R3SignHintAxial => Text(EditorKeys.K2R3SignHintAxial);
    public string K2R3PureCompressionAutoNote => Text(EditorKeys.K2R3PureCompressionAutoNote);
    public string K2R3PureBendingAutoNote => Text(EditorKeys.K2R3PureBendingAutoNote);
    public string K2R3FixedAxialForceLabel => Text(EditorKeys.K2R3FixedAxialForceLabel);
    public string K2R3RefAxialForceLabel => Text(EditorKeys.K2R3RefAxialForceLabel);
    public string K2R3RefMomentMagLabel => Text(EditorKeys.K2R3RefMomentMagLabel);
    public string K2R3AvgStressHelperLabel => Text(EditorKeys.K2R3AvgStressHelperLabel);
    public string K2R3ApplyAvgStressBtn => Text(EditorKeys.K2R3ApplyAvgStressBtn);
    public string K2R3AvgStressPreserveNote => Text(EditorKeys.K2R3AvgStressPreserveNote);
    public string K2R3PreviewHeading => Text(EditorKeys.K2R3PreviewHeading);
    public string K2R3PreviewNodeTableHint => Text(EditorKeys.K2R3PreviewNodeTableHint);
    public string K2R3ShowStressPreview => Text(EditorKeys.K2R3ShowStressPreview);
    public string K2R3ScopeLoadLine => Text(EditorKeys.K2R3ScopeLoadLine);
    public string K2R32CurrentPointStatusHeading => Text(EditorKeys.K2R32CurrentPointStatusHeading);

    public string FormatLongWaveBehavior(LongWavelengthBranchBehavior behavior) => behavior switch
    {
        LongWavelengthBranchBehavior.Flexural => Text(EditorKeys.K2R32LongWaveBehaviorFlexural),
        LongWavelengthBranchBehavior.Torsional => Text(EditorKeys.K2R32LongWaveBehaviorTorsional),
        LongWavelengthBranchBehavior.FlexuralTorsional => Text(EditorKeys.K2R32LongWaveBehaviorFlexuralTorsional),
        _ => Text(EditorKeys.K2R32LongWaveBehaviorUndetermined)
    };

    public string FormatLongWaveContinuity(SignatureBranchContinuity continuity) => continuity switch
    {
        SignatureBranchContinuity.Matched => Text(EditorKeys.K2R32LongWaveContinuityMatched),
        _ => Text(EditorKeys.K2R32LongWaveContinuityAmbiguous)
    };

    public string FormatRegionState(SignatureRegionState state) => state switch
    {
        SignatureRegionState.Converged => Text(EditorKeys.K2R32LongWaveRegionConverged),
        SignatureRegionState.Incomplete => Text(EditorKeys.K2R32LongWaveRegionIncomplete),
        _ => Text(EditorKeys.K2R32LongWaveRegionBudgetLimited)
    };

    public string FormatBucklingPointStatus(FsmBucklingPointStatus? status) => status switch
    {
        null or FsmBucklingPointStatus.CertifiedModes => Text(EditorKeys.K2R3PointStatusCertified),
        FsmBucklingPointStatus.InitialCritical => Text(EditorKeys.K2R3PointStatusInitialCritical),
        FsmBucklingPointStatus.InitialUnstable => Text(EditorKeys.K2R3PointStatusInitialUnstable),
        FsmBucklingPointStatus.InitialIndeterminate => Text(EditorKeys.K2R3PointStatusInitialIndeterminate),
        FsmBucklingPointStatus.NoPositiveRoot => Text(EditorKeys.K2R3PointStatusNoPositiveRoot),
        FsmBucklingPointStatus.Uncertified => Text(EditorKeys.K2R3PointStatusUncertified),
        _ => status.Value.ToString()
    };
}
