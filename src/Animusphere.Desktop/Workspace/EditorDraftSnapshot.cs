using System.Text.Json.Serialization;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Editor;

namespace Animusphere.Desktop.Workspace;

public sealed record OctagonDraft(
    string RotationDegreesText,
    string ChamferXText,
    string ChamferYText,
    bool LinkRegularDimensions);

public sealed record NodalStressDraftEntry(int NodeId, string StressMpaText);

/// <summary>
/// Lossless snapshot of Task H <see cref="DesktopEditorViewModel"/> user draft fields and display units.
/// Allows clean New/Reset, Project Package persistence (Task I), and rollback on failed transitions
/// without mutating or duplicating Task H validation logic.
/// </summary>
public sealed record EditorDraftSnapshot(
    string CaseId,
    CaseOriginKind CaseOrigin,
    string InputSource,
    // Material
    string MaterialId,
    string MaterialName,
    string MaterialSource,
    ModulusDisplayUnit ModulusUnit,
    string YoungsModulusText,
    string PoissonsRatioText,
    bool UseExplicitShearModulus,
    string ExplicitShearModulusText,
    // Section
    PresetSectionKind SelectedPreset,
    LengthDisplayUnit SectionLengthUnit,
    string SectionId,
    string SectionName,
    string PrimaryHeightOrSideText,
    string SecondaryWidthText,
    string LipLengthText,
    string ThicknessText,
    string CornerRadiusText,
    CornerRadiusBasis CornerRadiusBasis,
    string StraightSubdivisionsText,
    string CornerSubdivisionsText,
    string St170ThicknessTenthsText,
    // Loading
    LoadingInputKind SelectedLoadingKind,
    string LoadingId,
    string LoadingSource,
    ForceDisplayUnit ForceUnit,
    MomentDisplayUnit MomentUnit,
    string AxialForceText,
    string MomentXText,
    string MomentZText,
    string UniformStressFillText,
    IReadOnlyList<NodalStressDraftEntry> NodalStressDrafts,
    // Analysis Mode
    AnalysisType SelectedAnalysisType,
    LengthDisplayUnit HalfWavelengthUnit,
    string HalfWavelengthsText,
    string LogSweepMinText,
    string LogSweepMaxText,
    string LogSweepPointCountText,
    LengthDisplayUnit MemberLengthUnit,
    string MemberLengthText,
    EndConditionKind MemberEndCondition,
    string LongitudinalTermsText,
    string RequestedModeCountText,
    bool IncludeClusterCompletion,
    string NormalizedResidualToleranceText,
    string SymmetryToleranceText,
    string PositiveEigenvalueFloorText)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public OctagonDraft? Octagon { get; init; }

    internal bool HasConsistentOctagonDraft() => SelectedPreset switch
    {
        PresetSectionKind.RegularOctagonalTube or PresetSectionKind.ChamferedOctagonalTube =>
            Octagon is { RotationDegreesText: not null, ChamferXText: not null, ChamferYText: not null } &&
            (!Octagon.LinkRegularDimensions || SelectedPreset == PresetSectionKind.ChamferedOctagonalTube),
        _ => Octagon is null
    };

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CustomPlateDraft? CustomPlates { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, int>? RegionSubdivisions { get; init; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public K2LoadingDraftState? K2Loading { get; init; }


    // Only new, editable projects start in the verified single-term domain.
    // Keep the legacy member template separate for batch and old-file compatibility.
    internal static EditorDraftSnapshot CreateNewProject() => CreateCanonicalDefault() with
    {
        CaseId = "ST170-T40-SS-Compression",
        SelectedAnalysisType = AnalysisType.SignatureCurve,
        StraightSubdivisionsText = "4",
        CornerSubdivisionsText = "8",
        K2Loading = new(true, FsmLoadCase.PureCompression, FsmLoadingPath.Proportional,
            null, 0, null, "10", "1", "")
    };

    public static EditorDraftSnapshot CreateCanonicalDefault()
    {
        return new EditorDraftSnapshot(
            CaseId: "ST170-T40-L6000-SS-MX1",
            CaseOrigin: CaseOriginKind.Standardized,
            InputSource: "DesktopEditor",
            MaterialId: "steel-default",
            MaterialName: "Default Isotropic Steel",
            MaterialSource: "Animusphere canonical default steel (E = 210000 MPa, nu = 0.3)",
            ModulusUnit: ModulusDisplayUnit.Megapascal,
            YoungsModulusText: EditorInputParsing.FormatNumber(ContractMetadata.DefaultSteelYoungsModulusMpa),
            PoissonsRatioText: EditorInputParsing.FormatNumber(ContractMetadata.DefaultSteelPoissonsRatio),
            UseExplicitShearModulus: false,
            ExplicitShearModulusText: string.Empty,
            SelectedPreset: PresetSectionKind.RoundedCornerSquareTube,
            SectionLengthUnit: LengthDisplayUnit.Millimeter,
            SectionId: "sec-st170-t40",
            SectionName: "ST170x170x4.0 R40",
            PrimaryHeightOrSideText: "170",
            SecondaryWidthText: "100",
            LipLengthText: "20",
            ThicknessText: "4",
            CornerRadiusText: "40",
            CornerRadiusBasis: CornerRadiusBasis.OuterRadius,
            StraightSubdivisionsText: "8",
            CornerSubdivisionsText: "8",
            St170ThicknessTenthsText: "40",
            SelectedLoadingKind: LoadingInputKind.CentroidalResultants,
            LoadingId: "load-pure-bending-mx1",
            LoadingSource: "ADR06 default pure bending +Mx = 1 kN*m",
            ForceUnit: ForceDisplayUnit.Kilonewton,
            MomentUnit: MomentDisplayUnit.KilonewtonMeter,
            AxialForceText: "0",
            MomentXText: "1",
            MomentZText: "0",
            UniformStressFillText: "1",
            NodalStressDrafts: [],
            SelectedAnalysisType: AnalysisType.GeneralBoundaryMember,
            HalfWavelengthUnit: LengthDisplayUnit.Millimeter,
            HalfWavelengthsText: "50, 100, 200, 500, 1000, 2000, 5000",
            LogSweepMinText: "40",
            LogSweepMaxText: "10000",
            LogSweepPointCountText: "48",
            MemberLengthUnit: LengthDisplayUnit.Millimeter,
            MemberLengthText: "6000",
            MemberEndCondition: EndConditionKind.SimplySupported,
            LongitudinalTermsText: "1, 2, 3, 4, 5",
            RequestedModeCountText: "10",
            IncludeClusterCompletion: true,
            NormalizedResidualToleranceText: "1E-08",
            SymmetryToleranceText: "1E-10",
            PositiveEigenvalueFloorText: "1E-12");
    }

    public static EditorDraftSnapshot Capture(DesktopEditorViewModel editor)
    {
        ArgumentNullException.ThrowIfNull(editor);

        NodalStressDraftEntry[] nodalRows = editor.Loading.NodalStressRows
            .Select(r => new NodalStressDraftEntry(r.NodeId, r.StressMpaText))
            .ToArray();

        return new EditorDraftSnapshot(
            CaseId: editor.CaseId,
            CaseOrigin: editor.CaseOrigin,
            InputSource: editor.InputSource,
            MaterialId: editor.Material.MaterialId,
            MaterialName: editor.Material.MaterialName,
            MaterialSource: editor.Material.Source,
            ModulusUnit: editor.Material.ModulusUnit,
            YoungsModulusText: editor.Material.YoungsModulusText,
            PoissonsRatioText: editor.Material.PoissonsRatioText,
            UseExplicitShearModulus: editor.Material.UseExplicitShearModulus,
            ExplicitShearModulusText: editor.Material.ExplicitShearModulusText,
            SelectedPreset: editor.Section.SelectedPreset,
            SectionLengthUnit: editor.Section.LengthUnit,
            SectionId: editor.Section.SectionId,
            SectionName: editor.Section.SectionName,
            PrimaryHeightOrSideText: editor.Section.PrimaryHeightOrSideText,
            SecondaryWidthText: editor.Section.SecondaryWidthText,
            LipLengthText: editor.Section.LipLengthText,
            ThicknessText: editor.Section.ThicknessText,
            CornerRadiusText: editor.Section.CornerRadiusText,
            CornerRadiusBasis: editor.Section.CornerRadiusBasis,
            StraightSubdivisionsText: editor.Section.StraightSubdivisionsText,
            CornerSubdivisionsText: editor.Section.CornerSubdivisionsText,
            St170ThicknessTenthsText: editor.Section.St170ThicknessTenthsText,
            SelectedLoadingKind: editor.Loading.SelectedLoadingKind,
            LoadingId: editor.Loading.LoadingId,
            LoadingSource: editor.Loading.Source,
            ForceUnit: editor.Loading.ForceUnit,
            MomentUnit: editor.Loading.MomentUnit,
            AxialForceText: editor.Loading.AxialForceText,
            MomentXText: editor.Loading.MomentXText,
            MomentZText: editor.Loading.MomentZText,
            UniformStressFillText: editor.Loading.UniformStressFillText,
            NodalStressDrafts: Array.AsReadOnly(nodalRows),
            SelectedAnalysisType: editor.AnalysisMode.SelectedAnalysisType,
            HalfWavelengthUnit: editor.AnalysisMode.HalfWavelengthUnit,
            HalfWavelengthsText: editor.AnalysisMode.HalfWavelengthsText,
            LogSweepMinText: editor.AnalysisMode.LogSweepMinText,
            LogSweepMaxText: editor.AnalysisMode.LogSweepMaxText,
            LogSweepPointCountText: editor.AnalysisMode.LogSweepPointCountText,
            MemberLengthUnit: editor.AnalysisMode.MemberLengthUnit,
            MemberLengthText: editor.AnalysisMode.MemberLengthText,
            MemberEndCondition: editor.AnalysisMode.MemberEndCondition,
            LongitudinalTermsText: editor.AnalysisMode.LongitudinalTermsText,
            RequestedModeCountText: editor.AnalysisMode.RequestedModeCountText,
            IncludeClusterCompletion: editor.AnalysisMode.IncludeClusterCompletion,
            NormalizedResidualToleranceText: editor.AnalysisMode.NormalizedResidualToleranceText,
            SymmetryToleranceText: editor.AnalysisMode.SymmetryToleranceText,
            PositiveEigenvalueFloorText: editor.AnalysisMode.PositiveEigenvalueFloorText)
        {
            Octagon = editor.Section.IsOctagon
                ? new OctagonDraft(editor.Section.RotationDegreesText, editor.Section.ChamferXText,
                    editor.Section.ChamferYText, editor.Section.LinkRegularDimensions)
                : null,
            CustomPlates = editor.CaptureCustomPlateDraft(),
            RegionSubdivisions = editor.Section.RegionSubdivisions,
            K2Loading = editor.CaptureK2LoadingDraft()
        };
    }

    public void ApplyTo(DesktopEditorViewModel editor)
    {
        ArgumentNullException.ThrowIfNull(editor);

        editor.ClearAttachedResult();
        editor.ResetMeshEditing();

        // Material
        editor.Material.ModulusUnit = ModulusUnit;
        editor.Material.MaterialId = MaterialId;
        editor.Material.MaterialName = MaterialName;
        editor.Material.Source = MaterialSource;
        editor.Material.YoungsModulusText = YoungsModulusText;
        editor.Material.PoissonsRatioText = PoissonsRatioText;
        editor.Material.UseExplicitShearModulus = UseExplicitShearModulus;
        editor.Material.ExplicitShearModulusText = ExplicitShearModulusText;

        // Section (set SelectedPreset first since switching preset writes defaults, then overwrite exact draft fields)
        editor.Section.LengthUnit = SectionLengthUnit;
        editor.Section.SelectedPreset = SelectedPreset;
        editor.Section.SectionId = SectionId;
        editor.Section.SectionName = SectionName;
        if (Octagon is { } octagon)
        {
            editor.Section.LinkRegularDimensions = false;
            editor.Section.RotationDegreesText = octagon.RotationDegreesText;
            editor.Section.ChamferXText = octagon.ChamferXText;
            editor.Section.ChamferYText = octagon.ChamferYText;
        }
        editor.Section.PrimaryHeightOrSideText = PrimaryHeightOrSideText;
        editor.Section.SecondaryWidthText = SecondaryWidthText;
        editor.Section.LipLengthText = LipLengthText;
        editor.Section.ThicknessText = ThicknessText;
        editor.Section.CornerRadiusText = CornerRadiusText;
        editor.Section.CornerRadiusBasis = CornerRadiusBasis;
        editor.Section.StraightSubdivisionsText = StraightSubdivisionsText;
        editor.Section.CornerSubdivisionsText = CornerSubdivisionsText;
        editor.Section.St170ThicknessTenthsText = St170ThicknessTenthsText;

        editor.Section.LinkRegularDimensions = Octagon?.LinkRegularDimensions ?? false;
        editor.Section.ApplyRegionSubdivisions(RegionSubdivisions);
        editor.RestoreCustomPlateDraft(CustomPlates);

        // Loading
        editor.Loading.ClearPrincipalAxisAttemptNotice();
        editor.Loading.SelectedLoadingKind = SelectedLoadingKind;
        editor.Loading.LoadingId = LoadingId;
        editor.Loading.Source = LoadingSource;
        editor.Loading.ForceUnit = ForceUnit;
        editor.Loading.MomentUnit = MomentUnit;
        editor.Loading.AxialForceText = AxialForceText;
        editor.Loading.MomentXText = MomentXText;
        editor.Loading.MomentZText = MomentZText;
        editor.Loading.UniformStressFillText = UniformStressFillText;
        if (NodalStressDrafts.Count > 0)
        {
            var byNodeId = NodalStressDrafts.ToDictionary(entry => entry.NodeId, entry => entry.StressMpaText);
            foreach (NodalStressRowViewModel row in editor.Loading.NodalStressRows)
            {
                if (byNodeId.TryGetValue(row.NodeId, out string? stressText))
                {
                    row.StressMpaText = stressText;
                }
            }
        }

        // Analysis Mode
        editor.AnalysisMode.SelectedAnalysisType = SelectedAnalysisType;
        editor.AnalysisMode.HalfWavelengthUnit = HalfWavelengthUnit;
        editor.AnalysisMode.HalfWavelengthsText = HalfWavelengthsText;
        editor.AnalysisMode.LogSweepMinText = LogSweepMinText;
        editor.AnalysisMode.LogSweepMaxText = LogSweepMaxText;
        editor.AnalysisMode.LogSweepPointCountText = LogSweepPointCountText;
        editor.AnalysisMode.MemberLengthUnit = MemberLengthUnit;
        editor.AnalysisMode.MemberLengthText = MemberLengthText;
        editor.AnalysisMode.MemberEndCondition = MemberEndCondition;
        editor.AnalysisMode.LongitudinalTermsText = LongitudinalTermsText;
        editor.AnalysisMode.RequestedModeCountText = RequestedModeCountText;
        editor.AnalysisMode.IncludeClusterCompletion = IncludeClusterCompletion;
        editor.AnalysisMode.NormalizedResidualToleranceText = NormalizedResidualToleranceText;
        editor.AnalysisMode.SymmetryToleranceText = SymmetryToleranceText;
        editor.AnalysisMode.PositiveEigenvalueFloorText = PositiveEigenvalueFloorText;

        // Case metadata
        editor.CaseId = CaseId;
        editor.CaseOrigin = CaseOrigin;
        editor.InputSource = InputSource;
        editor.RestoreK2LoadingDraft(K2Loading);
    }
}
