using System.Text.Json;
using Animusphere.Cufsm.Classification;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;
using Animusphere.Desktop.Editor;
using MathNet.Numerics.LinearAlgebra.Double;

namespace Animusphere.Desktop.Bootstrap;

internal static class R33Check
{
    public static int Main(string[] args)
    {
        if (args.FirstOrDefault() == "--worker") return Program.Main(args);
        var pilot = new CfsmPilotDecompositionService(args[0]);
        var service = new InternalFsmAnalysisService(new WindowsG3Backend());
        var material = MaterialDefinition.CreateDefaultSteel();
        var report = new List<object>();
        foreach (string file in Directory.GetFiles(args[0], "*.json").Order())
        {
            using var document = JsonDocument.Parse(File.ReadAllBytes(file));
            var station = document.RootElement;
            string name = station.GetProperty("id").GetString()!;
            int subdivisions = station.GetProperty("subdivisions").GetInt32();
            var mesh = SectionMeshBuilder.BuildMesh(SectionDefinition.FromPreset("channel", "C",
                new LippedChannelSectionParameters(100, 60, 12, 0.8, material.Id, straightSubdivisions: subdivisions))).Value!;
            var load = name == "bending" ?
                new FsmLoadingRequest(FsmLoadCase.PureBending, FsmLoadingPath.Proportional, CoordinateAxis.SectionHorizontalX, 1, null, null) :
                new FsmLoadingRequest(FsmLoadCase.PureCompression, FsmLoadingPath.Proportional, null, 0, null, null);
            var loading = service.PrepareLoading(mesh, load).Value!.VariableLoading;
            double a = station.GetProperty("length").GetDouble();
            var sweep = new SignatureSweepSpecification([40, a]);
            var precision = new SolverPrecisionOptions(requestedModeCount: 3);
            var hash = EditorInputFingerprint.Compute(name, CaseOriginKind.Derived, material, mesh, loading,
                AnalysisType.SignatureCurve, sweep, null, precision, "R33", null);
            var input = AnalysisInput.CreateSignatureSweep(name, CaseOriginKind.Derived, material, mesh, loading,
                sweep, precision, "R33", hash);
            var response = service.Run(input, null, default);
            var result = response.Result ?? throw new InvalidDataException(JsonSerializer.Serialize(response.Diagnostics));
            int index = result.Points.ToList().FindIndex(p => p.LengthMm == a);
            var point = result.Points[index];
            var comparisons = new List<object>();
            var guards = new Dictionary<string, string>();
            CfsmDecompositionResult Project(AnalysisResult run, int mode = 1) =>
                pilot.DecomposeAsync(new(input, run, index, mode), default).Result;
            AnalysisResult Replace(LengthAnalysisPointResult change) => result with
            { Points = result.Points.Select((p, i) => i == index ? change : p).ToArray() };
            void Reject(string test, AnalysisResult run)
            {
                var rejected = Project(run);
                if (rejected.Status == CfsmDecompositionStatus.Available || rejected.Evidence != null ||
                    rejected.Contributions.Count != 0 || rejected.Diagnostics.Count == 0)
                    throw new InvalidDataException(test);
                guards.Add(test, rejected.Diagnostics[0].Code);
            }
            var K = DenseMatrix.OfRowArrays(station.GetProperty("elastic").Deserialize<double[][]>()!);
            var G = DenseMatrix.OfRowArrays(station.GetProperty("geometric").Deserialize<double[][]>()!);
            foreach (var mode in point.Modes.Take(3))
            {
                var projection = Project(result, mode.ModeIndex);
                if (projection.Evidence is not { } evidence)
                    throw new InvalidDataException(name + "/" + mode.ModeIndex + JsonSerializer.Serialize(projection.Diagnostics));
                var expected = projection.OriginalModeNumbers.Count > 1 ? station.GetProperty("clusterPercent") :
                    station.GetProperty("percent")[mode.ModeIndex - 1];
                var percent = projection.Contributions.Select(g => g.ParticipationPercent).ToArray();
                var v = DenseVector.OfArray(mode.RawEigenvector.ToArray());
                double lambda = mode.LoadFactorLambda;
                var originalResidual = (K*v-lambda*(G*v)).L2Norm()/((K.FrobeniusNorm()+lambda*G.FrobeniusNorm())*v.L2Norm());
                comparisons.Add(new { mode.ModeIndex, projection.ClusterId, members = projection.OriginalModeNumbers, lambda,
                    vector = mode.RawEigenvector, percent, expected = expected.Deserialize<double[]>(),
                    maxPercentagePointError = percent.Zip(expected.Deserialize<double[]>()!, (x,y) => Math.Abs(x-y)).Max(),
                    relativeRootError = Math.Abs(lambda/station.GetProperty("roots")[mode.ModeIndex-1].GetDouble()-1),
                    originalResidual, evidence.MaximumSubspaceAngleRadians, evidence.RelativeReconstructionResidual });
                if (projection.OriginalModeNumbers.Count > 1 && projection.Contributions.Any(c => c.ComponentVector.HasValue))
                    throw new InvalidDataException("Cluster exposed arbitrary component basis");
            }
            if (comparisons.Count != 3) throw new InvalidDataException(name + " incomplete: " + JsonSerializer.Serialize(point.Diagnostics));
            Reject("wrong-input", result with { Manifest = result.Manifest with { InputHash = "different" } });
            Reject("wrong-source", result with { Manifest = result.Manifest with { SolverBackendVersion = "other" } });
            Reject("uncertified", Replace(point with { BucklingStatus = FsmBucklingPointStatus.Uncertified }));
            Reject("duplicate", Replace(point with { Modes = point.Modes.Append(point.Modes[0]).ToArray() }));
            Reject("reordered-lengths", result with { Points = result.Points.Reverse().ToArray() });
            Reject("wrong-boundary", Replace(point with { EndCondition = EndConditionKind.ClampedClamped }));
            var missing = pilot.DecomposeAsync(new(input, result, 0, 1), default).Result;
            if (missing.Status != CfsmDecompositionStatus.NotSupported || missing.Contributions.Count != 0)
                throw new InvalidDataException("Unexpected reference at 40 mm");
            guards.Add("unreferenced-length", missing.Diagnostics.Single().Code);
            if (name == "axial-cluster")
            {
                if (!Project(result).OriginalModeNumbers.SequenceEqual([1,2])) throw new InvalidDataException("Incomplete crossing");
                Reject("cut-cluster", Replace(point with { Modes = point.Modes.Where(p => p.ModeIndex != 2).ToArray() }));
                var modes = point.Modes.ToArray();
                var second = modes[1];
                modes[1] = new(second.ModeIndex, second.LoadFactorLambda, second.CriticalAxialForceN,
                    second.CriticalMomentXMxNmm, second.CriticalMomentZMzNmm, modes[0].RawEigenvector.Span, second.DofMap,
                    second.NormalizationRule, second.PreNormalizationScale, second.NormalizedResidual, second.ClusterId, second.Classification);
                Reject("rank-loss", Replace(point with { Modes = modes }));
            }
            report.Add(new { name, index, a, hash, result.Manifest, comparisons, guards });
        }
        File.WriteAllText(args[1], JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented=true }));
        return 0;
    }
}
