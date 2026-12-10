using System.Globalization;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Workspace;

namespace Animusphere.Desktop.Batch;

internal readonly record struct BatchRange(double First, double Last, int Count)
{
    public IReadOnlyList<double> Expand() => BatchInputRange.LinearMillimeters(First, Last, Count);
}

internal sealed record BatchMemberGroup(string Label, BatchAnalysisRequest Request);

internal sealed class BatchMemberQueue(IInternalFsmLoadingPreviewService? loadingPreview)
{
    // Bound the number of frozen inputs and retained modal results in an interactive session.
    internal const int MaximumCases = 24;
    private readonly List<BatchMemberGroup> _groups = [];
    private int _nextGroup = 1;

    public IReadOnlyList<BatchMemberGroup> Groups => _groups;
    public int Count => _groups.Sum(group => group.Request.Cases.Count);

    public void Add(EditorDraftSnapshot draft, BatchRange thickness, BatchRange length)
    {
        _groups.Add(FreezeGroup(draft, thickness, length, _nextGroup++));
    }

    public void Remove(int index) => _groups.RemoveAt(index);

    public BatchAnalysisRequest FreezeRequest() =>
        new(_groups.SelectMany(group => group.Request.Cases).ToArray());

    public void AddVerificationExample()
    {
        var sample = EditorDraftSnapshot.CreateCanonicalDefault() with
        {
            MemberEndCondition = EndConditionKind.SimplySupportedClamped,
            LongitudinalTermsText = "1, 2, 3",
            RequestedModeCountText = "3",
            StraightSubdivisionsText = "3",
            CornerSubdivisionsText = "2",
            K2Loading = new K2LoadingDraftState(true, FsmLoadCase.PureCompression, FsmLoadingPath.Proportional,
                null, 0, null, string.Empty, string.Empty, string.Empty)
        };
        var lipped = sample with
        {
            CaseId = "C-121x81x15.5",
            SelectedPreset = PresetSectionKind.LippedChannel,
            SectionId = "batch-example-lipped-c",
            SectionName = "C 121 × 81 × 15.5",
            PrimaryHeightOrSideText = "121",
            SecondaryWidthText = "81",
            LipLengthText = "15.5",
            CornerRadiusText = "0"
        };
        var lengths = new BatchRange(600, 1800, 3);
        var groups = new[]
        {
            FreezeGroup(lipped, new BatchRange(1, 1.25, 2), lengths, _nextGroup),
            FreezeGroup(sample with { CaseId = "ST170-R40" }, new BatchRange(4, 4, 1), lengths, _nextGroup + 1)
        };
        _groups.AddRange(groups);
        _nextGroup += groups.Length;
    }

    private BatchMemberGroup FreezeGroup(EditorDraftSnapshot draft, BatchRange thicknessRange,
        BatchRange lengthRange, int group)
    {
        var thicknesses = thicknessRange.Expand();
        var lengths = lengthRange.Expand();
        var editor = new DesktopEditorViewModel(new MaterialEditorViewModel(), new PresetSectionEditorViewModel(),
            new LoadingEditorViewModel(null, loadingPreview),
            new AnalysisModeEditorViewModel(), new EditorResultStateTracker());
        double? lastThickness = null;
        var request = BatchInputRange.Members(thicknesses, lengths, (thickness, length) =>
        {
            if (lastThickness != thickness)
            {
                (draft with
                {
                    ThicknessText = Number(EditorUnitConverter.FromCanonicalLengthMm(thickness, draft.SectionLengthUnit)),
                    MemberLengthUnit = LengthDisplayUnit.Millimeter,
                    MemberLengthText = Number(length)
                }).ApplyTo(editor);
                lastThickness = thickness;
            }

            editor.CaseId = $"{group:D2}/{draft.CaseId}/t={Number(thickness)}/L={Number(length)}";
            editor.AnalysisMode.MemberLengthText = Number(length);
            var validation = editor.ValidateAndFreeze();
            if (!validation.IsValid || validation.FrozenSnapshot is not { } snapshot)
            {
                string reason = string.Join(" | ", validation.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)
                    .Select(d => $"{d.Code} · {d.Reason}"));
                throw new InvalidDataException($"{editor.CaseId} · {reason}");
            }

            return snapshot.AnalysisInput;
        });
        string label = $"{group:D2} · {draft.SectionName} ({draft.CaseId}) · " +
            $"t {RangeLabel(thicknessRange)} mm · L {RangeLabel(lengthRange)} mm · " +
            $"{draft.MemberEndCondition} · m {draft.LongitudinalTermsText} · {draft.K2Loading?.LoadCase.ToString() ?? draft.SelectedLoadingKind.ToString()}";
        return new BatchMemberGroup(label, request);
    }

    internal static string Number(double value) => value.ToString("R", CultureInfo.InvariantCulture);

    private static string RangeLabel(BatchRange range) => range.Count == 1 ? Number(range.First)
        : $"{Number(range.First)}–{Number(range.Last)} ({range.Count})";
}
