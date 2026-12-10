using Animusphere.Cufsm.Contracts;

namespace Animusphere.Desktop.Workspace;

internal static class K2R32ProductCases
{
    internal const int MaximumHalfWavelengthMm = 40000;
    internal const string Scope = "K2-R3.2 Windows x64 qualification specimens only, S-S m=1";
    internal sealed record Case(string Id, FsmLoadCase Load, FsmLoadingPath Path, double AxialForce,
        double ReferenceMoment, IReadOnlyList<double> Lengths);

    internal static IReadOnlyList<Case> All { get; } = Build();

    internal static bool IsQualification(AnalysisResult result) => result.Manifest.ApplicableScope == Scope;

    internal static bool Matches(string caseId, IReadOnlyList<double> lengths) =>
        All.Any(c => c.Id == caseId && c.Lengths.SequenceEqual(lengths));

    private static IReadOnlyList<Case> Build()
    {
        (string Name, FsmLoadCase Load, FsmLoadingPath Path, double N, double M)[] loads =
        [
            ("axial", FsmLoadCase.PureCompression, FsmLoadingPath.Proportional, 0, 1),
            ("bending", FsmLoadCase.PureBending, FsmLoadingPath.Proportional, 0, 1),
            ("fixed-compression", FsmLoadCase.CompressionBending, FsmLoadingPath.FixedAxialForce, 500, 1),
            ("fixed-tension", FsmLoadCase.TensionBending, FsmLoadingPath.FixedAxialForce, -500, 1),
            ("prop-compression", FsmLoadCase.CompressionBending, FsmLoadingPath.Proportional, 500, 100000),
            ("prop-tension", FsmLoadCase.TensionBending, FsmLoadingPath.Proportional, -500, 100000)
        ];
        var cases = new List<Case>();
        foreach (var load in loads)
        {
            Add("before", 9000, 10000, 3);
            Add("20k", 10000, 20000, 17);
            Add("40k", 20000, MaximumHalfWavelengthMm, 17);
            if (load.Name is "axial" or "bending")
                Add("tail", 20000, Math.Sqrt(800000000), 9);
            if (load.Name == "axial")
            {
                Add("crossing", 14500, 14660, 33);
                Add("torsion", 3000, 9000, 33);
            }
            if (load.Name == "bending")
            {
                Add("baseline", 3000, 10000, 25);
                Add("valley", 54, 58, 25);
                Add("budget", 40, 10000, 25);
            }

            void Add(string band, double min, double max, int count) =>
                cases.Add(new(load.Name + "-" + band, load.Load, load.Path, load.N, load.M,
                    Array.AsReadOnly(Enumerable.Range(0, count)
                        .Select(i => i == count - 1 ? max : min * Math.Pow(max / min, i / (count - 1.0)))
                        .ToArray())));
        }
        return cases.AsReadOnly();
    }
}
