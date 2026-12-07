using System.ComponentModel;
using System.Globalization;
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
    public string AnalysisGenerateLogSweep => Text(EditorKeys.AnalysisGenerateLogSweep);
    public string AnalysisMemberLengthUnit => Text(EditorKeys.AnalysisMemberLengthUnit);
    public string AnalysisMemberLength => Text(EditorKeys.AnalysisMemberLength);
    public string AnalysisLongitudinalTermsM => Text(EditorKeys.AnalysisLongitudinalTermsM);
    public string AnalysisSortTerms => Text(EditorKeys.AnalysisSortTerms);
    public string AnalysisRequestedModes => Text(EditorKeys.AnalysisRequestedModes);
    public string AnalysisClusterCompletion => Text(EditorKeys.AnalysisClusterCompletion);
    public string AnalysisTolerances => Text(EditorKeys.AnalysisTolerances);

    public string DiagnosticsHeading => Text(EditorKeys.DiagnosticsHeading);
}
