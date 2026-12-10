using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Geometry;

namespace Animusphere.Cufsm.Analysis;

/// <summary>Discrete same-mesh qualification for the internal S-S, m=1 path.</summary>
public static class St170VerificationDomain
{
    private static readonly double[] Lengths = Enumerable.Range(0, 17)
        .Select(i => 40 * Math.Pow(250, i / 16.0)).ToArray();

    public static bool Matches(AnalysisInput input)
    {
        var mesh = input.Mesh;
        if (mesh.SourceKind != SectionGeometrySourceKind.PresetTemplate ||
            mesh.TopologyKind != SectionTopologyKind.ClosedSingleLoop ||
            mesh.Strips.Count is not (12 or 13) || mesh.Nodes.Count != mesh.Strips.Count ||
            input.Precision != new SolverPrecisionOptions() || input.FixedAxialForceN.HasValue ||
            input.AnalysisType != AnalysisType.SignatureCurve || input.SignatureSweep is not { } sweep ||
            input.Loading.CentroidalLoading is not { AxialForceN: 0, MomentXMxNmm: > 0, MomentZMzNmm: 0 } ||
            !MatchesSamples(sweep.HalfWavelengthsMm))
            return false;

        double t = mesh.Strips[0].ThicknessMm;
        if (t is not (2 or 4 or 6)) return false;
        var preset = RoundedCornerSquareTubeParameters.CreateStandardSt170((int)(10 * t), input.Material.Id, 1, 2);
        if (mesh.Strips.Count == 13)
            preset = preset with { RegionSubdivisions = new Dictionary<string, int> { ["flat-top"] = 2 } };

        var expected = SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset(mesh.SectionId, "ST170", preset)).Value;
        return expected is not null && mesh.TemplateVersion == expected.TemplateVersion &&
            mesh.ContentHash == expected.ContentHash && mesh.Nodes.SequenceEqual(expected.Nodes) &&
            mesh.Strips.SequenceEqual(expected.Strips);
    }
    private static bool MatchesSamples(IReadOnlyList<double> lengths)
    {
        // The editor writes G12 decimal lengths when generating a logarithmic grid.
        int previous = -1;
        foreach (double length in lengths)
        {
            int index = Array.FindIndex(Lengths, sample => Math.Abs(sample - length) <= 5e-12 * sample);
            if (index <= previous) return false;
            previous = index;
        }
        return lengths.Count >= 2;
    }
}
