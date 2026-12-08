using System.Globalization;
using System.Text.Json;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Desktop.Curves;
using Animusphere.Desktop.Curves.Model;
using Animusphere.Desktop.Editor;
using Animusphere.Desktop.Storage;
using Animusphere.Desktop.Workspace;
using Microsoft.Extensions.DependencyInjection;

namespace Animusphere.Desktop.Bootstrap;

internal static class K2R3SignatureCheck
{
    private sealed record ReferencePoint(double A, double Lambda, double SigmaCrMpa, double MomentCrNmm, double[] Mode);
    private sealed record ReferenceSweep(string Pin, int AxisIndex, double ReferenceMomentNmm,
        double[] ReferenceStress, ReferencePoint[] Coarse, ReferencePoint[] Refined, ReferencePoint[] Confirm,
        ReferencePoint[] Second, ReferencePoint[] SecondConfirm);

    internal static int Run(string referenceFile, string output)
    {
        Directory.CreateDirectory(output);
        try
        {
            var reference = JsonSerializer.Deserialize<ReferenceSweep>(File.ReadAllText(referenceFile),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                ?? throw new InvalidDataException("Missing independent CUFSM reference.");
            Verify(reference, output);
            return 0;
        }
        catch (Exception error)
        {
            File.WriteAllText(Path.Combine(output, "failure.txt"), error.ToString());
            return 2;
        }
    }

    private static void Verify(ReferenceSweep reference, string output)
    {
        Require(reference.Pin == ContractMetadata.PinnedUpstreamCommit && reference.AxisIndex == 2,
            "Independent CUFSM commit and Mx loading");
        var collection = new ServiceCollection();
        DesktopCompositionRoot.ConfigureServices(collection);
        collection.AddSingleton(new ProjectStorageOptions { RecentFilesDirectory = Path.Combine(output, "recent") });
        using var services = collection.BuildServiceProvider();
        var workspace = services.GetRequiredService<IActiveProjectWorkspace>();
        var editor = services.GetRequiredService<DesktopEditorViewModel>();
        var service = services.GetRequiredService<IInternalFsmAnalysisService>();
        var curves = services.GetRequiredService<CurveWorkspaceViewModel>();
        ConfigurePreset(editor);
        var stages = new[] { ("coarse", reference.Coarse), ("refined", reference.Refined), ("confirm", reference.Confirm),
            ("second", reference.Second), ("second-confirm", reference.SecondConfirm) };
        var report = stages.Select(stage => VerifySweep(stage.Item1, stage.Item2)).ToArray();
        File.WriteAllText(Path.Combine(output, "signature-comparison.json"), JsonSerializer.Serialize(report,
            new JsonSerializerOptions { WriteIndented = true }));

        object VerifySweep(string name, ReferencePoint[] expected)
        {
            editor.AnalysisMode.HalfWavelengthsText = string.Join(", ", expected.Select(p => p.A.ToString("R", CultureInfo.InvariantCulture)));
            var input = editor.ValidateAndFreeze().FrozenSnapshot?.AnalysisInput
                ?? throw new InvalidDataException("Unable to freeze " + name);
            var token = workspace.BeginAsyncOperation(name);
            var response = service.RunSingleAnalysisAsync(input).GetAwaiter().GetResult();
            Require(response.IsSuccess && workspace.TryPublishInternalResult(token, input, response).IsSuccess, name + " publication");
            var result = response.Result!;
            var dataset = curves.Dataset!;
            var signature = dataset.SignatureSeries.Single().Samples;
            Require(curves.LogX && curves.SignatureOnly &&
                curves.ActiveVerticalAxis == CurveVerticalAxisKind.CriticalMomentMagnitudeKnm &&
                signature.Count == expected.Length, name + " plotted curve and default axis");
            var stress = result.ReferenceStress!;
            Require(RelativeError(stress.ReferenceMomentXMxNmm, reference.ReferenceMomentNmm) <= 1e-12 &&
                stress.NodalStresses.Zip(reference.ReferenceStress).All(pair =>
                    Math.Abs(pair.First.LongitudinalStressMpa - pair.Second) <= 1e-12), name + " reference stress and signs");
            var points = expected.Select((referencePoint, i) =>
            {
                var sample = signature[i];
                var mode = result.Points[i].Modes.MinBy(m => m.LoadFactorLambda)!;
                double mac = Mac(mode.RawEigenvector.Span, referencePoint.Mode);
                double lambdaError = RelativeError(mode.LoadFactorLambda, referencePoint.Lambda);
                double stressError = RelativeError(sample.CriticalCompressiveStressMpa!.Value, referencePoint.SigmaCrMpa);
                double momentError = RelativeError(mode.CriticalMomentXMxNmm, referencePoint.MomentCrNmm);
                Require(sample.IsValid && sample.OriginalLengthIndex == i && sample.OriginalModeNumber == mode.ModeIndex &&
                    sample.LoadFactor == mode.LoadFactorLambda && sample.LengthMm == referencePoint.A &&
                    lambdaError <= 1e-3 && stressError <= 1e-3 && momentError <= 1e-3 &&
                    mode.NormalizedResidual <= 1e-8 && referencePoint.Mode.Length == mode.RawEigenvector.Length && mac >= .999,
                    name + " eigenpair at " + referencePoint.A.ToString("R", CultureInfo.InvariantCulture));
                return new
                {
                    a = sample.LengthMm, lambda = mode.LoadFactorLambda, sigmaCrMpa = sample.CriticalCompressiveStressMpa,
                    momentCrNmm = mode.CriticalMomentXMxNmm, modeIndex = mode.ModeIndex, mode.NormalizedResidual,
                    lambdaError, stressError, momentError, mac
                };
            }).ToArray();
            var minima = CurveLocalMinimumFinder.Find(dataset, CurveVerticalAxisKind.CriticalCompressiveStressMpa, signatureOnly: true);
            var valley = minima.MinBy(v => v.LoadFactor) ?? throw new InvalidDataException("No sampled valley: " + name);
            curves.PlotCriticalStressAxis = true;
            Require(curves.ActiveVerticalAxis == CurveVerticalAxisKind.CriticalCompressiveStressMpa, "Stress axis");
            Require(curves.TrySelectByOriginalIndices(valley.OriginalLengthIndex, valley.OriginalModeNumber) &&
                workspace.TryResolveSelectedEigenpair().Value?.Mode.ModeIndex == valley.OriginalModeNumber, "Valley eigenpair binding");
            curves.PlotLoadFactorAxis = true;
            Require(curves.ActiveVerticalAxis == CurveVerticalAxisKind.LoadFactor && curves.HasSelection, "Lambda axis retains selection");
            return new { name, result.Manifest, points, minima, valley = points[valley.OriginalLengthIndex] };
        }
    }

    internal static void ConfigurePreset(DesktopEditorViewModel editor)
    {
        editor.SwitchToOpenPresetCommand.Execute(null);
        editor.Section.SelectedPreset = PresetSectionKind.LippedChannel;
        editor.Section.PrimaryHeightOrSideText = "100";
        editor.Section.SecondaryWidthText = "60";
        editor.Section.LipLengthText = "12";
        editor.Section.ThicknessText = "0.8";
        editor.Section.CornerRadiusText = "0";
        editor.Section.StraightSubdivisionsText = "3";
        editor.AnalysisMode.SelectedAnalysisType = AnalysisType.SignatureCurve;
        editor.Loading.UseK2LoadCaseMode = true;
        editor.Loading.SelectedLoadCase = FsmLoadCase.PureBending;
        editor.Loading.SelectedBendingAxis = CoordinateAxis.SectionHorizontalX;
        editor.Loading.BendingDirection = 1;
    }

    private static double RelativeError(double observed, double expected) => Math.Abs(observed / expected - 1);

    private static double Mac(ReadOnlySpan<double> left, ReadOnlySpan<double> right)
    {
        if (left.Length != right.Length)
            return 0;
        double dot = 0, leftNorm = 0, rightNorm = 0;
        for (int i = 0; i < left.Length; i++)
        {
            dot += left[i] * right[i];
            leftNorm += left[i] * left[i];
            rightNorm += right[i] * right[i];
        }
        return dot * dot / (leftNorm * rightNorm);
    }

    private static void Require(bool condition, string detail)
    {
        if (!condition)
            throw new InvalidDataException(detail);
    }
}
