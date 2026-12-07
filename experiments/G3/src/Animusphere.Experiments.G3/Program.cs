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
        using var cli = new IsolatedNativeWorkerClient(nativeDir, budget);
        var probe = cli.CapabilityProbe()!;
        var cap = AbiAndCounterexampleSuite.BuildCapabilityRecord(probe, cli.MemoryLimitMechanism, budget);
        var cert = new G3OnlineCertifier(cli, cap);

        // 1. Task J actual assembled matrices (10 original + 1 separately numbered symmetrized copy of C-C box)
        Console.WriteLine("=== 1. Certifying Actual Task J Assembled Matrices ===");
        var jCases = AssembleAllTaskJCases(repoRoot);
        var jCsv = new StringBuilder();
        jCsv.AppendLine("name,order,request,k_sha256_row,kg_sha256_row,symmetry_class,is_derived_sym,status,highest_tier,route,pos,neg,inf,floor,published,first_lambda,last_lambda,max_pub_res,min_svd_ratio,elapsed_ms,peak_wset_bytes,peak_job_bytes,reason");

        foreach (var jc in jCases)
        {
            var env = cert.Certify(jc.K, jc.G, jc.Request, budget, DataSourceKind.Autonomous, jc.Name, "TaskJ-GlobalMatrixAssembler",
                isDerivedSymmetrizedCopy: jc.IsDerivedSym, sourceKSha256: jc.SourceKSha, sourceKgSha256: jc.SourceKgSha);
            var c = env.Certification;
            var p = env.Provenance;
            AppendCertCsvRow(jCsv, jc.Name, p, c);
            Console.WriteLine($"[J ] {jc.Name,-34} n={c.Order,3} {p.SymmetryClass,-15} {c.Status,-25} {c.HighestTier,-30} pos/neg/inf={c.PositiveCount}/{c.NegativeCount}/{c.InfiniteCount} pub={c.PublishedCount} res={c.MaxPublishedResidual:E2} {c.TotalElapsedMilliseconds:F1}ms");
            File.WriteAllText(Path.Combine(outDir, $"envelope_J_{jc.Name}.json"), JsonSerializer.Serialize(env, JsonOpts));
        }
        File.WriteAllText(Path.Combine(outDir, "g3_j_summary.csv"), jCsv.ToString(), Encoding.UTF8);

        // 2. C-R Candidate Closed-Box Supplements (benchmarks/supplements/CR-v1/)
        Console.WriteLine("=== 2. Certifying C-R Candidate Closed-Box Supplements ===");
        var crCsv = new StringBuilder();
        crCsv.AppendLine("name,order,request,k_sha256_row,kg_sha256_row,symmetry_class,is_derived_sym,status,highest_tier,route,pos,neg,inf,floor,published,first_lambda,last_lambda,max_pub_res,min_svd_ratio,elapsed_ms,peak_wset_bytes,peak_job_bytes,reason,max_rel_diff_vs_cr,max_cluster_angle_rad");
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

            var env = cert.Certify(K, G, 6, budget, DataSourceKind.FrozenMatlab, $"CR_{caseName}", "benchmarks/supplements/CR-v1");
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

            AppendCertCsvRow(crCsv, $"CR_{caseName}", p, c, extraCols: $",{(double.IsNaN(maxRelDiff) ? "" : maxRelDiff.ToString("E3", CultureInfo.InvariantCulture))},{(double.IsNaN(maxAngle) ? "" : maxAngle.ToString("E3", CultureInfo.InvariantCulture))}");
            Console.WriteLine($"[CR] {caseName,-34} n={n,3} {c.Status,-25} pub={c.PublishedCount} maxRelDiff={maxRelDiff:E2} maxClusterAngle={maxAngle:E2}rad {c.TotalElapsedMilliseconds:F1}ms");
        }
        File.WriteAllText(Path.Combine(outDir, "g3_cr_summary.csv"), crCsv.ToString(), Encoding.UTF8);

        // 3. All 179 G2 Archived Matrix Pairs (Blind Online Certification!)
        if (!string.IsNullOrWhiteSpace(g2Archive) && Directory.Exists(Path.Combine(g2Archive, "in")))
        {
            Console.WriteLine("=== 3. Blind Online Certification of All 179 G2 Archived Pairs ===");
            string[] matFiles = Directory.GetFiles(Path.Combine(g2Archive, "in"), "*.mat").OrderBy(x => x, StringComparer.Ordinal).ToArray();
            var g2Csv = new StringBuilder();
            g2Csv.AppendLine("name,order,request,k_sha256_row,kg_sha256_row,symmetry_class,is_derived_sym,status,highest_tier,route,pos,neg,inf,floor,published,first_lambda,last_lambda,max_pub_res,min_svd_ratio,elapsed_ms,peak_wset_bytes,peak_job_bytes,reason");

            int certCount = 0, insCount = 0, guardCount = 0, mathRefCount = 0, otherRefCount = 0;
            var swBatch = Stopwatch.StartNew();
            int idx = 0;
            foreach (string mp in matFiles)
            {
                idx++;
                string name = Path.GetFileNameWithoutExtension(mp);
                var (K, G, req) = MatV5Reader.ReadBlindPencilFromMat(mp);
                var env = cert.Certify(K, G, req, budget, DataSourceKind.FrozenMatlab, name, "D:/00-Code/Animusphere-Evidence/G2/8ce38ef");
                var c = env.Certification;
                AppendCertCsvRow(g2Csv, name, env.Provenance, c);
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
}
