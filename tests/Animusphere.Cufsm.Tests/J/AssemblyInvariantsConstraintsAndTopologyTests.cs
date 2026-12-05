using System.Reflection;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Elements;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Geometry;
using Animusphere.Cufsm.Loading;
using Animusphere.Cufsm.Longitudinal;
using Animusphere.Cufsm.MatrixAssembly;
using Xunit;

namespace Animusphere.Cufsm.Tests.J;

public sealed class AssemblyInvariantsConstraintsAndTopologyTests
{
    [Theory]
    [InlineData(EndConditionKind.SimplySupported, new[] { 1, 3, 5 })]
    [InlineData(EndConditionKind.ClampedClamped, new[] { 1, 3, 5 })]
    [InlineData(EndConditionKind.SimplySupportedClamped, new[] { 1, 2, 3 })]
    public void InclinedAsymmetricZSection_NodePermutationRelabelingAndStripReversal_AreExactInvariants(
        EndConditionKind bc,
        int[] terms)
    {
        MaterialDefinition steel = MaterialDefinition.CreateDefaultSteel("steel");

        // Asymmetric Z-section with inclined lips/flanges and nonzero Ixz
        SectionNode[] baseNodes =
        [
            new(101, -45.0, -55.0),
            new(205, -30.0, -70.0),
            new(309,   0.0, -70.0),
            new(412,   0.0,   0.0),
            new(518,   0.0,  70.0),
            new(627,  40.0,  70.0),
            new(733,  52.0,  50.0)
        ];

        SectionStrip[] baseStrips =
        [
            new(11, 101, 205, 2.5, steel.Id, "lip1"),
            new(22, 205, 309, 2.5, steel.Id, "flange1"),
            new(33, 309, 412, 2.5, steel.Id, "web1"),
            new(44, 412, 518, 2.5, steel.Id, "web2"),
            new(55, 518, 627, 2.5, steel.Id, "flange2"),
            new(66, 627, 733, 2.5, steel.Id, "lip2")
        ];

        var meshBase = new SectionMesh("z-base", SectionGeometrySourceKind.CustomManualMesh, SectionTopologyKind.Open, baseNodes, baseStrips);
        LoadingDefinition loading = LoadingDefinition.FromCentroidalResultants(
            "z-combined",
            new CentroidalLoadingInput(axialForceN: 25_000.0, momentXMxNmm: 1.2e6, momentZMzNmm: -0.45e6),
            "invariance-test");
        LongitudinalExpansionSpec exp = LongitudinalExpansionSpec.ForPhysicalMember(2400.0, bc, terms);

        AssembledSystemMatrices baseSys = GlobalMatrixAssembler.Assemble(meshBase, steel, loading, exp).Value!;

        // 1. Arbitrary external node ID relabeling (same ordering) -> bit-identical K and Kg
        int[] newIds = [9001, 42, 777, 8, 5555, 19, 31415];
        var idMap = new Dictionary<int, int>();
        for (int i = 0; i < baseNodes.Length; i++) idMap[baseNodes[i].Id] = newIds[i];

        var meshRelabeled = new SectionMesh(
            "z-relabeled",
            SectionGeometrySourceKind.CustomManualMesh,
            SectionTopologyKind.Open,
            baseNodes.Select(n => new SectionNode(idMap[n.Id], n.XMm, n.ZMm, n.DofFlags)).ToArray(),
            baseStrips.Select(s => new SectionStrip(s.Id + 100, idMap[s.StartNodeId], idMap[s.EndNodeId], s.ThicknessMm, s.MaterialId, s.RegionId)).ToArray());

        AssembledSystemMatrices relabeledSys = GlobalMatrixAssembler.Assemble(meshRelabeled, steel, loading, exp).Value!;
        Assert.Equal(baseSys.GlobalElasticStiffness.Values.ToArray(), relabeledSys.GlobalElasticStiffness.Values.ToArray());
        Assert.Equal(baseSys.GlobalGeometricStiffness.Values.ToArray(), relabeledSys.GlobalGeometricStiffness.Values.ToArray());

        // 2. Partial and full strip direction reversal -> identical global K and Kg
        SectionStrip[] mixedReversedStrips = baseStrips
            .Select((s, idx) => idx % 2 == 0
                ? new SectionStrip(s.Id, s.EndNodeId, s.StartNodeId, s.ThicknessMm, s.MaterialId, s.RegionId)
                : s)
            .ToArray();
        var meshReversed = new SectionMesh("z-rev", SectionGeometrySourceKind.CustomManualMesh, SectionTopologyKind.Open, baseNodes, mixedReversedStrips);
        AssembledSystemMatrices revSys = GlobalMatrixAssembler.Assemble(meshReversed, steel, loading, exp).Value!;

        AssertRelFroClose(baseSys.GlobalElasticStiffness, revSys.GlobalElasticStiffness, 1e-13);
        AssertRelFroClose(baseSys.GlobalGeometricStiffness, revSys.GlobalGeometricStiffness, 1e-13);

        // 3. Arbitrary node order permutation -> K_perm == P * K * P^T, Kg_perm == P * Kg * P^T
        int[] permOrder = [4, 1, 6, 0, 5, 2, 3];
        SectionNode[] permutedNodes = permOrder.Select(i => baseNodes[i]).ToArray();
        var meshPermuted = new SectionMesh("z-perm", SectionGeometrySourceKind.CustomManualMesh, SectionTopologyKind.Open, permutedNodes, baseStrips);
        AssembledSystemMatrices permSys = GlobalMatrixAssembler.Assemble(meshPermuted, steel, loading, exp).Value!;

        AssertPermutedMatrixEquivalence(baseSys, permSys, 1e-13);
    }

    [Theory]
    [InlineData(EndConditionKind.SimplySupported, new[] { 1 })]
    [InlineData(EndConditionKind.ClampedClamped, new[] { 1, 2, 3 })]
    [InlineData(EndConditionKind.SimplySupportedClamped, new[] { 1, 2, 3 })]
    public void ClosedRoundedSt170AndMultiCellBox_AssembleSymmetricallyAndPreserveReversalAndPermutation(
        EndConditionKind bc,
        int[] terms)
    {
        MaterialDefinition steel = MaterialDefinition.CreateDefaultSteel("steel-st170");
        RoundedCornerSquareTubeParameters st170Params = RoundedCornerSquareTubeParameters.CreateStandardSt170(
            thicknessTenthsMm: 40,
            materialId: steel.Id,
            straightSubdivisions: 2,
            cornerSubdivisions: 2);

        SectionMesh st170 = SectionMeshBuilder.BuildMesh(
            SectionDefinition.FromPreset("st170-t4", "ST170x170 R40 t=4mm", st170Params)).Value!;
        Assert.Equal(SectionTopologyKind.ClosedSingleLoop, st170.TopologyKind);
        Assert.NotEmpty(st170.CornerStripIds);

        LoadingDefinition pureBending = LoadingDefinition.FromCentroidalResultants(
            "st170-pb",
            new CentroidalLoadingInput(0.0, 1e6, 0.0),
            "st170-test");
        LongitudinalExpansionSpec exp = LongitudinalExpansionSpec.ForPhysicalMember(3000.0, bc, terms);

        AssembledSystemMatrices sys = GlobalMatrixAssembler.Assemble(st170, steel, pureBending, exp).Value!;
        Assert.True(sys.GlobalElasticSymmetry.RelativeFrobeniusAsymmetry < 1e-14);
        Assert.True(sys.GlobalGeometricSymmetry.RelativeFrobeniusAsymmetry < 1e-14);

        // Reverse every strip on the closed rounded loop (including all curved corner chords & closing strip)
        SectionStrip[] allReversed = st170.Strips
            .Select(s => new SectionStrip(s.Id, s.EndNodeId, s.StartNodeId, s.ThicknessMm, s.MaterialId, s.RegionId, s.RegionKind))
            .ToArray();
        var st170Rev = new SectionMesh("st170-rev", SectionGeometrySourceKind.CustomManualMesh, SectionTopologyKind.ClosedSingleLoop, st170.Nodes, allReversed);
        AssembledSystemMatrices revSys = GlobalMatrixAssembler.Assemble(st170Rev, steel, pureBending, exp).Value!;

        AssertRelFroClose(sys.GlobalElasticStiffness, revSys.GlobalElasticStiffness, 1e-13);
        AssertRelFroClose(sys.GlobalGeometricStiffness, revSys.GlobalGeometricStiffness, 1e-13);

        // Permute closed-loop nodes (cyclically + shuffled)
        SectionNode[] shuffledNodes = st170.Nodes.Reverse().ToArray();
        var st170Perm = new SectionMesh("st170-perm", SectionGeometrySourceKind.CustomManualMesh, SectionTopologyKind.ClosedSingleLoop, shuffledNodes, st170.Strips);
        AssembledSystemMatrices permSys = GlobalMatrixAssembler.Assemble(st170Perm, steel, pureBending, exp).Value!;
        AssertPermutedMatrixEquivalence(sys, permSys, 1e-13);
    }

    [Fact]
    public void MultiCellBranchedClosedSection_AssemblesAndSatisfiesReversalAndSymmetry()
    {
        MaterialDefinition steel = MaterialDefinition.CreateDefaultSteel("steel-mc");

        // Two-cell closed box with central interior web (nodes 2 and 5 have degree 3 => branched closed topology)
        SectionNode[] nodes =
        [
            new(10,   0.0,  0.0),
            new(20,  50.0,  0.0),
            new(30, 100.0,  0.0),
            new(40, 100.0, 60.0),
            new(50,  50.0, 60.0),
            new(60,   0.0, 60.0)
        ];

        SectionStrip[] strips =
        [
            new(1, 10, 20, 3.0, steel.Id, "bot1"),
            new(2, 20, 30, 3.0, steel.Id, "bot2"),
            new(3, 30, 40, 3.0, steel.Id, "right"),
            new(4, 40, 50, 3.0, steel.Id, "top2"),
            new(5, 50, 60, 3.0, steel.Id, "top1"),
            new(6, 60, 10, 3.0, steel.Id, "left"),
            new(7, 20, 50, 2.5, steel.Id, "inner-web")
        ];

        var mesh = new SectionMesh("two-cell", SectionGeometrySourceKind.CustomManualMesh, SectionTopologyKind.MultiCell, nodes, strips);
        var reversedMesh = new SectionMesh(
            "two-cell-rev",
            SectionGeometrySourceKind.CustomManualMesh,
            SectionTopologyKind.MultiCell,
            nodes,
            strips.Select(s => new SectionStrip(s.Id, s.EndNodeId, s.StartNodeId, s.ThicknessMm, s.MaterialId, s.RegionId)).ToArray());

        NodalStressEntry[] stresses = nodes.Select(n => new NodalStressEntry(n.Id, 10.0 + (0.2 * n.ZMm))).ToArray();
        LongitudinalExpansionSpec exp = LongitudinalExpansionSpec.ForPhysicalMember(1000.0, EndConditionKind.ClampedClamped, [1, 3]);

        AssembledSystemMatrices sys = GlobalMatrixAssembler.Assemble(mesh, steel, stresses, exp).Value!;
        AssembledSystemMatrices rev = GlobalMatrixAssembler.Assemble(reversedMesh, steel, stresses, exp).Value!;

        Assert.Equal(48, sys.DofMap.TotalDofCount);
        Assert.True(sys.GlobalElasticSymmetry.RelativeFrobeniusAsymmetry < 1e-14);
        Assert.True(sys.GlobalGeometricSymmetry.RelativeFrobeniusAsymmetry < 1e-14);
        AssertRelFroClose(sys.GlobalElasticStiffness, rev.GlobalElasticStiffness, 1e-13);
        AssertRelFroClose(sys.GlobalGeometricStiffness, rev.GlobalGeometricStiffness, 1e-13);
    }

    [Fact]
    public void NodalFixityConstraintReduction_MatchesExplicitRtKRAndVectorRoundTrip()
    {
        MaterialDefinition steel = MaterialDefinition.CreateDefaultSteel("steel");

        SectionNode[] nodes =
        [
            new(10, 0.0, 0.0, new NodeDofFlags(FreeU: false, FreeV: true, FreeW: false, FreeR: true)),
            new(20, 50.0, 0.0, NodeDofFlags.AllFree),
            new(30, 50.0, 80.0, new NodeDofFlags(FreeU: true, FreeV: false, FreeW: true, FreeR: false))
        ];

        SectionStrip[] strips =
        [
            new(1, 10, 20, 2.0, steel.Id, "flange"),
            new(2, 20, 30, 2.0, steel.Id, "web")
        ];

        var mesh = new SectionMesh("fixed-l", SectionGeometrySourceKind.CustomManualMesh, SectionTopologyKind.Open, nodes, strips);
        NodalStressEntry[] stresses = [new(10, 100.0), new(20, 50.0), new(30, -50.0)];
        LongitudinalExpansionSpec exp = LongitudinalExpansionSpec.ForPhysicalMember(1200.0, EndConditionKind.SimplySupportedClamped, [1, 3, 5]);

        var snapshots = new List<DebugMatrixSnapshot>();
        var spec = new AssemblyConstraintSpec(emitElementDebugSnapshots: true, caseIdForDebugSnapshots: "fixed-l-case");

        OperationResult<AssembledSystemMatrices> result = GlobalMatrixAssembler.Assemble(
            mesh, steel, stresses, exp, spec, snapshots.Add);

        Assert.True(result.IsSuccess);
        AssembledSystemMatrices sys = result.Value!;
        DofReductionMap red = sys.ReducedSystem.ReductionMap;

        // 3 nodes * 4 DOFs * 3 terms = 36 total; fixed per term = 4 (node10 U,W + node30 V,R) => 12 fixed, 24 free
        Assert.Equal(36, red.TotalDofCount);
        Assert.Equal(12, red.FixedDofCount);
        Assert.Equal(24, red.FreeDofCount);
        Assert.False(red.IsIdentity);

        DenseMatrixBuffer rMat = red.BuildReductionBasisMatrix();
        Assert.Equal(36, rMat.RowCount);
        Assert.Equal(24, rMat.ColumnCount);

        // Verify R^T * R = I_24
        for (int i = 0; i < 24; i++)
        {
            for (int j = 0; j < 24; j++)
            {
                double dot = 0.0;
                for (int k = 0; k < 36; k++) dot += rMat[k, i] * rMat[k, j];
                Assert.Equal(i == j ? 1.0 : 0.0, dot, precision: 14);
            }
        }

        // Verify Kff == R^T * K * R and Kgff == R^T * Kg * R explicitly
        double[,] expectedKff = ComputeRtMR(rMat, sys.GlobalElasticStiffness);
        double[,] expectedKgff = ComputeRtMR(rMat, sys.GlobalGeometricStiffness);

        for (int r = 0; r < 24; r++)
        {
            for (int c = 0; c < 24; c++)
            {
                Assert.Equal(expectedKff[r, c], sys.ReducedSystem.ReducedElasticStiffness[r, c], precision: 12);
                Assert.Equal(expectedKgff[r, c], sys.ReducedSystem.ReducedGeometricStiffness[r, c], precision: 12);
            }
        }

        // Verify ExpandReducedVector & RestrictFullVector round-trip
        double[] reducedVec = Enumerable.Range(1, 24).Select(i => (double)i * 0.5).ToArray();
        double[] fullVec = red.ExpandReducedVector(reducedVec);
        Assert.Equal(36, fullVec.Length);
        foreach (int fixedIdx in red.FixedDofIndices)
        {
            Assert.Equal(0.0, fullVec[fixedIdx]);
        }

        double[] restrictedBack = red.RestrictFullVector(fullVec);
        Assert.Equal(reducedVec, restrictedBack);

        // Verify debug snapshot callback captured element, assembly, and reduction matrices
        Assert.Contains(snapshots, s => s.Stage == AnalysisStage.ElementFormulation && s.MatrixName == "strip_1_k_local");
        Assert.Contains(snapshots, s => s.Stage == AnalysisStage.Assembly && s.MatrixName == "K");
        Assert.Contains(snapshots, s => s.Stage == AnalysisStage.Assembly && s.MatrixName == "Kg");
        Assert.Contains(snapshots, s => s.Stage == AnalysisStage.Reduction && s.MatrixName == "Kff");
        Assert.Contains(snapshots, s => s.Stage == AnalysisStage.Reduction && s.MatrixName == "Kgff");
    }

    [Fact]
    public void Guardrails_RejectA01PrincipalAxisUnsupportedConstraintsAllFixedDofsAndInvalidInputs()
    {
        MaterialDefinition steel = MaterialDefinition.CreateDefaultSteel("steel");
        var mesh = new SectionMesh(
            "simple",
            SectionGeometrySourceKind.CustomManualMesh,
            SectionTopologyKind.Open,
            [new(1, 0, 0), new(2, 50, 0), new(3, 50, 100)],
            [new(1, 1, 2, 2.0, steel.Id, "f"), new(2, 2, 3, 2.0, steel.Id, "w")]);
        LongitudinalExpansionSpec exp = LongitudinalExpansionSpec.ForHalfWavelength(200.0);

        // 1. A-01 principal-axis loading remains strictly locked
        Assert.Equal(
            PrincipalAxisMomentVerificationStatus.UnverifiedPendingA01,
            CoordinateSystemConvention.CanonicalCufsm.PrincipalAxisMomentStatus);

        LoadingDefinition principalAxisLoad = LoadingDefinition.FromCentroidalResultants(
            "locked-a01",
            new CentroidalLoadingInput(0.0, 1e6, 0.0, MomentAxisConvention.PrincipalAxes),
            "test");
        OperationResult<AssembledSystemMatrices> a01Result = GlobalMatrixAssembler.Assemble(mesh, steel, principalAxisLoad, exp);
        Assert.Equal(ExecutionStatus.Failed, a01Result.Status);
        Assert.Contains(a01Result.Diagnostics, d => d.Code == AssemblyDiagnosticCodes.PrincipalAxisLockedA01);

        // 2. Out-of-scope constraints (springs, master-slave, modal, unrecognized) are rejected, never silently ignored
        NodalStressEntry[] stresses = [new(1, 10.0), new(2, 10.0), new(3, 10.0)];
        AssemblyConstraintSpec[] unsupportedSpecs =
        [
            new(hasExternalSprings: true),
            new(hasMasterSlaveConstraints: true),
            new(hasModalConstraints: true),
            new(unrecognizedConstraintNames: ["CustomRigidLink"])
        ];

        foreach (AssemblyConstraintSpec badSpec in unsupportedSpecs)
        {
            OperationResult<AssembledSystemMatrices> badRes = GlobalMatrixAssembler.Assemble(mesh, steel, stresses, exp, badSpec);
            Assert.Equal(ExecutionStatus.Failed, badRes.Status);
            Assert.Contains(badRes.Diagnostics, d => d.Code == AssemblyDiagnosticCodes.UnsupportedConstraintScope);
        }

        // 3. All DOFs fixed -> fails with ASM_NO_FREE_DOFS
        var allFixedMesh = new SectionMesh(
            "all-fixed",
            SectionGeometrySourceKind.CustomManualMesh,
            SectionTopologyKind.Open,
            [
                new(1, 0, 0, new NodeDofFlags(false, false, false, false)),
                new(2, 50, 0, new NodeDofFlags(false, false, false, false))
            ],
            [new(1, 1, 2, 2.0, steel.Id, "f")]);
        OperationResult<AssembledSystemMatrices> allFixedRes = GlobalMatrixAssembler.Assemble(
            allFixedMesh, steel, [new(1, 1.0), new(2, 1.0)], exp);
        Assert.Equal(ExecutionStatus.Failed, allFixedRes.Status);
        Assert.Contains(allFixedRes.Diagnostics, d => d.Code == AssemblyDiagnosticCodes.NoFreeDofs);

        // 4. Non-canonical upstream material paired with canonical centroidal resultants -> rejected
        MaterialDefinition usMat = MaterialDefinition.CreateUpstreamPreserved(
            steel.Id, "US", MaterialModel.IsotropicLinearElastic, 29500, 29500, 0.3, 0.3, 11346.15, "test");
        LoadingDefinition centroidal = LoadingDefinition.FromCentroidalResultants("c", new CentroidalLoadingInput(1000.0, 0.0, 0.0), "test");
        OperationResult<AssembledSystemMatrices> unitMismatch = GlobalMatrixAssembler.Assemble(mesh, usMat, centroidal, exp);
        Assert.Equal(ExecutionStatus.Failed, unitMismatch.Status);
        Assert.Contains(unitMismatch.Diagnostics, d => d.Code == AssemblyDiagnosticCodes.NonCanonicalMaterialForCentroidalLoading);

        // 5. Zero stress emits warning and zero Kg
        OperationResult<AssembledSystemMatrices> zeroStressRes = GlobalMatrixAssembler.Assemble(
            mesh, steel, [new(1, 0.0), new(2, 0.0), new(3, 0.0)], exp);
        Assert.True(zeroStressRes.IsSuccess);
        Assert.Equal(0.0, zeroStressRes.Value!.GlobalGeometricSymmetry.MaxAbsEntry);
        Assert.Contains(zeroStressRes.Diagnostics, d => d.Code == AssemblyDiagnosticCodes.ZeroGeometricStiffness);

        // 6. Cancellation token respected
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        OperationResult<AssembledSystemMatrices> cancelledRes = GlobalMatrixAssembler.Assemble(
            mesh, steel, stresses, exp, cancellationToken: cts.Token);
        Assert.Equal(ExecutionStatus.Cancelled, cancelledRes.Status);
    }

    [Fact]
    public void TaskJModules_DoNotCoupleToExperimentalOrProductionEigenSolvers()
    {
        Assembly coreAssembly = typeof(GlobalMatrixAssembler).Assembly;
        Type[] taskJTypes = coreAssembly.GetTypes()
            .Where(t => t.Namespace is "Animusphere.Cufsm.Elements" or "Animusphere.Cufsm.MatrixAssembly")
            .ToArray();

        Assert.NotEmpty(taskJTypes);

        string[] forbiddenTypeNames = ["ReciprocalEigenSolver", "RefinedEigenSolver", "IGeneralizedEigenSolver"];
        foreach (Type type in taskJTypes)
        {
            foreach (MethodInfo method in type.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                Assert.DoesNotContain(forbiddenTypeNames, f => method.ReturnType.Name.Contains(f, StringComparison.Ordinal));
                foreach (ParameterInfo p in method.GetParameters())
                {
                    Assert.DoesNotContain(forbiddenTypeNames, f => p.ParameterType.Name.Contains(f, StringComparison.Ordinal));
                }
            }
        }
    }

    private static void AssertPermutedMatrixEquivalence(
        AssembledSystemMatrices baseSys,
        AssembledSystemMatrices permSys,
        double relTol)
    {
        int n = baseSys.DofMap.TotalDofCount;
        Assert.Equal(n, permSys.DofMap.TotalDofCount);

        // Build map from base global DOF index -> permuted global DOF index via (TermNumber, ExternalNodeId, Kind)
        var baseToPerm = new int[n];
        for (int i = 0; i < n; i++)
        {
            DofEntry e = baseSys.DofMap.Resolve(i);
            baseToPerm[i] = permSys.DofMap.GetIndexByExternalNodeId(e.TermNumber, e.ExternalNodeId, e.Kind);
        }

        double kDiffSq = 0.0, kRefSq = 0.0;
        double kgDiffSq = 0.0, kgRefSq = 0.0;

        for (int r = 0; r < n; r++)
        {
            int rp = baseToPerm[r];
            for (int c = 0; c < n; c++)
            {
                int cp = baseToPerm[c];
                double ke = baseSys.GlobalElasticStiffness[r, c];
                double kd = permSys.GlobalElasticStiffness[rp, cp] - ke;
                kDiffSq += kd * kd;
                kRefSq += ke * ke;

                double kge = baseSys.GlobalGeometricStiffness[r, c];
                double kgd = permSys.GlobalGeometricStiffness[rp, cp] - kge;
                kgDiffSq += kgd * kgd;
                kgRefSq += kge * kge;
            }
        }

        double kRel = Math.Sqrt(kDiffSq / kRefSq);
        double kgRel = Math.Sqrt(kgDiffSq / kgRefSq);
        Assert.True(kRel <= relTol, $"Node-permuted K relative Frobenius diff {kRel:E3} > {relTol:E3}");
        Assert.True(kgRel <= relTol, $"Node-permuted Kg relative Frobenius diff {kgRel:E3} > {relTol:E3}");
    }

    private static void AssertRelFroClose(DenseMatrixBuffer expected, DenseMatrixBuffer actual, double relTol)
    {
        Assert.Equal(expected.RowCount, actual.RowCount);
        Assert.Equal(expected.ColumnCount, actual.ColumnCount);
        double diffSq = 0.0, refSq = 0.0;
        for (int r = 0; r < expected.RowCount; r++)
        {
            for (int c = 0; c < expected.ColumnCount; c++)
            {
                double e = expected[r, c];
                double d = actual[r, c] - e;
                diffSq += d * d;
                refSq += e * e;
            }
        }

        double rel = refSq > 0.0 ? Math.Sqrt(diffSq / refSq) : Math.Sqrt(diffSq);
        Assert.True(rel <= relTol, $"Relative Frobenius diff {rel:E3} > {relTol:E3}.");
    }

    private static double[,] ComputeRtMR(DenseMatrixBuffer rMat, DenseMatrixBuffer m)
    {
        int nFull = rMat.RowCount;
        int nFree = rMat.ColumnCount;
        var mr = new double[nFull, nFree];
        for (int i = 0; i < nFull; i++)
        {
            for (int j = 0; j < nFree; j++)
            {
                double s = 0.0;
                for (int k = 0; k < nFull; k++) s += m[i, k] * rMat[k, j];
                mr[i, j] = s;
            }
        }

        var rtMr = new double[nFree, nFree];
        for (int i = 0; i < nFree; i++)
        {
            for (int j = 0; j < nFree; j++)
            {
                double s = 0.0;
                for (int k = 0; k < nFull; k++) s += rMat[k, i] * mr[k, j];
                rtMr[i, j] = s;
            }
        }

        return rtMr;
    }
}
