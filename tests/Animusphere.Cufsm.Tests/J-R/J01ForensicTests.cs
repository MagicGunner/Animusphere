using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Elements;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Loading;
using Animusphere.Cufsm.Longitudinal;
using Animusphere.Cufsm.MatrixAssembly;
using Animusphere.Cufsm.Section;
using Xunit;
using Xunit.Abstractions;

namespace Animusphere.Cufsm.Tests.JR;

/// <summary>
/// Task J-R layered forensic verification tests for issue J-01 (96-DOF closed-box pure bending
/// S-S, L = 3000 mm, m = [1, 2, 3], Mx = +1 kN*m).
/// <para>
/// Verifies bit-for-bit reproduction of Alpha 1 check_j.py SHA-256 hashes, exact z-reflection
/// antisymmetry of Kg (Pz^T Kg Pz = -Kg), exact 12-dimensional analytical nullspace action
/// (4 null directions per S-S term: 2 in V, 2 in U/W/R), Layer 3 strip-reversal and rigid-body
/// rotation invariance, and Layer 4 closing-strip / neutral-axis cancellation.
/// </para>
/// <para>
/// Optionally exports deterministic Layer 0-5 binary64 and hex-exact snapshots when the
/// environment variable <c>ANIMUSPHERE_JR_EXPORT_DIR</c> is set (no files written otherwise).
/// </para>
/// </summary>
public sealed class J01ForensicTests(ITestOutputHelper output)
{
    public const string ExpectedPbKSha256 = "91d799e9ee0644d8513f3538f345b76991cbb1be821ddfcd63c1e4ee586a4dc3";
    public const string ExpectedFixKSha256 = "91d799e9ee0644d8513f3538f345b76991cbb1be821ddfcd63c1e4ee586a4dc3";
    public const string ExpectedPbKgSha256 = "be77529e67dacea2ca08ae9fe51124ffaacec8f9a01c3a2e8abf07aabcdc5988";
    public const string ExpectedFixKgSha256 = "2c9b799dbe8fd761dbee1a65daf725d1b874ea95cec6d22f59ec11cc036b93eb";

    [Fact]
    public void J01_ClosedBoxPureBending_ReproducesCheckJHashesSymmetryAndParity()
    {
        (SectionMesh mesh, NodalStressEntry[] frozenPbStresses, _) = LoadClosedBoxCase();
        MaterialDefinition steel = MaterialDefinition.CreateDefaultSteel("mat-100");
        LongitudinalExpansionSpec expansion = LongitudinalExpansionSpec.ForPhysicalMember(
            3000.0, EndConditionKind.SimplySupported, [1, 2, 3]);

        LoadingDefinition centroidalPb = LoadingDefinition.FromCentroidalResultants(
            "box-pb-1knm",
            new CentroidalLoadingInput(axialForceN: 0.0, momentXMxNmm: 1e6, momentZMzNmm: 0.0),
            "closed_box_benchmark");

        AssembledSystemMatrices pbSys = GlobalMatrixAssembler.Assemble(mesh, steel, centroidalPb, expansion).Value!;
        AssembledSystemMatrices fixSys = GlobalMatrixAssembler.Assemble(mesh, steel, frozenPbStresses, expansion).Value!;

        // 1. Exact check_j.py SHA-256 reproduction (column-major IEEE-754 little-endian binary64)
        string pbKHash = ComputeColumnMajorSha256(pbSys.GlobalElasticStiffness);
        string fixKHash = ComputeColumnMajorSha256(fixSys.GlobalElasticStiffness);
        string pbKgHash = ComputeColumnMajorSha256(pbSys.GlobalGeometricStiffness);
        string fixKgHash = ComputeColumnMajorSha256(fixSys.GlobalGeometricStiffness);

        output.WriteLine($"PB  K  SHA-256 = {pbKHash}");
        output.WriteLine($"FIX K  SHA-256 = {fixKHash}");
        output.WriteLine($"PB  Kg SHA-256 = {pbKgHash}");
        output.WriteLine($"FIX Kg SHA-256 = {fixKgHash}");

        Assert.Equal(ExpectedPbKSha256, pbKHash);
        Assert.Equal(ExpectedFixKSha256, fixKHash);
        Assert.Equal(ExpectedPbKgSha256, pbKgHash);
        Assert.Equal(ExpectedFixKgSha256, fixKgHash);
        Assert.NotEqual(pbKgHash, fixKgHash);

        // 2. Exact symmetry, identity reduction R = I, and exact zero off-diagonal term blocks (S-S)
        foreach ((string label, AssembledSystemMatrices sys) in new[] { ("PB", pbSys), ("FIX", fixSys) })
        {
            Assert.Equal(96, sys.DofMap.TotalDofCount);
            Assert.True(sys.ReducedSystem.ReductionMap.IsIdentity);
            Assert.Equal(0.0, sys.GlobalElasticSymmetry.MaxAbsAsymmetry);
            Assert.Equal(0.0, sys.GlobalGeometricSymmetry.MaxAbsAsymmetry);

            for (int rSlot = 0; rSlot < 3; rSlot++)
            {
                for (int cSlot = 0; cSlot < 3; cSlot++)
                {
                    if (rSlot == cSlot)
                    {
                        continue;
                    }

                    for (int r = 0; r < 32; r++)
                    {
                        for (int c = 0; c < 32; c++)
                        {
                            Assert.Equal(0.0, sys.GlobalElasticStiffness[(rSlot * 32) + r, (cSlot * 32) + c]);
                            Assert.Equal(0.0, sys.GlobalGeometricStiffness[(rSlot * 32) + r, (cSlot * 32) + c]);
                        }
                    }
                }
            }

            // 3. Exact z -> -z reflection symmetry: Pz^T K Pz = +K and Pz^T Kg Pz = -Kg
            (double maxKParityErr, double maxKgParityErr) = MeasureZReflectionParityErrors(
                sys.GlobalElasticStiffness, sys.GlobalGeometricStiffness);
            output.WriteLine($"{label}: max |Pz^T K Pz - K| = {maxKParityErr:E3}, max |Pz^T Kg Pz + Kg| = {maxKgParityErr:E3}");
            Assert.Equal(0.0, maxKParityErr);
            Assert.Equal(0.0, maxKgParityErr);
        }
    }

    [Fact]
    public void J01_ExactAnalyticalNullspace_TwelveIndependentVectorsAnnihilatedByKgWithPositiveK()
    {
        (SectionMesh mesh, NodalStressEntry[] frozenPbStresses, _) = LoadClosedBoxCase();
        MaterialDefinition steel = MaterialDefinition.CreateDefaultSteel("mat-100");
        LongitudinalExpansionSpec expansion = LongitudinalExpansionSpec.ForPhysicalMember(
            3000.0, EndConditionKind.SimplySupported, [1, 2, 3]);

        LoadingDefinition centroidalPb = LoadingDefinition.FromCentroidalResultants(
            "box-pb-1knm",
            new CentroidalLoadingInput(axialForceN: 0.0, momentXMxNmm: 1e6, momentZMzNmm: 0.0),
            "closed_box_benchmark");

        AssembledSystemMatrices pbSys = GlobalMatrixAssembler.Assemble(mesh, steel, centroidalPb, expansion).Value!;
        AssembledSystemMatrices fixSys = GlobalMatrixAssembler.Assemble(mesh, steel, frozenPbStresses, expansion).Value!;

        // Four exact integer-valued analytical nullspace vectors per 32-DOF term block
        // (2 in the V subspace with +1 Pz-parity; 2 in the U/W/R subspace with -1 Pz-parity).
        double[][] blockNullBasis = BuildExactSingleTermNullBasis();
        Assert.Equal(4, blockNullBasis.Length);

        // Verify parity of the four analytical basis vectors under Pz: (U,V,W,R)(x,z) -> (U,V,-W,-R)(x,-z)
        for (int b = 0; b < 4; b++)
        {
            double[] v = blockNullBasis[b];
            double[] pzv = ApplyZReflection32(v);
            double expectedSign = b < 2 ? 1.0 : -1.0;
            for (int i = 0; i < 32; i++)
            {
                Assert.Equal(expectedSign * v[i], pzv[i]);
            }
        }

        foreach ((string label, AssembledSystemMatrices sys) in new[] { ("PB", pbSys), ("FIX", fixSys) })
        {
            DenseMatrixBuffer k = sys.GlobalElasticStiffness;
            DenseMatrixBuffer kg = sys.GlobalGeometricStiffness;
            double kgFro = sys.GlobalGeometricSymmetry.FrobeniusNorm;

            for (int termSlot = 0; termSlot < 3; termSlot++)
            {
                for (int b = 0; b < 4; b++)
                {
                    var fullVec = new double[96];
                    Array.Copy(blockNullBasis[b], 0, fullVec, termSlot * 32, 32);

                    double vNorm = Norm2(fullVec);
                    double[] kgv = Multiply(kg, fullVec);
                    double relResidual = Norm2(kgv) / (kgFro * vNorm);

                    double[] kv = Multiply(k, fullVec);
                    double rayleighK = Dot(fullVec, kv) / (vNorm * vNorm);

                    output.WriteLine(string.Create(
                        CultureInfo.InvariantCulture,
                        $"{label} m={termSlot + 1} nullVec[{b}]: ||Kg*v||/(||Kg||_F||v||) = {relResidual:E3}, v^T K v / ||v||^2 = {rayleighK:E6}"));

                    Assert.True(relResidual < 1e-14, $"{label} m={termSlot + 1} nullVec[{b}] residual {relResidual:E3} too large.");
                    Assert.True(rayleighK > 0.0, $"{label} m={termSlot + 1} nullVec[{b}] must have positive elastic energy.");
                }
            }
        }
    }

    [Fact]
    public void J01_Layer3RotationInvariance_ReversedStripsAndRigidBodyRotation()
    {
        (SectionMesh mesh, NodalStressEntry[] frozenPbStresses, _) = LoadClosedBoxCase();
        MaterialDefinition steel = MaterialDefinition.CreateDefaultSteel("mat-100");
        LongitudinalExpansionSpec expansion = LongitudinalExpansionSpec.ForPhysicalMember(
            3000.0, EndConditionKind.SimplySupported, [1, 2, 3]);

        AssembledSystemMatrices baseSys = GlobalMatrixAssembler.Assemble(mesh, steel, frozenPbStresses, expansion).Value!;

        // 1. Reverse top flange strips (5, 6) so their angle changes from pi -> 0, and reverse left web (7, 8)
        var reversedStrips = new List<SectionStrip>(mesh.Strips.Count);
        foreach (SectionStrip s in mesh.Strips)
        {
            if (s.Id is 5 or 6 or 7 or 8)
            {
                reversedStrips.Add(new SectionStrip(s.Id, s.EndNodeId, s.StartNodeId, s.ThicknessMm, s.MaterialId, s.RegionId, s.RegionKind));
            }
            else
            {
                reversedStrips.Add(s);
            }
        }

        var reversedMesh = new SectionMesh("closed_box_rev", SectionGeometrySourceKind.CustomManualMesh, SectionTopologyKind.ClosedSingleLoop, mesh.Nodes, reversedStrips);
        AssembledSystemMatrices revSys = GlobalMatrixAssembler.Assemble(reversedMesh, steel, frozenPbStresses, expansion).Value!;

        double kRevRelDiff = RelativeFrobeniusDiff(baseSys.GlobalElasticStiffness, revSys.GlobalElasticStiffness);
        double kgRevRelDiff = RelativeFrobeniusDiff(baseSys.GlobalGeometricStiffness, revSys.GlobalGeometricStiffness);
        output.WriteLine($"Strip reversal (5,6,7,8): K relFro={kRevRelDiff:E3}, Kg relFro={kgRevRelDiff:E3}, Kg asym={revSys.GlobalGeometricSymmetry.MaxAbsAsymmetry:E3}");
        Assert.True(kRevRelDiff <= 1e-14);
        Assert.True(kgRevRelDiff <= 1e-14);
        Assert.Equal(0.0, revSys.GlobalGeometricSymmetry.MaxAbsAsymmetry);

        // 2. Rigid-body cross-section rotation by theta = 37 degrees: K_rot = Q * K * Q^T, Kg_rot = Q * Kg * Q^T
        double theta = 37.0 * Math.PI / 180.0;
        double cosT = Math.Cos(theta);
        double sinT = Math.Sin(theta);

        var rotNodes = new List<SectionNode>(mesh.Nodes.Count);
        foreach (SectionNode n in mesh.Nodes)
        {
            double xr = (cosT * n.XMm) - (sinT * n.ZMm);
            double zr = (sinT * n.XMm) + (cosT * n.ZMm);
            rotNodes.Add(new SectionNode(n.Id, xr, zr, n.DofFlags));
        }

        var rotMesh = new SectionMesh("closed_box_rot37", SectionGeometrySourceKind.CustomManualMesh, SectionTopologyKind.ClosedSingleLoop, rotNodes, mesh.Strips);
        AssembledSystemMatrices rotSys = GlobalMatrixAssembler.Assemble(rotMesh, steel, frozenPbStresses, expansion).Value!;

        double[,] kBack = RotateGlobalMatrixBack(rotSys.GlobalElasticStiffness, cosT, sinT);
        double[,] kgBack = RotateGlobalMatrixBack(rotSys.GlobalGeometricStiffness, cosT, sinT);

        double kRotRelDiff = RelativeFrobeniusDiff(baseSys.GlobalElasticStiffness, kBack);
        double kgRotRelDiff = RelativeFrobeniusDiff(baseSys.GlobalGeometricStiffness, kgBack);
        output.WriteLine($"Rigid-body rotation 37 deg (transformed back): K relFro={kRotRelDiff:E3}, Kg relFro={kgRotRelDiff:E3}");
        Assert.True(kRotRelDiff <= 1e-13);
        Assert.True(kgRotRelDiff <= 1e-13);
    }

    [Fact]
    public void J01_Layer4AssemblyNeutralAxisCancellationAndStripOrderInvariance()
    {
        (SectionMesh mesh, NodalStressEntry[] frozenPbStresses, _) = LoadClosedBoxCase();
        MaterialDefinition steel = MaterialDefinition.CreateDefaultSteel("mat-100");
        LongitudinalExpansionSpec expansion = LongitudinalExpansionSpec.ForPhysicalMember(
            3000.0, EndConditionKind.SimplySupported, [1, 2, 3]);

        AssembledSystemMatrices baseSys = GlobalMatrixAssembler.Assemble(mesh, steel, frozenPbStresses, expansion).Value!;

        // Neutral-axis nodes 4 and 8 have exact zero diagonal in Kg across all 4 DOFs (U, V, W, R) and all 3 terms
        foreach (int nodeId in new[] { 4, 8 })
        {
            foreach (int term in new[] { 1, 2, 3 })
            {
                foreach (DofKind dof in new[] { DofKind.U, DofKind.V, DofKind.W, DofKind.R })
                {
                    int idx = baseSys.DofMap.GetIndexByExternalNodeId(term, nodeId, dof);
                    Assert.Equal(0.0, baseSys.GlobalGeometricStiffness[idx, idx]);
                }
            }
        }

        // Cyclic shift of strip assembly order (moving closing strip 8->1 to index 0)
        var shiftedStrips = new List<SectionStrip>(mesh.Strips.Count);
        shiftedStrips.Add(mesh.Strips[7]);
        for (int i = 0; i < 7; i++)
        {
            shiftedStrips.Add(mesh.Strips[i]);
        }

        var shiftedMesh = new SectionMesh("closed_box_shift", SectionGeometrySourceKind.CustomManualMesh, SectionTopologyKind.ClosedSingleLoop, mesh.Nodes, shiftedStrips);
        AssembledSystemMatrices shiftedSys = GlobalMatrixAssembler.Assemble(shiftedMesh, steel, frozenPbStresses, expansion).Value!;

        double kShiftDiff = RelativeFrobeniusDiff(baseSys.GlobalElasticStiffness, shiftedSys.GlobalElasticStiffness);
        double kgShiftDiff = RelativeFrobeniusDiff(baseSys.GlobalGeometricStiffness, shiftedSys.GlobalGeometricStiffness);
        output.WriteLine($"Strip order cyclic shift: K relFro={kShiftDiff:E3}, Kg relFro={kgShiftDiff:E3}");
        Assert.True(kShiftDiff <= 1e-15);
        Assert.True(kgShiftDiff <= 1e-15);

        // Exact zero diagonal at nodes 4 and 8 persists regardless of strip assembly order
        foreach (int nodeId in new[] { 4, 8 })
        {
            foreach (int term in new[] { 1, 2, 3 })
            {
                foreach (DofKind dof in new[] { DofKind.U, DofKind.V, DofKind.W, DofKind.R })
                {
                    int idx = shiftedSys.DofMap.GetIndexByExternalNodeId(term, nodeId, dof);
                    Assert.Equal(0.0, shiftedSys.GlobalGeometricStiffness[idx, idx]);
                }
            }
        }
    }

    [Fact]
    public void J01_ReplayMinimalInputArtifact_MatchesLiveCSharpHashesAndNullspaceBasis()
    {
        string replayPath = Path.Combine(FindRepoRoot(), "experiments", "J-R", "replay_minimal_input.json");
        Assert.True(File.Exists(replayPath), $"Expected replay artifact at '{replayPath}'.");

        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(replayPath));
        JsonElement root = doc.RootElement;
        JsonElement hashes = root.GetProperty("verifiedHashes");

        Assert.Equal(ExpectedPbKSha256, hashes.GetProperty("j_centroidal_K_colMajorSha256").GetString());
        Assert.Equal(ExpectedFixKSha256, hashes.GetProperty("j_frozen_stress_K_colMajorSha256").GetString());
        Assert.Equal(ExpectedPbKgSha256, hashes.GetProperty("j_centroidal_Kg_colMajorSha256").GetString());
        Assert.Equal(ExpectedFixKgSha256, hashes.GetProperty("j_frozen_stress_Kg_colMajorSha256").GetString());

        // Verify the 4 integer single-term nullspace vectors stored in replay_minimal_input.json
        // are exact null vectors of live J-assembled Kg (both PB and FIX) across all 3 terms.
        (SectionMesh mesh, NodalStressEntry[] frozenPbStresses, _) = LoadClosedBoxCase();
        MaterialDefinition steel = MaterialDefinition.CreateDefaultSteel("mat-100");
        LongitudinalExpansionSpec expansion = LongitudinalExpansionSpec.ForPhysicalMember(
            3000.0, EndConditionKind.SimplySupported, [1, 2, 3]);
        AssembledSystemMatrices fixSys = GlobalMatrixAssembler.Assemble(mesh, steel, frozenPbStresses, expansion).Value!;

        JsonElement basisObj = root.GetProperty("exactSingleTermNullspaceBasis32");
        string[] vecKeys = ["vNull0_PzEven", "vNull1_PzEven", "uwrNull0_PzOdd", "uwrNull1_PzOdd"];
        double kgFro = fixSys.GlobalGeometricSymmetry.FrobeniusNorm;
        foreach (string key in vecKeys)
        {
            var vec32 = new double[32];
            foreach (JsonProperty entry in basisObj.GetProperty(key).EnumerateObject())
            {
                vec32[int.Parse(entry.Name, CultureInfo.InvariantCulture)] = entry.Value.GetDouble();
            }

            for (int termSlot = 0; termSlot < 3; termSlot++)
            {
                var full = new double[96];
                Array.Copy(vec32, 0, full, termSlot * 32, 32);
                double relRes = Norm2(Multiply(fixSys.GlobalGeometricStiffness, full)) / (kgFro * Norm2(full));
                Assert.True(relRes < 1e-14, $"Replay null vector '{key}' term {termSlot + 1} residual {relRes:E3}.");
            }
        }
    }

    [Fact]
    public void J01_OptionalForensicExport_WritesDeterministicLayerSnapshotsWhenEnvVarSet()
    {
        string? exportDir = Environment.GetEnvironmentVariable("ANIMUSPHERE_JR_EXPORT_DIR");
        if (string.IsNullOrWhiteSpace(exportDir))
        {
            output.WriteLine("ANIMUSPHERE_JR_EXPORT_DIR not set; skipping external file export.");
            return;
        }

        Directory.CreateDirectory(exportDir);

        (SectionMesh mesh, NodalStressEntry[] frozenPbStresses, NodalStressEntry[] uniformStresses) = LoadClosedBoxCase();
        MaterialDefinition steel = MaterialDefinition.CreateDefaultSteel("mat-100");
        LongitudinalExpansionSpec pbExp = LongitudinalExpansionSpec.ForPhysicalMember(
            3000.0, EndConditionKind.SimplySupported, [1, 2, 3]);
        LongitudinalExpansionSpec ssExp = LongitudinalExpansionSpec.ForHalfWavelength(200.0);
        LongitudinalExpansionSpec ccExp = LongitudinalExpansionSpec.ForPhysicalMember(
            3000.0, EndConditionKind.ClampedClamped, [1, 2, 3]);

        LoadingDefinition centroidalPb = LoadingDefinition.FromCentroidalResultants(
            "box-pb-1knm",
            new CentroidalLoadingInput(axialForceN: 0.0, momentXMxNmm: 1e6, momentZMzNmm: 0.0),
            "closed_box_benchmark");

        var pbSnapshots = new Dictionary<string, DebugMatrixSnapshot>(StringComparer.Ordinal);
        var fixSnapshots = new Dictionary<string, DebugMatrixSnapshot>(StringComparer.Ordinal);

        var pbSpec = new AssemblyConstraintSpec(emitElementDebugSnapshots: true, caseIdForDebugSnapshots: "PB");
        var fixSpec = new AssemblyConstraintSpec(emitElementDebugSnapshots: true, caseIdForDebugSnapshots: "FIX");

        AssembledSystemMatrices pbSys = GlobalMatrixAssembler.Assemble(
            mesh, steel, centroidalPb, pbExp, pbSpec, s => pbSnapshots[s.MatrixName] = s).Value!;
        AssembledSystemMatrices fixSys = GlobalMatrixAssembler.Assemble(
            mesh, steel, frozenPbStresses, pbExp, fixSpec, s => fixSnapshots[s.MatrixName] = s).Value!;
        AssembledSystemMatrices ssSys = GlobalMatrixAssembler.Assemble(mesh, steel, uniformStresses, ssExp).Value!;
        AssembledSystemMatrices ccSys = GlobalMatrixAssembler.Assemble(mesh, steel, uniformStresses, ccExp).Value!;

        SectionPropertiesResult props = SectionPropertiesCalculator.ComputeProperties(mesh).Value!;
        LongitudinalIntegralTable integrals = LongitudinalIntegralCalculator.ComputeTable(pbExp);

        // Write global matrices (column-major binary64, matching check_j.py layout)
        var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach ((string prefix, AssembledSystemMatrices sys) in new[] { ("PB", pbSys), ("FIX", fixSys), ("SS", ssSys), ("CC", ccSys) })
        {
            hashes[$"{prefix}_K"] = WriteColumnMajorBinary(Path.Combine(exportDir, $"{prefix}_K.bin"), sys.GlobalElasticStiffness);
            hashes[$"{prefix}_Kg"] = WriteColumnMajorBinary(Path.Combine(exportDir, $"{prefix}_Kg.bin"), sys.GlobalGeometricStiffness);
        }

        // Write per-strip element snapshots (local and global, 24x24 column-major)
        string elemDir = Path.Combine(exportDir, "elements");
        Directory.CreateDirectory(elemDir);
        foreach ((string prefix, Dictionary<string, DebugMatrixSnapshot> snaps) in new[] { ("PB", pbSnapshots), ("FIX", fixSnapshots) })
        {
            foreach (KeyValuePair<string, DebugMatrixSnapshot> kvp in snaps)
            {
                if (!kvp.Key.StartsWith("strip_", StringComparison.Ordinal))
                {
                    continue;
                }

                string filePath = Path.Combine(elemDir, $"{prefix}_{kvp.Key}.bin");
                byte[] bytes = ToLittleEndianBytes(kvp.Value.Values.Span);
                File.WriteAllBytes(filePath, bytes);
            }
        }

        // Write structured hex-exact Layer 0 and Layer 1 manifest
        var stripGeomRecords = new List<object>();
        for (int s = 0; s < mesh.Strips.Count; s++)
        {
            StripElementGeometry g = StripElementGeometry.FromMesh(mesh, s);
            StripConstitutiveConstants c = StripConstitutiveConstants.FromMaterial(steel, g.ThicknessMm);
            StripEndTraction pbT = pbSys.StripEndTractions[s];
            StripEndTraction fixT = fixSys.StripEndTractions[s];
            stripGeomRecords.Add(new
            {
                stripIndex0 = s,
                stripId = g.StripId,
                startNodeId = g.StartNodeId,
                endNodeId = g.EndNodeId,
                widthMm = g.WidthMm,
                widthBits = DoubleToUInt64Hex(g.WidthMm),
                thicknessMm = g.ThicknessMm,
                cosAlpha = g.CosAlpha,
                cosAlphaBits = DoubleToUInt64Hex(g.CosAlpha),
                sinAlpha = g.SinAlpha,
                sinAlphaBits = DoubleToUInt64Hex(g.SinAlpha),
                orientationAngleRad = g.OrientationAngleRad,
                orientationAngleRadBits = DoubleToUInt64Hex(g.OrientationAngleRad),
                constitutive = new
                {
                    E1 = c.E1, E1Bits = DoubleToUInt64Hex(c.E1),
                    E2 = c.E2, E2Bits = DoubleToUInt64Hex(c.E2),
                    Dx = c.Dx, DxBits = DoubleToUInt64Hex(c.Dx),
                    Dy = c.Dy, DyBits = DoubleToUInt64Hex(c.Dy),
                    D1 = c.D1, D1Bits = DoubleToUInt64Hex(c.D1),
                    Dxy = c.Dxy, DxyBits = DoubleToUInt64Hex(c.Dxy)
                },
                pbTy1 = pbT.StartTractionNPerMm,
                pbTy1Bits = DoubleToUInt64Hex(pbT.StartTractionNPerMm),
                pbTy2 = pbT.EndTractionNPerMm,
                pbTy2Bits = DoubleToUInt64Hex(pbT.EndTractionNPerMm),
                fixTy1 = fixT.StartTractionNPerMm,
                fixTy1Bits = DoubleToUInt64Hex(fixT.StartTractionNPerMm),
                fixTy2 = fixT.EndTractionNPerMm,
                fixTy2Bits = DoubleToUInt64Hex(fixT.EndTractionNPerMm)
            });
        }

        var integralRecords = new List<object>();
        for (int r = 0; r < 3; r++)
        {
            for (int c = 0; c < 3; c++)
            {
                LongitudinalIntegralSet set = integrals.GetBySlot(r, c);
                integralRecords.Add(new
                {
                    m = set.RowTermM,
                    p = set.ColumnTermN,
                    isCoupled = set.IsCoupled,
                    I1 = set.I1Mm, I1Bits = DoubleToUInt64Hex(set.I1Mm),
                    I2 = set.I2PerMm, I2Bits = DoubleToUInt64Hex(set.I2PerMm),
                    I3 = set.I3PerMm, I3Bits = DoubleToUInt64Hex(set.I3PerMm),
                    I4 = set.I4PerMm3, I4Bits = DoubleToUInt64Hex(set.I4PerMm3),
                    I5 = set.I5PerMm, I5Bits = DoubleToUInt64Hex(set.I5PerMm)
                });
            }
        }

        var manifest = new
        {
            material = new
            {
                steel.Id,
                steel.ExMpa, ExBits = DoubleToUInt64Hex(steel.ExMpa),
                steel.EyMpa, EyBits = DoubleToUInt64Hex(steel.EyMpa),
                steel.NuX, NuXBits = DoubleToUInt64Hex(steel.NuX),
                steel.NuY, NuYBits = DoubleToUInt64Hex(steel.NuY),
                steel.ShearModulusMpa, GBits = DoubleToUInt64Hex(steel.ShearModulusMpa)
            },
            sectionProperties = new
            {
                props.AreaMm2, AreaBits = DoubleToUInt64Hex(props.AreaMm2),
                props.CentroidXMm, XcBits = DoubleToUInt64Hex(props.CentroidXMm),
                props.CentroidZMm, ZcBits = DoubleToUInt64Hex(props.CentroidZMm),
                props.IxxMm4, IxxBits = DoubleToUInt64Hex(props.IxxMm4),
                props.IzzMm4, IzzBits = DoubleToUInt64Hex(props.IzzMm4),
                props.IxzMm4, IxzBits = DoubleToUInt64Hex(props.IxzMm4)
            },
            centroidalStresses = pbSys.ReferenceStress!.NodalStresses.Select(s => new
            {
                nodeId = s.NodeId,
                stressMpa = s.LongitudinalStressMpa,
                stressBits = DoubleToUInt64Hex(s.LongitudinalStressMpa)
            }).ToArray(),
            frozenStresses = frozenPbStresses.Select(s => new
            {
                nodeId = s.NodeId,
                stressMpa = s.LongitudinalStressMpa,
                stressBits = DoubleToUInt64Hex(s.LongitudinalStressMpa)
            }).ToArray(),
            strips = stripGeomRecords,
            integrals = integralRecords,
            hashes
        };

        string manifestPath = Path.Combine(exportDir, "j_export_manifest.json");
        File.WriteAllText(manifestPath, JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }));
        output.WriteLine($"Exported J-R Layer 0-5 snapshots to '{exportDir}'.");
    }

    private static (SectionMesh Mesh, NodalStressEntry[] FrozenPbStresses, NodalStressEntry[] UniformStresses) LoadClosedBoxCase()
    {
        string path = Path.Combine(FindRepoRoot(), "benchmarks", "fixtures", "derived_small_suite", "closed_box.json");
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(path));
        JsonElement root = doc.RootElement;

        var nodes = new List<SectionNode>();
        var uniformStresses = new List<NodalStressEntry>();
        foreach (JsonElement row in root.GetProperty("nodeUniform1MPa").EnumerateArray())
        {
            double[] cols = [.. row.EnumerateArray().Select(e => e.GetDouble())];
            int id = (int)Math.Round(cols[0]);
            var flags = new NodeDofFlags(cols[3] != 0.0, cols[5] != 0.0, cols[4] != 0.0, cols[6] != 0.0);
            nodes.Add(new SectionNode(id, cols[1], cols[2], flags));
            uniformStresses.Add(new NodalStressEntry(id, cols[7]));
        }

        var frozenPbStresses = new List<NodalStressEntry>();
        foreach (JsonElement row in root.GetProperty("nodePureBending1kNm").EnumerateArray())
        {
            double[] cols = [.. row.EnumerateArray().Select(e => e.GetDouble())];
            int id = (int)Math.Round(cols[0]);
            frozenPbStresses.Add(new NodalStressEntry(id, cols[7]));
        }

        var strips = new List<SectionStrip>();
        foreach (JsonElement row in root.GetProperty("elem").EnumerateArray())
        {
            double[] cols = [.. row.EnumerateArray().Select(e => e.GetDouble())];
            strips.Add(new SectionStrip(
                id: (int)Math.Round(cols[0]),
                startNodeId: (int)Math.Round(cols[1]),
                endNodeId: (int)Math.Round(cols[2]),
                thicknessMm: cols[3],
                materialId: "mat-100",
                regionId: "strip",
                regionKind: SectionRegionKind.Flat));
        }

        var mesh = new SectionMesh("derived_closed_box", SectionGeometrySourceKind.CustomManualMesh, SectionTopologyKind.ClosedSingleLoop, nodes, strips);
        return (mesh, frozenPbStresses.ToArray(), uniformStresses.ToArray());
    }

    private static double[][] BuildExactSingleTermNullBasis()
    {
        // Exact integer nullspace basis of the 32x32 single-term analytical closed-box Kg
        // DOF layout: 0..15 = U1,V1,U2,V2,...,U8,V8; 16..31 = W1,R1,W2,R2,...,W8,R8.
        var v0 = new double[32];
        v0[1] = -1.0; v0[3] = 3.5; v0[5] = -13.0; v0[7] = 84.0;
        v0[9] = -13.0; v0[11] = 3.5; v0[13] = -1.0; v0[15] = 0.0;

        var v1 = new double[32];
        v1[1] = 0.0; v1[3] = 0.5; v1[5] = -2.0; v1[7] = 13.0;
        v1[9] = -2.0; v1[11] = 0.5; v1[13] = 0.0; v1[15] = -1.0;

        var v2 = new double[32];
        v2[0] = 31722600.0; v2[2] = -87237150.0; v2[4] = 317226000.0;
        v2[8] = -317226000.0; v2[10] = 87237150.0; v2[12] = -31722600.0;
        v2[16] = -377650.0; v2[17] = 1719900.0;
        v2[18] = 32013100.0; v2[19] = 3453450.0;
        v2[20] = 1594815950.0; v2[21] = 90772500.0;
        v2[22] = -7312895940.0; v2[23] = 63063000.0;
        v2[24] = 1594815950.0; v2[25] = 90772500.0;
        v2[26] = 32013100.0; v2[27] = 3453450.0;
        v2[28] = -377650.0; v2[29] = 1719900.0;
        v2[30] = -29840160.0; v2[31] = 0.0;

        var v3 = new double[32];
        v3[0] = -3828713308.0; v3[2] = 10157451605.0; v3[4] = -36801093112.0;
        v3[8] = 36801093112.0; v3[10] = -10157451605.0; v3[12] = 3828713308.0;
        v3[16] = 798428211.0; v3[17] = -242394362.0;
        v3[18] = -3697147186.0; v3[19] = -402102215.0;
        v3[20] = -184937829709.0; v3[21] = -10526951918.0;
        v3[22] = 848002102566.0; v3[23] = -7312895940.0;
        v3[24] = -184937829709.0; v3[25] = -10526951918.0;
        v3[26] = -3697147186.0; v3[27] = -402102215.0;
        v3[28] = 798428211.0; v3[29] = -242394362.0;
        v3[30] = 0.0; v3[31] = -29840160.0;

        return [v0, v1, v2, v3];
    }

    private static (double MaxKParityErr, double MaxKgParityErr) MeasureZReflectionParityErrors(
        DenseMatrixBuffer k, DenseMatrixBuffer kg)
    {
        // Node mirror map under z -> -z: 0<->6, 1<->5, 2<->4, 3<->3, 7<->7
        int[] mirrorNode = [6, 5, 4, 3, 2, 1, 0, 7];
        var perm = new int[96];
        var sign = new double[96];
        for (int t = 0; t < 3; t++)
        {
            int o = t * 32;
            for (int n = 0; n < 8; n++)
            {
                int mn = mirrorNode[n];
                // U: +1, V: +1, W: -1, R: -1
                perm[o + (2 * n)] = o + (2 * mn);
                sign[o + (2 * n)] = 1.0;
                perm[o + (2 * n) + 1] = o + (2 * mn) + 1;
                sign[o + (2 * n) + 1] = 1.0;
                perm[o + 16 + (2 * n)] = o + 16 + (2 * mn);
                sign[o + 16 + (2 * n)] = -1.0;
                perm[o + 16 + (2 * n) + 1] = o + 16 + (2 * mn) + 1;
                sign[o + 16 + (2 * n) + 1] = -1.0;
            }
        }

        double maxK = 0.0;
        double maxKg = 0.0;
        for (int i = 0; i < 96; i++)
        {
            for (int j = 0; j < 96; j++)
            {
                double kReflected = sign[i] * sign[j] * k[perm[i], perm[j]];
                double kgReflected = sign[i] * sign[j] * kg[perm[i], perm[j]];
                maxK = Math.Max(maxK, Math.Abs(kReflected - k[i, j]));
                maxKg = Math.Max(maxKg, Math.Abs(kgReflected + kg[i, j]));
            }
        }

        return (maxK, maxKg);
    }

    private static double[] ApplyZReflection32(double[] v)
    {
        int[] mirrorNode = [6, 5, 4, 3, 2, 1, 0, 7];
        var res = new double[32];
        for (int n = 0; n < 8; n++)
        {
            int mn = mirrorNode[n];
            res[2 * n] = v[2 * mn];
            res[(2 * n) + 1] = v[(2 * mn) + 1];
            res[16 + (2 * n)] = -v[16 + (2 * mn)];
            res[16 + (2 * n) + 1] = -v[16 + (2 * mn) + 1];
        }

        return res;
    }

    private static double[,] RotateGlobalMatrixBack(DenseMatrixBuffer rotated, double cosT, double sinT)
    {
        // Q maps original (U, W) -> rotated (U', W') via U' = c*U - s*W, W' = s*U + c*W; V, R unchanged.
        // We compute M_back = Q^T * M_rot * Q.
        int n = rotated.RowCount;
        var tmp = new double[n, n];
        for (int col = 0; col < n; col++)
        {
            for (int t = 0; t < 3; t++)
            {
                int o = t * 32;
                for (int node = 0; node < 8; node++)
                {
                    int iu = o + (2 * node);
                    int iv = iu + 1;
                    int iw = o + 16 + (2 * node);
                    int ir = iw + 1;
                    double mu = rotated[iu, col];
                    double mw = rotated[iw, col];
                    tmp[iu, col] = (cosT * mu) + (sinT * mw);
                    tmp[iv, col] = rotated[iv, col];
                    tmp[iw, col] = (-sinT * mu) + (cosT * mw);
                    tmp[ir, col] = rotated[ir, col];
                }
            }
        }

        var back = new double[n, n];
        for (int row = 0; row < n; row++)
        {
            for (int t = 0; t < 3; t++)
            {
                int o = t * 32;
                for (int node = 0; node < 8; node++)
                {
                    int iu = o + (2 * node);
                    int iv = iu + 1;
                    int iw = o + 16 + (2 * node);
                    int ir = iw + 1;
                    double tu = tmp[row, iu];
                    double tw = tmp[row, iw];
                    back[row, iu] = (cosT * tu) + (sinT * tw);
                    back[row, iv] = tmp[row, iv];
                    back[row, iw] = (-sinT * tu) + (cosT * tw);
                    back[row, ir] = tmp[row, ir];
                }
            }
        }

        return back;
    }

    private static double RelativeFrobeniusDiff(DenseMatrixBuffer a, DenseMatrixBuffer b)
    {
        double diffSq = 0.0;
        double refSq = 0.0;
        for (int r = 0; r < a.RowCount; r++)
        {
            for (int c = 0; c < a.ColumnCount; c++)
            {
                double d = a[r, c] - b[r, c];
                diffSq += d * d;
                refSq += a[r, c] * a[r, c];
            }
        }

        return Math.Sqrt(diffSq / refSq);
    }

    private static double RelativeFrobeniusDiff(DenseMatrixBuffer a, double[,] b)
    {
        double diffSq = 0.0;
        double refSq = 0.0;
        for (int r = 0; r < a.RowCount; r++)
        {
            for (int c = 0; c < a.ColumnCount; c++)
            {
                double d = a[r, c] - b[r, c];
                diffSq += d * d;
                refSq += a[r, c] * a[r, c];
            }
        }

        return Math.Sqrt(diffSq / refSq);
    }

    private static double[] Multiply(DenseMatrixBuffer m, double[] v)
    {
        var y = new double[m.RowCount];
        for (int c = 0; c < m.ColumnCount; c++)
        {
            double vc = v[c];
            if (vc == 0.0) continue;
            for (int r = 0; r < m.RowCount; r++)
            {
                y[r] += m[r, c] * vc;
            }
        }

        return y;
    }

    private static double Dot(double[] a, double[] b)
    {
        double s = 0.0;
        for (int i = 0; i < a.Length; i++) s += a[i] * b[i];
        return s;
    }

    private static double Norm2(double[] v) => Math.Sqrt(Dot(v, v));

    private static string ComputeColumnMajorSha256(DenseMatrixBuffer matrix)
    {
        DenseMatrixBuffer colMajor = matrix.ToStorageOrder(MatrixStorageOrder.ColumnMajor);
        byte[] bytes = ToLittleEndianBytes(colMajor.Values.Span);
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    private static string WriteColumnMajorBinary(string filePath, DenseMatrixBuffer matrix)
    {
        DenseMatrixBuffer colMajor = matrix.ToStorageOrder(MatrixStorageOrder.ColumnMajor);
        byte[] bytes = ToLittleEndianBytes(colMajor.Values.Span);
        File.WriteAllBytes(filePath, bytes);
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    private static byte[] ToLittleEndianBytes(ReadOnlySpan<double> values)
    {
        var bytes = new byte[values.Length * sizeof(double)];
        Span<byte> span = bytes;
        for (int i = 0; i < values.Length; i++)
        {
            BinaryPrimitives.WriteDoubleLittleEndian(span.Slice(i * sizeof(double), sizeof(double)), values[i]);
        }

        return bytes;
    }

    private static string DoubleToUInt64Hex(double v)
        => $"0x{BitConverter.DoubleToUInt64Bits(v):x16}";

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "Animusphere.slnx")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate Animusphere.slnx above test base directory.");
    }
}
