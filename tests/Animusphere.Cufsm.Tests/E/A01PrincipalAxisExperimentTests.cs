using System.Text.Json;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Loading;
using Animusphere.Cufsm.Section;
using Xunit;

namespace Animusphere.Cufsm.Tests.E;

/// <summary>
/// Verifies that production loading strictly keeps M11/M22 locked pending A-01 approval,
/// and independently reproduces all upstream A-01 experimental comparisons (helpers/stresgen.m vs analysis/stresgen.m,
/// rad-vs-deg unit bug, restrained unsymm=0 vs unrestrained unsymm=1, and MxxtoM11 roundtrip) strictly inside tests.
/// </summary>
public sealed class A01PrincipalAxisExperimentTests
{
    [Fact]
    public void ProductionLoadingApi_MustKeepM11M22LockedPendingA01Approval()
    {
        Assert.Equal(
            PrincipalAxisMomentVerificationStatus.UnverifiedPendingA01,
            CoordinateSystemConvention.CanonicalCufsm.PrincipalAxisMomentStatus);

        using JsonDocument doc = FrozenFixtureBenchmarkTests.LoadFixtureJson("derived_asymmetric_z_a01", "a01_report.json");
        SectionMesh asymMesh = FrozenFixtureBenchmarkTests.BuildMeshFromJson(
            "asym-z-lock-check",
            doc.RootElement.GetProperty("node"),
            doc.RootElement.GetProperty("elem"),
            SectionTopologyKind.Open,
            1.0);
        SectionPropertiesResult props = SectionPropertiesCalculator.ComputeProperties(asymMesh).Value!;

        var principalLoad = LoadingDefinition.FromCentroidalResultants(
            id: "locked-m11-attempt",
            centroidalLoading: new CentroidalLoadingInput(0.0, 1e6, 0.0, MomentAxisConvention.PrincipalAxes),
            source: "A-01 lock check");

        // Both overloads of production ReferenceStressBuilder MUST refuse PrincipalAxes.
        OperationResult<ReferenceStressResult> directRes = ReferenceStressBuilder.BuildReferenceStress(asymMesh, principalLoad);
        Assert.Equal(ExecutionStatus.Failed, directRes.Status);
        Assert.Null(directRes.Value);
        Assert.Contains(directRes.Diagnostics, d => d.Code == LoadingDiagnosticCodes.PrincipalAxisLockedA01);

        OperationResult<ReferenceStressResult> precomputedRes = ReferenceStressBuilder.BuildReferenceStress(asymMesh, principalLoad, props);
        Assert.Equal(ExecutionStatus.Failed, precomputedRes.Status);
        Assert.Null(precomputedRes.Value);
        Assert.Contains(precomputedRes.Diagnostics, d => d.Code == LoadingDiagnosticCodes.PrincipalAxisLockedA01);

        // AnalysisInput contract guard MUST also keep rejecting PrincipalAxes.
        MaterialDefinition steel = MaterialDefinition.CreateDefaultSteel("100");
        Assert.Throws<NotSupportedException>(() =>
            AnalysisInput.CreateSignatureSweep("a01-guard", CaseOriginKind.Derived, steel, asymMesh, principalLoad, new SignatureSweepSpecification([100.0])));
    }

    [Fact]
    public void ExperimentalA01Comparison_ReproducesHelpersVsAnalysisSignConflictRadBugRestrainedAndRoundtrip()
    {
        using JsonDocument doc = FrozenFixtureBenchmarkTests.LoadFixtureJson("derived_asymmetric_z_a01", "a01_report.json");
        JsonElement root = doc.RootElement;
        JsonElement scenarios = root.GetProperty("scenarios");

        SectionMesh mesh = FrozenFixtureBenchmarkTests.BuildMeshFromJson(
            "asym-z-experiment",
            root.GetProperty("node"),
            root.GetProperty("elem"),
            SectionTopologyKind.Open,
            1.0);
        SectionPropertiesResult props = SectionPropertiesCalculator.ComputeProperties(mesh).Value!;
        var thetaRad = new AngleRad(props.PrincipalAxisAngleRad.Value!.Value);
        double thetaDeg = thetaRad.ToDegrees();

        // 1) helpers/stresgen.m (+M11) vs analysis/stresgen.m (-M11) on M11 = +1e6 N*mm.
        double[] helpersM11 = EvaluateExperimentalPrincipalStress(mesh, props, thetaRad, m11: 1e6, m22: 0.0, negateM11LikeAnalysis: false);
        double[] analysisM11 = EvaluateExperimentalPrincipalStress(mesh, props, thetaRad, m11: 1e6, m22: 0.0, negateM11LikeAnalysis: true);

        AssertVectorClose(FrozenFixtureBenchmarkTests.ReadDoubleArray(FrozenFixtureBenchmarkTests.FindScenario(scenarios, "principal_M11_deg_helpers").GetProperty("nodalStresses")), helpersM11, 1e-11);
        AssertVectorClose(FrozenFixtureBenchmarkTests.ReadDoubleArray(FrozenFixtureBenchmarkTests.FindScenario(scenarios, "principal_M11_deg_analysis").GetProperty("nodalStresses")), analysisM11, 1e-11);

        double maxDiffM11 = helpersM11.Zip(analysisM11, (a, b) => Math.Abs(a - b)).Max();
        double maxSumM11 = helpersM11.Zip(analysisM11, (a, b) => Math.Abs(a + b)).Max();
        Assert.Equal(45.57155807365497, maxDiffM11, precision: 9); // 2 * 22.785779036827485 MPa
        Assert.True(maxSumM11 < 1e-13, "helpers/stresgen and analysis/stresgen M11 stresses are exact negatives.");

        (double hM11Back, double hM22Back) = BackCalculatePrincipalMoments(mesh, props, thetaRad, helpersM11);
        (double aM11Back, double aM22Back) = BackCalculatePrincipalMoments(mesh, props, thetaRad, analysisM11);
        FrozenFixtureBenchmarkTests.AssertRelClose(+1e6, hM11Back, 1e-13);
        Assert.True(Math.Abs(hM22Back) < 1e-7);
        FrozenFixtureBenchmarkTests.AssertRelClose(-1e6, aM11Back, 1e-13); // analysis/stresgen flips sign (-200% error)!
        Assert.True(Math.Abs(aM22Back) < 1e-7);

        // 2) M22 = +1e6 N*mm: helpers and analysis agree.
        double[] helpersM22 = EvaluateExperimentalPrincipalStress(mesh, props, thetaRad, m11: 0.0, m22: 1e6, negateM11LikeAnalysis: false);
        AssertVectorClose(FrozenFixtureBenchmarkTests.ReadDoubleArray(FrozenFixtureBenchmarkTests.FindScenario(scenarios, "principal_M22_deg_helpers").GetProperty("nodalStresses")), helpersM22, 1e-11);
        AssertVectorClose(FrozenFixtureBenchmarkTests.ReadDoubleArray(FrozenFixtureBenchmarkTests.FindScenario(scenarios, "principal_M22_deg_analysis").GetProperty("nodalStresses")), helpersM22, 1e-11);
        (double m11OnM22, double m22OnM22) = BackCalculatePrincipalMoments(mesh, props, thetaRad, helpersM22);
        Assert.True(Math.Abs(m11OnM22) < 1e-7);
        FrozenFixtureBenchmarkTests.AssertRelClose(+1e6, m22OnM22, 1e-13);

        // 3) Upstream rad-as-deg defect simulation (plasticbuild.m:73,80 passes raw thetaRad where degrees are expected).
        var bugAngleRad = AngleRad.FromDegrees(thetaRad.Value); // raw radians misread as degrees!
        double[] rawRadBugStresses = EvaluateExperimentalPrincipalStress(mesh, props, bugAngleRad, m11: 1e6, m22: 0.0, negateM11LikeAnalysis: false);
        AssertVectorClose(FrozenFixtureBenchmarkTests.ReadDoubleArray(FrozenFixtureBenchmarkTests.FindScenario(scenarios, "principal_M11_rawRad_helpers").GetProperty("nodalStresses")), rawRadBugStresses, 1e-11);

        (double bugM11Back, double bugM22Back) = BackCalculatePrincipalMoments(mesh, props, thetaRad, rawRadBugStresses);
        FrozenFixtureBenchmarkTests.AssertRelClose(946_433.37686422991, bugM11Back, 1e-11); // -5.36% loss
        FrozenFixtureBenchmarkTests.AssertRelClose(23_490.388182235249, bugM22Back, 1e-11); // spurious M22 coupling

        // 4) Unrestrained centroidal Mxx = +1e6 -> MxxtoM11 -> (M11, M22) -> principal stress roundtrip:
        //    helpers/stresgen closes to machine precision; analysis/stresgen breaks moment equilibrium completely!
        double c = Math.Cos(thetaRad.Value);
        double s = Math.Sin(thetaRad.Value);
        // Unrestrained Gi = [cos(th) sin(th); -sin(th) cos(th)], Mxx = +1e6, Mzz = 0
        double mappedM11 = c * 1e6;
        double mappedM22 = -s * 1e6;
        JsonElement expectedMap = root.GetProperty("mxxToM11Unrestrained");
        FrozenFixtureBenchmarkTests.AssertRelClose(expectedMap.GetProperty("M11").GetDouble(), mappedM11, 1e-13);
        FrozenFixtureBenchmarkTests.AssertRelClose(expectedMap.GetProperty("M22").GetDouble(), mappedM22, 1e-13);

        double[] centroidalMxxStresses = ReferenceStressBuilder.BuildReferenceStress(
            mesh, LoadingDefinition.FromCentroidalResultants("mxx-ref", new(0.0, 1e6, 0.0), "test"), props)
            .Value!.NodalStresses.Select(e => e.LongitudinalStressMpa).ToArray();

        double[] roundtripHelpers = EvaluateExperimentalPrincipalStress(mesh, props, thetaRad, mappedM11, mappedM22, negateM11LikeAnalysis: false);
        double[] roundtripAnalysis = EvaluateExperimentalPrincipalStress(mesh, props, thetaRad, mappedM11, mappedM22, negateM11LikeAnalysis: true);

        double helpersRoundtripMaxDiff = centroidalMxxStresses.Zip(roundtripHelpers, (a, b) => Math.Abs(a - b)).Max();
        double analysisRoundtripMaxDiff = centroidalMxxStresses.Zip(roundtripAnalysis, (a, b) => Math.Abs(a - b)).Max();
        Assert.True(helpersRoundtripMaxDiff < 1e-12, $"helpers/stresgen roundtrip must close to machine precision (got {helpersRoundtripMaxDiff:E3}).");
        Assert.True(analysisRoundtripMaxDiff > 43.0, $"analysis/stresgen roundtrip breaks equilibrium (expected ~43.04 MPa, got {analysisRoundtripMaxDiff:F4}).");

        ResultantForceBackCalculation analysisRoundtripBack = ReferenceStressBuilder.BackCalculateResultants(
            mesh,
            mesh.Nodes.Select((n, idx) => new NodalStressEntry(n.Id, roundtripAnalysis[idx])).ToArray(),
            props.CentroidXMm,
            props.CentroidZMm);
        FrozenFixtureBenchmarkTests.AssertRelClose(-784_279.051087809, analysisRoundtripBack.MomentXMxNmm, 1e-8);
        FrozenFixtureBenchmarkTests.AssertRelClose(+620_408.229230037, analysisRoundtripBack.MomentZMzNmm, 1e-8);

        // 5) Restrained bending (unsymm = 0, dropping Ixz) on asymmetric Z induces non-zero parasitic Mz = -319,601.87 N*mm.
        double[] restrainedStresses = mesh.Nodes
            .Select(n => 1e6 * (n.ZMm - props.CentroidZMm) / props.IxxMm4)
            .ToArray();
        AssertVectorClose(FrozenFixtureBenchmarkTests.ReadDoubleArray(FrozenFixtureBenchmarkTests.FindScenario(scenarios, "centroidal_Mxx_restrained_helpers").GetProperty("nodalStresses")), restrainedStresses, 1e-11);
        ResultantForceBackCalculation restrainedBack = ReferenceStressBuilder.BackCalculateResultants(
            mesh,
            mesh.Nodes.Select((n, idx) => new NodalStressEntry(n.Id, restrainedStresses[idx])).ToArray(),
            props.CentroidXMm,
            props.CentroidZMm);
        FrozenFixtureBenchmarkTests.AssertRelClose(1e6, restrainedBack.MomentXMxNmm, 1e-12);
        FrozenFixtureBenchmarkTests.AssertRelClose(-319_601.86776779895, restrainedBack.MomentZMzNmm, 1e-11);

        // Sanity: thetaDeg matches frozen report.
        FrozenFixtureBenchmarkTests.AssertRelClose(-19.172975860717987, thetaDeg, 1e-12);
    }

    // TEST-ONLY experimental formula evaluator; never exposed in Animusphere.Cufsm.Loading while A-01 is pending.
    private static double[] EvaluateExperimentalPrincipalStress(
        SectionMesh mesh,
        SectionPropertiesResult props,
        AngleRad theta,
        double m11,
        double m22,
        bool negateM11LikeAnalysis)
    {
        double c = Math.Cos(theta.Value);
        double s = Math.Sin(theta.Value);
        double m11Sign = negateM11LikeAnalysis ? -1.0 : +1.0;

        var stresses = new double[mesh.Nodes.Count];
        for (int i = 0; i < mesh.Nodes.Count; i++)
        {
            double rx = mesh.Nodes[i].XMm - props.CentroidXMm;
            double rz = mesh.Nodes[i].ZMm - props.CentroidZMm;
            double x1 = (c * rx) + (s * rz);
            double z2 = (-s * rx) + (c * rz);
            stresses[i] = (m11Sign * m11 * z2 / props.PrincipalI1Mm4) - (m22 * x1 / props.PrincipalI2Mm4);
        }

        return stresses;
    }

    private static (double M11, double M22) BackCalculatePrincipalMoments(
        SectionMesh mesh,
        SectionPropertiesResult props,
        AngleRad theta,
        double[] nodalStresses)
    {
        double c = Math.Cos(theta.Value);
        double s = Math.Sin(theta.Value);
        double m11 = 0.0;
        double m22 = 0.0;

        foreach (SectionStrip strip in mesh.Strips)
        {
            int u = mesh.ExternalNodeIdToIndex[strip.StartNodeId];
            int v = mesh.ExternalNodeIdToIndex[strip.EndNodeId];
            SectionNode a = mesh.Nodes[u];
            SectionNode b = mesh.Nodes[v];
            double len = double.Hypot(b.XMm - a.XMm, b.ZMm - a.ZMm);
            double ai = len * strip.ThicknessMm;

            double rxa = a.XMm - props.CentroidXMm;
            double rza = a.ZMm - props.CentroidZMm;
            double rxb = b.XMm - props.CentroidXMm;
            double rzb = b.ZMm - props.CentroidZMm;

            double x1a = (c * rxa) + (s * rza);
            double z2a = (-s * rxa) + (c * rza);
            double x1b = (c * rxb) + (s * rzb);
            double z2b = (-s * rxb) + (c * rzb);

            double sa = nodalStresses[u];
            double sb = nodalStresses[v];

            m11 += ((((sa * z2a) + (sb * z2b)) / 3.0) + (((sa * z2b) + (sb * z2a)) / 6.0)) * ai;
            m22 -= ((((sa * x1a) + (sb * x1b)) / 3.0) + (((sa * x1b) + (sb * x1a)) / 6.0)) * ai;
        }

        return (m11, m22);
    }

    private static void AssertVectorClose(double[] expected, double[] actual, double absTol)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.True(
                Math.Abs(expected[i] - actual[i]) <= absTol,
                $"Index {i}: expected {expected[i]:R}, got {actual[i]:R}, diff={Math.Abs(expected[i] - actual[i]):E3}");
        }
    }
}
