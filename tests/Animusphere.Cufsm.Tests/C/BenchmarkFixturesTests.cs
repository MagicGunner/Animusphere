using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Animusphere.Cufsm.Engineering;
using Xunit;

namespace Animusphere.Cufsm.Tests.C;

public sealed class BenchmarkFixturesTests
{
    private const string LockedUpstreamCommit = "ab449cef8d05bb489df591d2e5b4e74571a793f5";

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

        throw new InvalidOperationException("Could not locate repository root containing Animusphere.slnx.");
    }

    private static string ComputeSha256Hex(string filePath)
    {
        using FileStream stream = File.OpenRead(filePath);
        byte[] hash = SHA256.HashData(stream);
        return Convert.ToHexStringLower(hash);
    }

    private static double[] ReadFloat64LittleEndian(string filePath, int expectedCount)
    {
        byte[] bytes = File.ReadAllBytes(filePath);
        Assert.Equal(expectedCount * sizeof(double), bytes.Length);

        var values = new double[expectedCount];
        ReadOnlySpan<byte> span = bytes;
        for (int i = 0; i < expectedCount; i++)
        {
            values[i] = BinaryPrimitives.ReadDoubleLittleEndian(span.Slice(i * sizeof(double), sizeof(double)));
            Assert.True(double.IsFinite(values[i]), $"Non-finite double at element {i} in {filePath}.");
        }

        return values;
    }

    private static double ComputeNormalizedResidualFrobenius(
        double[] kColMajor,
        double[] kgColMajor,
        int n,
        double lambda,
        double[] phi)
    {
        double kFroSq = 0.0;
        double kgFroSq = 0.0;
        var r = new double[n];

        for (int col = 0; col < n; col++)
        {
            double phiCol = phi[col];
            int colOffset = col * n;
            for (int row = 0; row < n; row++)
            {
                double kij = kColMajor[colOffset + row];
                // Symmetrize Kg exactly as stripmain.m line 328: (Kgff + Kgff') / 2
                double kgij = 0.5 * (kgColMajor[colOffset + row] + kgColMajor[row * n + col]);
                kFroSq += kij * kij;
                kgFroSq += kgij * kgij;
                r[row] += (kij - lambda * kgij) * phiCol;
            }
        }

        double rNorm = 0.0;
        double phiNorm = 0.0;
        for (int i = 0; i < n; i++)
        {
            rNorm += r[i] * r[i];
            phiNorm += phi[i] * phi[i];
        }

        rNorm = Math.Sqrt(rNorm);
        phiNorm = Math.Sqrt(phiNorm);
        double denom = (Math.Sqrt(kFroSq) + Math.Abs(lambda) * Math.Sqrt(kgFroSq)) * phiNorm;
        Assert.True(denom > 0.0 && double.IsFinite(denom), "Residual denominator must be finite and positive.");
        return rNorm / denom;
    }

    [Fact]
    public void Manifest_MatchesLockedUpstreamSnapshotAndAllFixtureSha256Hashes()
    {
        string repoRoot = FindRepoRoot();
        string fixturesDir = Path.Combine(repoRoot, "benchmarks", "fixtures");
        string manifestPath = Path.Combine(fixturesDir, "manifest.json");
        Assert.True(File.Exists(manifestPath), $"Missing manifest: {manifestPath}");

        string manifestText = File.ReadAllText(manifestPath);

        // Ensure no machine-private paths or credential strings leaked into manifest.json
        Assert.DoesNotContain(@"C:\Users\", manifestText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(@"D:\00-Code\", manifestText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("license_number", manifestText, StringComparison.OrdinalIgnoreCase);

        using JsonDocument doc = JsonDocument.Parse(manifestText);
        JsonElement root = doc.RootElement;

        Assert.Equal("1.0.0", root.GetProperty("schemaVersion").GetString());
        Assert.Equal(LockedUpstreamCommit, root.GetProperty("upstream").GetProperty("commit").GetString());
        Assert.True(root.GetProperty("upstream").GetProperty("sourceRepoReadOnlyVerified").GetBoolean());

        // Verify which -all resolution reflects batchcufsm5.m path precedence (helpers shadows analysis)
        JsonElement whichAll = root.GetProperty("searchPathAndResolution").GetProperty("whichAll");
        string[] shadowedByHelpers = ["doubler", "cutwp_prop2", "yieldMP", "stresgen", "shapef"];
        foreach (string fn in shadowedByHelpers)
        {
            JsonElement entry = whichAll.GetProperty(fn);
            Assert.Equal($"helpers/{fn}.m", entry.GetProperty("activeRelative").GetString());
            Assert.True(entry.GetProperty("shadowedCount").GetInt32() >= 1);
        }

        // Cross-check every resolved upstream file hash against reference/manifests/snapshot.tsv
        string snapshotPath = Path.Combine(repoRoot, "reference", "manifests", "snapshot.tsv");
        var snapshotHashes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string line in File.ReadLines(snapshotPath).Skip(1))
        {
            string[] cols = line.Split('\t');
            if (cols.Length >= 4)
            {
                snapshotHashes[cols[0]] = cols[3];
            }
        }

        JsonElement resolvedHashes = root.GetProperty("searchPathAndResolution").GetProperty("resolvedFileHashes");
        foreach (JsonProperty prop in resolvedHashes.EnumerateObject())
        {
            Assert.True(snapshotHashes.TryGetValue(prop.Name, out string? expectedSha), $"Upstream file '{prop.Name}' missing from snapshot.tsv.");
            string? actualBlobSha = prop.Value.GetProperty("sha256UpstreamBlob").GetString();
            Assert.Equal(expectedSha, actualBlobSha);
        }

        // Verify every fixture file on disk is listed in manifest.json with exact byte length and SHA-256
        var manifested = new Dictionary<string, (long Bytes, string Sha256)>(StringComparer.Ordinal);
        foreach (JsonElement f in root.GetProperty("files").EnumerateArray())
        {
            string relPath = f.GetProperty("path").GetString()!;
            long expectedBytes = f.GetProperty("bytes").GetInt64();
            string expectedSha = f.GetProperty("sha256").GetString()!;
            manifested.Add(relPath, (expectedBytes, expectedSha));

            string fullPath = Path.Combine(fixturesDir, relPath.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(File.Exists(fullPath), $"Manifested fixture file missing: {relPath}");
            Assert.Equal(expectedBytes, new FileInfo(fullPath).Length);
            Assert.Equal(expectedSha, ComputeSha256Hex(fullPath));
        }

        var diskFiles = Directory.EnumerateFiles(fixturesDir, "*", SearchOption.AllDirectories)
            .Select(p => Path.GetRelativePath(fixturesDir, p).Replace('\\', '/'))
            .Where(rel => !string.Equals(rel, "manifest.json", StringComparison.Ordinal))
            .OrderBy(rel => rel, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(manifested.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray(), diskFiles);
    }

    [Fact]
    public void OfficialBatchcufsm5_CurveShapesProbesAndCSharpResiduals_AreConsistent()
    {
        string repoRoot = FindRepoRoot();
        string officialDir = Path.Combine(repoRoot, "benchmarks", "fixtures", "official_batchcufsm5");

        using JsonDocument metaDoc = JsonDocument.Parse(File.ReadAllText(Path.Combine(officialDir, "metadata.json")));
        JsonElement meta = metaDoc.RootElement;

        // 1. Pre-stripmain stress assertion: uniform +50 ksi across all 19 nodes
        Assert.True(meta.GetProperty("preStripmainStressAssertion").GetProperty("passed").GetBoolean());
        Assert.Equal(0.0, meta.GetProperty("preStripmainStressAssertion").GetProperty("maxAbsDeviationFrom50").GetDouble(), precision: 12);

        // 2. Material 100 preserves rounded G = 11346.15
        double[] prop = [.. meta.GetProperty("prop").EnumerateArray().Select(e => e.GetDouble())];
        Assert.Equal(29500.0, prop[1], precision: 12);
        Assert.Equal(11346.15, prop[5], precision: 12);

        // 3. Consistency checks: orig_copy == obs_copy, scalar ~ vec, SI unit equivalence
        JsonElement checks = meta.GetProperty("consistencyChecks");
        Assert.Equal(0.0, checks.GetProperty("origCopyVsObsCopy").GetProperty("maxCurveRelDiff").GetDouble(), precision: 12);
        Assert.Equal(0.0, checks.GetProperty("origCopyVsObsCopy").GetProperty("maxShapeAbsDiffAligned").GetDouble(), precision: 12);
        Assert.Equal(1.0, checks.GetProperty("origCopyVsObsCopy").GetProperty("minMac").GetDouble(), precision: 12);
        Assert.True(checks.GetProperty("scalarVsVectorized").GetProperty("maxCurveRelDiff").GetDouble() < 1e-6);
        Assert.True(checks.GetProperty("scalarVsVectorized").GetProperty("minMac").GetDouble() > 0.999999);
        Assert.True(checks.GetProperty("unitEquivalenceKipInVsNMm").GetProperty("maxCurveRelDiff").GetDouble() < 1e-6);
        Assert.True(checks.GetProperty("unitEquivalenceKipInVsNMm").GetProperty("minLengthScaledMac").GetDouble() > 0.999999);
        Assert.True(checks.GetProperty("unitEquivalenceKipInVsNMm").GetProperty("minUnscaledMac").GetDouble() < 0.5);

        // 4. Verify DofMap alignment and shapes.bin tensor
        int[] nodeIds = [.. Enumerable.Range(1, 19)];
        DofMap dofMap = DofMap.Create(nodeIds, [1]);
        Assert.Equal(76, dofMap.TotalDofCount);

        using JsonDocument curveDoc = JsonDocument.Parse(File.ReadAllText(Path.Combine(officialDir, "curve.json")));
        JsonElement curveRoot = curveDoc.RootElement;
        double[] lengths = [.. curveRoot.GetProperty("halfWavelengths").EnumerateArray().Select(e => e.GetDouble())];
        Assert.Equal(100, lengths.Length);
        Assert.Equal(1.0, lengths[0], precision: 12);
        Assert.Equal(1000.0, lengths[^1], precision: 12);

        double[] shapesTensor = ReadFloat64LittleEndian(Path.Combine(officialDir, "shapes.bin"), 76 * 10 * 100);

        // 5. Independent C# generalized eigenvalue residual check on all 5 frozen probes
        foreach (JsonElement probeSummary in meta.GetProperty("probes").EnumerateArray())
        {
            string probeRelDir = probeSummary.GetProperty("probeDir").GetString()!;
            int lenIdx1 = probeSummary.GetProperty("lengthIndex1Based").GetInt32();
            string probeDir = Path.Combine(officialDir, probeRelDir.Replace('/', Path.DirectorySeparatorChar));

            using JsonDocument probeDoc = JsonDocument.Parse(File.ReadAllText(Path.Combine(probeDir, "probe.json")));
            JsonElement pr = probeDoc.RootElement;
            Assert.Equal(76, pr.GetProperty("dofCount").GetInt32());
            Assert.True(pr.GetProperty("RIsIdentity").GetBoolean());

            double[] kMat = ReadFloat64LittleEndian(Path.Combine(probeDir, "K.bin"), 76 * 76);
            double[] kgMat = ReadFloat64LittleEndian(Path.Combine(probeDir, "Kg.bin"), 76 * 76);
            double[] lfs = [.. pr.GetProperty("filteredLoadFactors").EnumerateArray().Select(e => e.GetDouble())];
            Assert.Equal(10, lfs.Length);

            // Verify symmetry of K and Kg
            for (int c = 0; c < 76; c++)
            {
                for (int r = c + 1; r < 76; r++)
                {
                    double kDiff = Math.Abs(kMat[c * 76 + r] - kMat[r * 76 + c]);
                    double kgDiff = Math.Abs(kgMat[c * 76 + r] - kgMat[r * 76 + c]);
                    Assert.True(kDiff < 1e-8, $"K asymmetry {kDiff} at ({r},{c}) in {probeRelDir}");
                    Assert.True(kgDiff < 1e-10, $"Kg asymmetry {kgDiff} at ({r},{c}) in {probeRelDir}");
                }
            }

            // Compute C# Frobenius normalized residual for every mode using shapes.bin
            for (int m = 0; m < 10; m++)
            {
                var phi = new double[76];
                int tensorOffset = ((lenIdx1 - 1) * 10 + m) * 76;
                Array.Copy(shapesTensor, tensorOffset, phi, 0, 76);

                double residual = ComputeNormalizedResidualFrobenius(kMat, kgMat, 76, lfs[m], phi);
                Assert.True(
                    residual <= 1e-12,
                    string.Create(CultureInfo.InvariantCulture, $"Probe {probeRelDir} mode {m + 1} residual {residual:E3} exceeded 1e-12."));
            }
        }
    }

    [Fact]
    public void DerivedAsymmetricZ_A01Audit_PreservesM11SignAndThetaUnitDiscrepanciesForReview()
    {
        string repoRoot = FindRepoRoot();
        string a01Path = Path.Combine(repoRoot, "benchmarks", "fixtures", "derived_asymmetric_z_a01", "a01_report.json");
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(a01Path));
        JsonElement root = doc.RootElement;

        // Asymmetric Z section has clearly nonzero Ixz and principal angle away from 0, 45, 90 deg
        JsonElement props = root.GetProperty("propertiesHelpers");
        double ixz = props.GetProperty("Ixz").GetDouble();
        double thetaDeg = props.GetProperty("thetaDeg").GetDouble();
        double thetaRad = props.GetProperty("thetaRad").GetDouble();
        Assert.True(Math.Abs(ixz) > 1e5);
        Assert.Equal(thetaRad * 180.0 / Math.PI, thetaDeg, precision: 12);
        Assert.True(Math.Abs(thetaDeg) > 10.0 && Math.Abs(thetaDeg) < 35.0);

        // Verify A-01 discrepancies are explicitly preserved in fixtures (never silently overwritten)
        JsonElement kf = root.GetProperty("keyFindings");
        Assert.Equal(-1.0, kf.GetProperty("helpersVsAnalysisM11SignRatio").GetDouble(), precision: 12);
        Assert.Equal(0.0, kf.GetProperty("helpersVsAnalysisM11ExactOppositeMaxErr").GetDouble(), precision: 12);
        Assert.True(kf.GetProperty("helpersVsAnalysisM11MaxAbsDiff").GetDouble() > 40.0);

        Assert.True(kf.GetProperty("helpersM11BackCalcRelErr").GetDouble() < 1e-12);
        Assert.Equal(2.0, kf.GetProperty("analysisM11BackCalcRelErr").GetDouble(), precision: 12);

        Assert.True(kf.GetProperty("mxxToM11RoundTripHelpersMaxDiff").GetDouble() < 1e-12);
        Assert.True(kf.GetProperty("mxxToM11RoundTripAnalysisMaxDiff").GetDouble() > 40.0);

        Assert.True(kf.GetProperty("thetaDegVsRawRadMaxStressDiff").GetDouble() > 3.0);

        JsonElement callerAudit = kf.GetProperty("upstreamCallerAudit");
        Assert.True(callerAudit.GetProperty("batchcufsm5Line97ConvertsToDegrees").GetBoolean());
        Assert.True(callerAudit.GetProperty("plasticbuildLine72To80OmitsConversionPassesRadians").GetBoolean());
        Assert.Equal("DiscrepancyPreservedPendingCodexAndEReview", callerAudit.GetProperty("status").GetString());

        // Core contract MUST still hold A-01 unverified pending Codex & Task E sign-off
        Assert.Equal(
            PrincipalAxisMomentVerificationStatus.UnverifiedPendingA01,
            CoordinateSystemConvention.CanonicalCufsm.PrincipalAxisMomentStatus);
    }

    [Fact]
    public void DerivedSmallSuite_BcCouplingPureBendingAndClosedBox_ValidateExpectedProperties()
    {
        string repoRoot = FindRepoRoot();
        string smallDir = Path.Combine(repoRoot, "benchmarks", "fixtures", "derived_small_suite");

        // 1. Multi-term BC coupling & sparse term DOF alignment
        using (JsonDocument bcDoc = JsonDocument.Parse(File.ReadAllText(Path.Combine(smallDir, "bc_multiterm.json"))))
        {
            JsonElement bcRoot = bcDoc.RootElement;
            Assert.True(bcRoot.GetProperty("ssSingleTermUnionCheck").GetProperty("maxRelDiff").GetDouble() < 1e-10);

            DofMap sparseDofMap = DofMap.Create([.. Enumerable.Range(1, 10)], [1, 3, 5]);
            Assert.Equal(120, sparseDofMap.TotalDofCount);

            var subcases = bcRoot.GetProperty("cases").EnumerateArray().ToDictionary(
                c => c.GetProperty("subcaseId").GetString()!,
                c => c,
                StringComparer.Ordinal);

            // S-S [1,2,3] off-diagonal I1 is 0
            double[][] ssI1 = Read2DMatrix(subcases["ss_123"].GetProperty("integrals").GetProperty("I1"));
            Assert.Equal(0.0, ssI1[0][1], precision: 12);
            Assert.Equal(0.0, ssI1[0][2], precision: 12);

            // C-C [1,3,5] has nonzero |m-n|=2 coupling (I1(1,3) = -L/8 = -7.5)
            double[][] cc135I1 = Read2DMatrix(subcases["cc_135"].GetProperty("integrals").GetProperty("I1"));
            Assert.Equal(-7.5, cc135I1[0][1], precision: 12);
            Assert.Equal(-7.5, cc135I1[1][2], precision: 12);
            Assert.Equal(0.0, cc135I1[0][2], precision: 12);

            // S-C [1,2,3] has nonzero |m-n|=1 coupling, while S-C [1,3,5] has zero off-diagonal coupling
            double[][] sc123I1 = Read2DMatrix(subcases["sc_123"].GetProperty("integrals").GetProperty("I1"));
            Assert.True(Math.Abs(sc123I1[0][1]) > 1.0);
            double[][] sc135I1 = Read2DMatrix(subcases["sc_135"].GetProperty("integrals").GetProperty("I1"));
            Assert.Equal(0.0, sc135I1[0][1], precision: 12);

            // Independent C# residual verification on sparse C-C [1,3,5] and S-C [1,3,5] binary matrices
            foreach (string id in new[] { "cc_135", "sc_135" })
            {
                JsonElement sc = subcases[id];
                double[] kMat = ReadFloat64LittleEndian(Path.Combine(smallDir, $"bc_{id}_K.bin"), 120 * 120);
                double[] kgMat = ReadFloat64LittleEndian(Path.Combine(smallDir, $"bc_{id}_Kg.bin"), 120 * 120);
                double lf1 = sc.GetProperty("loadFactors")[0].GetDouble();
                double[] phi1 = [.. sc.GetProperty("mode1Vector").EnumerateArray().Select(e => e.GetDouble())];
                double res = ComputeNormalizedResidualFrobenius(kMat, kgMat, 120, lf1, phi1);
                Assert.True(res <= 1e-12, $"Sparse BC case {id} mode-1 residual {res:E3} exceeded 1e-12.");
            }
        }

        // 2. Pure bending indefinite Kg (both positive and negative QZ roots)
        using (JsonDocument pbDoc = JsonDocument.Parse(File.ReadAllText(Path.Combine(smallDir, "pure_bending_indefinite.json"))))
        {
            foreach (JsonElement c in pbDoc.RootElement.GetProperty("cases").EnumerateArray())
            {
                Assert.Equal(20, c.GetProperty("fullQzPositiveFiniteCount").GetInt32());
                Assert.Equal(20, c.GetProperty("fullQzNegativeFiniteCount").GetInt32());
                Assert.True(c.GetProperty("eigsVsQzMaxRelDiff").GetDouble() < 1e-12);
            }
        }

        // 3. Closed box 170x170x4 mm (centerline 166x166 mm): exact Bredt-Batho J and NaN shear center / Cw
        using (JsonDocument boxDoc = JsonDocument.Parse(File.ReadAllText(Path.Combine(smallDir, "closed_box.json"))))
        {
            JsonElement hProps = boxDoc.RootElement.GetProperty("helpersCutwpProp2");
            Assert.Equal(2656.0, hProps.GetProperty("A").GetDouble(), precision: 10);
            Assert.Equal(18_297_184.0, hProps.GetProperty("J").GetDouble(), precision: 6);
            Assert.True(hProps.GetProperty("XsIsNaN").GetBoolean());
            Assert.True(hProps.GetProperty("YsIsNaN").GetBoolean());
            Assert.True(hProps.GetProperty("CwIsNaN").GetBoolean());
            Assert.Equal(JsonValueKind.Null, hProps.GetProperty("Xs").ValueKind);
            Assert.Equal(JsonValueKind.Null, hProps.GetProperty("Cw").ValueKind);
        }
    }

    private static double[][] Read2DMatrix(JsonElement element)
        => [.. element.EnumerateArray().Select(row => row.EnumerateArray().Select(v => v.GetDouble()).ToArray())];
}
