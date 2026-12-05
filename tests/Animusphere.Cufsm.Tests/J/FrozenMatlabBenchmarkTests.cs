using System.Buffers.Binary;
using System.Globalization;
using System.Text.Json;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Elements;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Loading;
using Animusphere.Cufsm.Longitudinal;
using Animusphere.Cufsm.MatrixAssembly;
using Xunit;
using Xunit.Abstractions;

namespace Animusphere.Cufsm.Tests.J;

/// <summary>
/// Layered numerical benchmark suite comparing Animusphere Task J element matrices, coordinate transforms,
/// global assembly, and constraint reduction directly against Task C frozen MATLAB CUFSM fixtures
/// (<c>cufsm-git @ ab449cef8d05bb489df591d2e5b4e74571a793f5</c>).
/// Does NOT invoke any experimental eigensolver; compares matrices entry-by-entry and verifies frozen eigenpair residuals.
/// </summary>
public sealed class FrozenMatlabBenchmarkTests(ITestOutputHelper output)
{
    private const double MatrixRelFroTolerance = 1e-12;
    private const double ResidualTolerance = 1e-12;

    [Theory]
    [InlineData(1)]
    [InlineData(20)]
    [InlineData(29)]
    [InlineData(55)]
    [InlineData(100)]
    public void OfficialBatchcufsm5_AllFiveProbes_ElementLocalGlobalAndAssembledMatricesMatchMatlab(int lengthIndex1Based)
    {
        string officialDir = Path.Combine(FindFixturesDir(), "official_batchcufsm5");
        using JsonDocument metaDoc = JsonDocument.Parse(File.ReadAllText(Path.Combine(officialDir, "metadata.json")));
        JsonElement meta = metaDoc.RootElement;

        MaterialDefinition mat = ReadMaterial(meta.GetProperty("prop"), "mat-100", UnitSystemId.UpstreamPreserved);
        (SectionMesh mesh, NodalStressEntry[] stresses) = ReadMeshAndStresses(
            "official_batchcufsm5",
            SectionTopologyKind.Open,
            meta.GetProperty("nodeBeforeStripmain"),
            meta.GetProperty("elemAfterDoubler"),
            mat.Id);

        string probeRelDir = $"probes/len_{lengthIndex1Based:D3}";
        string probeDir = Path.Combine(officialDir, "probes", $"len_{lengthIndex1Based:D3}");
        using JsonDocument probeDoc = JsonDocument.Parse(File.ReadAllText(Path.Combine(probeDir, "probe.json")));
        JsonElement probe = probeDoc.RootElement;

        double halfWavelength = probe.GetProperty("halfWavelength").GetDouble();
        LongitudinalExpansionSpec expansion = LongitudinalExpansionSpec.ForHalfWavelength(halfWavelength);

        // Layer 1 & Layer 2: Element local (k_l, kg_l) and transformed global (k, kg) probes (elem 1 and elem 9)
        foreach (JsonElement elemProbe in probe.GetProperty("elementProbes").EnumerateArray())
        {
            int elemIdx0 = elemProbe.GetProperty("elemIndex1Based").GetInt32() - 1;
            int nodeI = elemProbe.GetProperty("nodei1Based").GetInt32();
            int nodeJ = elemProbe.GetProperty("nodej1Based").GetInt32();
            double sigma1 = stresses.Single(s => s.NodeId == nodeI).LongitudinalStressMpa;
            double sigma2 = stresses.Single(s => s.NodeId == nodeJ).LongitudinalStressMpa;

            StripElementMatrices elem = StripCoordinateTransform.ComputeStripElementMatrices(
                mesh, elemIdx0, mat, sigma1, sigma2, expansion);

            Assert.Equal(elemProbe.GetProperty("width").GetDouble(), elem.Geometry.WidthMm, precision: 12);
            Assert.Equal(elemProbe.GetProperty("alphaRad").GetDouble(), elem.Geometry.OrientationAngleRad, precision: 12);
            Assert.Equal(elemProbe.GetProperty("Ty1").GetDouble(), elem.StartTractionNPerMm, precision: 12);
            Assert.Equal(elemProbe.GetProperty("Ty2").GetDouble(), elem.EndTractionNPerMm, precision: 12);

            JsonElement files = elemProbe.GetProperty("files");
            double[] refKL = ReadFloat64(Path.Combine(probeDir, files.GetProperty("kLocal").GetString()!), 64);
            double[] refKgL = ReadFloat64(Path.Combine(probeDir, files.GetProperty("kgLocal").GetString()!), 64);
            double[] refK = ReadFloat64(Path.Combine(probeDir, files.GetProperty("kGlobal").GetString()!), 64);
            double[] refKg = ReadFloat64(Path.Combine(probeDir, files.GetProperty("kgGlobal").GetString()!), 64);

            MatrixErrorSummary errKL = CompareColumnMajor(refKL, elem.LocalElasticStiffness);
            MatrixErrorSummary errKgL = CompareColumnMajor(refKgL, elem.LocalGeometricStiffness);
            MatrixErrorSummary errK = CompareColumnMajor(refK, elem.GlobalElasticStiffness);
            MatrixErrorSummary errKg = CompareColumnMajor(refKg, elem.GlobalGeometricStiffness);

            output.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"[Official len_{lengthIndex1Based:D3} elem {elemIdx0 + 1} a={halfWavelength:G6}] " +
                $"k_l relFro={errKL.RelativeFrobenius:E3} maxAbs={errKL.MaxAbsDiff:E3} | " +
                $"kg_l relFro={errKgL.RelativeFrobenius:E3} maxAbs={errKgL.MaxAbsDiff:E3} | " +
                $"k_g relFro={errK.RelativeFrobenius:E3} maxAbs={errK.MaxAbsDiff:E3} | " +
                $"kg_g relFro={errKg.RelativeFrobenius:E3} maxAbs={errKg.MaxAbsDiff:E3}"));

            Assert.True(errKL.RelativeFrobenius <= MatrixRelFroTolerance, $"elem {elemIdx0 + 1} k_local relFro={errKL.RelativeFrobenius:E3}");
            Assert.True(errKgL.RelativeFrobenius <= MatrixRelFroTolerance, $"elem {elemIdx0 + 1} kg_local relFro={errKgL.RelativeFrobenius:E3}");
            Assert.True(errK.RelativeFrobenius <= MatrixRelFroTolerance, $"elem {elemIdx0 + 1} k_global relFro={errK.RelativeFrobenius:E3}");
            Assert.True(errKg.RelativeFrobenius <= MatrixRelFroTolerance, $"elem {elemIdx0 + 1} kg_global relFro={errKg.RelativeFrobenius:E3}");
        }

        // Layer 3: Global assembled K and Kg (76x76) and identity reduction R = I
        OperationResult<AssembledSystemMatrices> assembled = GlobalMatrixAssembler.Assemble(mesh, mat, stresses, expansion);
        Assert.True(assembled.IsSuccess);
        AssembledSystemMatrices sys = assembled.Value!;

        Assert.Equal(76, sys.DofMap.TotalDofCount);
        Assert.True(sys.ReducedSystem.ReductionMap.IsIdentity);
        Assert.Same(sys.GlobalElasticStiffness, sys.ReducedSystem.ReducedElasticStiffness);
        Assert.Same(sys.GlobalGeometricStiffness, sys.ReducedSystem.ReducedGeometricStiffness);

        double[] refGlobalK = ReadFloat64(Path.Combine(probeDir, "K.bin"), 76 * 76);
        double[] refGlobalKg = ReadFloat64(Path.Combine(probeDir, "Kg.bin"), 76 * 76);

        MatrixErrorSummary errGlobalK = CompareColumnMajor(refGlobalK, sys.GlobalElasticStiffness);
        MatrixErrorSummary errGlobalKg = CompareColumnMajor(refGlobalKg, sys.GlobalGeometricStiffness);

        output.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"[Official {probeRelDir} GLOBAL 76x76] " +
            $"K relFro={errGlobalK.RelativeFrobenius:E3} maxAbs={errGlobalK.MaxAbsDiff:E3} symRel={sys.GlobalElasticSymmetry.RelativeFrobeniusAsymmetry:E3} | " +
            $"Kg relFro={errGlobalKg.RelativeFrobenius:E3} maxAbs={errGlobalKg.MaxAbsDiff:E3} symRel={sys.GlobalGeometricSymmetry.RelativeFrobeniusAsymmetry:E3}"));

        Assert.True(errGlobalK.RelativeFrobenius <= MatrixRelFroTolerance, $"{probeRelDir} global K relFro={errGlobalK.RelativeFrobenius:E3}");
        Assert.True(errGlobalKg.RelativeFrobenius <= MatrixRelFroTolerance, $"{probeRelDir} global Kg relFro={errGlobalKg.RelativeFrobenius:E3}");
        Assert.True(sys.GlobalElasticSymmetry.RelativeFrobeniusAsymmetry < 1e-14);
        Assert.True(sys.GlobalGeometricSymmetry.RelativeFrobeniusAsymmetry < 1e-14);

        // Layer 4: Verify C# assembled (K, Kg) directly against MATLAB frozen 10 eigenpairs from shapes.bin
        double[] shapesTensor = ReadFloat64(Path.Combine(officialDir, "shapes.bin"), 76 * 10 * 100);
        double[] lfs = [.. probe.GetProperty("filteredLoadFactors").EnumerateArray().Select(e => e.GetDouble())];
        double maxResidual = 0.0;
        for (int m = 0; m < 10; m++)
        {
            var phi = new double[76];
            Array.Copy(shapesTensor, ((lengthIndex1Based - 1) * 10 + m) * 76, phi, 0, 76);
            double res = ComputeNormalizedResidualFrobenius(sys.GlobalElasticStiffness, sys.GlobalGeometricStiffness, lfs[m], phi);
            maxResidual = Math.Max(maxResidual, res);
        }

        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"[Official {probeRelDir}] max 10-mode normalized residual = {maxResidual:E3}"));
        Assert.True(maxResidual <= ResidualTolerance, $"{probeRelDir} max residual {maxResidual:E3} > {ResidualTolerance:E3}");
    }

    [Theory]
    [InlineData("ss_123")]
    [InlineData("ss_135")]
    [InlineData("cc_123")]
    [InlineData("cc_135")]
    [InlineData("sc_123")]
    [InlineData("sc_135")]
    public void DerivedMultiTermBcSuite_AllSixSubcases_MatchFrozenMatricesCouplingSparsityAndResiduals(string subcaseId)
    {
        string smallDir = Path.Combine(FindFixturesDir(), "derived_small_suite");
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(smallDir, "bc_multiterm.json")));
        JsonElement root = doc.RootElement;

        MaterialDefinition mat = ReadMaterial(root.GetProperty("prop"), "mat-100", UnitSystemId.UpstreamPreserved);
        (SectionMesh mesh, NodalStressEntry[] stresses) = ReadMeshAndStresses(
            "derived_bc_multiterm",
            SectionTopologyKind.Open,
            root.GetProperty("node"),
            root.GetProperty("elem"),
            mat.Id);

        JsonElement subcase = root.GetProperty("cases").EnumerateArray()
            .Single(c => string.Equals(c.GetProperty("subcaseId").GetString(), subcaseId, StringComparison.Ordinal));

        EndConditionKind bc = ParseBc(subcase.GetProperty("BC").GetString()!);
        double length = subcase.GetProperty("physicalLength").GetDouble();
        int[] terms = [.. subcase.GetProperty("m_a").EnumerateArray().Select(e => e.GetInt32())];
        LongitudinalExpansionSpec expansion = LongitudinalExpansionSpec.ForPhysicalMember(length, bc, terms);

        OperationResult<AssembledSystemMatrices> assembled = GlobalMatrixAssembler.Assemble(mesh, mat, stresses, expansion);
        Assert.True(assembled.IsSuccess);
        AssembledSystemMatrices sys = assembled.Value!;
        Assert.Equal(120, sys.DofMap.TotalDofCount);
        Assert.True(sys.GlobalElasticSymmetry.RelativeFrobeniusAsymmetry < 1e-14);
        Assert.True(sys.GlobalGeometricSymmetry.RelativeFrobeniusAsymmetry < 1e-14);

        // 1. Verify exact term-block coupling / sparsity pattern
        int blockSize = sys.DofMap.DofsPerTerm; // 40
        for (int rSlot = 0; rSlot < terms.Length; rSlot++)
        {
            for (int cSlot = 0; cSlot < terms.Length; cSlot++)
            {
                bool expectedCoupled = LongitudinalIntegralCalculator.IsCoupledPair(bc, terms[rSlot], terms[cSlot]);
                double maxKBlock = MaxAbsBlock(sys.GlobalElasticStiffness, rSlot * blockSize, cSlot * blockSize, blockSize);
                double maxKgBlock = MaxAbsBlock(sys.GlobalGeometricStiffness, rSlot * blockSize, cSlot * blockSize, blockSize);

                if (expectedCoupled)
                {
                    Assert.True(maxKBlock > 0.0, $"{subcaseId}: expected nonzero K coupling block ({terms[rSlot]},{terms[cSlot]}).");
                    Assert.True(maxKgBlock > 0.0, $"{subcaseId}: expected nonzero Kg coupling block ({terms[rSlot]},{terms[cSlot]}).");
                }
                else
                {
                    Assert.Equal(0.0, maxKBlock);
                    Assert.Equal(0.0, maxKgBlock);
                }
            }
        }

        // 2. For S-S multi-term, verify exact diagonal scaling equivalence K_block(L, m) == m * K_single(L/m, 1)
        if (bc == EndConditionKind.SimplySupported)
        {
            for (int slot = 0; slot < terms.Length; slot++)
            {
                int m = terms[slot];
                LongitudinalExpansionSpec singleHalfWave = LongitudinalExpansionSpec.ForHalfWavelength(length / m);
                AssembledSystemMatrices singleSys = GlobalMatrixAssembler.Assemble(mesh, mat, stresses, singleHalfWave).Value!;
                int offset = slot * blockSize;

                double maxKDiff = 0.0;
                double maxKgDiff = 0.0;
                for (int r = 0; r < blockSize; r++)
                {
                    for (int c = 0; c < blockSize; c++)
                    {
                        maxKDiff = Math.Max(maxKDiff, Math.Abs(sys.GlobalElasticStiffness[offset + r, offset + c] - (m * singleSys.GlobalElasticStiffness[r, c])));
                        maxKgDiff = Math.Max(maxKgDiff, Math.Abs(sys.GlobalGeometricStiffness[offset + r, offset + c] - (m * singleSys.GlobalGeometricStiffness[r, c])));
                    }
                }

                Assert.True(maxKDiff <= 1e-12 * sys.GlobalElasticSymmetry.MaxAbsEntry);
                Assert.True(maxKgDiff <= 1e-12 * sys.GlobalGeometricSymmetry.MaxAbsEntry);
            }
        }

        // 3. Direct entry-by-entry binary matrix comparison for cc_135 and sc_135
        if (subcaseId is "cc_135" or "sc_135")
        {
            double[] refK = ReadFloat64(Path.Combine(smallDir, $"bc_{subcaseId}_K.bin"), 120 * 120);
            double[] refKg = ReadFloat64(Path.Combine(smallDir, $"bc_{subcaseId}_Kg.bin"), 120 * 120);

            MatrixErrorSummary errK = CompareColumnMajor(refK, sys.GlobalElasticStiffness);
            MatrixErrorSummary errKg = CompareColumnMajor(refKg, sys.GlobalGeometricStiffness);

            output.WriteLine(string.Create(
                CultureInfo.InvariantCulture,
                $"[MultiTerm {subcaseId} 120x120] " +
                $"K relFro={errK.RelativeFrobenius:E3} maxAbs={errK.MaxAbsDiff:E3} | " +
                $"Kg relFro={errKg.RelativeFrobenius:E3} maxAbs={errKg.MaxAbsDiff:E3}"));

            Assert.True(errK.RelativeFrobenius <= MatrixRelFroTolerance, $"{subcaseId} K relFro={errK.RelativeFrobenius:E3}");
            Assert.True(errKg.RelativeFrobenius <= MatrixRelFroTolerance, $"{subcaseId} Kg relFro={errKg.RelativeFrobenius:E3}");
        }

        // 4. Verify frozen MATLAB mode-1 eigenpair residual on all 6 subcases (including coupled cc_123 and sc_123)
        double lambda1 = subcase.GetProperty("loadFactors")[0].GetDouble();
        double[] phi1 = [.. subcase.GetProperty("mode1Vector").EnumerateArray().Select(e => e.GetDouble())];
        double residual = ComputeNormalizedResidualFrobenius(sys.GlobalElasticStiffness, sys.GlobalGeometricStiffness, lambda1, phi1);

        output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"[MultiTerm {subcaseId}] mode-1 normalized residual = {residual:E3}"));
        Assert.True(residual <= ResidualTolerance, $"{subcaseId} mode-1 residual {residual:E3} > {ResidualTolerance:E3}");
    }

    [Theory]
    [InlineData(5)]
    [InlineData(30)]
    public void DerivedPureBendingIndefinite_MatchesFrozenBinaryMatricesAndIsIndefinite(int halfWavelength)
    {
        string smallDir = Path.Combine(FindFixturesDir(), "derived_small_suite");
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(smallDir, "pure_bending_indefinite.json")));
        JsonElement root = doc.RootElement;

        MaterialDefinition mat = ReadMaterial(root.GetProperty("prop"), "mat-100", UnitSystemId.UpstreamPreserved);
        (SectionMesh mesh, NodalStressEntry[] stresses) = ReadMeshAndStresses(
            "derived_pure_bending",
            SectionTopologyKind.Open,
            root.GetProperty("node"),
            root.GetProperty("elem"),
            mat.Id);

        LongitudinalExpansionSpec expansion = LongitudinalExpansionSpec.ForHalfWavelength(halfWavelength);
        OperationResult<AssembledSystemMatrices> assembled = GlobalMatrixAssembler.Assemble(mesh, mat, stresses, expansion);
        Assert.True(assembled.IsSuccess);
        AssembledSystemMatrices sys = assembled.Value!;
        Assert.Equal(40, sys.DofMap.TotalDofCount);

        double[] refK = ReadFloat64(Path.Combine(smallDir, $"pb_a{halfWavelength}_K.bin"), 40 * 40);
        double[] refKg = ReadFloat64(Path.Combine(smallDir, $"pb_a{halfWavelength}_Kg.bin"), 40 * 40);

        MatrixErrorSummary errK = CompareColumnMajor(refK, sys.GlobalElasticStiffness);
        MatrixErrorSummary errKg = CompareColumnMajor(refKg, sys.GlobalGeometricStiffness);

        output.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"[PureBending a={halfWavelength} 40x40] " +
            $"K relFro={errK.RelativeFrobenius:E3} maxAbs={errK.MaxAbsDiff:E3} | " +
            $"Kg relFro={errKg.RelativeFrobenius:E3} maxAbs={errKg.MaxAbsDiff:E3}"));

        Assert.True(errK.RelativeFrobenius <= MatrixRelFroTolerance, $"pb_a{halfWavelength} K relFro={errK.RelativeFrobenius:E3}");
        Assert.True(errKg.RelativeFrobenius <= MatrixRelFroTolerance, $"pb_a{halfWavelength} Kg relFro={errKg.RelativeFrobenius:E3}");

        // Verify indefiniteness of Kg: positive Rayleigh quotient on compressed flange node (node 7, +50 ksi),
        // negative Rayleigh quotient on tension flange node (node 4, -50 ksi).
        int wCompIdx = sys.DofMap.GetIndexByExternalNodeId(1, 7, DofKind.W);
        int wTensIdx = sys.DofMap.GetIndexByExternalNodeId(1, 4, DofKind.W);
        Assert.True(sys.GlobalGeometricStiffness[wCompIdx, wCompIdx] > 0.0, "Compressed flange Kg diagonal must be positive.");
        Assert.True(sys.GlobalGeometricStiffness[wTensIdx, wTensIdx] < 0.0, "Tension flange Kg diagonal must be negative.");
        Assert.True(sys.GlobalElasticStiffness[wCompIdx, wCompIdx] > 0.0);
        Assert.True(sys.GlobalElasticStiffness[wTensIdx, wTensIdx] > 0.0);
    }

    [Fact]
    public void DerivedClosedBox_UniformCompressionAndCentroidalPureBending_AssembleSymmetricClosedLoopMatrices()
    {
        string smallDir = Path.Combine(FindFixturesDir(), "derived_small_suite");
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(smallDir, "closed_box.json")));
        JsonElement root = doc.RootElement;

        MaterialDefinition steel = MaterialDefinition.CreateDefaultSteel("mat-100");
        (SectionMesh mesh, NodalStressEntry[] uniformStresses) = ReadMeshAndStresses(
            "derived_closed_box",
            SectionTopologyKind.ClosedSingleLoop,
            root.GetProperty("nodeUniform1MPa"),
            root.GetProperty("elem"),
            steel.Id);

        // 1. Uniform 1 MPa compression at a = 200 mm (S-S) and L = 3000 mm (C-C [1,2,3])
        AssembledSystemMatrices ssBox = GlobalMatrixAssembler.Assemble(
            mesh, steel, uniformStresses, LongitudinalExpansionSpec.ForHalfWavelength(200.0)).Value!;
        Assert.Equal(32, ssBox.DofMap.TotalDofCount);
        Assert.True(ssBox.GlobalElasticSymmetry.RelativeFrobeniusAsymmetry < 1e-14);
        Assert.True(ssBox.GlobalGeometricSymmetry.RelativeFrobeniusAsymmetry < 1e-14);

        // Verify closing strip 8 (node 8 -> node 1) produces direct nonzero coupling between node 8 and node 1 DOFs
        int uNode1 = ssBox.DofMap.GetIndexByExternalNodeId(1, 1, DofKind.U);
        int uNode8 = ssBox.DofMap.GetIndexByExternalNodeId(1, 8, DofKind.U);
        int wNode1 = ssBox.DofMap.GetIndexByExternalNodeId(1, 1, DofKind.W);
        int wNode8 = ssBox.DofMap.GetIndexByExternalNodeId(1, 8, DofKind.W);
        Assert.True(Math.Abs(ssBox.GlobalElasticStiffness[uNode1, uNode8]) > 0.0 || Math.Abs(ssBox.GlobalElasticStiffness[wNode1, wNode8]) > 0.0);

        AssembledSystemMatrices ccBox = GlobalMatrixAssembler.Assemble(
            mesh, steel, uniformStresses, LongitudinalExpansionSpec.ForPhysicalMember(3000.0, EndConditionKind.ClampedClamped, [1, 2, 3])).Value!;
        Assert.Equal(96, ccBox.DofMap.TotalDofCount);
        Assert.True(ccBox.GlobalElasticSymmetry.RelativeFrobeniusAsymmetry < 1e-14);
        Assert.True(ccBox.GlobalGeometricSymmetry.RelativeFrobeniusAsymmetry < 1e-14);

        // 2. Pure bending +1 kN*m via ReferenceStressBuilder matches frozen nodePureBending1kNm and builds indefinite Kg
        LoadingDefinition pureBending = LoadingDefinition.FromCentroidalResultants(
            "box-pb-1knm",
            new CentroidalLoadingInput(axialForceN: 0.0, momentXMxNmm: 1e6, momentZMzNmm: 0.0),
            "closed_box_benchmark");

        AssembledSystemMatrices pbBox = GlobalMatrixAssembler.Assemble(
            mesh,
            steel,
            pureBending,
            LongitudinalExpansionSpec.ForPhysicalMember(3000.0, EndConditionKind.SimplySupported, [1, 2, 3])).Value!;

        Assert.NotNull(pbBox.ReferenceStress);
        double[] expectedPbStresses = [.. root.GetProperty("nodePureBending1kNm").EnumerateArray().Select(row => row[7].GetDouble())];
        for (int i = 0; i < expectedPbStresses.Length; i++)
        {
            Assert.Equal(expectedPbStresses[i], pbBox.ReferenceStress!.NodalStresses[i].LongitudinalStressMpa, precision: 12);
        }

        // Top flange (node 5, z=+83) compressed (+), bottom flange (node 1, z=-83) tensioned (-)
        int wTop = pbBox.DofMap.GetIndexByExternalNodeId(1, 5, DofKind.W);
        int wBot = pbBox.DofMap.GetIndexByExternalNodeId(1, 1, DofKind.W);
        Assert.True(pbBox.GlobalGeometricStiffness[wTop, wTop] > 0.0);
        Assert.True(pbBox.GlobalGeometricStiffness[wBot, wBot] < 0.0);
        Assert.Equal(pbBox.GlobalGeometricStiffness[wTop, wTop], -pbBox.GlobalGeometricStiffness[wBot, wBot], precision: 9);
    }

    private readonly record struct MatrixErrorSummary(double MaxAbsDiff, double RelativeFrobenius);

    private static MatrixErrorSummary CompareColumnMajor(double[] expectedColMajor, DenseMatrixBuffer actual)
    {
        DenseMatrixBuffer actualColMajor = actual.ToStorageOrder(MatrixStorageOrder.ColumnMajor);
        ReadOnlySpan<double> act = actualColMajor.Values.Span;
        Assert.Equal(expectedColMajor.Length, act.Length);

        double maxAbs = 0.0;
        double diffSq = 0.0;
        double refSq = 0.0;
        for (int i = 0; i < expectedColMajor.Length; i++)
        {
            double e = expectedColMajor[i];
            double d = Math.Abs(act[i] - e);
            if (d > maxAbs) maxAbs = d;
            diffSq += d * d;
            refSq += e * e;
        }

        double relFro = refSq > 0.0 ? Math.Sqrt(diffSq / refSq) : Math.Sqrt(diffSq);
        return new MatrixErrorSummary(maxAbs, relFro);
    }

    private static double ComputeNormalizedResidualFrobenius(
        DenseMatrixBuffer k,
        DenseMatrixBuffer kg,
        double lambda,
        double[] phi)
    {
        int n = k.RowCount;
        double kFroSq = 0.0;
        double kgFroSq = 0.0;
        var r = new double[n];

        for (int col = 0; col < n; col++)
        {
            double phiCol = phi[col];
            for (int row = 0; row < n; row++)
            {
                double kij = k[row, col];
                double kgij = 0.5 * (kg[row, col] + kg[col, row]);
                kFroSq += kij * kij;
                kgFroSq += kgij * kgij;
                r[row] += (kij - (lambda * kgij)) * phiCol;
            }
        }

        double rNorm = 0.0;
        double phiNorm = 0.0;
        for (int i = 0; i < n; i++)
        {
            rNorm += r[i] * r[i];
            phiNorm += phi[i] * phi[i];
        }

        double denom = (Math.Sqrt(kFroSq) + (Math.Abs(lambda) * Math.Sqrt(kgFroSq))) * Math.Sqrt(phiNorm);
        Assert.True(denom > 0.0 && double.IsFinite(denom));
        return Math.Sqrt(rNorm) / denom;
    }

    private static double MaxAbsBlock(DenseMatrixBuffer matrix, int rowStart, int colStart, int size)
    {
        double max = 0.0;
        for (int c = 0; c < size; c++)
        {
            for (int r = 0; r < size; r++)
            {
                double v = Math.Abs(matrix[rowStart + r, colStart + c]);
                if (v > max) max = v;
            }
        }

        return max;
    }

    private static MaterialDefinition ReadMaterial(JsonElement propArray, string id, UnitSystemId unitSystem)
    {
        double[] p = [.. propArray.EnumerateArray().Select(e => e.GetDouble())];
        return MaterialDefinition.CreateUpstreamPreserved(
            id: id,
            name: $"Upstream Material {p[0]}",
            model: MaterialModel.IsotropicLinearElastic,
            ex: p[1],
            ey: p[2],
            nuX: p[3],
            nuY: p[4],
            shearModulus: p[5],
            source: "task-c-frozen-fixture",
            unitSystem: unitSystem);
    }

    private static (SectionMesh Mesh, NodalStressEntry[] Stresses) ReadMeshAndStresses(
        string sectionId,
        SectionTopologyKind topology,
        JsonElement nodeArray,
        JsonElement elemArray,
        string materialId)
    {
        var nodes = new List<SectionNode>();
        var stresses = new List<NodalStressEntry>();

        foreach (JsonElement row in nodeArray.EnumerateArray())
        {
            double[] cols = [.. row.EnumerateArray().Select(e => e.GetDouble())];
            int id = (int)Math.Round(cols[0]);
            var flags = new NodeDofFlags(
                FreeU: cols[3] != 0.0,
                FreeV: cols[5] != 0.0,
                FreeW: cols[4] != 0.0,
                FreeR: cols[6] != 0.0);
            nodes.Add(new SectionNode(id, cols[1], cols[2], flags));
            stresses.Add(new NodalStressEntry(id, cols[7]));
        }

        var strips = new List<SectionStrip>();
        foreach (JsonElement row in elemArray.EnumerateArray())
        {
            double[] cols = [.. row.EnumerateArray().Select(e => e.GetDouble())];
            int id = (int)Math.Round(cols[0]);
            int startId = (int)Math.Round(cols[1]);
            int endId = (int)Math.Round(cols[2]);
            double t = cols[3];
            strips.Add(new SectionStrip(id, startId, endId, t, materialId, "strip", SectionRegionKind.Flat));
        }

        var mesh = new SectionMesh(sectionId, SectionGeometrySourceKind.CustomManualMesh, topology, nodes, strips);
        return (mesh, stresses.ToArray());
    }

    private static EndConditionKind ParseBc(string bc)
        => bc switch
        {
            "S-S" => EndConditionKind.SimplySupported,
            "C-C" => EndConditionKind.ClampedClamped,
            "S-C" => EndConditionKind.SimplySupportedClamped,
            _ => throw new InvalidDataException($"Unsupported BC '{bc}'.")
        };

    private static double[] ReadFloat64(string filePath, int expectedCount)
    {
        byte[] bytes = File.ReadAllBytes(filePath);
        Assert.Equal(expectedCount * sizeof(double), bytes.Length);
        var values = new double[expectedCount];
        ReadOnlySpan<byte> span = bytes;
        for (int i = 0; i < expectedCount; i++)
        {
            values[i] = BinaryPrimitives.ReadDoubleLittleEndian(span.Slice(i * sizeof(double), sizeof(double)));
        }

        return values;
    }

    private static string FindFixturesDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Animusphere.slnx")))
            {
                return Path.Combine(dir.FullName, "benchmarks", "fixtures");
            }

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate Animusphere.slnx above test base directory.");
    }
}
