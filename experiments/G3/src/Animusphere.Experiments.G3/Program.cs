using System.Buffers.Binary;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Loading;
using Animusphere.Cufsm.Longitudinal;
using Animusphere.Cufsm.MatrixAssembly;

namespace Animusphere.Experiments.G3;

internal static class Program
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
    };
    public static int Main(string[] args)
    {
        if (args.Length == 0)
        {
            PrintUsage();
            return 2;
        }

        try
        {
            string cmd = args[0];
            var opts = ParseOptions(args.Skip(1).ToArray());

            return cmd switch
            {
                "--worker" => IsolatedNativeWorkerClient.RunWorkerMain(
                    RequireOpt(opts, "--native-path"),
                    opts.ContainsKey("--allow-fault-fixture")),
                "--abi-direct-selftest" => AbiAndCounterexampleSuite.RunDirectAbiSelfTest(RequireOpt(opts, "--native-dir")),
                "probe" => RunProbe(RequireOpt(opts, "--native-dir")),
                "verify-abi" => RunVerifyAbi(RequireOpt(opts, "--native-dir"), opts.GetValueOrDefault("--fault-dll"), opts.GetValueOrDefault("--out")),
                "compare" => RunSolverComparison(RequireOpt(opts, "--native-dir"), RequireOpt(opts, "--repo-root"), opts.GetValueOrDefault("--g2-archive"), RequireOpt(opts, "--out")),
                "certify-all" => RunFullCertificationSuite(
                    RequireOpt(opts, "--native-dir"),
                    RequireOpt(opts, "--repo-root"),
                    opts.GetValueOrDefault("--g2-archive"),
                    RequireOpt(opts, "--out")),
                "verify-g3r" => RunG3RGapAndBoundarySuite(
                    RequireOpt(opts, "--native-dir"),
                    RequireOpt(opts, "--repo-root"),
                    RequireOpt(opts, "--g2-archive"),
                    RequireOpt(opts, "--out")),
                "verify-resource-guard" => RunResourceGuardVerificationSuite(
                    RequireOpt(opts, "--native-dir"),
                    RequireOpt(opts, "--fault-dll"),
                    RequireOpt(opts, "--g2-archive"),
                    opts.GetValueOrDefault("--out")),
                _ => UnknownCommand(cmd)
            };
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"FATAL: {ex.GetType().Name}: {ex.Message}");
            return 1;
        }
    }

    private static int UnknownCommand(string cmd)
    {
        Console.Error.WriteLine($"Unknown command: {cmd}");
        PrintUsage();
        return 2;
    }

    private static void PrintUsage()
    {
        Console.WriteLine("Animusphere G3 Isolated Native Prototype CLI (.NET 10, C ABI v1)");
        Console.WriteLine("Commands:");
        Console.WriteLine("  probe       --native-dir <dir>");
        Console.WriteLine("  verify-abi  --native-dir <dir> [--fault-dll <path>] [--out <dir>]");
        Console.WriteLine("  compare     --native-dir <dir> --repo-root <dir> [--g2-archive <dir>] --out <dir>");
        Console.WriteLine("  certify-all --native-dir <dir> --repo-root <dir> [--g2-archive <dir>] --out <dir>");
        Console.WriteLine("  verify-g3r            --native-dir <dir> --repo-root <dir> --g2-archive <dir> --out <dir>");
        Console.WriteLine("  verify-resource-guard --native-dir <dir> --fault-dll <path> --g2-archive <dir> [--out <dir>]");
    }

    private static Dictionary<string, string> ParseOptions(string[] args)
    {
        var d = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i].StartsWith("--"))
            {
                if (i + 1 < args.Length && !args[i + 1].StartsWith("--"))
                {
                    d[args[i]] = args[i + 1];
                    i++;
                }
                else
                {
                    d[args[i]] = "true";
                }
            }
        }
        return d;
    }

    private static string RequireOpt(Dictionary<string, string> opts, string key)
    {
        if (!opts.TryGetValue(key, out string? v) || string.IsNullOrWhiteSpace(v))
            throw new ArgumentException($"Missing required option {key}");
        return v;
    }

    private static int RunProbe(string nativeDir)
    {
        var budget = new G3BudgetV1();
        using var cli = new IsolatedNativeWorkerClient(nativeDir, budget);
        var info = cli.CapabilityProbe()!;
        var cap = AbiAndCounterexampleSuite.BuildCapabilityRecord(info, cli.MemoryLimitMechanism, budget);
        Console.WriteLine(JsonSerializer.Serialize(new { probe = info, capability = cap }, JsonOpts));
        return 0;
    }

    private static int RunVerifyAbi(string nativeDir, string? faultDll, string? outDir)
    {
        var abiResults = AbiAndCounterexampleSuite.RunAbiAndLoadingSuite(nativeDir, faultDll);
        var ceResults = AbiAndCounterexampleSuite.RunBoundaryAndCounterexampleSuite(nativeDir);
        var all = abiResults.Concat(ceResults).ToList();

        int passed = all.Count(r => r.Passed);
        int failed = all.Count(r => !r.Passed);
        foreach (var r in all)
        {
            Console.WriteLine($"[{(r.Passed ? "PASS" : "FAIL")}] {r.Category}/{r.Id} ({r.ElapsedMs:F1} ms): {r.Detail}");
        }
        Console.WriteLine($"SUMMARY: {passed}/{all.Count} passed, {failed} failed.");

        if (!string.IsNullOrWhiteSpace(outDir))
        {
            Directory.CreateDirectory(outDir);
            File.WriteAllText(
                Path.Combine(outDir, "abi_and_counterexamples.json"),
                JsonSerializer.Serialize(new { passed, failed, total = all.Count, cases = all }, JsonOpts));
        }
        return failed == 0 ? 0 : 1;
    }

    /// <summary>
    /// Stage 2: Direct comparison of DSYGVD (op=1), DGGEVX-N (op=2), and DGGEV (op=3) on identical inputs,
    /// recording cold start, 3x warmed median, workspace bytes, worker peak memory, residuals, and counts.
    /// </summary>
    private static int RunSolverComparison(string nativeDir, string repoRoot, string? g2Archive, string outDir)
    {
        Directory.CreateDirectory(outDir);
        var budget = new G3BudgetV1();

        var samples = new List<(string Name, double[,] K, double[,] G, int Request)>();
        // Include J assembled matrices + C-R + representative G2 pairs up to n=240!
        foreach (var jCase in AssembleAllTaskJCases(repoRoot))
        {
            if (jCase.Name is "J01_PB_Centroid" or "J_Box_SS_UniformComp_a200" or "J_Box_CC_UniformComp_L3000" or "J_Official_len_100")
                samples.Add((jCase.Name, jCase.K, jCase.G, jCase.Request));
        }

        if (!string.IsNullOrWhiteSpace(g2Archive) && Directory.Exists(Path.Combine(g2Archive, "in")))
        {
            string[] g2Targets = [
                "len_100",
                "raw_ssPureBending1kNmL3000mmM123",
                "R40_20_9000_S-C_Mx_2",
                "R40_20_9000_S-C_Mx_4",
                "d-52s0",
                "block17-null",
                "block17-tiny"
            ];
            foreach (string t in g2Targets)
            {
                string mp = Path.Combine(g2Archive, "in", t + ".mat");
                if (File.Exists(mp))
                {
                    var (k, g, req) = MatV5Reader.ReadBlindPencilFromMat(mp);
                    samples.Add(($"G2_{t}", k, g, req));
                }
            }
        }

        var rows = new List<object>();
        var csv = new StringBuilder();
        csv.AppendLine("name,order,op,op_name,rc,lapack_info,cold_ms,warm_median_ms,work_bytes,peak_wset_bytes,peak_job_bytes,inputs_unchanged,pos_cand,neg_cand,inf_cand,complex_cand,first_pos_lambda,max_right_res");

        // Measure cold start of worker + each op on fresh worker first, then 3x warmed runs.
        foreach (var (name, K, G, req) in samples)
        {
            int n = K.GetLength(0);
            double[] kCol = DenseVerificationMath.ToColMajor(K);
            double[] gCol = DenseVerificationMath.ToColMajor(G);

            foreach (var op in new[] { NativeOp.Dsygvd, NativeOp.DggevxN, NativeOp.Dggev })
            {
                // Cold measurement (fresh worker process on n=240 or first run)
                NativeRunResponse coldRes;
                double coldMs;
                using (var coldCli = new IsolatedNativeWorkerClient(nativeDir, budget))
                {
                    var swCold = Stopwatch.StartNew();
                    coldRes = coldCli.Run(op, n, n, kCol, gCol, budget.MaxWorkCapBytes, budget.SingleFp64TimeoutMs);
                    coldMs = swCold.Elapsed.TotalMilliseconds;
                }

                // 1 warmup + 3 timed runs in persistent isolated worker
                var warmTimes = new double[3];
                NativeRunResponse lastRes = coldRes;
                using (var warmCli = new IsolatedNativeWorkerClient(nativeDir, budget))
                {
                    warmCli.CapabilityProbe();
                    _ = warmCli.Run(op, n, n, kCol, gCol, budget.MaxWorkCapBytes, budget.SingleFp64TimeoutMs);
                    for (int t = 0; t < 3; t++)
                    {
                        var sw = Stopwatch.StartNew();
                        lastRes = warmCli.Run(op, n, n, kCol, gCol, budget.MaxWorkCapBytes, budget.SingleFp64TimeoutMs);
                        warmTimes[t] = sw.Elapsed.TotalMilliseconds;
                    }
                }
                Array.Sort(warmTimes);
                double warmMed = warmTimes[1];

                int posC = 0, negC = 0, infC = 0, cplxC = 0;
                double firstPos = double.NaN;
                double maxRes = double.NaN;
                if (lastRes.ReturnCode == 0 && lastRes.OutputBuffer is not null)
                {
                    double[] o = lastRes.OutputBuffer;
                    var lams = new double[n];
                    for (int j = 0; j < n; j++)
                    {
                        double ar = o[j], ai = o[n + j], be = o[2 * n + j];
                        if (ai != 0.0) { cplxC++; lams[j] = double.NaN; }
                        else if (be == 0.0) { infC++; lams[j] = double.PositiveInfinity; }
                        else
                        {
                            double q = ar / be;
                            lams[j] = q;
                            if (q > DenseVerificationMath.FloorTolerance) posC++;
                            else if (q < 0.0) negC++;
                        }
                    }
                    var posSorted = lams.Where(x => double.IsFinite(x) && x > DenseVerificationMath.FloorTolerance).OrderBy(x => x).ToArray();
                    if (posSorted.Length > 0) firstPos = posSorted[0];
                    if (cplxC == 0)
                    {
                        double[,] vr = DenseVerificationMath.FromColMajor(o.AsSpan(7 * n + 2 + n * n, n * n), n, n);
                        double[] rr = DenseVerificationMath.HomogeneousResiduals(K, G, lams, vr);
                        maxRes = rr.All(double.IsFinite) ? rr.Max() : double.PositiveInfinity;
                    }
                }

                string line = string.Join(",",
                    name, n, (int)op, op.ToString(), lastRes.ReturnCode, lastRes.LapackInfo,
                    coldMs.ToString("F3", CultureInfo.InvariantCulture),
                    warmMed.ToString("F3", CultureInfo.InvariantCulture),
                    lastRes.WorkBytes, lastRes.WorkerPeakWorkingSetBytes, lastRes.WorkerPeakJobCommitBytes,
                    lastRes.InputsVerifiedUnchanged, posC, negC, infC, cplxC,
                    double.IsNaN(firstPos) ? "" : firstPos.ToString("G12", CultureInfo.InvariantCulture),
                    double.IsNaN(maxRes) ? "" : maxRes.ToString("E3", CultureInfo.InvariantCulture));
                csv.AppendLine(line);
                rows.Add(new { name, order = n, op = op.ToString(), rc = lastRes.ReturnCode, info = lastRes.LapackInfo, coldMs, warmMed, lastRes.WorkBytes, lastRes.WorkerPeakWorkingSetBytes, lastRes.WorkerPeakJobCommitBytes, posC, negC, infC, cplxC, firstPos, maxRes });
                Console.WriteLine($"[CMP] {name,-34} n={n,3} {op,-8} rc={lastRes.ReturnCode} cold={coldMs,6:F1}ms warm={warmMed,6:F2}ms work={lastRes.WorkBytes,7}B jobPeak={lastRes.WorkerPeakJobCommitBytes / (1024.0 * 1024.0),5:F1}MiB pos/neg/inf={posC}/{negC}/{infC} res={maxRes:E2}");
            }
        }

        File.WriteAllText(Path.Combine(outDir, "solver_comparison.csv"), csv.ToString(), Encoding.UTF8);
        File.WriteAllText(Path.Combine(outDir, "solver_comparison.json"), JsonSerializer.Serialize(rows, JsonOpts));
        return 0;
    }

    private static int RunFullCertificationSuite(string nativeDir, string repoRoot, string? g2Archive, string outDir)
    {
        Directory.CreateDirectory(outDir);
        var budget = new G3BudgetV1();
        DateTime batchDeadlineUtc = DateTime.UtcNow.AddMilliseconds(budget.BatchTimeoutMs);
        using var cli = new IsolatedNativeWorkerClient(nativeDir, budget);
        var probe = cli.CapabilityProbe()!;
        var cap = AbiAndCounterexampleSuite.BuildCapabilityRecord(probe, cli.MemoryLimitMechanism, budget);
        var cert = new G3OnlineCertifier(cli, cap);

        // 1. Task J actual assembled matrices (10 original + 1 separately numbered symmetrized copy of C-C box)
        Console.WriteLine("=== 1. Certifying Actual Task J Assembled Matrices ===");
        var jCases = AssembleAllTaskJCases(repoRoot);
        var jCsv = new StringBuilder();
        jCsv.AppendLine("name,order,request,k_sha256_row,kg_sha256_row,symmetry_class,is_derived_sym,status,highest_tier,route,pos,neg,inf,floor,published,first_lambda,last_lambda,max_pub_res,min_svd_ratio,elapsed_ms,peak_wset_bytes,peak_job_bytes,reason,max_pub_left_res");

        foreach (var jc in jCases)
        {
            var env = cert.Certify(jc.K, jc.G, jc.Request, budget, DataSourceKind.Autonomous, jc.Name, "TaskJ-GlobalMatrixAssembler",
                isDerivedSymmetrizedCopy: jc.IsDerivedSym, sourceKSha256: jc.SourceKSha, sourceKgSha256: jc.SourceKgSha,
                dofReductionDigest: null, batchDeadlineUtc: batchDeadlineUtc);
            var c = env.Certification;
            var p = env.Provenance;
            string lRes = double.IsFinite(c.MaxPublishedLeftResidual) ? c.MaxPublishedLeftResidual.ToString("E3", CultureInfo.InvariantCulture) : "";
            AppendCertCsvRow(jCsv, jc.Name, p, c, extraCols: $",{lRes}");
            Console.WriteLine($"[J ] {jc.Name,-34} n={c.Order,3} {p.SymmetryClass,-15} {c.Status,-25} {c.HighestTier,-30} pos/neg/inf={c.PositiveCount}/{c.NegativeCount}/{c.InfiniteCount} pub={c.PublishedCount} res={c.MaxPublishedResidual:E2} lRes={c.MaxPublishedLeftResidual:E2} {c.TotalElapsedMilliseconds:F1}ms");
            File.WriteAllText(Path.Combine(outDir, $"envelope_J_{jc.Name}.json"), JsonSerializer.Serialize(env, JsonOpts));
        }
        File.WriteAllText(Path.Combine(outDir, "g3_j_summary.csv"), jCsv.ToString(), Encoding.UTF8);

        // 2. C-R Candidate Closed-Box Supplements (benchmarks/supplements/CR-v1/)
        Console.WriteLine("=== 2. Certifying C-R Candidate Closed-Box Supplements ===");
        var crCsv = new StringBuilder();
        crCsv.AppendLine("name,order,request,k_sha256_row,kg_sha256_row,symmetry_class,is_derived_sym,status,highest_tier,route,pos,neg,inf,floor,published,first_lambda,last_lambda,max_pub_res,min_svd_ratio,elapsed_ms,peak_wset_bytes,peak_job_bytes,reason,max_rel_diff_vs_cr,max_cluster_angle_rad,max_pub_left_res");
        string crDir = Path.Combine(repoRoot, "benchmarks", "supplements", "CR-v1");
        foreach (string caseName in new[] { "ssUniformCompressionA200mm", "ccUniformCompressionL3000mmM123" })
        {
            string cDir = Path.Combine(crDir, caseName);
            using JsonDocument caseDoc = JsonDocument.Parse(File.ReadAllText(Path.Combine(cDir, "case.json")));
            JsonElement root = caseDoc.RootElement;
            int n = root.GetProperty("matrixChecks").GetProperty("dofCount").GetInt32();
            double[] kRaw = ReadLittleEndianDoubles(Path.Combine(cDir, "K.bin"));
            double[] gRaw = ReadLittleEndianDoubles(Path.Combine(cDir, "Kg.bin"));
            double[,] K = DenseVerificationMath.FromColMajor(kRaw, n, n);
            double[,] G = DenseVerificationMath.FromColMajor(gRaw, n, n);

            var env = cert.Certify(K, G, 6, budget, DataSourceKind.FrozenMatlab, $"CR_{caseName}", "benchmarks/supplements/CR-v1",
                isDerivedSymmetrizedCopy: false, sourceKSha256: null, sourceKgSha256: null, dofReductionDigest: null, batchDeadlineUtc: batchDeadlineUtc);
            var c = env.Certification;
            var p = env.Provenance;

            // Compare certified 7-mode prefix against CR-v1 eigs(k=8) candidate reference
            double maxRelDiff = double.NaN;
            double maxAngle = double.NaN;
            if (c.Status == SpectrumCertificationStatus.CertifiedFullSpectrum && c.PublishedLambdas is not null && c.PublishedVectorsColMajor is not null)
            {
                double[] refLams = root.GetProperty("completedClusterRecommendation").GetProperty("completedLoadFactorsFromK8").EnumerateArray().Select(e => e.GetDouble()).Take(7).ToArray();
                double[] refModesRaw = ReadLittleEndianDoubles(Path.Combine(cDir, "modes_eigs_k8.bin"));
                double[,] refModes = DenseVerificationMath.FromColMajor(refModesRaw, n, 8);
                double[,] pubModes = DenseVerificationMath.FromColMajor(c.PublishedVectorsColMajor, n, c.PublishedCount);
                maxRelDiff = Enumerable.Range(0, 7).Max(i => Math.Abs(c.PublishedLambdas[i] - refLams[i]) / Math.Abs(refLams[i]));
                // Check cluster (2,3) and cluster (6,7) principal angles
                double a23 = DenseVerificationMath.MaxPrincipalAngleRadians(SliceCols(pubModes, 1, 2), SliceCols(refModes, 1, 2));
                double a67 = DenseVerificationMath.MaxPrincipalAngleRadians(SliceCols(pubModes, 5, 2), SliceCols(refModes, 5, 2));
                maxAngle = Math.Max(a23, a67);
            }

            string lRes = double.IsFinite(c.MaxPublishedLeftResidual) ? c.MaxPublishedLeftResidual.ToString("E3", CultureInfo.InvariantCulture) : "";
            AppendCertCsvRow(crCsv, $"CR_{caseName}", p, c, extraCols: $",{(double.IsNaN(maxRelDiff) ? "" : maxRelDiff.ToString("E3", CultureInfo.InvariantCulture))},{(double.IsNaN(maxAngle) ? "" : maxAngle.ToString("E3", CultureInfo.InvariantCulture))},{lRes}");
            File.WriteAllText(Path.Combine(outDir, $"envelope_CR_{caseName}.json"), JsonSerializer.Serialize(env, JsonOpts));
            Console.WriteLine($"[CR] {caseName,-34} n={n,3} {c.Status,-25} pub={c.PublishedCount} maxRelDiff={maxRelDiff:E2} maxClusterAngle={maxAngle:E2}rad {c.TotalElapsedMilliseconds:F1}ms");
        }
        File.WriteAllText(Path.Combine(outDir, "g3_cr_summary.csv"), crCsv.ToString(), Encoding.UTF8);

        // 3. All 179 G2 Archived Matrix Pairs (Blind Online Certification!)
        if (!string.IsNullOrWhiteSpace(g2Archive) && Directory.Exists(Path.Combine(g2Archive, "in")))
        {
            Console.WriteLine("=== 3. Blind Online Certification of All 179 G2 Archived Pairs ===");
            string[] matFiles = Directory.GetFiles(Path.Combine(g2Archive, "in"), "*.mat").OrderBy(x => x, StringComparer.Ordinal).ToArray();
            string g2EnvDir = Path.Combine(outDir, "g2_envelopes");
            Directory.CreateDirectory(g2EnvDir);
            var g2Csv = new StringBuilder();
            g2Csv.AppendLine("name,order,request,k_sha256_row,kg_sha256_row,symmetry_class,is_derived_sym,status,highest_tier,route,pos,neg,inf,floor,published,first_lambda,last_lambda,max_pub_res,min_svd_ratio,elapsed_ms,peak_wset_bytes,peak_job_bytes,reason,max_pub_left_res");

            int certCount = 0, insCount = 0, guardCount = 0, mathRefCount = 0, otherRefCount = 0;
            var swBatch = Stopwatch.StartNew();
            int idx = 0;
            foreach (string mp in matFiles)
            {
                idx++;
                string name = Path.GetFileNameWithoutExtension(mp);
                var (K, G, req) = MatV5Reader.ReadBlindPencilFromMat(mp);
                var env = cert.Certify(K, G, req, budget, DataSourceKind.FrozenMatlab, name, "D:/00-Code/Animusphere-Evidence/G2/8ce38ef",
                    isDerivedSymmetrizedCopy: false, sourceKSha256: null, sourceKgSha256: null, dofReductionDigest: null, batchDeadlineUtc: batchDeadlineUtc);
                var c = env.Certification;
                string lRes = double.IsFinite(c.MaxPublishedLeftResidual) ? c.MaxPublishedLeftResidual.ToString("E3", CultureInfo.InvariantCulture) : "";
                AppendCertCsvRow(g2Csv, name, env.Provenance, c, extraCols: $",{lRes}");
                File.WriteAllText(Path.Combine(g2EnvDir, $"{name}.json"), JsonSerializer.Serialize(env, JsonOpts));
                switch (c.Status)
                {
                    case SpectrumCertificationStatus.CertifiedFullSpectrum: certCount++; break;
                    case SpectrumCertificationStatus.InsufficientPositiveRoots: insCount++; break;
                    case SpectrumCertificationStatus.RefusedGuard: guardCount++; break;
                    case SpectrumCertificationStatus.RefusedMathematical: mathRefCount++; break;
                    default: otherRefCount++; break;
                }
                if (c.Status != SpectrumCertificationStatus.CertifiedFullSpectrum || c.HighestTier >= CertificationTier.Tier2HomogeneousQzOnline || idx % 30 == 0 || idx == matFiles.Length)
                {
                    Console.WriteLine($"[G2 {idx,3}/{matFiles.Length}] {name,-36} n={c.Order,3} {c.Status,-25} {c.HighestTier,-28} pos/neg/inf={c.PositiveCount}/{c.NegativeCount}/{c.InfiniteCount} pub={c.PublishedCount} {c.TotalElapsedMilliseconds:F1}ms ({c.ReasonCode})");
                }
            }
            File.WriteAllText(Path.Combine(outDir, "g3_g2_179_summary.csv"), g2Csv.ToString(), Encoding.UTF8);
            Console.WriteLine($"G2 179 BATCH COMPLETE in {swBatch.Elapsed.TotalSeconds:F2} s: Certified={certCount}, Insufficient={insCount}, RefusedGuard={guardCount}, RefusedMath={mathRefCount}, OtherRefused={otherRefCount}");
        }

        return 0;
    }

    private static void AppendCertCsvRow(StringBuilder sb, string name, InputProvenanceRecord p, SpectrumCertificationRecord c, string extraCols = "")
    {
        string firstLam = (c.PublishedLambdas is { Length: > 0 }) ? c.PublishedLambdas[0].ToString("G15", CultureInfo.InvariantCulture) : "";
        string lastLam = (c.PublishedLambdas is { Length: > 0 }) ? c.PublishedLambdas[^1].ToString("G15", CultureInfo.InvariantCulture) : "";
        string maxPubRes = double.IsFinite(c.MaxPublishedResidual) ? c.MaxPublishedResidual.ToString("E3", CultureInfo.InvariantCulture) : "";
        string minSvd = double.IsFinite(c.MinPublishedClusterSvdRatio) ? c.MinPublishedClusterSvdRatio.ToString("E3", CultureInfo.InvariantCulture) : "";
        string reasonSafe = c.ReasonCode.Replace(',', ';');
        sb.AppendLine(string.Join(",",
            name, c.Order, c.RequestedCount, p.KSha256RowMajor, p.KgSha256RowMajor,
            p.SymmetryClass, p.IsDerivedSymmetrizedCopy, c.Status, c.HighestTier, c.RouteSummary,
            c.PositiveCount, c.NegativeCount, c.InfiniteCount, c.FloorCount, c.PublishedCount,
            firstLam, lastLam, maxPubRes, minSvd,
            c.TotalElapsedMilliseconds.ToString("F3", CultureInfo.InvariantCulture),
            c.WorkerPeakWorkingSetBytes, c.WorkerPeakJobCommitBytes, reasonSafe) + extraCols);
    }

    private sealed record JCaseInput(
        string Name, double[,] K, double[,] G, int Request,
        bool IsDerivedSym = false, string? SourceKSha = null, string? SourceKgSha = null);

    private static List<JCaseInput> AssembleAllTaskJCases(string repoRoot)
    {
        string fixturesDir = Path.Combine(repoRoot, "benchmarks", "fixtures");
        var list = new List<JCaseInput>();

        void AddSys(string name, AssembledSystemMatrices sys, int req)
        {
            var kBuf = sys.ReducedSystem.ReducedElasticStiffness.ToStorageOrder(MatrixStorageOrder.RowMajor);
            var gBuf = sys.ReducedSystem.ReducedGeometricStiffness.ToStorageOrder(MatrixStorageOrder.RowMajor);
            int n = kBuf.RowCount;
            list.Add(new JCaseInput(name,
                DenseVerificationMath.FromRowMajor(kBuf.Values.Span, n, n),
                DenseVerificationMath.FromRowMajor(gBuf.Values.Span, n, n),
                req));
        }

        // Closed box cases (including J-01 Centroid & FrozenStress, SS Comp, CC Comp + separately numbered symmetrized copy)
        using (JsonDocument doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(fixturesDir, "derived_small_suite", "closed_box.json"))))
        {
            JsonElement root = doc.RootElement;
            MaterialDefinition steel = MaterialDefinition.CreateDefaultSteel("mat-100");
            var (mesh, uniformStresses) = AbiAndCounterexampleSuite.ReadMeshAndStresses("derived_closed_box", SectionTopologyKind.ClosedSingleLoop,
                root.GetProperty("nodeUniform1MPa"), root.GetProperty("elem"), steel.Id);
            var (_, frozenPbStresses) = AbiAndCounterexampleSuite.ReadMeshAndStresses("derived_closed_box_pb_frozen", SectionTopologyKind.ClosedSingleLoop,
                root.GetProperty("nodePureBending1kNm"), root.GetProperty("elem"), steel.Id);

            LoadingDefinition pureBending = LoadingDefinition.FromCentroidalResultants("box-pb-1knm", new CentroidalLoadingInput(0.0, 1e6, 0.0), "closed_box_benchmark");
            AddSys("J01_PB_Centroid", GlobalMatrixAssembler.Assemble(mesh, steel, pureBending, LongitudinalExpansionSpec.ForPhysicalMember(3000.0, EndConditionKind.SimplySupported, [1, 2, 3])).Value!, 6);
            AddSys("J01_PB_FrozenStress", GlobalMatrixAssembler.Assemble(mesh, steel, frozenPbStresses, LongitudinalExpansionSpec.ForPhysicalMember(3000.0, EndConditionKind.SimplySupported, [1, 2, 3])).Value!, 6);
            AddSys("J_Box_SS_UniformComp_a200", GlobalMatrixAssembler.Assemble(mesh, steel, uniformStresses, LongitudinalExpansionSpec.ForHalfWavelength(200.0)).Value!, 6);

            var ccSys = GlobalMatrixAssembler.Assemble(mesh, steel, uniformStresses, LongitudinalExpansionSpec.ForPhysicalMember(3000.0, EndConditionKind.ClampedClamped, [1, 2, 3])).Value!;
            AddSys("J_Box_CC_UniformComp_L3000", ccSys, 6);
            // Separately numbered symmetrized copy per ADR-0007 Rule 1 (never overwrites original!)
            var orig = list[^1];
            string srcKSha = DenseVerificationMath.Sha256LittleEndian(DenseVerificationMath.ToRowMajor(orig.K));
            string srcGSha = DenseVerificationMath.Sha256LittleEndian(DenseVerificationMath.ToRowMajor(orig.G));
            list.Add(new JCaseInput("sym_J_Box_CC_UniformComp_L3000",
                DenseVerificationMath.SymmetrizeAverage(orig.K),
                DenseVerificationMath.SymmetrizeAverage(orig.G),
                6, IsDerivedSym: true, SourceKSha: srcKSha, SourceKgSha: srcGSha));
        }

        // Official probes len_001, len_055, len_100
        string officialDir = Path.Combine(fixturesDir, "official_batchcufsm5");
        using (JsonDocument metaDoc = JsonDocument.Parse(File.ReadAllText(Path.Combine(officialDir, "metadata.json"))))
        {
            JsonElement meta = metaDoc.RootElement;
            double[] p = meta.GetProperty("prop").EnumerateArray().Select(e => e.GetDouble()).ToArray();
            var mat = MaterialDefinition.CreateUpstreamPreserved("mat-100", $"Upstream Material {p[0]}", MaterialModel.IsotropicLinearElastic, p[1], p[2], p[3], p[4], p[5], "task-c-frozen-fixture", UnitSystemId.UpstreamPreserved);
            var (mesh, stresses) = AbiAndCounterexampleSuite.ReadMeshAndStresses("official_batchcufsm5", SectionTopologyKind.Open, meta.GetProperty("nodeBeforeStripmain"), meta.GetProperty("elemAfterDoubler"), mat.Id);
            foreach (int idx in new[] { 1, 55, 100 })
            {
                using JsonDocument pDoc = JsonDocument.Parse(File.ReadAllText(Path.Combine(officialDir, "probes", $"len_{idx:D3}", "probe.json")));
                double a = pDoc.RootElement.GetProperty("halfWavelength").GetDouble();
                AddSys($"J_Official_len_{idx:D3}", GlobalMatrixAssembler.Assemble(mesh, mat, stresses, LongitudinalExpansionSpec.ForHalfWavelength(a)).Value!, 10);
            }
        }

        // Derived multi-term & open-section pure bending
        string smallDir = Path.Combine(fixturesDir, "derived_small_suite");
        using (JsonDocument doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(smallDir, "bc_multiterm.json"))))
        {
            JsonElement root = doc.RootElement;
            double[] p = root.GetProperty("prop").EnumerateArray().Select(e => e.GetDouble()).ToArray();
            var mat = MaterialDefinition.CreateUpstreamPreserved("mat-100", $"Upstream Material {p[0]}", MaterialModel.IsotropicLinearElastic, p[1], p[2], p[3], p[4], p[5], "task-c-frozen-fixture", UnitSystemId.UpstreamPreserved);
            var (mesh, stresses) = AbiAndCounterexampleSuite.ReadMeshAndStresses("derived_bc_multiterm", SectionTopologyKind.Open, root.GetProperty("node"), root.GetProperty("elem"), mat.Id);
            foreach (string subId in new[] { "cc_135", "sc_123" })
            {
                JsonElement sub = root.GetProperty("cases").EnumerateArray().Single(c => c.GetProperty("subcaseId").GetString() == subId);
                EndConditionKind bc = sub.GetProperty("BC").GetString() switch { "S-S" => EndConditionKind.SimplySupported, "C-C" => EndConditionKind.ClampedClamped, _ => EndConditionKind.SimplySupportedClamped };
                double len = sub.GetProperty("physicalLength").GetDouble();
                int[] terms = sub.GetProperty("m_a").EnumerateArray().Select(e => e.GetInt32()).ToArray();
                AddSys($"J_Derived_{subId}", GlobalMatrixAssembler.Assemble(mesh, mat, stresses, LongitudinalExpansionSpec.ForPhysicalMember(len, bc, terms)).Value!, 6);
            }
        }

        using (JsonDocument doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(smallDir, "pure_bending_indefinite.json"))))
        {
            JsonElement root = doc.RootElement;
            double[] p = root.GetProperty("prop").EnumerateArray().Select(e => e.GetDouble()).ToArray();
            var mat = MaterialDefinition.CreateUpstreamPreserved("mat-100", $"Upstream Material {p[0]}", MaterialModel.IsotropicLinearElastic, p[1], p[2], p[3], p[4], p[5], "task-c-frozen-fixture", UnitSystemId.UpstreamPreserved);
            var (mesh, stresses) = AbiAndCounterexampleSuite.ReadMeshAndStresses("derived_pure_bending", SectionTopologyKind.Open, root.GetProperty("node"), root.GetProperty("elem"), mat.Id);
            AddSys("J_Derived_pb_a30", GlobalMatrixAssembler.Assemble(mesh, mat, stresses, LongitudinalExpansionSpec.ForHalfWavelength(30.0)).Value!, 10);
        }

        return list;
    }

    private static double[] ReadLittleEndianDoubles(string path)
    {
        byte[] raw = File.ReadAllBytes(path);
        int count = raw.Length / 8;
        var res = new double[count];
        for (int i = 0; i < count; i++) res[i] = BinaryPrimitives.ReadDoubleLittleEndian(raw.AsSpan(i * 8, 8));
        return res;
    }

    private static double[,] SliceCols(double[,] m, int startCol, int count)
    {
        int r = m.GetLength(0);
        var s = new double[r, count];
        for (int j = 0; j < count; j++)
            for (int i = 0; i < r; i++)
                s[i, j] = m[i, startCol + j];
        return s;
    }

    private static int RunG3RGapAndBoundarySuite(string nativeDir, string repoRoot, string g2Archive, string outDir)
    {
        Directory.CreateDirectory(outDir);
        var budget = new G3BudgetV1();
        using var cli = new IsolatedNativeWorkerClient(nativeDir, budget);
        var probe = cli.CapabilityProbe()!;
        var cap = AbiAndCounterexampleSuite.BuildCapabilityRecord(probe, cli.MemoryLimitMechanism, budget);
        var cert = new G3OnlineCertifier(cli, cap);

        var suiteResults = new List<object>();
        int suiteFailed = 0;

        void Check(string id, string cat, Func<string> fn)
        {
            var sw = Stopwatch.StartNew();
            try
            {
                string detail = fn();
                Console.WriteLine($"[PASS] {cat}/{id} ({sw.Elapsed.TotalMilliseconds:F1} ms): {detail}");
                suiteResults.Add(new { id, category = cat, passed = true, elapsedMs = sw.Elapsed.TotalMilliseconds, detail });
            }
            catch (Exception ex)
            {
                suiteFailed++;
                Console.WriteLine($"[FAIL] {cat}/{id} ({sw.Elapsed.TotalMilliseconds:F1} ms): {ex.Message}");
                suiteResults.Add(new { id, category = cat, passed = false, elapsedMs = sw.Elapsed.TotalMilliseconds, detail = ex.Message });
            }
        }

        Console.WriteLine("=== 1. G3-R Exact Arithmetic & Outward Rounding Primitives ===");
        Check("PRIM_01_OutwardFloatRoundingAndIntervalOps", "Primitives", () =>
        {
            ExactRational[] qs = [
                new(999999000001L, 1000000000001L),
                new(999998999999L, 999999999999L),
                new(999999L, 1000000L),
                ExactRational.FloorThreshold,
                new(1, 3),
                new(-1, 3),
                new(1, System.Numerics.BigInteger.Pow(10, 300)),
                new(System.Numerics.BigInteger.Pow(10, 300), 1),
                new(-System.Numerics.BigInteger.Pow(10, 300), 1),
                ExactRational.ClusterGapThreshold + new ExactRational(1, System.Numerics.BigInteger.Pow(10, 25)),
                ExactRational.ClusterGapThreshold - new ExactRational(1, System.Numerics.BigInteger.Pow(10, 25)),
            ];
            foreach (var q in qs)
            {
                double lo = q.ToDoubleDown();
                double hi = q.ToDoubleUp();
                if (double.IsFinite(lo) && ExactRational.FromDoubleExact(lo) > q)
                    throw new Exception($"ToDoubleDown violated for {q}: {lo}");
                if (double.IsFinite(hi) && ExactRational.FromDoubleExact(hi) < q)
                    throw new Exception($"ToDoubleUp violated for {q}: {hi}");
                if (lo > hi) throw new Exception($"lo > hi for {q}");
            }
            var qBnd = new ExactRational(999999000001L, 1000000000001L);
            if (!(ExactRational.FromDoubleExact(qBnd.ToDoubleDown()) < qBnd && qBnd < ExactRational.FromDoubleExact(qBnd.ToDoubleUp())))
                throw new Exception("boundary.py value not strictly enclosed by outward bounds");

            var iv = ExactInterval.FromPoint(qBnd);
            var ivRt = iv.ScaleByPowerOfTwo(100).Reciprocal().ScaleByPowerOfTwo(100).Reciprocal();
            if (!(ivRt.Lo <= qBnd && qBnd <= ivRt.Hi))
                throw new Exception("Reciprocal/Scale roundtrip failed");

            var gIn = new ExactRational(999999000001L, 1000000000001L);
            var gEq = new ExactRational(999999L, 1000000L);
            var gOut = new ExactRational(999998999999L, 999999999999L);
            if (ExactInterval.IntervalWithinClusterGap(gIn, gIn, ExactRational.One, ExactRational.One, ExactRational.ClusterGapThreshold) != "same")
                throw new Exception("gIn != same");
            if (ExactInterval.IntervalWithinClusterGap(gEq, gEq, ExactRational.One, ExactRational.One, ExactRational.ClusterGapThreshold) != "same")
                throw new Exception("gEq != same");
            if (ExactInterval.IntervalWithinClusterGap(gOut, gOut, ExactRational.One, ExactRational.One, ExactRational.ClusterGapThreshold) != "separated")
                throw new Exception("gOut != separated");
            if (ExactInterval.IntervalWithinClusterGap(gOut, gIn, ExactRational.One, ExactRational.One, ExactRational.ClusterGapThreshold) != "ambiguous")
                throw new Exception("gOut..gIn != ambiguous");
            return $"Verified {qs.Length} outward rationals, roundtrip, and 3-valued gap logic";
        });

        Check("PRIM_02_BigFloat288VsExactRationalAccuracy", "Primitives", () =>
        {
            var rng = new Random(20261207);
            double worstRel = 0.0;
            double tol = Math.ScaleB(1.0, -280);
            for (int t = 0; t < 500; t++)
            {
                double a = (rng.NextDouble() * 2.0 - 1.0) * Math.ScaleB(1.0, rng.Next(-100, 100));
                double b = (rng.NextDouble() * 2.0 - 1.0) * Math.ScaleB(1.0, rng.Next(-100, 100));
                if (b == 0.0) b = 1.0;
                var ra = ExactRational.FromDoubleExact(a);
                var rb = ExactRational.FromDoubleExact(b);
                var ba = BigFloat288.FromDouble(a);
                var bb = BigFloat288.FromDouble(b);

                void CheckOp(string op, BigFloat288 got, ExactRational exact)
                {
                    ExactRational diff = (got.ToExactRational() - exact).Abs();
                    double rel = exact.IsZero ? diff.ToDoubleNearest() : (diff / exact.Abs()).ToDoubleNearest();
                    if (rel > worstRel) worstRel = rel;
                    if (rel > tol) throw new Exception($"{op} rel error {rel:E3} > {tol:E3}");
                }

                CheckOp("Add", BigFloat288.Add(ba, bb), ra + rb);
                CheckOp("Sub", BigFloat288.Sub(ba, bb), ra - rb);
                CheckOp("Mul", BigFloat288.Mul(ba, bb), ra * rb);
                CheckOp("Div", BigFloat288.Div(ba, bb), ra / rb);
                var posA = ba.Abs();
                var sq = BigFloat288.Sqrt(posA);
                CheckOp("Sqrt^2", BigFloat288.Mul(sq, sq), ra.Abs());
            }
            return $"2500 BigFloat288 ops verified vs ExactRational: maxRelErr={worstRel:E3} (tol={tol:E2})";
        });

        Console.WriteLine("=== 2. G3-R Extended Boundary, Scale, Order, Chain & Explicit Refusal Suite ===");
        static (double[,] K, double[,] G) Hadamard2(double k0, double k1, double g0, double g1) =>
            (new double[,] { { k0 + k1, k0 - k1 }, { k0 - k1, k0 + k1 } },
             new double[,] { { g0 + g1, g0 - g1 }, { g0 - g1, g0 + g1 } });

        double gInD = 1000000000001.0, gEqD = 1000000000000.0, gOutD = 999999999999.0;

        Check("BND_G3R_01_Alpha2BoundaryPy", "BoundaryThreshold", () =>
        {
            double[,] K = { { gInD - 1e6, 0 }, { 0, gInD } }, G = { { gInD, 0 }, { 0, gInD } };
            var env = cert.Certify(K, G, 1, budget, DataSourceKind.Synthetic);
            var c = env.Certification;
            if (c.Status != SpectrumCertificationStatus.CertifiedFullSpectrum || c.PublishedCount != 2 || c.PublishedClusters?.Count != 1)
                throw new Exception($"Got {c.Status} pub={c.PublishedCount}");
            return $"Certified pub=2, clusters=1, svdRatio={c.MinPublishedClusterSvdRatio:F6}";
        });

        foreach (var (id, gv, expPub) in new[] {
            ("BND_G3R_02_CoupledInside", gInD, 2),
            ("BND_G3R_03_CoupledExactEqual", gEqD, 2),
            ("BND_G3R_04_CoupledOutside", gOutD, 1) })
        {
            Check(id, "BoundaryCoupled", () =>
            {
                var (K, G) = Hadamard2(gv - 1e6, gv, gv, gv);
                var env = cert.Certify(K, G, 1, budget, DataSourceKind.Synthetic);
                var c = env.Certification;
                if (c.Status != SpectrumCertificationStatus.CertifiedFullSpectrum || c.PublishedCount != expPub)
                    throw new Exception($"Expected Certified pub={expPub}, got {c.Status} pub={c.PublishedCount} ({c.ReasonCode})");
                return $"Certified pub={c.PublishedCount} ({c.RouteSummary})";
            });
        }

        Check("BND_G3R_05_OrderInvarianceAnd5x5Permuted", "OrderInvariance", () =>
        {
            double[,] Krev = { { gInD, 0 }, { 0, gInD - 1e6 } }, Grev = { { gInD, 0 }, { 0, gInD } };
            var e1 = cert.Certify(Krev, Grev, 1, budget, DataSourceKind.Synthetic);
            if (e1.Certification.Status != SpectrumCertificationStatus.CertifiedFullSpectrum || e1.Certification.PublishedCount != 2)
                throw new Exception($"Reversed inside failed: {e1.Certification.Status} pub={e1.Certification.PublishedCount}");

            double[,] KrevOut = { { gOutD, 0 }, { 0, gOutD - 1e6 } }, GrevOut = { { gOutD, 0 }, { 0, gOutD } };
            var e2 = cert.Certify(KrevOut, GrevOut, 1, budget, DataSourceKind.Synthetic);
            if (e2.Certification.Status != SpectrumCertificationStatus.CertifiedFullSpectrum || e2.Certification.PublishedCount != 1)
                throw new Exception($"Reversed outside failed: {e2.Certification.Status} pub={e2.Certification.PublishedCount}");

            // 5x5 permuted 4-root chained cluster (total span 2.7e-6 > 1e-6, adjacent ~0.9e-6 <= 1e-6) + 5th separated
            double[] kDiag = [1000000000.0, 1000000900.0, 1000001800.0, 1000002700.0, 1005000000.0];
            int[] perm = [3, 0, 4, 1, 2];
            var K5 = new double[5, 5]; var G5 = new double[5, 5];
            for (int i = 0; i < 5; i++) { K5[i, i] = kDiag[perm[i]]; G5[i, i] = 1000000000.0; }
            var e5 = cert.Certify(K5, G5, 1, budget, DataSourceKind.Synthetic);
            if (e5.Certification.Status != SpectrumCertificationStatus.CertifiedFullSpectrum || e5.Certification.PublishedCount != 4)
                throw new Exception($"5x5 chained failed: {e5.Certification.Status} pub={e5.Certification.PublishedCount}");
            return "Reversed inside/outside & 5x5 permuted 4-root chain all invariant";
        });

        Check("BND_G3R_06_ExtremeCommonAndUnequalScales", "ScaleInvariance", () =>
        {
            foreach (double sc in new[] { Math.ScaleB(1.0, -400), Math.ScaleB(1.0, 400), 3.0, 7.0 })
            {
                double[,] K = { { sc * (gInD - 1e6), 0 }, { 0, sc * gInD } }, G = { { sc * gInD, 0 }, { 0, sc * gInD } };
                var e = cert.Certify(K, G, 1, budget, DataSourceKind.Synthetic);
                if (e.Certification.Status != SpectrumCertificationStatus.CertifiedFullSpectrum || e.Certification.PublishedCount != 2)
                    throw new Exception($"Common scale {sc:E2} failed: {e.Certification.Status} pub={e.Certification.PublishedCount}");
            }
            // Unequal K/G scales: (2^300, 2^-300) -> lambda ~ 2^600, pub=2
            double sK = Math.ScaleB(1.0, 300), sG = Math.ScaleB(1.0, -300);
            var (Ku, Gu) = Hadamard2(sK * (gInD - 1e6), sK * gInD, sG * gInD, sG * gInD);
            var eu = cert.Certify(Ku, Gu, 1, budget, DataSourceKind.Synthetic);
            if (eu.Certification.Status != SpectrumCertificationStatus.CertifiedFullSpectrum || eu.Certification.PublishedCount != 2)
                throw new Exception($"Unequal scale (2^300,2^-300) failed: {eu.Certification.Status} pub={eu.Certification.PublishedCount} ({eu.Certification.ReasonCode})");
            // Sub-floor unequal scale: (2^-200, 2^200) -> lambda ~ 2^-400 < 1e-12 => floor=2, InsufficientPositiveRoots!
            double sKf = Math.ScaleB(1.0, -200), sGf = Math.ScaleB(1.0, 200);
            double[,] Kf = { { sKf, 0 }, { 0, sKf * 2.0 } }, Gf = { { sGf, 0 }, { 0, sGf } };
            var ef = cert.Certify(Kf, Gf, 1, budget, DataSourceKind.Synthetic);
            if (ef.Certification.Status != SpectrumCertificationStatus.InsufficientPositiveRoots || ef.Certification.FloorCount != 2 || ef.Certification.PublishedCount != 0)
                throw new Exception($"Sub-floor scale failed: {ef.Certification.Status} floor={ef.Certification.FloorCount}");
            return "Common 2^+-400/3/7, coupled unequal (2^300,2^-300), and sub-floor (2^-200,2^200) all exact";
        });

        Check("BND_G3R_07_CrossBlockCoupledPlus1x1Chain", "ChainedCluster", () =>
        {
            // Block 0 (2x2 coupled): roots (10^6-1)/10^6 and 1; Block 1 (1x1): 10^6/(10^6-1) [exact == 1e-6 from 1!]; Block 2 (1x1): 2.0
            var (K2, G2) = Hadamard2(999999.0, 1000000.0, 1000000.0, 1000000.0);
            var K = new double[4, 4]; var G = new double[4, 4];
            for (int i = 0; i < 2; i++) for (int j = 0; j < 2; j++) { K[i, j] = K2[i, j]; G[i, j] = G2[i, j]; }
            K[2, 2] = 1000000.0; G[2, 2] = 999999.0;
            K[3, 3] = 2.0; G[3, 3] = 1.0;
            var e = cert.Certify(K, G, 1, budget, DataSourceKind.Synthetic);
            if (e.Certification.Status != SpectrumCertificationStatus.CertifiedFullSpectrum || e.Certification.PublishedCount != 3)
                throw new Exception($"Expected Certified pub=3, got {e.Certification.Status} pub={e.Certification.PublishedCount} ({e.Certification.ReasonCode})");
            return "Cross-block coupled 2x2 + 1x1 exact-equality chain => Certified pub=3";
        });

        Check("BND_G3R_08_RefuseAmbiguousIrrationalExactEq", "ExplicitRefusal", () =>
        {
            // Two irrational roots whose exact ratio is 1000000/999999 (gap == 1e-6 exactly):
            // Block 0: K = I, G = [[2,1],[1,1]] => eigenvalues phi^2 and phi^-2 (irrational sqrt(5)!)
            // Block 1: K = 1000000*I, G = 999999*[[2,1],[1,1]] => eigenvalues (1000000/999999)*phi^-2 (exact 1e-6 ratio!)
            // Any 288-bit ball around irrational roots straddles exact 1e-6 -> MUST explicitly refuse AmbiguousClusterBoundary!
            var K = new double[4, 4]; var G = new double[4, 4];
            K[0, 0] = 1.0; K[1, 1] = 1.0;
            G[0, 0] = 2.0; G[0, 1] = 1.0; G[1, 0] = 1.0; G[1, 1] = 1.0;
            K[2, 2] = 1000000.0; K[3, 3] = 1000000.0;
            G[2, 2] = 2.0 * 999999.0; G[2, 3] = 999999.0; G[3, 2] = 999999.0; G[3, 3] = 999999.0;
            var e = cert.Certify(K, G, 1, budget, DataSourceKind.Synthetic);
            if (e.Certification.Status != SpectrumCertificationStatus.RefusedMathematical ||
                !e.Certification.ReasonCode.Contains("AmbiguousClusterBoundary") ||
                e.Certification.PublishedCount != 0)
                throw new Exception($"Expected RefusedMathematical(AmbiguousClusterBoundary) pub=0, got {e.Certification.Status}:{e.Certification.ReasonCode} pub={e.Certification.PublishedCount}");
            return $"Explicitly refused {e.Certification.ReasonCode} with pub=0";
        });

        Check("BND_G3R_09_RefuseTinyNormAsymmetryAndDefectiveJordan", "ExplicitRefusal", () =>
        {
            double tiny = 1e-200;
            double[,] Ka = { { tiny, tiny }, { 0.0, tiny } };
            double[,] Ga = { { tiny, 0.0 }, { 0.0, tiny } };
            var ea = cert.Certify(Ka, Ga, 1, budget, DataSourceKind.Synthetic);
            if (ea.Certification.Status != SpectrumCertificationStatus.RefusedGuard || !ea.Certification.ReasonCode.Contains("Asymmetry") || ea.Certification.PublishedCount != 0)
                throw new Exception($"Tiny-norm asym not refused: {ea.Certification.Status}:{ea.Certification.ReasonCode}");

            // Near-symmetric defective Jordan block (no exact symmetry, non-diagonalizable double root)
            double[,] Kj = { { 1.0, 0.0 }, { 0.0, 1.0 } };
            double[,] Gj = { { 1.0, 1e-15 }, { 0.0, 1.0 } };
            var ej = cert.Certify(Kj, Gj, 1, budget, DataSourceKind.Synthetic);
            if (ej.Certification.Status != SpectrumCertificationStatus.RefusedMathematical || ej.Certification.PublishedCount != 0)
                throw new Exception($"NearSym defective Jordan not refused: {ej.Certification.Status}:{ej.Certification.ReasonCode}");
            return $"TinyNorm->{ea.Certification.ReasonCode} (pub=0); DefectiveJordan->{ej.Certification.ReasonCode} (pub=0)";
        });

        Check("N2FIX_01_PrefixInternalBoundaryClusterSeparation", "N2TargetedFix", () =>
        {
            // N2 counterexample: d=999999999999, K=[[2d-1e6,-1e6],[-1e6,2d-1e6]], Kg=2d*I
            // Exact roots: 1-1e6/d and 1, relative gap strictly > 1e-6 by 1/(999999999999*1e6)
            var (ko, go) = Hadamard2(gOutD - 1e6, gOutD, gOutD, gOutD);
            var c1 = cert.Certify(ko, go, 1, budget, DataSourceKind.Synthetic).Certification;
            var c2 = cert.Certify(ko, go, 2, budget, DataSourceKind.Synthetic).Certification;
            int[] d1 = c1.PublishedClusters?.Select(x => x.Multiplicity).ToArray() ?? [];
            int[] d2 = c2.PublishedClusters?.Select(x => x.Multiplicity).ToArray() ?? [];
            if (c1.Status != SpectrumCertificationStatus.CertifiedFullSpectrum || c1.PublishedCount != 1 || !d1.SequenceEqual([1]))
                throw new Exception($"req=1 failed: {c1.Status} pub={c1.PublishedCount} dims=[{string.Join(",", d1)}]");
            if (c2.Status != SpectrumCertificationStatus.CertifiedFullSpectrum || c2.PublishedCount != 2 || !d2.SequenceEqual([1, 1]))
                throw new Exception($"req=2 failed: {c2.Status} pub={c2.PublishedCount} dims=[{string.Join(",", d2)}]");

            // Exact equality and inside with req=2 must remain single 2D cluster [2]
            var (ke, ge) = Hadamard2(gEqD - 1e6, gEqD, gEqD, gEqD);
            var ce2 = cert.Certify(ke, ge, 2, budget, DataSourceKind.Synthetic).Certification;
            int[] de2 = ce2.PublishedClusters?.Select(x => x.Multiplicity).ToArray() ?? [];
            if (ce2.Status != SpectrumCertificationStatus.CertifiedFullSpectrum || ce2.PublishedCount != 2 || !de2.SequenceEqual([2]))
                throw new Exception($"exact-eq req=2 failed: {ce2.Status} dims=[{string.Join(",", de2)}]");
            return "outside req=1->[1], req=2->[1,1]; exact-eq req=2->[2]";
        });

        Check("N2FIX_02_PreAllocationBudgetShapeAndBatchDeadline", "N2TargetedFix", () =>
        {
            // 1. Tall invalid shape 2x1 vs 2x2 must return structured RefusedGuard(InvalidInput) with zero exception
            var cShape = cert.Certify(new double[2, 1], new double[2, 2], 1, budget, DataSourceKind.Synthetic).Certification;
            if (cShape.Status != SpectrumCertificationStatus.RefusedGuard || cShape.ReasonCode != "InvalidInput" || cShape.PublishedCount != 0)
                throw new Exception($"Invalid shape expected RefusedGuard(InvalidInput), got {cShape.Status}:{cShape.ReasonCode}");

            // 2. 128x128 with 64 B cap must refuse BEFORE copying matrices (< 64 KB allocated, not > 1 MB)
            var k128 = new double[128, 128];
            var g128 = new double[128, 128];
            long a0 = GC.GetAllocatedBytesForCurrentThread();
            var cBud = cert.Certify(k128, g128, 1, budget with { MaxExplicitFp64StageBytes = 64 }, DataSourceKind.Synthetic).Certification;
            long alloc = GC.GetAllocatedBytesForCurrentThread() - a0;
            if (cBud.Status != SpectrumCertificationStatus.RefusedResourceBudget || cBud.PublishedCount != 0)
                throw new Exception($"64B cap expected RefusedResourceBudget, got {cBud.Status}:{cBud.ReasonCode}");
            if (alloc > 65536)
                throw new Exception($"Pre-allocation budget check allocated too much: {alloc} B > 65536 B");

            // 3. 1x1 scalar with 120 B cap
            var c1 = cert.Certify(new double[,] { { 1.0 } }, new double[,] { { 1.0 } }, 1,
                budget with { MaxExplicitFp64StageBytes = 120 }, DataSourceKind.Synthetic).Certification;
            if (c1.Status != SpectrumCertificationStatus.CertifiedFullSpectrum || c1.PublishedCount != 1)
                throw new Exception($"1x1 120B cap failed: {c1.Status}:{c1.ReasonCode}");

            // 4. Hard worker-tree memory cap enforcement on managed certification
            var cTree = cert.Certify(new double[,] { { 2, 0 }, { 0, 3 } }, new double[,] { { 1, 0 }, { 0, 1 } }, 1,
                budget with { MaxWorkerTreePeakBytes = 1024 }, DataSourceKind.Synthetic).Certification;
            if (cTree.Status != SpectrumCertificationStatus.RefusedResourceBudget || cTree.PublishedCount != 0)
                throw new Exception($"Tight worker-tree cap expected RefusedResourceBudget, got {cTree.Status}:{cTree.ReasonCode}");

            // 5. Expired batch deadline enforcement
            var cBatch = cert.Certify(new double[,] { { 2, 0 }, { 0, 3 } }, new double[,] { { 1, 0 }, { 0, 1 } }, 1,
                budget, DataSourceKind.Synthetic, "batch-test", "runtime", false, null, null, null,
                batchDeadlineUtc: DateTime.UtcNow.AddSeconds(-1)).Certification;
            if (cBatch.Status != SpectrumCertificationStatus.RefusedTimeout || cBatch.ReasonCode != "BatchTimeout" || cBatch.PublishedCount != 0)
                throw new Exception($"Expired batch deadline expected RefusedTimeout(BatchTimeout), got {cBatch.Status}:{cBatch.ReasonCode}");

            if (!cert.TryRecover(budget)) throw new InvalidOperationException("Batch deadline recovery failed");
            return $"InvalidShape->RefusedGuard; 128x128@64B->RefusedResourceBudget(alloc={alloc}B); 1x1@120B->Certified; TreeCap->RefusedResourceBudget; BatchDeadline->RefusedTimeout";
        });

        Check("N2FIX_03_ExactRationalFullPersistenceRoundTrip", "N2TargetedFix", () =>
        {
            var r = new ExactRational(System.Numerics.BigInteger.Pow(10, 90) + 7, System.Numerics.BigInteger.Pow(10, 80) + 19);
            string s = r.ToString();
            if (s.Contains("...") || !ExactRational.TryParseExact(s, out var parsed) || parsed != r)
                throw new Exception($"ExactRational roundtrip failed: len={s.Length}");
            return $"ExactRational >170 chars roundtrips losslessly (len={s.Length}, zero ellipsis)";
        });

        Check("N2FIX_04_JOfficialLen100FullLeftAndRightResiduals", "N2TargetedFix", () =>
        {
            var jAll = AssembleAllTaskJCases(repoRoot);
            var j100 = jAll.Single(x => x.Name == "J_Official_len_100");
            var env = cert.Certify(j100.K, j100.G, j100.Request, budget, DataSourceKind.Autonomous, j100.Name, "TaskJ-GlobalMatrixAssembler");
            var c = env.Certification;
            if (c.Status != SpectrumCertificationStatus.CertifiedFullSpectrum || c.FullLambdas is null ||
                c.FullRightVectorsColMajor is null || c.FullLeftVectorsColMajor is null)
                throw new Exception($"J_Official_len_100 not certified: {c.Status}:{c.ReasonCode}");
            int n = j100.K.GetLength(0);
            var vr = DenseVerificationMath.FromColMajor(c.FullRightVectorsColMajor, n, n);
            var vl = DenseVerificationMath.FromColMajor(c.FullLeftVectorsColMajor, n, n);
            double maxR = DenseVerificationMath.HomogeneousResiduals(j100.K, j100.G, c.FullLambdas, vr).Max();
            double maxL = DenseVerificationMath.HomogeneousResiduals(DenseVerificationMath.Transpose(j100.K), DenseVerificationMath.Transpose(j100.G), c.FullLambdas, vl).Max();
            if (maxR > DenseVerificationMath.ResidualTolerance || maxL > DenseVerificationMath.ResidualTolerance)
                throw new Exception($"Full residual exceeded: maxR={maxR:E3}, maxL={maxL:E3}");
            if (Math.Abs(c.MaxOriginalLeftResidual - maxL) > 1e-12 * Math.Max(1.0, maxL))
                throw new Exception($"Claimed MaxOriginalLeftResidual ({c.MaxOriginalLeftResidual:E3}) != actual ({maxL:E3})");
            return $"Certified 76/76: actualMaxR={maxR:E3}, actualMaxL={maxL:E3}, claimedMaxL={c.MaxOriginalLeftResidual:E3}";
        });

        Check("N2FIX_05_ClosedPureBendingExactKernelAndFullSpectrum", "N2TargetedFix", () =>
        {
            var details = new List<string>();
            foreach (string key in new[] { "raw", "average" })
            {
                string name = $"{key}_ssPureBending1kNmL3000mmM123";
                var (K, G, req) = MatV5Reader.ReadBlindPencilFromMat(Path.Combine(g2Archive, "in", name + ".mat"));
                int n = K.GetLength(0);
                var env = cert.Certify(K, G, req, budget, DataSourceKind.FrozenMatlab, name, g2Archive);
                var c = env.Certification;
                if (c.Status != SpectrumCertificationStatus.CertifiedFullSpectrum ||
                    c.PositiveCount != 48 || c.NegativeCount != 42 || c.InfiniteCount != 6 ||
                    c.FullLambdas is null || c.FullRightVectorsColMajor is null || c.FullLeftVectorsColMajor is null)
                    throw new Exception($"{name} failed: {c.Status} {c.PositiveCount}/{c.NegativeCount}/{c.InfiniteCount} ({c.ReasonCode})");

                int clipped = c.Components.Count(x => x.ExactLambdaLoRational.Contains("...") || x.ExactLambdaHiRational.Contains("..."));
                if (clipped != 0)
                    throw new Exception($"{name} still has {clipped} truncated rational endpoints");

                var vr = DenseVerificationMath.FromColMajor(c.FullRightVectorsColMajor, n, n);
                var vl = DenseVerificationMath.FromColMajor(c.FullLeftVectorsColMajor, n, n);
                int[] infCols = Enumerable.Range(0, n).Where(j => double.IsInfinity(c.FullLambdas[j])).ToArray();
                if (infCols.Length != 6) throw new Exception($"{name} infCols={infCols.Length} != 6");

                var vrNull = new double[n, 6];
                var vlNull = new double[n, 6];
                for (int k = 0; k < 6; k++)
                    for (int i = 0; i < n; i++) { vrNull[i, k] = vr[i, infCols[k]]; vlNull[i, k] = vl[i, infCols[k]]; }

                var blocks = DenseVerificationMath.ExactConnectedBlocks(K, G);
                var refR = new double[n, 6];
                var refL = new double[n, 6];
                int off = 0;
                foreach (var ix in blocks)
                {
                    var kb = DenseVerificationMath.ExtractSubmatrix(K, ix);
                    var gb = DenseVerificationMath.ExtractSubmatrix(G, ix);
                    var (m0, noCh, vn, un) = ExactRationalLinearAlgebra.AnalyzeNullspaceAndChains(kb, gb, key == "average");
                    if (!noCh || vn is null || un is null) throw new Exception($"{name} exact nullspace failed");
                    for (int k = 0; k < m0; k++)
                        for (int i = 0; i < ix.Length; i++) { refR[ix[i], off + k] = vn[i, k]; refL[ix[i], off + k] = un[i, k]; }
                    off += m0;
                }
                double angR = DenseVerificationMath.MaxPrincipalAngleRadians(refR, vrNull);
                double angL = DenseVerificationMath.MaxPrincipalAngleRadians(refL, vlNull);
                if (angR > 1e-6 || angL > 1e-6)
                    throw new Exception($"{name} kernel angle exceeded: R={angR:E3}, L={angL:E3}");
                details.Add($"{key}(angR={angR:E2},angL={angL:E2},resR={c.MaxOriginalRightResidual:E2},resL={c.MaxOriginalLeftResidual:E2})");
            }
            return string.Join("; ", details);
        });

        File.WriteAllText(Path.Combine(outDir, "g3r_boundary_suite.json"),
            JsonSerializer.Serialize(new { passed = suiteResults.Count - suiteFailed, failed = suiteFailed, total = suiteResults.Count, cases = suiteResults }, JsonOpts));

        Console.WriteLine("=== 3. Blind Run of the 9 Locked Gap Inputs (+ Separate sym_J_Box_CC Contrast) ===");
        string[] gapG2Names = [
            "R40_20_3000_S-C_P_2",
            "R40_20_6000_S-S_P_2",
            "R40_40_6000_S-C_P_2",
            "R40_60_9000_C-C_P_2",
            "R40_60_9000_S-C_P_2",
            "average_ssPureBending1kNmL3000mmM123",
            "integral_ssPureBending1kNmL3000mmM123",
            "raw_ssPureBending1kNmL3000mmM123",
        ];

        var gapCsv = new StringBuilder();
        gapCsv.AppendLine("name,order,request,k_sha256_row,kg_sha256_row,symmetry_class,is_derived_sym,status,highest_tier,route,pos,neg,inf,floor,published,first_lambda,last_lambda,max_pub_right_res,max_pub_left_res,min_svd_ratio,elapsed_ms,peak_wset_bytes,peak_job_bytes,reason");
        var gapDetails = new List<object>();
        int gapFailed = 0;

        foreach (string name in gapG2Names)
        {
            string mp = Path.Combine(g2Archive, "in", name + ".mat");
            var (K, G, req) = MatV5Reader.ReadBlindPencilFromMat(mp);
            var env = cert.Certify(K, G, req, budget, DataSourceKind.FrozenMatlab, name, g2Archive);
            var c = env.Certification;
            var p = env.Provenance;
            if (c.Status != SpectrumCertificationStatus.CertifiedFullSpectrum) gapFailed++;
            gapCsv.AppendLine(FormatG3RCsvRow(name, p, c));
            Console.WriteLine($"[GAP] {name,-38} n={c.Order,3} {c.Status,-22} {c.HighestTier,-24} pos/neg/inf={c.PositiveCount}/{c.NegativeCount}/{c.InfiniteCount} pub={c.PublishedCount} rRes={c.MaxPublishedResidual:E2} lRes={c.MaxPublishedLeftResidual:E2} {c.TotalElapsedMilliseconds:F1}ms");
            File.WriteAllText(Path.Combine(outDir, $"envelope_gap_{name}.json"), JsonSerializer.Serialize(env, JsonOpts));
            gapDetails.Add(new { name, provenance = p, certification = c, attempts = env.Attempts });
        }

        // Raw J_Box_CC_UniformComp_L3000 + separately numbered sym contrast
        var jCases = AssembleAllTaskJCases(repoRoot);
        var rawJBox = jCases.Single(x => x.Name == "J_Box_CC_UniformComp_L3000");
        var symJBox = jCases.Single(x => x.Name == "sym_J_Box_CC_UniformComp_L3000");

        var envRaw = cert.Certify(rawJBox.K, rawJBox.G, rawJBox.Request, budget, DataSourceKind.Autonomous, rawJBox.Name, "TaskJ-GlobalMatrixAssembler");
        var envSym = cert.Certify(symJBox.K, symJBox.G, symJBox.Request, budget, DataSourceKind.Autonomous, symJBox.Name, "TaskJ-GlobalMatrixAssembler",
            isDerivedSymmetrizedCopy: true, sourceKSha256: symJBox.SourceKSha, sourceKgSha256: symJBox.SourceKgSha);

        if (envRaw.Certification.Status != SpectrumCertificationStatus.CertifiedFullSpectrum || envRaw.Certification.PublishedCount != 7)
            gapFailed++;

        gapCsv.AppendLine(FormatG3RCsvRow(rawJBox.Name, envRaw.Provenance, envRaw.Certification));
        gapCsv.AppendLine(FormatG3RCsvRow(symJBox.Name, envSym.Provenance, envSym.Certification));
        Console.WriteLine($"[GAP] {rawJBox.Name,-38} n={envRaw.Certification.Order,3} {envRaw.Certification.Status,-22} {envRaw.Certification.HighestTier,-24} pos/neg/inf={envRaw.Certification.PositiveCount}/{envRaw.Certification.NegativeCount}/{envRaw.Certification.InfiniteCount} pub={envRaw.Certification.PublishedCount} rRes={envRaw.Certification.MaxPublishedResidual:E2} lRes={envRaw.Certification.MaxPublishedLeftResidual:E2} {envRaw.Certification.TotalElapsedMilliseconds:F1}ms");
        Console.WriteLine($"[SYM] {symJBox.Name,-38} n={envSym.Certification.Order,3} {envSym.Certification.Status,-22} {envSym.Certification.HighestTier,-24} pos/neg/inf={envSym.Certification.PositiveCount}/{envSym.Certification.NegativeCount}/{envSym.Certification.InfiniteCount} pub={envSym.Certification.PublishedCount} rRes={envSym.Certification.MaxPublishedResidual:E2} lRes={envSym.Certification.MaxPublishedLeftResidual:E2} {envSym.Certification.TotalElapsedMilliseconds:F1}ms");

        File.WriteAllText(Path.Combine(outDir, "envelope_gap_J_Box_CC_UniformComp_L3000.json"), JsonSerializer.Serialize(envRaw, JsonOpts));
        File.WriteAllText(Path.Combine(outDir, "envelope_gap_sym_J_Box_CC_UniformComp_L3000.json"), JsonSerializer.Serialize(envSym, JsonOpts));
        File.WriteAllText(Path.Combine(outDir, "g3r_9_gaps_summary.csv"), gapCsv.ToString(), Encoding.UTF8);

        // Full-spectrum 96-mode & raw-vs-sym subspace audit for J_Box_CC_UniformComp_L3000
        if (envRaw.Certification.Status == SpectrumCertificationStatus.CertifiedFullSpectrum &&
            envRaw.Certification.FullLambdas is not null &&
            envRaw.Certification.FullRightVectorsColMajor is not null &&
            envRaw.Certification.FullLeftVectorsColMajor is not null)
        {
            int n = rawJBox.K.GetLength(0);
            double[,] vFullR = DenseVerificationMath.FromColMajor(envRaw.Certification.FullRightVectorsColMajor, n, n);
            double[,] vFullL = DenseVerificationMath.FromColMajor(envRaw.Certification.FullLeftVectorsColMajor, n, n);
            // Normalize columns for full-spectrum SVD rank check
            var vFullRNorm = new double[n, n];
            for (int j = 0; j < n; j++)
            {
                double ns = 0.0;
                for (int i = 0; i < n; i++) ns += vFullR[i, j] * vFullR[i, j];
                double nm = Math.Sqrt(ns);
                for (int i = 0; i < n; i++) vFullRNorm[i, j] = vFullR[i, j] / nm;
            }
            double[] fullRRes = DenseVerificationMath.HomogeneousResiduals(rawJBox.K, rawJBox.G, envRaw.Certification.FullLambdas, vFullR);
            double[] fullLRes = DenseVerificationMath.HomogeneousResiduals(DenseVerificationMath.Transpose(rawJBox.K), DenseVerificationMath.Transpose(rawJBox.G), envRaw.Certification.FullLambdas, vFullL);
            double[] fullSv = DenseVerificationMath.SingularValues(vFullRNorm);
            int fullRank = fullSv.Count(s => s > DenseVerificationMath.RankRatioTolerance * fullSv[0]);
            double[] lowest12 = envRaw.Certification.FullLambdas.OrderBy(x => x).Take(12).ToArray();

            double maxRelRawVsSym = double.NaN;
            var clusterAngles = new List<object>();
            if (envSym.Certification.Status == SpectrumCertificationStatus.CertifiedFullSpectrum &&
                envRaw.Certification.PublishedLambdas is not null && envSym.Certification.PublishedLambdas is not null &&
                envRaw.Certification.PublishedVectorsColMajor is not null && envSym.Certification.PublishedVectorsColMajor is not null &&
                envRaw.Certification.PublishedClusters is not null)
            {
                maxRelRawVsSym = Enumerable.Range(0, 7).Max(i =>
                    Math.Abs(envRaw.Certification.PublishedLambdas[i] - envSym.Certification.PublishedLambdas[i]) / Math.Abs(envRaw.Certification.PublishedLambdas[i]));
                double[,] rawPubV = DenseVerificationMath.FromColMajor(envRaw.Certification.PublishedVectorsColMajor, n, 7);
                double[,] symPubV = DenseVerificationMath.FromColMajor(envSym.Certification.PublishedVectorsColMajor, n, 7);
                foreach (var cl in envRaw.Certification.PublishedClusters)
                {
                    int start = cl.ModeIndices1Based[0] - 1;
                    int cnt = cl.Multiplicity;
                    double ang = DenseVerificationMath.MaxPrincipalAngleRadians(SliceCols(rawPubV, start, cnt), SliceCols(symPubV, start, cnt));
                    clusterAngles.Add(new { modes_1based = cl.ModeIndices1Based, principal_angle_rad = ang });
                }
            }

            var jboxFullAudit = new
            {
                raw_k_sha256 = envRaw.Provenance.KSha256RowMajor,
                raw_g_sha256 = envRaw.Provenance.KgSha256RowMajor,
                raw_status = envRaw.Certification.Status.ToString(),
                raw_highest_tier = envRaw.Certification.HighestTier.ToString(),
                raw_route = envRaw.Certification.RouteSummary,
                counts = new { pos = envRaw.Certification.PositiveCount, neg = envRaw.Certification.NegativeCount, inf = envRaw.Certification.InfiniteCount, floor = envRaw.Certification.FloorCount, published = envRaw.Certification.PublishedCount },
                published_clusters = envRaw.Certification.PublishedClusters,
                full_spectrum_count = n,
                full_spectrum_lambda_min = envRaw.Certification.FullLambdas.Min(),
                full_spectrum_lambda_max = envRaw.Certification.FullLambdas.Max(),
                full_spectrum_max_right_residual_raw = fullRRes.Max(),
                full_spectrum_max_left_residual_raw = fullLRes.Max(),
                full_spectrum_right_eigenvector_svd_ratio = fullSv[^1] / fullSv[0],
                full_spectrum_right_eigenvector_numeric_rank = fullRank,
                lowest_12_lambdas_raw = lowest12,
                symmetrized_contrast_separate = new
                {
                    sym_k_sha256 = envSym.Provenance.KSha256RowMajor,
                    sym_g_sha256 = envSym.Provenance.KgSha256RowMajor,
                    sym_status = envSym.Certification.Status.ToString(),
                    sym_published_count = envSym.Certification.PublishedCount,
                    max_rel_lambda_diff_raw_vs_sym = maxRelRawVsSym,
                    cluster_subspace_angles_raw_vs_sym = clusterAngles
                }
            };
            File.WriteAllText(Path.Combine(outDir, "g3r_jbox_cc_raw_full_audit.json"), JsonSerializer.Serialize(jboxFullAudit, JsonOpts));
            Console.WriteLine($"[JBOX-FULL] rank={fullRank}/{n}, svdRatio={fullSv[^1] / fullSv[0]:F5}, fullRRes={fullRRes.Max():E3}, fullLRes={fullLRes.Max():E3}, rawVsSymMaxRel={maxRelRawVsSym:E3}");
        }

        Console.WriteLine($"G3-R SUITE SUMMARY: boundaryFailed={suiteFailed}, gapFailed={gapFailed}");
        return (suiteFailed == 0 && gapFailed == 0) ? 0 : 1;
    }

    private static int RunResourceGuardVerificationSuite(string nativeDir, string faultDll, string? g2Archive, string? outDir)
    {
        var budget = new G3BudgetV1();
        var results = new List<object>();
        int failed = 0;

        foreach (string input in new[] { "len_100.mat", "raw_ssPureBending1kNmL3000mmM123.mat" })
        {
            if (!File.Exists(Path.Combine(g2Archive!, "in", input)))
            {
                Console.Error.WriteLine($"Blocked: missing required G2 input {input}");
                return 2;
            }
        }

        var outstanding = new HashSet<string>(StringComparer.Ordinal)
        {
            "R1_01_WarmScalarControl",
            "R1_02_ScalarStage119Control",
            "R1_03_Scalar120Stage120ProcessWitness",
            "R1_04_Scalar120StageDefaultProcessControl",
            "R2_01_Order8Stage5200PreAllocationWitness",
            "R2_02_Order8Stage8500BeforeWorkspaceAllocation",
            "R2_03_DirectNativeRun5200RefusedPreLapack",
            "UnequalInputLengths",
            "QueryAllocationBudget",
            "ConcurrentHandleIsolation",
            "R3_01_Order8Control256MiBBoundBeforeResume",
            "R3_02_Order8Impossible32768BRefusedPreLaunchNoInheritance",
            "R3_03_Order8Cold32768BRefusedPreLaunch",
            "R3_04_Order8Intermediate16MiBKernelJobEnforced",
            "R4_01_FaultMode31SingleTimeout100msNoEscalation",
            "R4_02_SingleNativeTimeoutZeroMs",
            "R4_03_SingleNativeTimeoutOneMs",
            "R4_04_PreCancelAndExpiredBatch",
            "R4_05_InFlightCancelAndBatchCutoff",
            "R4_06_HealthyRecoveryAfterTimeoutsAndRefusals",
            "UnavailableGcStatistics",
            "AccountedStageBoundary",
            "LiveMatrices_9823",
            "LiveMatrices_9824",
            "LiveMatrices_10771",
            "NativeFault_40",
            "NativeFault_41",
            "NativeFault_31",
        };

        static (double[,] K, double[,] G) MakeOrder8Tridiag()
        {
            const int n = 8;
            var a = new double[n, n];
            var b = new double[n, n];
            for (int i = 0; i < n; i++)
            {
                a[i, i] = 4.0;
                b[i, i] = 1.0;
                if (i > 0) a[i, i - 1] = a[i - 1, i] = 1.0;
            }
            return (a, b);
        }

        static object? ReadKernelJobInfo(IsolatedNativeWorkerClient client)
        {
            const System.Reflection.BindingFlags bf = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            var jobObj = client.GetType().GetField("_job", bf)?.GetValue(client);
            if (jobObj is not WindowsJobObject wj) return null;
            var (flags, limit, peakProc, peakJob) = wj.QueryExtendedLimits();
            return new { flags, jobMemoryLimitBytes = limit, peakProcessCommitBytes = peakProc, peakJobCommitBytes = peakJob };
        }

        void Record(string id, string group, bool passed, string detail, object? metrics = null)
        {
            passed &= outstanding.Remove(id);
            if (!passed) failed++;
            Console.WriteLine($"[{(passed ? "PASS" : "FAIL")}] {group}/{id}: {detail}");
            results.Add(new { id, group, passed, detail, metrics });
        }

        using var worker = new IsolatedNativeWorkerClient(nativeDir, budget);
        var probe = worker.CapabilityProbe()!;
        var cap = AbiAndCounterexampleSuite.BuildCapabilityRecord(probe, worker.MemoryLimitMechanism, budget);
        var cert = new G3OnlineCertifier(worker, cap);

        // --- R1: 120 B Process Budget (Scalar & Controls) ---
        {
            var sK = new double[,] { { 1.0 } };
            var sG = new double[,] { { 1.0 } };
            var scalarAcct = ResourceGuard.ComputeScalarInProcessStageAccounting();

            var eWarm = cert.Certify(sK, sG, 1, budget, DataSourceKind.Synthetic, "R1_warm_scalar");
            Record("R1_01_WarmScalarControl", "R1",
                eWarm.Certification.Status == SpectrumCertificationStatus.CertifiedFullSpectrum && eWarm.Certification.PublishedCount == 1,
                $"status={eWarm.Certification.Status}, pub={eWarm.Certification.PublishedCount}, stageBytes={scalarAcct.TotalExplicitBytes}",
                new { stageAccounting = scalarAcct, status = eWarm.Certification.Status.ToString(), eWarm.Certification.PublishedCount });

            long a119 = GC.GetAllocatedBytesForCurrentThread();
            var e119 = cert.Certify(sK, sG, 1, budget with { MaxExplicitFp64StageBytes = 119 }, DataSourceKind.Synthetic, "R1_ctrl_119");
            long alloc119 = GC.GetAllocatedBytesForCurrentThread() - a119;
            Record("R1_02_ScalarStage119Control", "R1",
                e119.Certification.Status == SpectrumCertificationStatus.RefusedResourceBudget && e119.Certification.PublishedCount == 0 && e119.Attempts.Count == 0,
                $"status={e119.Certification.Status}, pub={e119.Certification.PublishedCount}, alloc={alloc119}B, reason={e119.Certification.ReasonCode}",
                new { status = e119.Certification.Status.ToString(), e119.Certification.PublishedCount, mainThreadAllocatedBytes = alloc119, e119.Certification.ReasonCode });

            var snapBefore = ResourceGuard.CaptureCurrentProcessMemory();
            long a120 = GC.GetAllocatedBytesForCurrentThread();
            var sw120 = Stopwatch.StartNew();
            var e120 = cert.Certify(sK, sG, 1, budget with { MaxExplicitFp64StageBytes = 120, MaxWorkerTreePeakBytes = 120 }, DataSourceKind.Synthetic, "R1_witness_120_120");
            sw120.Stop();
            long alloc120 = GC.GetAllocatedBytesForCurrentThread() - a120;
            var snapAfter = ResourceGuard.CaptureCurrentProcessMemory();
            Record("R1_03_Scalar120Stage120ProcessWitness", "R1",
                e120.Certification.Status == SpectrumCertificationStatus.RefusedResourceBudget &&
                e120.Certification.PublishedCount == 0 &&
                e120.Attempts.Count == 0,
                $"status={e120.Certification.Status}, pub={e120.Certification.PublishedCount}, attempts={e120.Attempts.Count}, alloc={alloc120}B, parentPeakWS={snapAfter.PeakWorkingSetBytes}B, reason={e120.Certification.ReasonCode}",
                new
                {
                    status = e120.Certification.Status.ToString(),
                    e120.Certification.PublishedCount,
                    attemptsCount = e120.Attempts.Count,
                    elapsedMs = sw120.Elapsed.TotalMilliseconds,
                    explicitFp64StageBytes = scalarAcct.TotalExplicitBytes,
                    mainThreadAllocatedBytes = alloc120,
                    processMemoryBefore = snapBefore,
                    processMemoryAfter = snapAfter,
                    e120.Certification.ReasonCode
                });

            var e120TreeOk = cert.Certify(sK, sG, 1, budget with { MaxExplicitFp64StageBytes = 120 }, DataSourceKind.Synthetic, "R1_ctrl_120_512MiB");
            Record("R1_04_Scalar120StageDefaultProcessControl", "R1",
                e120TreeOk.Certification.Status == SpectrumCertificationStatus.CertifiedFullSpectrum && e120TreeOk.Certification.PublishedCount == 1,
                $"status={e120TreeOk.Certification.Status}, pub={e120TreeOk.Certification.PublishedCount}",
                new { status = e120TreeOk.Certification.Status.ToString(), e120TreeOk.Certification.PublishedCount });
        }

        // --- R2: Order-8 Stage 5,200 B Budget ---
        var (a8, b8) = MakeOrder8Tridiag();
        {
            var q8 = worker.Query(NativeOp.Dsygvd, 8, 8, budget.MaxWorkCapBytes);
            var acct8 = ResourceGuard.ComputeNativeStageAccounting(NativeOp.Dsygvd, 8, q8.WorkBytes, usesIpc: true, includeCallerOriginalAndTransform: true);
            ulong minimalN2Lower = 8UL * (6UL * 64UL + 2UL * (2UL * 64UL + 56UL + 2UL)); // 6048 B

            long a5200 = GC.GetAllocatedBytesForCurrentThread();
            var sw5200 = Stopwatch.StartNew();
            var e5200 = cert.Certify(a8, b8, 1, budget with { MaxExplicitFp64StageBytes = 5200 }, DataSourceKind.Synthetic, "R2_witness_n8_5200");
            sw5200.Stop();
            long alloc5200 = GC.GetAllocatedBytesForCurrentThread() - a5200;

            bool r2Pass = q8.ReturnCode == 0 && q8.WorkBytes == 1664UL &&
                minimalN2Lower == 6048UL &&
                e5200.Certification.Status == SpectrumCertificationStatus.RefusedResourceBudget &&
                e5200.Certification.PublishedCount == 0 &&
                e5200.Attempts.Count == 0 &&
                alloc5200 < 65536;

            Record("R2_01_Order8Stage5200PreAllocationWitness", "R2", r2Pass,
                $"status={e5200.Certification.Status}, pub={e5200.Certification.PublishedCount}, attempts={e5200.Attempts.Count}, queryWork={q8.WorkBytes}B, minimalLower={minimalN2Lower}B, itemizedFixed={acct8.FixedPreWorkspaceBytes}B, itemizedTotal={acct8.TotalExplicitBytes}B, alloc={alloc5200}B",
                new
                {
                    queryReturnCode = q8.ReturnCode,
                    queriedWorkspaceBytes = q8.WorkBytes,
                    minimalExplicitPayloadLowerBoundBytes = minimalN2Lower,
                    itemizedAccounting = acct8,
                    status = e5200.Certification.Status.ToString(),
                    e5200.Certification.PublishedCount,
                    attemptsCount = e5200.Attempts.Count,
                    elapsedMs = sw5200.Elapsed.TotalMilliseconds,
                    mainThreadAllocatedBytes = alloc5200,
                    e5200.Certification.ReasonCode
                });

            // Boundary just above fixed payload (8,500 B > 8,160 B fixed, < 9,824 B fixed+workspace) must also refuse before LAPACK allocation!
            var e8500 = cert.Certify(a8, b8, 1, budget with { MaxExplicitFp64StageBytes = 8500 }, DataSourceKind.Synthetic, "R2_boundary_n8_8500");
            Record("R2_02_Order8Stage8500BeforeWorkspaceAllocation", "R2",
                e8500.Certification.Status == SpectrumCertificationStatus.RefusedResourceBudget && e8500.Certification.PublishedCount == 0 && e8500.Attempts.Count == 0,
                $"status={e8500.Certification.Status}, pub={e8500.Certification.PublishedCount}, attempts={e8500.Attempts.Count}, reason={e8500.Certification.ReasonCode}",
                new { status = e8500.Certification.Status.ToString(), e8500.Certification.PublishedCount, attemptsCount = e8500.Attempts.Count, e8500.Certification.ReasonCode });

            // Direct native worker Run() with 5,200 B cap must also refuse pre-IPC / pre-LAPACK!
            using var tightCli = new IsolatedNativeWorkerClient(nativeDir, budget with { MaxExplicitFp64StageBytes = 5200 });
            var rDirect = tightCli.Run(NativeOp.Dsygvd, 8, 8, DenseVerificationMath.ToColMajor(a8), DenseVerificationMath.ToColMajor(b8), budget.MaxWorkCapBytes, 5000);
            Record("R2_03_DirectNativeRun5200RefusedPreLapack", "R2",
                rDirect.ReturnCode == (int)NativeReturnCode.CapacityOrBudgetError && rDirect.OutputBuffer is null && tightCli.LastLaunchTimeline is null,
                $"rc={rDirect.ReturnCode}, workerCreated={tightCli.LastLaunchTimeline is not null}, err={rDirect.ErrorMessage}",
                new { rDirect.ReturnCode, workerCreated = tightCli.LastLaunchTimeline is not null, rDirect.ErrorMessage });
        }

        var unavailable = ResourceGuard.ReadProcessMemory(() => throw new InvalidOperationException("Injected observation failure"));
        bool observed = ResourceGuard.CheckSnapshot(unavailable, budget.MaxWorkerTreePeakBytes, 120, out string observationReason);
        Record("UnavailableGcStatistics", "Round3", !observed && observationReason == "ProcessMemoryStatisticsUnavailable", observationReason);

        ulong stageBoundary = ResourceGuard.ComputeCertPreEntryStageAccounting(8, true).TotalExplicitBytes;
        var below = cert.Certify(a8, b8, 1, budget with { MaxExplicitFp64StageBytes = stageBoundary - 1 }, DataSourceKind.Synthetic, "stage-boundary");
        var at = cert.Certify(a8, b8, 1, budget with { MaxExplicitFp64StageBytes = stageBoundary }, DataSourceKind.Synthetic, "stage-boundary");
        Record("AccountedStageBoundary", "Round3",
            below.Certification.Status == SpectrumCertificationStatus.RefusedResourceBudget && below.Certification.PublishedCount == 0 &&
            at.Certification.Status == SpectrumCertificationStatus.CertifiedFullSpectrum && at.Certification.PublishedCount == 1,
            $"budget={stageBoundary}, below={below.Certification.Status}, at={at.Certification.Status}");
        foreach (ulong stageCap in new ulong[] { 9823, 9824, 10771 })
        {
            var env = cert.Certify(a8, b8, 1, budget with { MaxExplicitFp64StageBytes = stageCap },
                DataSourceKind.Synthetic, "multi-matrix-budget");
            Record($"LiveMatrices_{stageCap}", "Round3", env.Certification.Status == SpectrumCertificationStatus.RefusedResourceBudget &&
                env.Certification.PublishedCount == 0 && env.Attempts.Count == 0, env.Certification.ReasonCode);
        }
        using (var client = new IsolatedNativeWorkerClient(nativeDir, budget))
        {
            var mismatch = client.Run(NativeOp.Dsygvd, 8, 8, new double[65], new double[63], budget.MaxWorkCapBytes, 1000);
            Record("UnequalInputLengths", "Round3", mismatch.ReturnCode == (int)NativeReturnCode.CapacityOrBudgetError &&
                client.LastLaunchTimeline is null && mismatch.OutputBuffer is null, $"rc={mismatch.ReturnCode}");
        }
        using (var client = new IsolatedNativeWorkerClient(nativeDir, budget with { MaxExplicitFp64StageBytes = 1024 }))
        {
            var query = client.Query(NativeOp.Dsygvd, 8, 8, budget.MaxWorkCapBytes);
            Record("QueryAllocationBudget", "Round3", query.ReturnCode == (int)NativeReturnCode.CapacityOrBudgetError &&
                client.ActiveWorkerPid is null, $"queryBytes={ResourceGuard.ComputeNativeQueryBytes(NativeOp.Dsygvd, 8)}, rc={query.ReturnCode}");
        }
        foreach (int mode in new[] { 40, 41, 31 })
        {
            using var client = new IsolatedNativeWorkerClient(faultDll, budget, requireManifest: false,
                allowFaultFixture: true, extraEnv: new() { ["AS_G3_FAULT_MODE"] = mode.ToString() });
            var capability = AbiAndCounterexampleSuite.BuildCapabilityRecord(client.CapabilityProbe()!, client.MemoryLimitMechanism, budget);
            var verifier = new G3OnlineCertifier(client, capability);
            using var witness = Process.GetProcessById(client.ActiveWorkerPid!.Value);
            _ = witness.Handle;
            if (mode == 31) client.ConfirmExit = _ => false;
            var envelope = verifier.Certify(a8, b8, 1, budget with { SingleFp64TimeoutMs = 100 },
                DataSourceKind.Synthetic, "native-fault");
            var timeline = client.LastCallTimeline;
            bool passed = envelope.Certification.PublishedCount == 0 && envelope.Attempts.Count == 1;
            if (mode == 40)
                passed &= envelope.Certification.Status == SpectrumCertificationStatus.RefusedNativeAllocation &&
                    envelope.Attempts[0].AbiReturnCode == 4;
            else
                passed &= envelope.Certification.Status == SpectrumCertificationStatus.RefusedTimeout &&
                    witness.WaitForExit(0) && timeline?.WorkerReaped == (mode == 41);
            if (mode == 31)
            {
                var next = verifier.Certify(a8, b8, 1, budget, DataSourceKind.Synthetic, "quarantine");
                passed &= next.Certification.PublishedCount == 0 && client.ActiveWorkerPid is null;
            }
            Record($"NativeFault_{mode}", "Round3", passed, envelope.Certification.ReasonCode,
                new { witness.Id, exited = witness.HasExited, timeline, envelope.Attempts, envelope.Certification.PublishedCount });
        }
        using (var canary = new System.IO.Pipes.AnonymousPipeServerStream(System.IO.Pipes.PipeDirection.In,
            HandleInheritability.Inheritable))
        using (var first = new IsolatedNativeWorkerClient(nativeDir, budget))
        using (var second = new IsolatedNativeWorkerClient(nativeDir, budget))
        {
            Parallel.Invoke(() => first.CapabilityProbe(), () => second.CapabilityProbe());
            canary.DisposeLocalCopyOfClientHandle();
            var eof = Task.Run(canary.ReadByte);
            bool isolated = eof.Wait(1000) && eof.Result == -1;
            Record("ConcurrentHandleIsolation", "Round3", isolated,
                $"eofWithBothWorkersAlive={isolated}, pids={first.ActiveWorkerPid},{second.ActiveWorkerPid}");
        }

        // --- R3: Order-8 Process Startup Peak (32,768 B cap vs 256 MiB control & live kernel enforcement) ---
        {
            ulong cap256 = 256UL << 20;
            var e256 = cert.Certify(a8, b8, 1, budget with { MaxWorkerTreePeakBytes = cap256 }, DataSourceKind.Synthetic, "R3_ctrl_256MiB");
            var tl256 = worker.LastLaunchTimeline;
            var job256 = ReadKernelJobInfo(worker);
            bool ok256 = e256.Certification.Status == SpectrumCertificationStatus.CertifiedFullSpectrum &&
                e256.Certification.PublishedCount == 1 &&
                tl256 is not null && tl256.ProcessCreated && tl256.AssignedBeforeResume &&
                tl256.KernelReadbackJobLimitBytes == cap256 &&
                tl256.KernelReadbackLimitFlags == 0x2200U &&
                e256.Certification.WorkerPeakJobCommitBytes <= (long)cap256;

            Record("R3_01_Order8Control256MiBBoundBeforeResume", "R3", ok256,
                $"status={e256.Certification.Status}, pub={e256.Certification.PublishedCount}, assignedBeforeResume={tl256?.AssignedBeforeResume}, kernelLimit={tl256?.KernelReadbackJobLimitBytes}B, peakJob={e256.Certification.WorkerPeakJobCommitBytes}B, peakWS={e256.Certification.WorkerPeakWorkingSetBytes}B",
                new
                {
                    status = e256.Certification.Status.ToString(),
                    e256.Certification.PublishedCount,
                    workerPeakJobCommitBytes = e256.Certification.WorkerPeakJobCommitBytes,
                    workerPeakWorkingSetBytes = e256.Certification.WorkerPeakWorkingSetBytes,
                    launchTimeline = tl256,
                    kernelJobReadback = job256
                });

            // Immediately run 32,768 B on the SAME client (previously holding 256 MiB worker) -> MUST tear down wider worker & refuse pre-launch!
            var e32k = cert.Certify(a8, b8, 1, budget with { MaxWorkerTreePeakBytes = 32768 }, DataSourceKind.Synthetic, "R3_witness_32768B");
            var tl32k = worker.LastLaunchTimeline;
            var job32k = ReadKernelJobInfo(worker);
            bool ok32k = e32k.Certification.Status == SpectrumCertificationStatus.RefusedResourceBudget &&
                e32k.Certification.PublishedCount == 0 &&
                e32k.Certification.WorkerPeakJobCommitBytes == 0 &&
                e32k.Certification.WorkerPeakWorkingSetBytes == 0 &&
                tl32k is not null && !tl32k.ProcessCreated && tl32k.RefusedPreLaunch &&
                job32k is null;

            Record("R3_02_Order8Impossible32768BRefusedPreLaunchNoInheritance", "R3", ok32k,
                $"status={e32k.Certification.Status}, pub={e32k.Certification.PublishedCount}, processCreated={tl32k?.ProcessCreated}, peakJob={e32k.Certification.WorkerPeakJobCommitBytes}B<=32768B, cachedJobAfter={job32k is not null}, reason={e32k.Certification.ReasonCode}",
                new
                {
                    status = e32k.Certification.Status.ToString(),
                    e32k.Certification.PublishedCount,
                    workerPeakJobCommitBytes = e32k.Certification.WorkerPeakJobCommitBytes,
                    workerPeakWorkingSetBytes = e32k.Certification.WorkerPeakWorkingSetBytes,
                    launchTimeline = tl32k,
                    kernelJobReadback = job32k,
                    e32k.Certification.ReasonCode
                });

            // Cold fresh client (no prior probe) with 32,768 B -> STILL refused pre-launch!
            using var coldClient = new IsolatedNativeWorkerClient(nativeDir, budget);
            var coldCert = new G3OnlineCertifier(coldClient, cap);
            var eCold32k = coldCert.Certify(a8, b8, 1, budget with { MaxWorkerTreePeakBytes = 32768 }, DataSourceKind.Synthetic, "R3_cold_32768B");
            var tlCold = coldClient.LastLaunchTimeline;
            Record("R3_03_Order8Cold32768BRefusedPreLaunch", "R3",
                eCold32k.Certification.Status == SpectrumCertificationStatus.RefusedResourceBudget &&
                eCold32k.Certification.PublishedCount == 0 &&
                eCold32k.Certification.WorkerPeakJobCommitBytes == 0 &&
                tlCold is not null && !tlCold.ProcessCreated && tlCold.RefusedPreLaunch,
                $"status={eCold32k.Certification.Status}, pub={eCold32k.Certification.PublishedCount}, processCreated={tlCold?.ProcessCreated}, estimate={tlCold?.PreLaunchEstimateBytes}B, peakJob={eCold32k.Certification.WorkerPeakJobCommitBytes}B",
                new { launchTimeline = tlCold, eCold32k.Certification.WorkerPeakJobCommitBytes, eCold32k.Certification.ReasonCode });

            // Verify the kernel limit readback and record working set and Job commit separately.
            ulong cap16MiB = 16UL << 20;
            var e16m = cert.Certify(a8, b8, 1, budget with { MaxWorkerTreePeakBytes = cap16MiB }, DataSourceKind.Synthetic, "R3_kernel_enforce_16MiB");
            var tl16m = worker.LastLaunchTimeline;
            bool ok16m = e16m.Certification.Status == SpectrumCertificationStatus.RefusedResourceBudget &&
                e16m.Certification.PublishedCount == 0 &&
                e16m.Certification.WorkerPeakJobCommitBytes <= (long)cap16MiB &&
                tl16m is not null && tl16m.ProcessCreated && tl16m.AssignedBeforeResume &&
                tl16m.KernelReadbackJobLimitBytes == cap16MiB;
            Record("R3_04_Order8Intermediate16MiBKernelJobEnforced", "R3", ok16m,
                $"status={e16m.Certification.Status}, pub={e16m.Certification.PublishedCount}, assignedBeforeResume={tl16m?.AssignedBeforeResume}, kernelLimit={tl16m?.KernelReadbackJobLimitBytes}B, peakJob={e16m.Certification.WorkerPeakJobCommitBytes}B<={cap16MiB}B, reason={e16m.Certification.ReasonCode}",
                new
                {
                    status = e16m.Certification.Status.ToString(),
                    e16m.Certification.PublishedCount,
                    workerPeakJobCommitBytes = e16m.Certification.WorkerPeakJobCommitBytes,
                    workerPeakWorkingSetBytes = e16m.Certification.WorkerPeakWorkingSetBytes,
                    launchTimeline = tl16m,
                    e16m.Certification.ReasonCode
                });
        }

        // --- R4: 100 ms Single Native Call Timeout (Fault Mode 31 + 0/1 ms + Cancel + Healthy Recovery) ---
        {
            var faultBudget = budget with { SingleFp64TimeoutMs = 100, FullPairTimeoutMs = 18000 };
            using var slowWorker = new IsolatedNativeWorkerClient(
                faultDll, faultBudget, requireManifest: false, allowFaultFixture: true,
                extraEnv: new() { ["AS_G3_FAULT_MODE"] = "31" });
            var faultCap = AbiAndCounterexampleSuite.BuildCapabilityRecord(slowWorker.CapabilityProbe()!, slowWorker.MemoryLimitMechanism, faultBudget);
            var slowCert = new G3OnlineCertifier(slowWorker, faultCap);

            var swSlow = Stopwatch.StartNew();
            var eSlow = slowCert.Certify(a8, b8, 1, faultBudget, DataSourceKind.Synthetic, "R4_fault31_100ms");
            swSlow.Stop();
            var slowTl = slowWorker.LastCallTimeline;
            var slowJobAfter = ReadKernelJobInfo(slowWorker);

            bool okR4Main = eSlow.Certification.Status == SpectrumCertificationStatus.RefusedTimeout &&
                eSlow.Certification.PublishedCount == 0 &&
                swSlow.Elapsed.TotalMilliseconds < 1500.0 &&
                eSlow.Attempts.Count == 1 &&
                eSlow.Attempts[0].MethodId == "DSYGVD" &&
                eSlow.Attempts[0].Outcome == "Timeout" &&
                slowTl is not null && slowTl.NativeInvocationCount == 1 && slowTl.SingleStageTimedOut &&
                slowTl.WorkerTerminated && slowTl.WorkerReaped &&
                slowJobAfter is null;

            Record("R4_01_FaultMode31SingleTimeout100msNoEscalation", "R4", okR4Main,
                $"status={eSlow.Certification.Status}, pub={eSlow.Certification.PublishedCount}, wallMs={swSlow.Elapsed.TotalMilliseconds:F1}ms, attempts={eSlow.Attempts.Count} ({eSlow.Attempts.FirstOrDefault()?.MethodId}:{eSlow.Attempts.FirstOrDefault()?.Outcome}), nativeCalls={slowTl?.NativeInvocationCount}, reaped={slowTl?.WorkerReaped}",
                new
                {
                    status = eSlow.Certification.Status.ToString(),
                    eSlow.Certification.PublishedCount,
                    wallMs = swSlow.Elapsed.TotalMilliseconds,
                    eSlow.Certification.ReasonCode,
                    attempts = eSlow.Attempts,
                    supervisionTimeline = slowTl,
                    kernelJobAfterReap = slowJobAfter
                });

            {
                var (mk, mg, mreq) = MatV5Reader.ReadBlindPencilFromMat(Path.Combine(g2Archive!, "in", "len_100.mat"));
                var eZero = cert.Certify(mk, mg, mreq, budget with { SingleFp64TimeoutMs = 0 }, DataSourceKind.FrozenMatlab, "R4_len100_0ms");
                Record("R4_02_SingleNativeTimeoutZeroMs", "R4",
                    eZero.Certification.Status == SpectrumCertificationStatus.RefusedTimeout && eZero.Certification.PublishedCount == 0 &&
                    eZero.Attempts.Count == 1 && eZero.Attempts[0].Outcome == "Timeout",
                    $"status={eZero.Certification.Status}, pub={eZero.Certification.PublishedCount}, attempts={eZero.Attempts.Count}, calls={worker.LastCallTimeline?.NativeInvocationCount}",
                    new { status = eZero.Certification.Status.ToString(), eZero.Certification.PublishedCount, eZero.Attempts, timeline = worker.LastCallTimeline });

                if (!cert.TryRecover(budget)) throw new InvalidOperationException("Explicit recovery failed");

                var eOne = cert.Certify(mk, mg, mreq, budget with { SingleFp64TimeoutMs = 1 }, DataSourceKind.FrozenMatlab, "R4_len100_1ms");
                Record("R4_03_SingleNativeTimeoutOneMs", "R4",
                    eOne.Certification.Status == SpectrumCertificationStatus.RefusedTimeout && eOne.Certification.PublishedCount == 0 &&
                    eOne.Attempts.Count >= 1 && eOne.Attempts[^1].Outcome == "Timeout" &&
                    eOne.Attempts.All(a => a.Tier <= CertificationTier.Tier2HomogeneousQzOnline),
                    $"status={eOne.Certification.Status}, pub={eOne.Certification.PublishedCount}, attempts={eOne.Attempts.Count} (last={eOne.Attempts.LastOrDefault()?.MethodId}:{eOne.Attempts.LastOrDefault()?.Outcome}), calls={worker.LastCallTimeline?.NativeInvocationCount}",
                    new { status = eOne.Certification.Status.ToString(), eOne.Certification.PublishedCount, eOne.Attempts, timeline = worker.LastCallTimeline });
            }

            // Pre-cancel, expired batch, in-flight cancel, in-flight batch cutoff, and healthy recovery
            if (!cert.TryRecover(budget)) throw new InvalidOperationException("Explicit recovery failed");
            var ePreCan = cert.Certify(a8, b8, 1, budget, DataSourceKind.Synthetic, "R4_pre_cancel", ct: new CancellationToken(true));
            if (!cert.TryRecover(budget)) throw new InvalidOperationException("Explicit recovery failed");
            var eExpBatch = cert.Certify(a8, b8, 1, budget, DataSourceKind.Synthetic, "R4_expired_batch", "runtime", false, null, null, null, DateTime.UtcNow.AddSeconds(-1));
            bool okCtrl = ePreCan.Certification.Status == SpectrumCertificationStatus.Cancelled && ePreCan.Certification.PublishedCount == 0 &&
                eExpBatch.Certification.Status == SpectrumCertificationStatus.RefusedTimeout && eExpBatch.Certification.PublishedCount == 0;
            Record("R4_04_PreCancelAndExpiredBatch", "R4", okCtrl,
                $"preCancel={ePreCan.Certification.Status}(pub={ePreCan.Certification.PublishedCount}); expiredBatch={eExpBatch.Certification.Status}(pub={eExpBatch.Certification.PublishedCount})");

            {
                var (hk, hg, hreq) = MatV5Reader.ReadBlindPencilFromMat(Path.Combine(g2Archive!, "in", "raw_ssPureBending1kNmL3000mmM123.mat"));
                using var ctsInFlight = new CancellationTokenSource(250);
                var swCan = Stopwatch.StartNew();
                if (!cert.TryRecover(budget)) throw new InvalidOperationException("Explicit recovery failed");
                var eCan = cert.Certify(hk, hg, hreq, budget, DataSourceKind.FrozenMatlab, "R4_inflight_cancel", ct: ctsInFlight.Token);
                swCan.Stop();
                var swCut = Stopwatch.StartNew();
                if (!cert.TryRecover(budget)) throw new InvalidOperationException("Explicit recovery failed");
                var eCut = cert.Certify(hk, hg, hreq, budget, DataSourceKind.FrozenMatlab, "R4_inflight_batch_cutoff", "runtime", false, null, null, null, DateTime.UtcNow.AddMilliseconds(250));
                swCut.Stop();
                Record("R4_05_InFlightCancelAndBatchCutoff", "R4",
                    eCan.Certification.Status == SpectrumCertificationStatus.Cancelled && eCan.Certification.PublishedCount == 0 && swCan.Elapsed.TotalMilliseconds < 1500.0 &&
                    eCut.Certification.Status == SpectrumCertificationStatus.RefusedTimeout && eCut.Certification.PublishedCount == 0 && swCut.Elapsed.TotalMilliseconds < 1500.0,
                    $"inFlightCancel={eCan.Certification.Status}({swCan.Elapsed.TotalMilliseconds:F1}ms,pub=0); inFlightBatch={eCut.Certification.Status}({swCut.Elapsed.TotalMilliseconds:F1}ms,pub=0)");
            }

            if (!cert.TryRecover(budget)) throw new InvalidOperationException("Explicit recovery failed");

            var eRec = cert.Certify(a8, b8, 1, budget, DataSourceKind.Synthetic, "R4_healthy_recovery");
            Record("R4_06_HealthyRecoveryAfterTimeoutsAndRefusals", "R4",
                eRec.Certification.Status == SpectrumCertificationStatus.CertifiedFullSpectrum && eRec.Certification.PublishedCount == 1,
                $"status={eRec.Certification.Status}, pub={eRec.Certification.PublishedCount}, peakJob={eRec.Certification.WorkerPeakJobCommitBytes}B, peakWS={eRec.Certification.WorkerPeakWorkingSetBytes}B",
                new
                {
                    status = eRec.Certification.Status.ToString(),
                    eRec.Certification.PublishedCount,
                    eRec.Certification.WorkerPeakJobCommitBytes,
                    eRec.Certification.WorkerPeakWorkingSetBytes,
                    launchTimeline = worker.LastLaunchTimeline
                });
        }

        if (outstanding.Count != 0)
        {
            failed += outstanding.Count;
            Console.Error.WriteLine($"NotRun: {string.Join(", ", outstanding)}");
        }
        Console.WriteLine($"RESOURCE GUARD SUITE SUMMARY: {results.Count - failed}/{results.Count} passed, {failed} failed.");
        if (!string.IsNullOrWhiteSpace(outDir))
        {
            Directory.CreateDirectory(outDir);
            File.WriteAllText(
                Path.Combine(outDir, "resource_guard_suite.json"),
                JsonSerializer.Serialize(new
                {
                    passed = results.Count - failed,
                    failed,
                    total = results.Count,
                    nativeBinaryPath = probe.ResolvedFullPath,
                    nativeBinarySha256 = probe.ActualSha256,
                    nativeBinaryBytes = probe.ByteLength,
                    rid = probe.Rid,
                    cases = results
                }, JsonOpts));
        }
        return failed == 0 ? 0 : 1;
    }

    private static string FormatG3RCsvRow(string name, InputProvenanceRecord p, SpectrumCertificationRecord c)
    {
        string firstLam = (c.PublishedLambdas is { Length: > 0 }) ? c.PublishedLambdas[0].ToString("G15", CultureInfo.InvariantCulture) : "";
        string lastLam = (c.PublishedLambdas is { Length: > 0 }) ? c.PublishedLambdas[^1].ToString("G15", CultureInfo.InvariantCulture) : "";
        string maxPubR = double.IsFinite(c.MaxPublishedResidual) ? c.MaxPublishedResidual.ToString("E3", CultureInfo.InvariantCulture) : "";
        string maxPubL = double.IsFinite(c.MaxPublishedLeftResidual) ? c.MaxPublishedLeftResidual.ToString("E3", CultureInfo.InvariantCulture) : "";
        string minSvd = double.IsFinite(c.MinPublishedClusterSvdRatio) ? c.MinPublishedClusterSvdRatio.ToString("E3", CultureInfo.InvariantCulture) : "";
        string reasonSafe = c.ReasonCode.Replace(',', ';');
        return string.Join(",",
            name, c.Order, c.RequestedCount, p.KSha256RowMajor, p.KgSha256RowMajor,
            p.SymmetryClass, p.IsDerivedSymmetrizedCopy, c.Status, c.HighestTier, c.RouteSummary,
            c.PositiveCount, c.NegativeCount, c.InfiniteCount, c.FloorCount, c.PublishedCount,
            firstLam, lastLam, maxPubR, maxPubL, minSvd,
            c.TotalElapsedMilliseconds.ToString("F3", CultureInfo.InvariantCulture),
            c.WorkerPeakWorkingSetBytes, c.WorkerPeakJobCommitBytes, reasonSafe);
    }
}
