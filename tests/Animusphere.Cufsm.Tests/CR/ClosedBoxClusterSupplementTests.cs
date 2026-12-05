using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Animusphere.Cufsm.Engineering;
using Xunit;

namespace Animusphere.Cufsm.Tests.CR;

public sealed class ClosedBoxClusterSupplementTests
{
    private const string LockedUpstreamCommit = "ab449cef8d05bb489df591d2e5b4e74571a793f5";
    private const string FrozenManifestSha256 = "ba143be4736c3a604cafd52eb3f1f4fcc857e96b92bd566e2f7b5a1c25e64d94";
    private const double ClusterGapTolerance = 1e-6;
    private const double ResidualFrobeniusLimit = 1e-8;
    private const double IsolatedMacMin = 0.999;
    private const double ClusterPrincipalAngleMaxRad = 1e-6;
    private const double RootRelDiffLimit = 0.001;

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

    private static double[] GetColumn(double[] colMajor, int rows, int col0Based)
    {
        var vec = new double[rows];
        Array.Copy(colMajor, col0Based * rows, vec, 0, rows);
        return vec;
    }

    private static double ComputeNormalizedResidualFrobenius(
        double[] kColMajor,
        double[] kgColMajor,
        int n,
        double lambda,
        double[] phi,
        bool symmetrizeKg)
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
                double kgij = symmetrizeKg
                    ? 0.5 * (kgColMajor[colOffset + row] + kgColMajor[row * n + col])
                    : kgColMajor[colOffset + row];
                kFroSq += kij * kij;
                kgFroSq += kgij * kgij;
                r[row] += (kij - lambda * kgij) * phiCol;
            }
        }

        double rNormSq = 0.0;
        double phiNormSq = 0.0;
        for (int i = 0; i < n; i++)
        {
            rNormSq += r[i] * r[i];
            phiNormSq += phi[i] * phi[i];
        }

        double denom = (Math.Sqrt(kFroSq) + Math.Abs(lambda) * Math.Sqrt(kgFroSq)) * Math.Sqrt(phiNormSq);
        Assert.True(denom > 0.0 && double.IsFinite(denom), "Residual denominator must be finite and positive.");
        return Math.Sqrt(rNormSq) / denom;
    }

    private static double Dot(double[] a, double[] b)
    {
        double sum = 0.0;
        for (int i = 0; i < a.Length; i++)
        {
            sum += a[i] * b[i];
        }

        return sum;
    }

    private static double Norm2(double[] a) => Math.Sqrt(Dot(a, a));

    private static double[] Normalize(double[] a)
    {
        double nrm = Norm2(a);
        Assert.True(nrm > 0.0 && double.IsFinite(nrm));
        var u = new double[a.Length];
        for (int i = 0; i < a.Length; i++)
        {
            u[i] = a[i] / nrm;
        }

        return u;
    }

    private static double[][] Orthonormalize2(double[] v0, double[] v1)
    {
        // Twice-iterated Modified Gram-Schmidt for full double precision
        double[] q0 = Normalize(v0);
        var w = (double[])v1.Clone();
        for (int pass = 0; pass < 2; pass++)
        {
            double proj = Dot(q0, w);
            for (int i = 0; i < w.Length; i++)
            {
                w[i] -= proj * q0[i];
            }
        }

        double wNorm = Norm2(w);
        Assert.True(wNorm > 1e-8 * Norm2(v1), $"Subspace rank loss detected: residual norm {wNorm:E3}.");
        double[] q1 = Normalize(w);
        return [q0, q1];
    }

    private static double MaxPrincipalAngle2D(double[][] u, double[][] v)
    {
        // High-precision principal angle via largest singular value of S = U - V * (V^T * U)
        // For 2-D subspaces, S is n x 2, so S^T * S is a symmetric 2x2 matrix whose max eigenvalue is sin^2(theta_max).
        int n = u[0].Length;
        double[][] sCols = new double[2][];
        for (int j = 0; j < 2; j++)
        {
            double c0 = Dot(v[0], u[j]);
            double c1 = Dot(v[1], u[j]);
            var s = new double[n];
            for (int i = 0; i < n; i++)
            {
                s[i] = u[j][i] - (c0 * v[0][i] + c1 * v[1][i]);
            }

            sCols[j] = s;
        }

        double g00 = Dot(sCols[0], sCols[0]);
        double g01 = Dot(sCols[0], sCols[1]);
        double g11 = Dot(sCols[1], sCols[1]);
        double halfTrace = 0.5 * (g00 + g11);
        double halfDiff = 0.5 * (g00 - g11);
        double maxEig = Math.Max(0.0, halfTrace + Math.Sqrt(halfDiff * halfDiff + g01 * g01));
        double sinMax = Math.Min(1.0, Math.Sqrt(maxEig));
        return Math.Asin(sinMax);
    }

    private static List<(int Start0, int End0Exclusive)> DetectClusters(double[] roots)
    {
        var result = new List<(int, int)>();
        if (roots.Length == 0)
        {
            return result;
        }

        int start = 0;
        for (int i = 1; i < roots.Length; i++)
        {
            double a = roots[i - 1];
            double b = roots[i];
            if (Math.Abs(b - a) > ClusterGapTolerance * Math.Max(Math.Abs(a), Math.Abs(b)))
            {
                result.Add((start, i));
                start = i;
            }
        }

        result.Add((start, roots.Length));
        return result;
    }

    private static double[] ApplyP90SquareBox(double[] vec, int nnodes, int termCount)
    {
        // 90-deg CCW rotation (x,z)->(-z,x) on 8-node square box:
        // node i -> (i + 2) % 8; U'=-W, V'=+V, W'=+U, R'=+R
        int termDofs = 4 * nnodes;
        var outVec = new double[vec.Length];
        for (int t = 0; t < termCount; t++)
        {
            int offset = t * termDofs;
            for (int i = 0; i < nnodes; i++)
            {
                int j = (i + 2) % nnodes;
                int ui = offset + 2 * i;
                int vi = offset + 2 * i + 1;
                int wi = offset + 2 * nnodes + 2 * i;
                int ri = offset + 2 * nnodes + 2 * i + 1;

                int uj = offset + 2 * j;
                int vj = offset + 2 * j + 1;
                int wj = offset + 2 * nnodes + 2 * j;
                int rj = offset + 2 * nnodes + 2 * j + 1;

                outVec[uj] = -vec[wi];
                outVec[vj] = vec[vi];
                outVec[wj] = vec[ui];
                outVec[rj] = vec[ri];
            }
        }

        return outVec;
    }

    private static double ComputeP90MatrixCommutatorRelFro(double[] matColMajor, int n, int nnodes, int termCount)
    {
        // Computes ||P90 * M - M * P90||_F / ||M||_F (equivalent to ||P90^T M P90 - M||_F / ||M||_F since P90 is orthogonal)
        double matFroSq = 0.0;
        double diffFroSq = 0.0;

        // Apply column-by-column: compare P90 * (M * e_c) with M * (P90 * e_c)
        for (int c = 0; c < n; c++)
        {
            double[] mEc = GetColumn(matColMajor, n, c);
            foreach (double v in mEc)
            {
                matFroSq += v * v;
            }

            double[] lhs = ApplyP90SquareBox(mEc, nnodes, termCount);

            var ec = new double[n];
            ec[c] = 1.0;
            double[] pEc = ApplyP90SquareBox(ec, nnodes, termCount);

            var rhs = new double[n];
            for (int col = 0; col < n; col++)
            {
                double coeff = pEc[col];
                if (coeff == 0.0)
                {
                    continue;
                }

                int colOff = col * n;
                for (int row = 0; row < n; row++)
                {
                    rhs[row] += matColMajor[colOff + row] * coeff;
                }
            }

            for (int row = 0; row < n; row++)
            {
                double d = lhs[row] - rhs[row];
                diffFroSq += d * d;
            }
        }

        return Math.Sqrt(diffFroSq) / Math.Sqrt(matFroSq);
    }

    private static void AssertPrefixSubspacesAgree(
        double[] refRoots,
        double[] refModesColMajor,
        double[] candRoots,
        double[] candModesColMajor,
        int n,
        int count,
        string label)
    {
        for (int i = 0; i < count; i++)
        {
            double rel = Math.Abs(candRoots[i] - refRoots[i]) / Math.Abs(refRoots[i]);
            Assert.True(
                rel <= RootRelDiffLimit,
                string.Create(CultureInfo.InvariantCulture, $"{label} root {i + 1} relDiff {rel:E3} > {RootRelDiffLimit:E3}."));
        }

        List<(int Start0, int End0Exclusive)> clusters = DetectClusters(refRoots[..count]);
        foreach ((int start0, int end0) in clusters)
        {
            int dim = end0 - start0;
            if (dim == 1)
            {
                double[] a = Normalize(GetColumn(refModesColMajor, n, start0));
                double[] b = Normalize(GetColumn(candModesColMajor, n, start0));
                double dot = Dot(a, b);
                double mac = dot * dot;
                Assert.True(
                    mac >= IsolatedMacMin,
                    string.Create(CultureInfo.InvariantCulture, $"{label} mode {start0 + 1} MAC {mac:F12} < {IsolatedMacMin}."));
            }
            else if (dim == 2)
            {
                double[][] u = Orthonormalize2(
                    GetColumn(refModesColMajor, n, start0),
                    GetColumn(refModesColMajor, n, start0 + 1));
                double[][] v = Orthonormalize2(
                    GetColumn(candModesColMajor, n, start0),
                    GetColumn(candModesColMajor, n, start0 + 1));
                double theta = MaxPrincipalAngle2D(u, v);
                Assert.True(
                    theta <= ClusterPrincipalAngleMaxRad,
                    string.Create(CultureInfo.InvariantCulture, $"{label} cluster {start0 + 1}..{end0} principal angle {theta:E3} rad > {ClusterPrincipalAngleMaxRad:E3}."));
            }
            else
            {
                Assert.Fail($"Unexpected cluster dimension {dim} at {start0 + 1}..{end0} in {label}.");
            }
        }
    }

    [Fact]
    public void FrozenBaseline_All71FixturesAndManifestSha256_AreCompletelyUnchanged()
    {
        string repoRoot = FindRepoRoot();
        string fixturesDir = Path.Combine(repoRoot, "benchmarks", "fixtures");
        string manifestPath = Path.Combine(fixturesDir, "manifest.json");

        Assert.Equal(FrozenManifestSha256, ComputeSha256Hex(manifestPath));

        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(manifestPath));
        JsonElement files = doc.RootElement.GetProperty("files");
        Assert.Equal(71, files.GetArrayLength());

        var manifested = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonElement f in files.EnumerateArray())
        {
            string rel = f.GetProperty("path").GetString()!;
            long expectedBytes = f.GetProperty("bytes").GetInt64();
            string expectedSha = f.GetProperty("sha256").GetString()!;
            Assert.True(manifested.Add(rel));

            string full = Path.Combine(fixturesDir, rel.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(File.Exists(full), $"Frozen fixture missing: {rel}");
            Assert.Equal(expectedBytes, new FileInfo(full).Length);
            Assert.Equal(expectedSha, ComputeSha256Hex(full));
        }

        string[] diskFiles = Directory.EnumerateFiles(fixturesDir, "*", SearchOption.AllDirectories)
            .Select(p => Path.GetRelativePath(fixturesDir, p).Replace('\\', '/'))
            .Where(rel => !string.Equals(rel, "manifest.json", StringComparison.Ordinal))
            .OrderBy(rel => rel, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(manifested.OrderBy(k => k, StringComparer.Ordinal).ToArray(), diskFiles);
    }

    [Fact]
    public void CandidateManifest_IsMarkedPendingN2Review_HasCleanProvenanceAndValidHashes()
    {
        string repoRoot = FindRepoRoot();
        string suppDir = Path.Combine(repoRoot, "benchmarks", "supplements", "CR-v1");
        string manifestPath = Path.Combine(suppDir, "manifest.json");
        Assert.True(File.Exists(manifestPath), $"Missing CR-v1 manifest: {manifestPath}");

        string manifestText = File.ReadAllText(manifestPath);
        Assert.DoesNotContain(@"C:\Users\", manifestText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(@"D:\00-Code\", manifestText, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("license_number", manifestText, StringComparison.OrdinalIgnoreCase);

        using JsonDocument doc = JsonDocument.Parse(manifestText);
        JsonElement root = doc.RootElement;

        // Candidate status must NEVER claim to be frozen or supersede frozen fixtures
        Assert.Equal("1.0.0", root.GetProperty("schemaVersion").GetString());
        Assert.Equal("CR-v1", root.GetProperty("supplementVersion").GetString());
        Assert.Equal("CandidatePendingN2Review", root.GetProperty("status").GetString());
        Assert.False(root.GetProperty("supersedesFrozenFixtures").GetBoolean());

        // Upstream locked commit & read-only provenance
        JsonElement upstream = root.GetProperty("upstream");
        Assert.Equal(LockedUpstreamCommit, upstream.GetProperty("commit").GetString());
        Assert.True(upstream.GetProperty("sourceRepoReadOnlyVerified").GetBoolean());
        Assert.True(root.GetProperty("isolationPatches").GetProperty("matchesTaskCFrozenObserverPatch").GetBoolean());

        // Frozen baseline integrity record
        JsonElement frozen = root.GetProperty("frozenBaselineIntegrity");
        Assert.Equal(FrozenManifestSha256, frozen.GetProperty("frozenManifestSha256").GetString());
        Assert.Equal(71, frozen.GetProperty("frozenFileCount").GetInt32());
        Assert.True(frozen.GetProperty("all71FrozenHashesVerified").GetBoolean());
        Assert.False(frozen.GetProperty("frozenFixturesModified").GetBoolean());

        // Repeat export Run 1 vs Run 2 verification
        JsonElement repeat = root.GetProperty("repeatExportComparison");
        Assert.Equal(2, repeat.GetProperty("runsCompared").GetInt32());
        Assert.True(repeat.GetProperty("allCaseFilesByteIdentical").GetBoolean());
        Assert.Equal(0.0, repeat.GetProperty("overallMaxEigenvalueRelDiff").GetDouble(), precision: 15);
        Assert.Equal(0.0, repeat.GetProperty("overallMaxBinaryAbsDiff").GetDouble(), precision: 15);

        // One-to-many legacy mapping covers both truncated closed-box compression cases
        JsonElement mapping = root.GetProperty("legacyToSupplementMapping");
        Assert.Equal(2, mapping.GetArrayLength());
        var mappedCases = mapping.EnumerateArray()
            .Select(m => (
                Legacy: m.GetProperty("legacyCaseId").GetString(),
                Field: m.GetProperty("legacyField").GetString(),
                LegacyCount: m.GetProperty("legacyRootCount").GetInt32(),
                CompletedCount: m.GetProperty("supplementCompletedRootCount").GetInt32(),
                FileCount: m.GetProperty("supplementFiles").GetArrayLength()))
            .ToList();
        Assert.Contains(mappedCases, x => x is { Legacy: "derived_closed_box", Field: "ssUniformCompressionA200mm", LegacyCount: 6, CompletedCount: 7 } && x.FileCount >= 9);
        Assert.Contains(mappedCases, x => x is { Legacy: "derived_closed_box", Field: "ccUniformCompressionL3000mmM123", LegacyCount: 6, CompletedCount: 7 } && x.FileCount >= 9);

        // Cross-check resolved upstream file hashes against reference/manifests/snapshot.tsv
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

        foreach (JsonProperty prop in root.GetProperty("searchPathAndResolution").GetProperty("resolvedFileHashes").EnumerateObject())
        {
            Assert.True(snapshotHashes.TryGetValue(prop.Name, out string? expectedSha), $"Upstream file '{prop.Name}' missing from snapshot.tsv.");
            Assert.Equal(expectedSha, prop.Value.GetProperty("sha256UpstreamBlob").GetString());
        }

        // Verify every candidate file listed in manifest.json matches disk bytes & SHA-256
        var manifested = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonElement f in root.GetProperty("files").EnumerateArray())
        {
            string rel = f.GetProperty("path").GetString()!;
            long expectedBytes = f.GetProperty("bytes").GetInt64();
            string expectedSha = f.GetProperty("sha256").GetString()!;
            Assert.True(manifested.Add(rel));
            Assert.False(string.IsNullOrWhiteSpace(f.GetProperty("source").GetString()));
            Assert.Equal("derived_closed_box", f.GetProperty("legacyId").GetString());

            string full = Path.Combine(suppDir, rel.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(File.Exists(full), $"Candidate supplement file missing: {rel}");
            Assert.Equal(expectedBytes, new FileInfo(full).Length);
            Assert.Equal(expectedSha, ComputeSha256Hex(full));

            if (rel.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || rel.EndsWith(".log", StringComparison.OrdinalIgnoreCase))
            {
                string text = File.ReadAllText(full);
                Assert.DoesNotContain(@"C:\Users\", text, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(@"D:\00-Code\", text, StringComparison.OrdinalIgnoreCase);
            }
        }

        string[] diskFiles = Directory.EnumerateFiles(suppDir, "*", SearchOption.AllDirectories)
            .Select(p => Path.GetRelativePath(suppDir, p).Replace('\\', '/'))
            .Where(rel => !string.Equals(rel, "manifest.json", StringComparison.Ordinal))
            .OrderBy(rel => rel, StringComparer.Ordinal)
            .ToArray();

        Assert.Equal(manifested.OrderBy(k => k, StringComparer.Ordinal).ToArray(), diskFiles);
    }

    [Theory]
    [InlineData("ssUniformCompressionA200mm", 32, new[] { 1 }, 8)]
    [InlineData("ccUniformCompressionL3000mmM123", 96, new[] { 1, 2, 3 }, 9)]
    public void ClosedBoxClusters_IndependentCSharpVerification_ResidualsSubspaceAnglesAndD4Symmetry(
        string caseId,
        int expectedDofCount,
        int[] expectedTerms,
        int expectedNextCompleteK)
    {
        string repoRoot = FindRepoRoot();
        string caseDir = Path.Combine(repoRoot, "benchmarks", "supplements", "CR-v1", caseId);
        string frozenBoxPath = Path.Combine(repoRoot, "benchmarks", "fixtures", "derived_small_suite", "closed_box.json");

        using JsonDocument frozenBoxDoc = JsonDocument.Parse(File.ReadAllText(frozenBoxPath));
        double[] frozen6 = [.. frozenBoxDoc.RootElement.GetProperty(caseId).EnumerateArray().Select(e => e.GetDouble())];
        Assert.Equal(6, frozen6.Length);

        using JsonDocument caseDoc = JsonDocument.Parse(File.ReadAllText(Path.Combine(caseDir, "case.json")));
        JsonElement root = caseDoc.RootElement;
        Assert.Equal("CandidatePendingN2Review", root.GetProperty("candidateStatus").GetString());
        Assert.Equal(caseId, root.GetProperty("caseId").GetString());
        Assert.Equal("derived_closed_box", root.GetProperty("legacyFrozenCaseId").GetString());

        // 1. Verify DofMap alignment with Animusphere.Cufsm.Engineering.DofMap
        DofMap dofMap = DofMap.Create([1, 2, 3, 4, 5, 6, 7, 8], expectedTerms);
        Assert.Equal(expectedDofCount, dofMap.TotalDofCount);
        Assert.Equal(expectedDofCount, root.GetProperty("dofMapping").GetProperty("totalDofCount").GetInt32());
        Assert.Equal(expectedDofCount, root.GetProperty("dofMapping").GetProperty("entries").GetArrayLength());

        // 2. Load K, Kg, R binaries and verify R == I and symmetry
        double[] kMat = ReadFloat64LittleEndian(Path.Combine(caseDir, "K.bin"), expectedDofCount * expectedDofCount);
        double[] kgMat = ReadFloat64LittleEndian(Path.Combine(caseDir, "Kg.bin"), expectedDofCount * expectedDofCount);
        double[] rMat = ReadFloat64LittleEndian(Path.Combine(caseDir, "R.bin"), expectedDofCount * expectedDofCount);

        for (int c = 0; c < expectedDofCount; c++)
        {
            for (int r = 0; r < expectedDofCount; r++)
            {
                double expectedR = r == c ? 1.0 : 0.0;
                Assert.Equal(expectedR, rMat[c * expectedDofCount + r]);
            }
        }

        // 3. Verify frozen 6-root replay exact match & completed cluster = 7 with large gap to root 8
        JsonElement replay = root.GetProperty("replayK6Verification");
        Assert.True(replay.GetProperty("obsVsFrozenMaxRelDiff").GetDouble() <= 1e-12);
        Assert.Equal(0.0, replay.GetProperty("obsVsOrigK6").GetProperty("maxEigenvalueRelDiff").GetDouble(), precision: 15);
        Assert.Equal(0.0, replay.GetProperty("obsVsOrigK8").GetProperty("maxEigenvalueRelDiff").GetDouble(), precision: 15);

        JsonElement rec = root.GetProperty("completedClusterRecommendation");
        Assert.Equal(6, rec.GetProperty("requestedBaseK").GetInt32());
        Assert.Equal(7, rec.GetProperty("completedPrefixCount").GetInt32());
        Assert.Equal(expectedNextCompleteK, rec.GetProperty("nextClusterCompletePrefixCount").GetInt32());

        var stepsByK = root.GetProperty("escalationSteps").EnumerateArray()
            .ToDictionary(s => s.GetProperty("requestedNeigs").GetInt32(), s => s);
        double[] lfsK6 = [.. stepsByK[6].GetProperty("loadFactors").EnumerateArray().Select(e => e.GetDouble())];
        double[] lfsK7 = [.. stepsByK[7].GetProperty("loadFactors").EnumerateArray().Select(e => e.GetDouble())];
        double[] lfsK8 = [.. stepsByK[8].GetProperty("loadFactors").EnumerateArray().Select(e => e.GetDouble())];
        double[] lfsK9 = [.. stepsByK[9].GetProperty("loadFactors").EnumerateArray().Select(e => e.GetDouble())];
        double[] lfsFullChol = [.. root.GetProperty("fullSpectrum").GetProperty("cholSortedEigenvalues").EnumerateArray().Select(e => e.GetDouble())];

        Assert.Equal(expectedDofCount, lfsFullChol.Length);
        Assert.Equal(expectedDofCount, root.GetProperty("fullSpectrum").GetProperty("positiveFiniteCount").GetInt32());
        Assert.Equal(0, root.GetProperty("fullSpectrum").GetProperty("negativeFiniteCount").GetInt32());
        Assert.Equal(0, root.GetProperty("fullSpectrum").GetProperty("infiniteCount").GetInt32());

        for (int i = 0; i < 6; i++)
        {
            double relFrozen = Math.Abs(lfsK6[i] - frozen6[i]) / Math.Abs(frozen6[i]);
            Assert.True(relFrozen <= 1e-12, $"{caseId} frozen root {i + 1} relDiff {relFrozen:E3}.");
        }

        // Verify cluster (6,7) spread <= 1e-6 and gap to root 8 >> 1e-6
        double spread67 = Math.Abs(lfsK8[6] - lfsK8[5]) / Math.Max(Math.Abs(lfsK8[6]), Math.Abs(lfsK8[5]));
        double gap78 = Math.Abs(lfsK8[7] - lfsK8[6]) / Math.Max(Math.Abs(lfsK8[7]), Math.Abs(lfsK8[6]));
        Assert.True(spread67 <= ClusterGapTolerance, $"{caseId} cluster (6,7) spread {spread67:E3} > {ClusterGapTolerance:E3}.");
        Assert.True(gap78 > 0.05, $"{caseId} post-cluster gap 7->8 {gap78:E3} unexpectedly small.");

        // 4. Independent C# original-matrix residual check (raw unsymmetrized K, Kg AND symmetrized Kg)
        double[] modesK7 = ReadFloat64LittleEndian(Path.Combine(caseDir, "modes_eigs_k7.bin"), expectedDofCount * 7);
        double[] modesK8 = ReadFloat64LittleEndian(Path.Combine(caseDir, "modes_eigs_k8.bin"), expectedDofCount * 8);
        double[] modesK9 = ReadFloat64LittleEndian(Path.Combine(caseDir, "modes_eigs_k9.bin"), expectedDofCount * 9);
        double[] modesChol = ReadFloat64LittleEndian(Path.Combine(caseDir, "modes_full_chol.bin"), expectedDofCount * expectedDofCount);

        for (int m = 0; m < 7; m++)
        {
            double resRawK8 = ComputeNormalizedResidualFrobenius(kMat, kgMat, expectedDofCount, lfsK8[m], GetColumn(modesK8, expectedDofCount, m), symmetrizeKg: false);
            double resSymK8 = ComputeNormalizedResidualFrobenius(kMat, kgMat, expectedDofCount, lfsK8[m], GetColumn(modesK8, expectedDofCount, m), symmetrizeKg: true);
            double resRawK7 = ComputeNormalizedResidualFrobenius(kMat, kgMat, expectedDofCount, lfsK7[m], GetColumn(modesK7, expectedDofCount, m), symmetrizeKg: false);
            Assert.True(resRawK8 <= ResidualFrobeniusLimit, $"{caseId} k8 mode {m + 1} raw Fro residual {resRawK8:E3}.");
            Assert.True(resSymK8 <= ResidualFrobeniusLimit, $"{caseId} k8 mode {m + 1} sym Fro residual {resSymK8:E3}.");
            Assert.True(resRawK7 <= ResidualFrobeniusLimit, $"{caseId} k7 mode {m + 1} raw Fro residual {resRawK7:E3}.");
        }

        for (int m = 0; m < expectedDofCount; m++)
        {
            double resChol = ComputeNormalizedResidualFrobenius(kMat, kgMat, expectedDofCount, lfsFullChol[m], GetColumn(modesChol, expectedDofCount, m), symmetrizeKg: false);
            Assert.True(resChol <= ResidualFrobeniusLimit, $"{caseId} full_chol mode {m + 1} raw Fro residual {resChol:E3}.");
        }

        // 5. Independent C# subspace dimension & principal angle checks
        AssertPrefixSubspacesAgree(lfsFullChol, modesChol, lfsK8, modesK8, expectedDofCount, 7, $"{caseId} eigs(k=8) vs full_chol (1..7)");
        AssertPrefixSubspacesAgree(lfsFullChol, modesChol, lfsK7, modesK7, expectedDofCount, 7, $"{caseId} eigs(k=7) vs full_chol (1..7)");
        AssertPrefixSubspacesAgree(lfsK8, modesK8, lfsK7, modesK7, expectedDofCount, 7, $"{caseId} eigs(k=7) vs eigs(k=8) (1..7)");
        AssertPrefixSubspacesAgree(lfsFullChol, modesChol, lfsK9, modesK9, expectedDofCount, expectedNextCompleteK, $"{caseId} eigs(k=9) vs full_chol (1..{expectedNextCompleteK})");

        // 6. Independent C# analytical D4 90-deg rotation symmetry proof on K, Kg and doublet subspaces (2,3) & (6,7)
        double kComm = ComputeP90MatrixCommutatorRelFro(kMat, expectedDofCount, 8, expectedTerms.Length);
        double kgComm = ComputeP90MatrixCommutatorRelFro(kgMat, expectedDofCount, 8, expectedTerms.Length);
        Assert.True(kComm < 1e-14, $"{caseId} P90 commutator on K = {kComm:E3}");
        Assert.True(kgComm < 1e-14, $"{caseId} P90 commutator on Kg = {kgComm:E3}");

        foreach ((int cStart0, string cName) in new[] { (1, "cluster (2,3)"), (5, "cluster (6,7)") })
        {
            double[][] q = Orthonormalize2(
                GetColumn(modesK8, expectedDofCount, cStart0),
                GetColumn(modesK8, expectedDofCount, cStart0 + 1));
            double[] pq0 = ApplyP90SquareBox(q[0], 8, expectedTerms.Length);
            double[] pq1 = ApplyP90SquareBox(q[1], 8, expectedTerms.Length);

            // Projected 2x2 matrix M = Q^T * P90 * Q
            double m00 = Dot(q[0], pq0);
            double m01 = Dot(q[0], pq1);
            double m10 = Dot(q[1], pq0);
            double m11 = Dot(q[1], pq1);

            // Verify P90 invariance: ||P90*Q - Q*M||_F
            double invErrSq = 0.0;
            for (int i = 0; i < expectedDofCount; i++)
            {
                double e0 = pq0[i] - (m00 * q[0][i] + m10 * q[1][i]);
                double e1 = pq1[i] - (m01 * q[0][i] + m11 * q[1][i]);
                invErrSq += e0 * e0 + e1 * e1;
            }

            Assert.True(Math.Sqrt(invErrSq) < 1e-9, $"{caseId} {cName} P90 invariance error {Math.Sqrt(invErrSq):E3}.");
            Assert.True(Math.Abs(m00 + m11) < 1e-11, $"{caseId} {cName} P90 trace != 0 ({m00 + m11:E3}).");
            Assert.True(Math.Abs((m00 * m11 - m01 * m10) - 1.0) < 1e-11, $"{caseId} {cName} P90 det != +1.");

            // M^2 + I_2 == 0 proves C4 eigenvalues are +/-i (2-D E irreducible representation of D4)
            double s00 = m00 * m00 + m01 * m10 + 1.0;
            double s01 = m00 * m01 + m01 * m11;
            double s10 = m10 * m00 + m11 * m10;
            double s11 = m10 * m01 + m11 * m11 + 1.0;
            double sqPlusIErr = Math.Sqrt(s00 * s00 + s01 * s01 + s10 * s10 + s11 * s11);
            Assert.True(sqPlusIErr < 1e-11, $"{caseId} {cName} ||M^2 + I||_F = {sqPlusIErr:E3}.");
        }
    }
}
