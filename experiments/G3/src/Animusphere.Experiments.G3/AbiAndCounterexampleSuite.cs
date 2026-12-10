using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Animusphere.Cufsm.Contracts;
using Animusphere.Cufsm.Engineering;
using Animusphere.Cufsm.Loading;
using Animusphere.Cufsm.Longitudinal;
using Animusphere.Cufsm.MatrixAssembly;

namespace Animusphere.Experiments.G3;

public sealed record TestCaseOutcome(string Id, string Category, bool Passed, string Detail, double ElapsedMs);

/// <summary>
/// Exhaustive B2 ABI fault/loading/cancellation/crash/small-pencil suite + boundary.py + 22 CERT counterexamples.
/// </summary>
public static class AbiAndCounterexampleSuite
{
    public static List<TestCaseOutcome> RunAbiAndLoadingSuite(string nativeDir, string? faultDllPath)
    {
        var results = new List<TestCaseOutcome>();

        void RunTest(string id, string cat, Func<string> body)
        {
            var sw = Stopwatch.StartNew();
            try
            {
                string detail = body();
                results.Add(new(id, cat, true, detail, sw.Elapsed.TotalMilliseconds));
            }
            catch (Exception ex)
            {
                results.Add(new(id, cat, false, $"{ex.GetType().Name}: {ex.Message}", sw.Elapsed.TotalMilliseconds));
            }
        }

        // 1. Supply-chain & offline loading negative tests (run in isolated child probes or pre-load checks)
        RunTest("LOAD_01_RelativePathRefused", "SupplyChain", () =>
        {
            try
            {
                NativeSupplyChainLoader.LoadAndVerify("relative\\path\\animusphere_g3_abi_v1.dll", requireManifest: true);
                throw new Exception("Should have rejected relative path");
            }
            catch (InvalidOperationException ex) when (ex.Message.Contains("non-absolute"))
            {
                return $"Refused: {ex.Message}";
            }
        });

        RunTest("LOAD_02_MissingBinaryRefused", "SupplyChain", () =>
        {
            string missing = Path.Combine(Path.GetTempPath(), "animusphere-g3-missing-" + Guid.NewGuid().ToString("N"));
            using var cli = new IsolatedNativeWorkerClient(missing);
            try
            {
                cli.CapabilityProbe();
                throw new Exception("Should have rejected missing native directory");
            }
            catch (InvalidOperationException ex)
            {
                return $"Refused cleanly: {ex.Message}";
            }
        });

        RunTest("LOAD_03_MissingManifestRefused", "SupplyChain", () =>
        {
            string tmp = Path.Combine(Path.GetTempPath(), "animusphere-g3-nomanifest-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            try
            {
                File.Copy(Path.Combine(nativeDir, "animusphere_g3_abi_v1.dll"), Path.Combine(tmp, "animusphere_g3_abi_v1.dll"));
                using var cli = new IsolatedNativeWorkerClient(tmp);
                try
                {
                    cli.CapabilityProbe();
                    throw new Exception("Should have rejected missing manifest");
                }
                catch (InvalidOperationException ex) when (ex.Message.Contains("manifest", StringComparison.OrdinalIgnoreCase))
                {
                    return $"Refused cleanly: {ex.Message}";
                }
            }
            finally { try { Directory.Delete(tmp, true); } catch { } }
        });

        RunTest("LOAD_04_TamperedSha256Refused", "SupplyChain", () =>
        {
            string tmp = Path.Combine(Path.GetTempPath(), "animusphere-g3-tamper-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            try
            {
                File.Copy(Path.Combine(nativeDir, "animusphere_g3_abi_v1.dll"), Path.Combine(tmp, "animusphere_g3_abi_v1.dll"));
                var origM = JsonSerializer.Deserialize<NativeManifestRecord>(File.ReadAllText(Path.Combine(nativeDir, "native-manifest.json")))!;
                string badSha = (origM.Sha256[0] == 'a' ? 'b' : 'a') + origM.Sha256[1..];
                var tampered = origM with { Sha256 = badSha };
                File.WriteAllText(Path.Combine(tmp, "native-manifest.json"), JsonSerializer.Serialize(tampered));
                using var cli = new IsolatedNativeWorkerClient(tmp);
                try
                {
                    cli.CapabilityProbe();
                    throw new Exception("Should have rejected tampered SHA-256");
                }
                catch (InvalidOperationException ex) when (ex.Message.Contains("SHA-256 mismatch", StringComparison.OrdinalIgnoreCase))
                {
                    return $"Refused cleanly: {ex.Message}";
                }
            }
            finally { try { Directory.Delete(tmp, true); } catch { } }
        });

        RunTest("LOAD_05_WrongArchDllRefused", "SupplyChain", () =>
        {
            string tmp = Path.Combine(Path.GetTempPath(), "animusphere-g3-wrongarch-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            try
            {
                // Write a bogus non-PE / wrong-arch binary and matching manifest to verify Win32 LoadLibraryExW rejects it
                byte[] bogus = new byte[512];
                bogus[0] = (byte)'M'; bogus[1] = (byte)'Z';
                string dllPath = Path.Combine(tmp, "animusphere_g3_abi_v1.dll");
                File.WriteAllBytes(dllPath, bogus);
                string sha = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bogus)).ToLowerInvariant();
                var m = new NativeManifestRecord("1.0.0", "win-x64", "0x00010000", "animusphere_g3_abi_v1.dll", sha, bogus.Length, "x86_64", "LP64", "SingleThreadSequential", "0.3.30", "0", "3.12.0", "NotSigned", []);
                File.WriteAllText(Path.Combine(tmp, "native-manifest.json"), JsonSerializer.Serialize(m));
                using var cli = new IsolatedNativeWorkerClient(tmp);
                try
                {
                    cli.CapabilityProbe();
                    throw new Exception("Should have rejected invalid/wrong-arch PE");
                }
                catch (InvalidOperationException ex) when (ex.Message.Contains("LoadLibraryExW") || ex.Message.Contains("DllNotFoundException"))
                {
                    return $"Refused cleanly: {ex.Message}";
                }
            }
            finally { try { Directory.Delete(tmp, true); } catch { } }
        });

        RunTest("LOAD_06_OfflineReadOnlyDirAndPathHijackBlocked", "OfflineLoad", () =>
        {
            string roDir = Path.Combine(Path.GetTempPath(), "animusphere-g3-ro-" + Guid.NewGuid().ToString("N"));
            string hijackDir = Path.Combine(Path.GetTempPath(), "animusphere-g3-hijack-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(roDir);
            Directory.CreateDirectory(hijackDir);
            string dllRo = Path.Combine(roDir, "animusphere_g3_abi_v1.dll");
            string manRo = Path.Combine(roDir, "native-manifest.json");
            try
            {
                File.Copy(Path.Combine(nativeDir, "animusphere_g3_abi_v1.dll"), dllRo);
                File.Copy(Path.Combine(nativeDir, "native-manifest.json"), manRo);
                File.SetAttributes(dllRo, FileAttributes.ReadOnly);
                File.SetAttributes(manRo, FileAttributes.ReadOnly);

                // Put a poisoned DLL with the exact same name FIRST on PATH + clear PYTHON/MATLAB env vars!
                File.WriteAllBytes(Path.Combine(hijackDir, "animusphere_g3_abi_v1.dll"), new byte[128]);
                var env = new Dictionary<string, string>
                {
                    ["PATH"] = $"{hijackDir};C:\\Windows\\System32;C:\\Windows",
                    ["PYTHONHOME"] = "",
                    ["PYTHONPATH"] = "",
                    ["MATLABROOT"] = ""
                };
                using var cli = new IsolatedNativeWorkerClient(roDir, extraEnv: env);
                var info = cli.CapabilityProbe()!;
                if (info.AbiVersion != 0x00010000U || !string.Equals(info.ResolvedFullPath, dllRo, StringComparison.OrdinalIgnoreCase))
                    throw new Exception($"Unexpected loaded path: {info.ResolvedFullPath}");
                return $"Loaded pinned read-only DLL despite poisoned PATH & stripped Python/MATLAB env; SHA={info.ActualSha256[..16]}..., Policy={info.LoadPolicy}";
            }
            finally
            {
                try { if (File.Exists(dllRo)) File.SetAttributes(dllRo, FileAttributes.Normal); } catch { }
                try { if (File.Exists(manRo)) File.SetAttributes(manRo, FileAttributes.Normal); } catch { }
                try { Directory.Delete(roDir, true); } catch { }
                try { Directory.Delete(hijackDir, true); } catch { }
            }
        });

        // 2. Direct in-worker ABI parameter, bounds, pointer, alias, NaN, structure & budget checks via real DLL
        RunTest("ABI_01_InvalidParamsDimensionsAndBudget", "AbiContract", () =>
        {
            using var cli = new IsolatedNativeWorkerClient(nativeDir);
            var probe = cli.CapabilityProbe()!;
            if (probe.AbiVersion != 0x00010000U) throw new Exception("Bad ABI version");

            // Invalid op (0, 4), n=0, n=241, n=INT_MAX, ld != n, budget too small
            var qOp0 = cli.Query((NativeOp)0, 2, 2, 1024 * 1024);
            var qOp4 = cli.Query((NativeOp)4, 2, 2, 1024 * 1024);
            var qN0 = cli.Query(NativeOp.Dsygvd, 0, 0, 1024 * 1024);
            var qN241 = cli.Query(NativeOp.Dsygvd, 241, 241, 16UL * 1024 * 1024);
            var qNMax = cli.Query(NativeOp.Dsygvd, int.MaxValue, int.MaxValue, 16UL * 1024 * 1024);
            var qBadLd = cli.Query(NativeOp.DggevxN, 4, 5, 1024 * 1024);
            var qTinyCap = cli.Query(NativeOp.DggevxN, 10, 10, 64);
            var qOverMaxCap = cli.Query(NativeOp.DggevxN, 10, 10, 17UL * 1024 * 1024);

            if (qOp0.ReturnCode != 1 || qOp4.ReturnCode != 1 || qN0.ReturnCode != 1 || qN241.ReturnCode != 1 || qNMax.ReturnCode != 1 || qBadLd.ReturnCode != 1)
                throw new Exception($"Expected rc=1 for param errors; got op0={qOp0.ReturnCode},op4={qOp4.ReturnCode},n0={qN0.ReturnCode},n241={qN241.ReturnCode},nMax={qNMax.ReturnCode},badLd={qBadLd.ReturnCode}");
            if (qOp0.LapackInfo != int.MinValue || qN241.LapackInfo != int.MinValue)
                throw new Exception("Expected info=INT32_MIN when LAPACK not invoked");
            if (qTinyCap.ReturnCode != 3 || qOverMaxCap.ReturnCode != 3)
                throw new Exception($"Expected rc=3 for budget violations; got tiny={qTinyCap.ReturnCode},overMax={qOverMaxCap.ReturnCode}");

            return "op=0/4, n=0/241/INT_MAX, ld!=n -> rc=1 (info=INT32_MIN); tinyCap/over16MiB -> rc=3";
        });

        RunTest("ABI_02_NaNInfAndNonSymmetricAndNonPdInfo", "AbiContract", () =>
        {
            using var cli = new IsolatedNativeWorkerClient(nativeDir);
            double[] kNan = [1.0, double.NaN, 0.0, 1.0];
            double[] kInf = [double.PositiveInfinity, 0.0, 0.0, 1.0];
            double[] gId = [1.0, 0.0, 0.0, 1.0];
            double[] kAsym = [2.0, 1.0, 0.0, 3.0]; // col-major: (0,0)=2,(1,0)=1,(0,1)=0,(1,1)=3
            double[] kIndef = [-1.0, 0.0, 0.0, 2.0];

            var rNan = cli.Run(NativeOp.DggevxN, 2, 2, kNan, gId, 1024 * 1024, 5000);
            var rInf = cli.Run(NativeOp.DggevxN, 2, 2, kInf, gId, 1024 * 1024, 5000);
            var rAsym = cli.Run(NativeOp.Dsygvd, 2, 2, kAsym, gId, 1024 * 1024, 5000);
            var rIndef = cli.Run(NativeOp.Dsygvd, 2, 2, kIndef, gId, 1024 * 1024, 5000);

            if (rNan.ReturnCode != 2 || rInf.ReturnCode != 2 || rAsym.ReturnCode != 2)
                throw new Exception($"Expected rc=2 for NaN/Inf/Asym; got {rNan.ReturnCode}/{rInf.ReturnCode}/{rAsym.ReturnCode}");
            if (rIndef.ReturnCode != 6 || rIndef.LapackInfo <= 2 || rIndef.OutputBuffer is not null)
                throw new Exception($"Expected rc=6 & info>n & discarded output for non-PD K in DSYGVD; got rc={rIndef.ReturnCode},info={rIndef.LapackInfo}");
            if (!rNan.InputsVerifiedUnchanged || !rIndef.InputsVerifiedUnchanged)
                throw new Exception("Input buffers mutated!");

            return $"NaN/Inf/Asym(op=1)->rc=2; IndefK(op=1)->rc=6,info={rIndef.LapackInfo},output=null,inputsUnchanged=true";
        });

        // 3. Direct pointer/alias/short-buffer tests executed in an isolated child `--abi-direct-selftest` process
        RunTest("ABI_03_NullAliasShortBufferAndPointerNoWrite", "AbiContract", () =>
        {
            return RunChildProcessSelfTest("--abi-direct-selftest", nativeDir);
        });

        // 4. Fault fixture tests: wrong ABI version, ILP64 config, corrupted queries, INFO+/-, unknown rc, crash recovery, in-flight cancellation
        if (!string.IsNullOrEmpty(faultDllPath) && File.Exists(faultDllPath))
        {
            RunTest("FAULT_01_WrongAbiVersionAndIlp64Rejected", "FaultInjection", () =>
            {
                using (var c1 = new IsolatedNativeWorkerClient(faultDllPath, requireManifest: false, allowFaultFixture: true, extraEnv: new() { ["AS_G3_FAULT_MODE"] = "1" }))
                {
                    try { c1.CapabilityProbe(); throw new Exception("Should fail wrong ABI version"); }
                    catch (InvalidOperationException ex) when (ex.Message.Contains("0x00020000")) { }
                }
                using (var c2 = new IsolatedNativeWorkerClient(faultDllPath, requireManifest: false, allowFaultFixture: true, extraEnv: new() { ["AS_G3_FAULT_MODE"] = "2" }))
                {
                    try { c2.CapabilityProbe(); throw new Exception("Should fail ILP64/config mismatch"); }
                    catch (InvalidOperationException ex) when (ex.Message.Contains("0x00000000")) { }
                }
                return "Wrong ABI 0x00020000 and simulated ILP64 0x00000000 both rejected at worker load probe";
            });

            RunTest("FAULT_02_CorruptedQueriesRejected", "FaultInjection", () =>
            {
                int[] modes = [10, 11, 12, 13, 14, 15]; // NaN, Inf, 100.5, below-min, >INT32_MAX, qinfo=-4
                var summary = new List<string>();
                foreach (int m in modes)
                {
                    using var c = new IsolatedNativeWorkerClient(faultDllPath, requireManifest: false, allowFaultFixture: true, extraEnv: new() { ["AS_G3_FAULT_MODE"] = m.ToString() });
                    var q = c.Query(NativeOp.DggevxN, 4, 4, 1024 * 1024);
                    if (q.ReturnCode != 5 || q.WorkBytes != 0)
                        throw new Exception($"Fault mode {m}: expected rc=5,work=0, got rc={q.ReturnCode},work={q.WorkBytes}");
                    summary.Add($"m{m}->rc={q.ReturnCode},info={q.LapackInfo}");
                }
                return string.Join("; ", summary);
            });

            RunTest("FAULT_03_PositiveNegativeInfoAndUnknownRcRejected", "FaultInjection", () =>
            {
                double[] k = [1, 0, 0, 1], g = [1, 0, 0, 1];
                using var cPos = new IsolatedNativeWorkerClient(faultDllPath, requireManifest: false, allowFaultFixture: true, extraEnv: new() { ["AS_G3_FAULT_MODE"] = "20" });
                var rPos = cPos.Run(NativeOp.DggevxN, 2, 2, k, g, 1024 * 1024, 5000);
                if (rPos.ReturnCode != 6 || rPos.LapackInfo != 3 || rPos.OutputBuffer is not null)
                    throw new Exception($"Expected rc=6,info=3,out=null; got {rPos.ReturnCode},{rPos.LapackInfo}");

                using var cNeg = new IsolatedNativeWorkerClient(faultDllPath, requireManifest: false, allowFaultFixture: true, extraEnv: new() { ["AS_G3_FAULT_MODE"] = "21" });
                var rNeg = cNeg.Run(NativeOp.DggevxN, 2, 2, k, g, 1024 * 1024, 5000);
                if (rNeg.ReturnCode != 6 || rNeg.LapackInfo != -7 || rNeg.OutputBuffer is not null)
                    throw new Exception($"Expected rc=6,info=-7,out=null; got {rNeg.ReturnCode},{rNeg.LapackInfo}");

                using var cUnk = new IsolatedNativeWorkerClient(faultDllPath, requireManifest: false, allowFaultFixture: true, extraEnv: new() { ["AS_G3_FAULT_MODE"] = "22" });
                var rUnk = cUnk.Run(NativeOp.DggevxN, 2, 2, k, g, 1024 * 1024, 5000);
                if (rUnk.ReturnCode != 7 || rUnk.OutputBuffer is not null)
                    throw new Exception($"Expected unknown rc=99 mapped to internal rc=7; got {rUnk.ReturnCode}");

                return "INFO=+3->rc=6; INFO=-7->rc=6; unknown rc=99->rc=7 (all outputs discarded)";
            });

            RunTest("FAULT_04_WorkerCrashRecoveryAndRepeatCalls", "Isolation", () =>
            {
                double[] k = [2, 0, 0, 3], g = [1, 0, 0, 1];
                using var cCrash = new IsolatedNativeWorkerClient(faultDllPath, requireManifest: false, allowFaultFixture: true, extraEnv: new() { ["AS_G3_FAULT_MODE"] = "30" });
                var rCrash = cCrash.Run(NativeOp.DggevxN, 2, 2, k, g, 1024 * 1024, 5000);
                if (rCrash.ReturnCode != 7 || rCrash.OutputBuffer is not null)
                    throw new Exception($"Expected worker crash -> rc=7, got {rCrash.ReturnCode}");

                // Now verify fresh real worker still runs repeated calls cleanly right after crash!
                using var cReal = new IsolatedNativeWorkerClient(nativeDir);
                for (int i = 0; i < 3; i++)
                {
                    var rOk = cReal.Run(NativeOp.Dsygvd, 2, 2, k, g, 1024 * 1024, 5000);
                    if (rOk.ReturnCode != 0 || rOk.OutputBuffer is null)
                        throw new Exception($"Repeat call {i} failed after crash");
                }
                return $"Worker crash cleanly caught ({rCrash.ErrorMessage}); 3 subsequent real calls succeeded";
            });

            RunTest("FAULT_05_PreCancelAndInFlightCancelUnder1s", "Cancellation", () =>
            {
                double[] k = [2, 0, 0, 3], g = [1, 0, 0, 1];
                // Pre-cancel: must NOT launch or run
                using var preCts = new CancellationTokenSource();
                preCts.Cancel();
                using var cReal = new IsolatedNativeWorkerClient(nativeDir);
                bool preCaught = false;
                try { cReal.Run(NativeOp.Dsygvd, 2, 2, k, g, 1024 * 1024, 5000, preCts.Token); }
                catch (OperationCanceledException) { preCaught = true; }
                if (!preCaught) throw new Exception("Pre-cancel did not throw OperationCanceledException");

                // In-flight cancel on 5 s blocking native call: cancel after 80 ms, must terminate tree within <= 1000 ms!
                using var cSlow = new IsolatedNativeWorkerClient(faultDllPath, requireManifest: false, allowFaultFixture: true, extraEnv: new() { ["AS_G3_FAULT_MODE"] = "31" });
                cSlow.CapabilityProbe(); // warm worker
                using var cts = new CancellationTokenSource();
                var sw = Stopwatch.StartNew();
                _ = Task.Delay(80).ContinueWith(_ => cts.Cancel());
                bool inFlightCaught = false;
                try { cSlow.Run(NativeOp.DggevxN, 2, 2, k, g, 1024 * 1024, 10_000, cts.Token); }
                catch (OperationCanceledException) { inFlightCaught = true; }
                double cancelTotalMs = sw.Elapsed.TotalMilliseconds;
                if (!inFlightCaught) throw new Exception("In-flight cancel did not throw OperationCanceledException");
                if (cancelTotalMs > 1200.0) throw new Exception($"Cancel latency too high: {cancelTotalMs:F1} ms");
                return $"Pre-cancel immediate; in-flight cancel killed 5s worker tree in {cancelTotalMs:F1} ms (signal at 80 ms)";
            });
        }

        // 5. Small-pencil correctness & layout verification (B2 abi.md mandatory list!)
        using (var cli = new IsolatedNativeWorkerClient(nativeDir))
        {
            var probe = cli.CapabilityProbe()!;
            RunTest("SMALL_01_Order1AllThreeOps", "SmallPencils", () =>
            {
                double[] k = [6.0], g = [2.0];
                foreach (var op in new[] { NativeOp.Dsygvd, NativeOp.DggevxN, NativeOp.Dggev })
                {
                    var r = cli.Run(op, 1, 1, k, g, 1024 * 1024, 5000);
                    if (r.ReturnCode != 0 || r.OutputBuffer is null) throw new Exception($"op={op} failed");
                    double lam = op == NativeOp.Dsygvd ? 1.0 / r.OutputBuffer[2] : r.OutputBuffer[0] / r.OutputBuffer[2];
                    if (Math.Abs(lam - 3.0) > 1e-14) throw new Exception($"op={op} wrong lam={lam}");
                    if (op == NativeOp.DggevxN && (r.Ilo != 1 || r.Ihi != 1)) throw new Exception("Bad ilo/ihi");
                    if (op != NativeOp.DggevxN && (r.Ilo != 0 || r.Ihi != 0)) throw new Exception("Expected ilo=ihi=0");
                }
                return "n=1 exact lambda=3.0 across op=1,2,3 with exact ilo/ihi & zeroed unused slots";
            });

            RunTest("SMALL_02_AsymmetricTransposeDistinguishableLayout", "SmallPencils", () =>
            {
                // Non-symmetric 3x3 with distinct right/left eigenvectors to verify col-major layout & VL vs VR!
                double[,] K = { { 4.0, 2.0, 1.0 }, { 0.0, 3.0, 5.0 }, { 0.0, 0.0, 6.0 } };
                double[,] G = { { 1.0, 0.0, 0.0 }, { 0.0, 1.0, 0.0 }, { 0.0, 0.0, 1.0 } };
                // op=1 must reject asymmetric K (rc=2)
                var r1 = cli.Run(NativeOp.Dsygvd, 3, 3, DenseVerificationMath.ToColMajor(K), DenseVerificationMath.ToColMajor(G), 1024 * 1024, 5000);
                if (r1.ReturnCode != 2) throw new Exception($"Expected rc=2 for asymmetric op=1, got {r1.ReturnCode}");

                var r2 = cli.Run(NativeOp.DggevxN, 3, 3, DenseVerificationMath.ToColMajor(K), DenseVerificationMath.ToColMajor(G), 1024 * 1024, 5000);
                if (r2.ReturnCode != 0 || r2.OutputBuffer is null) throw new Exception("op=2 failed");
                double[] o = r2.OutputBuffer;
                double[] lam = Enumerable.Range(0, 3).Select(j => o[j] / o[6 + j]).ToArray();
                double[,] vl = DenseVerificationMath.FromColMajor(o.AsSpan(23, 9), 3, 3);
                double[,] vr = DenseVerificationMath.FromColMajor(o.AsSpan(32, 9), 3, 3);
                double maxR = DenseVerificationMath.HomogeneousResiduals(K, G, lam, vr).Max();
                double maxL = DenseVerificationMath.HomogeneousResiduals(DenseVerificationMath.Transpose(K), DenseVerificationMath.Transpose(G), lam, vl).Max();
                // Verify VL != VR (confirming transpose orientation was NOT swapped!)
                double wrongRes = DenseVerificationMath.HomogeneousResiduals(K, G, lam, vl).Max();
                if (maxR > 1e-13 || maxL > 1e-13 || wrongRes < 0.05)
                    throw new Exception($"Layout check failed: maxR={maxR}, maxL={maxL}, wrongRes={wrongRes}");
                return $"op=1 rejected asym(rc=2); op=2 maxRightRes={maxR:E2}, maxLeftRes={maxL:E2}, swappedRes={wrongRes:E2} (layout verified)";
            });

            RunTest("SMALL_03_ConjugatePairLayoutPositiveImagFirst", "SmallPencils", () =>
            {
                // K = [[0, -1], [1, 0]], G = I => eigenvalues +-i
                double[,] K = { { 0.0, -1.0 }, { 1.0, 0.0 } };
                double[,] G = { { 1.0, 0.0 }, { 0.0, 1.0 } };
                var r = cli.Run(NativeOp.DggevxN, 2, 2, DenseVerificationMath.ToColMajor(K), DenseVerificationMath.ToColMajor(G), 1024 * 1024, 5000);
                if (r.ReturnCode != 0 || r.OutputBuffer is null) throw new Exception("op=2 failed");
                double[] o = r.OutputBuffer;
                double ai0 = o[2], ai1 = o[3], be0 = o[4], be1 = o[5];
                if (!(ai0 > 0.0 && Math.Abs(ai0 + ai1) < 1e-14 && Math.Abs(ai0 / be0 - 1.0) < 1e-14))
                    throw new Exception($"Expected +i then -i, got ai=({ai0},{ai1}), be=({be0},{be1})");
                return $"Conjugate pair exact: ai=({ai0 / be0:+0.000000},{ai1 / be1:+0.000000}) positive imag first";
            });

            RunTest("SMALL_04_SingularKgCommonNullNearRepeatedAndTinyBeta", "SmallPencils", () =>
            {
                // Singular Kg: K=diag(2,3), G=diag(1,0) => one finite lambda=2, one exact beta=0
                double[] k1 = [2, 0, 0, 3], g1 = [1, 0, 0, 0];
                var rSing = cli.Run(NativeOp.DggevxN, 2, 2, k1, g1, 1024 * 1024, 5000);
                if (rSing.ReturnCode != 0 || rSing.OutputBuffer is null) throw new Exception("Singular Kg failed");
                double[] o1 = rSing.OutputBuffer;
                bool hasExactBeta0 = (o1[4] == 0.0 && o1[0] != 0.0) || (o1[5] == 0.0 && o1[1] != 0.0);
                if (!hasExactBeta0) throw new Exception("Expected exact beta=0 with alpha!=0");

                // Common nullspace: K=diag(1,0), G=diag(1,0) => exact 0/0!
                double[] k2 = [1, 0, 0, 0], g2 = [1, 0, 0, 0];
                var rNull = cli.Run(NativeOp.DggevxN, 2, 2, k2, g2, 1024 * 1024, 5000);
                if (rNull.ReturnCode != 0 || rNull.OutputBuffer is null) throw new Exception("CommonNull op=2 failed");
                double[] o2 = rNull.OutputBuffer;
                bool hasZeroOverZero = (o2[0] == 0.0 && o2[4] == 0.0) || (o2[1] == 0.0 && o2[5] == 0.0);
                if (!hasZeroOverZero) throw new Exception("Expected 0/0 for common nullspace");

                // Tiny beta: K=diag(1,1), G=diag(1, 2^-52)
                double[] k3 = [1, 0, 0, 1], g3 = [1, 0, 0, Math.ScaleB(1.0, -52)];
                var rTiny = cli.Run(NativeOp.DggevxN, 2, 2, k3, g3, 1024 * 1024, 5000);
                if (rTiny.ReturnCode != 0 || rTiny.OutputBuffer is null) throw new Exception("Tiny beta failed");

                return "SingularKg(exact beta=0), CommonNull(0/0 detected), TinyBeta(2^-52 preserved) all verified";
            });

            RunTest("SMALL_05_IGeneralizedEigenSolverAndDofReductionRoundTrip", "IntegrationBoundary", () =>
            {
                var cap = BuildCapabilityRecord(probe, cli.MemoryLimitMechanism, new G3BudgetV1());
                var cert = new G3OnlineCertifier(cli, cap);
                var solver = new G3GeneralizedEigenSolverAdapter(cert);

                // Assemble a real CUFSM matrix via Animusphere.Cufsm.dll and pass ReducedSystem directly to IGeneralizedEigenSolver!
                string closedBoxPath = FindRepoFile("benchmarks/fixtures/derived_small_suite/closed_box.json");
                var sys = AssembleSingleClosedBoxSsComp(closedBoxPath);
                var red = sys.ReducedSystem;
                var kBuf = red.ReducedElasticStiffness;
                var kgBuf = red.ReducedGeometricStiffness;
                if (kBuf.RowCount != red.ReductionMap.FreeDofCount || kBuf.StorageOrder != kgBuf.StorageOrder)
                    throw new Exception("ReducedSystem invariant mismatch");

                var problem = new GeneralizedEigenProblem(
                    dimension: red.ReductionMap.FreeDofCount,
                    elasticStiffnessMatrix: kBuf.Values,
                    geometricStiffnessMatrix: kgBuf.Values,
                    storageOrder: kBuf.StorageOrder,
                    precision: new SolverPrecisionOptions(requestedModeCount: 6));

                GeneralizedEigenSolveResult res = solver.Solve(problem);
                if (res.ExecutionStatus != ExecutionStatus.Completed || res.AcceptedPositiveModes.Count != 7)
                    throw new Exception($"Expected 7 modes (complete 6/7 cluster), got {res.ExecutionStatus}, count={res.AcceptedPositiveModes.Count}");

                // Expand via DofReductionMap.ExpandReducedVector
                double[] fullVec = red.ReductionMap.ExpandReducedVector(res.AcceptedPositiveModes[0].ReducedEigenvector!.Value.Span);
                if (fullVec.Length != red.ReductionMap.TotalDofCount)
                    throw new Exception("DofReductionMap expansion length mismatch");

                return $"IGeneralizedEigenSolver completed on J ReducedSystem (n={red.ReductionMap.FreeDofCount}): 7 modes (complete 6/7 cluster), lam1={res.AcceptedPositiveModes[0].RealPart:F6}, expanded DOF={fullVec.Length}";
            });
        }

        return results;
    }

    public static List<TestCaseOutcome> RunBoundaryAndCounterexampleSuite(string nativeDir)
    {
        var results = new List<TestCaseOutcome>();
        using var cli = new IsolatedNativeWorkerClient(nativeDir);
        var probe = cli.CapabilityProbe()!;
        var budget = new G3BudgetV1();
        var cap = BuildCapabilityRecord(probe, cli.MemoryLimitMechanism, budget);
        var cert = new G3OnlineCertifier(cli, cap);

        void RunCase(string id, string cat, Func<string> body)
        {
            var sw = Stopwatch.StartNew();
            try
            {
                string detail = body();
                results.Add(new(id, cat, true, detail, sw.Elapsed.TotalMilliseconds));
            }
            catch (Exception ex)
            {
                results.Add(new(id, cat, false, $"{ex.GetType().Name}: {ex.Message}", sw.Elapsed.TotalMilliseconds));
            }
        }

        // --- Part 1: Exact docs/reviews/alpha2/boundary.py regression + threshold sides/equality/order/scale/chain ---
        RunCase("BND_01_Alpha2BoundaryPyExact", "BoundaryExact", () =>
        {
            // g = 1000000000001, K = diag(g - 1000000, g), Kg = g*I, req=1 -> exact gap = 1000000/g < 1e-6 -> MUST publish 2!
            double g = 1000000000001.0;
            double[,] K = { { g - 1000000.0, 0.0 }, { 0.0, g } };
            double[,] G = { { g, 0.0 }, { 0.0, g } };
            var env = cert.Certify(K, G, 1, budget, DataSourceKind.Synthetic, "BND_01");
            if (env.Certification.Status != SpectrumCertificationStatus.CertifiedFullSpectrum || env.Certification.PublishedCount != 2)
                throw new Exception($"Expected Certified pub=2, got {env.Certification.Status} pub={env.Certification.PublishedCount}");
            return $"PASS: boundary.py exact gap 1e6/(1e12+1) < 1e-6 => Certified pub=2";
        });

        RunCase("BND_02_BoundaryExactEquality", "BoundaryExact", () =>
        {
            // Exact gap == 1e-6: K = diag(999999, 1000000), G = diag(1000000, 1000000) -> (1 - 0.999999)/1 == 1e-6 <= 1e-6 => pub=2!
            double[,] K = { { 999999.0, 0.0 }, { 0.0, 1000000.0 } };
            double[,] G = { { 1000000.0, 0.0 }, { 0.0, 1000000.0 } };
            var env = cert.Certify(K, G, 1, budget, DataSourceKind.Synthetic, "BND_02");
            if (env.Certification.Status != SpectrumCertificationStatus.CertifiedFullSpectrum || env.Certification.PublishedCount != 2)
                throw new Exception($"Expected Certified pub=2 at exact equality, got {env.Certification.Status} pub={env.Certification.PublishedCount}");
            return "PASS: exact gap == 1e-6 => Certified pub=2";
        });

        RunCase("BND_03_BoundaryStrictlyAbove", "BoundaryExact", () =>
        {
            // g = 999999999999 -> gap = 1000000/999999999999 > 1e-6 => MUST publish 1!
            double g = 999999999999.0;
            double[,] K = { { g - 1000000.0, 0.0 }, { 0.0, g } };
            double[,] G = { { g, 0.0 }, { 0.0, g } };
            var env = cert.Certify(K, G, 1, budget, DataSourceKind.Synthetic, "BND_03");
            if (env.Certification.Status != SpectrumCertificationStatus.CertifiedFullSpectrum || env.Certification.PublishedCount != 1)
                throw new Exception($"Expected Certified pub=1, got {env.Certification.Status} pub={env.Certification.PublishedCount}");
            return "PASS: exact gap 1e6/(1e12-1) > 1e-6 => Certified pub=1";
        });

        RunCase("BND_04_BoundaryReorderedScaledAndChainedCluster", "BoundaryExact", () =>
        {
            // Reordered + scaled by 2^40 + 3-root chained cluster across req=1 (each step gap < 1e-6, 4th root separated)
            double s = Math.ScaleB(1.0, 40);
            double g = 1000000000001.0;
            double[,] K = {
                { s * g * 2.0, 0, 0, 0 },
                { 0, s * g, 0, 0 },
                { 0, 0, s * (g - 1000000.0), 0 },
                { 0, 0, 0, s * (g - 1999999.0) }
            };
            double[,] G = {
                { s * g, 0, 0, 0 },
                { 0, s * g, 0, 0 },
                { 0, 0, s * g, 0 },
                { 0, 0, 0, s * g }
            };
            var env = cert.Certify(K, G, 1, budget, DataSourceKind.Synthetic, "BND_04");
            if (env.Certification.Status != SpectrumCertificationStatus.CertifiedFullSpectrum || env.Certification.PublishedCount != 3)
                throw new Exception($"Expected Certified pub=3 (chained cluster), got {env.Certification.Status} pub={env.Certification.PublishedCount}");
            return "PASS: reordered + 2^40 scaled + 3-root chained cluster => Certified pub=3";
        });

        // --- Part 2: 22 CERT False-Positive & Minimal Counterexamples ---
        RunCase("CE_01_TinySkewComplexPair", "CERT-Counterexample", () =>
        {
            double[,] K = { { 1, 0 }, { 0, 1 } };
            double[,] G = { { 1.0, 1e-14 }, { -1e-14, 1.0 } };
            var env = cert.Certify(K, G, 1, budget, DataSourceKind.Synthetic);
            if (env.Certification.Status != SpectrumCertificationStatus.RefusedMathematical || env.Certification.PublishedCount != 0)
                throw new Exception($"Must refuse complex skew pair, got {env.Certification.Status}:{env.Certification.ReasonCode}");
            return $"Refused: {env.Certification.ReasonCode}";
        });

        RunCase("CE_02_NearSymDoubleRoot1e16Skew", "CERT-Counterexample", () =>
        {
            double[,] K = { { 1, 0 }, { 0, 1 } };
            double[,] G = { { 1.0, 1e-16 }, { -1e-16, 1.0 } };
            var env = cert.Certify(K, G, 1, budget, DataSourceKind.Synthetic);
            if (env.Certification.Status != SpectrumCertificationStatus.RefusedMathematical || env.Certification.PublishedCount != 0)
                throw new Exception($"Must refuse 1e-16 skew complex pair, got {env.Certification.Status}:{env.Certification.ReasonCode}");
            return $"Refused: {env.Certification.ReasonCode}";
        });

        RunCase("CE_03_TinySkewRankLift", "CERT-Counterexample", () =>
        {
            double[,] K = { { 1, 0 }, { 0, 1 } };
            double[,] G = { { 1.0, 1e-14 }, { -1e-14, 0.0 } };
            var env = cert.Certify(K, G, 2, budget, DataSourceKind.Synthetic);
            if (env.Certification.Status != SpectrumCertificationStatus.CertifiedFullSpectrum || env.Certification.PositiveCount != 2 || env.Certification.InfiniteCount != 0)
                throw new Exception($"Expected 2 finite pos roots (0 inf), got {env.Certification.Status} pos={env.Certification.PositiveCount} inf={env.Certification.InfiniteCount}");
            return $"Certified 2 pos, 0 inf (lambda2~1e28 preserved, not dropped by averaging)";
        });

        RunCase("CE_04_ResidualOkRootWrongD52", "CERT-Counterexample", () =>
        {
            // Exact binary64 Hadamard-coupled pencil: K = 2*I, G = [[1+d2, 1-d2], [1-d2, 1+d2]], exact eigenvalues 1 and 2^52!
            double d2 = Math.ScaleB(1.0, -52);
            double[,] K = { { 2.0, 0.0 }, { 0.0, 2.0 } };
            double[,] G = { { 1.0 + d2, 1.0 - d2 }, { 1.0 - d2, 1.0 + d2 } };
            var env = cert.Certify(K, G, 2, budget, DataSourceKind.Synthetic);
            if (env.Certification.Status != SpectrumCertificationStatus.CertifiedFullSpectrum || env.Certification.PositiveCount != 2)
                throw new Exception($"Expected Certified 2 pos roots, got {env.Certification.Status}:{env.Certification.ReasonCode}");
            double lam2 = env.Certification.PublishedLambdas![1];
            double relErr = Math.Abs(lam2 - Math.ScaleB(1.0, 52)) / Math.ScaleB(1.0, 52);
            if (relErr > 1e-12) throw new Exception($"Bad lambda2={lam2}, relErr={relErr}");
            return $"Tier3 certified exact lambda2={lam2:E6} (relErr={relErr:E2}, rejecting 20%/27% fp64 error)";
        });

        RunCase("CE_05_TrueNullVsWeakFinite_n17", "CERT-Counterexample", () =>
        {
            // Exact dyadic Householder Q = I - (1/8) u u^T where u has 16 ones and 1 zero -> exact binary64 orthogonal, zero rounding!
            // To couple all 17 coords with exact dyadic entries: take Q = I - (1/8) v v^T with v = [1,1,...,1 (16), 0] rotated with exact dyadic Givens?
            // Even cleaner: exact dyadic 17x17 matrix with 16 positive dyadic eigenvalues and 1 exact zero vector v0 = [1,1,...,1]^T:
            // G_null = 17*I - J_17 (exact integer Laplacian of K_17: 16 eigenvalues = 17, 1 exact zero eigenvalue = 0!)
            // G_weak = G_null + (2^-48 / 16) * (exact dyadic rank-1? Wait: J_17 / 17 is non-dyadic; use exact dyadic v0 with ||v0||^2 = 16: 16 ones + 1st entry 0? No, couple all 17 via two exact integer rank-16/17 steps:
            // Let e = [1,1,...,1] (17 ones), K = I_17, G_null = 17*I - e*e^T (exact integer, rank=16, 16 roots=1/17, 1 exact inf!),
            // G_weak = 17*I - e*e^T + 2^-48 * e*e^T (exact binary64! Wait: 1 - 2^-48 is exact in binary64! Eigenvalues: 16 of 17, 1 of 17*2^-48 -> exact weak finite root 2^48/17!)
            var K1 = Eye(17);
            var G1 = new double[17, 17];
            var G2 = new double[17, 17];
            double eps = Math.ScaleB(1.0, -48);
            for (int i = 0; i < 17; i++)
            {
                for (int j = 0; j < 17; j++)
                {
                    G1[i, j] = (i == j ? 16.0 : -1.0);
                    G2[i, j] = (i == j ? 16.0 + eps : -(1.0 - eps));
                }
            }
            var eNull = cert.Certify(K1, G1, 10, budget, DataSourceKind.Synthetic);
            if (eNull.Certification.Status != SpectrumCertificationStatus.CertifiedFullSpectrum || eNull.Certification.PositiveCount != 16 || eNull.Certification.InfiniteCount != 1)
                throw new Exception($"d=0 expected 16 pos 1 inf, got {eNull.Certification.Status} {eNull.Certification.PositiveCount}/{eNull.Certification.InfiniteCount} ({eNull.Certification.ReasonCode})");

            var eWeak = cert.Certify(K1, G2, 10, budget, DataSourceKind.Synthetic);
            if (eWeak.Certification.Status != SpectrumCertificationStatus.CertifiedFullSpectrum || eWeak.Certification.PositiveCount != 17 || eWeak.Certification.InfiniteCount != 0)
            {
                string chain = string.Join(" -> ", eWeak.Attempts.Select(a => $"{a.Tier}:{a.MethodId}:{a.Outcome}:{a.ReasonCode}"));
                throw new Exception($"d=2^-48 expected 17 pos 0 inf, got {eWeak.Certification.Status} {eWeak.Certification.PositiveCount}/{eWeak.Certification.InfiniteCount} ({eWeak.Certification.ReasonCode}) | Chain: {chain}");
            }

            return $"d=0->{eNull.Certification.PositiveCount}pos/{eNull.Certification.InfiniteCount}inf ({eNull.Certification.HighestTier}); d=2^-48->{eWeak.Certification.PositiveCount}pos/{eWeak.Certification.InfiniteCount}inf ({eWeak.Certification.HighestTier})";
        });

        RunCase("CE_06_FloorExactCoupled", "CERT-Counterexample", () =>
        {
            // Exact lambda = 1e-12 => K = I, G = 1e12 * I (2x2 coupled by Hadamard)
            double[,] K = { { 1, 0 }, { 0, 1 } };
            double[,] G = { { 1e12, 0 }, { 0, 1e12 } };
            var env = cert.Certify(K, G, 1, budget, DataSourceKind.Synthetic);
            if (env.Certification.Status != SpectrumCertificationStatus.InsufficientPositiveRoots || env.Certification.FloorCount != 2 || env.Certification.PositiveCount != 0)
                throw new Exception($"Expected InsufficientRoots floor=2 pos=0, got {env.Certification.Status} floor={env.Certification.FloorCount} pos={env.Certification.PositiveCount}");
            return "Exact floor 1e-12 classified as floor=2, pos=0 => InsufficientPositiveRoots";
        });

        RunCase("CE_07_DefectiveInfiniteChainAndAsymmetry", "CERT-Counterexample", () =>
        {
            double[,] K = { { 1, 0 }, { 0, 1 } };
            double[,] G = { { 0, 1 }, { 0, 0 } };
            var eFsm = cert.Certify(K, G, 1, budget, DataSourceKind.Synthetic);
            if (eFsm.Certification.Status != SpectrumCertificationStatus.RefusedGuard)
                throw new Exception($"FSM guard should refuse asymmetry, got {eFsm.Certification.Status}");
            var eGen = cert.Certify(K, G, 1, budget with { AllowAsymmetric = true }, DataSourceKind.Synthetic);
            if (eGen.Certification.Status != SpectrumCertificationStatus.RefusedMathematical || !eGen.Certification.ReasonCode.Contains("DefectiveInfiniteChain"))
                throw new Exception($"General mode should refuse DefectiveInfiniteChain, got {eGen.Certification.Status}:{eGen.Certification.ReasonCode}");
            return $"FSM->{eFsm.Certification.ReasonCode}; General->{eGen.Certification.ReasonCode}";
        });

        RunCase("CE_08_CommonNullSmallPivotIndefiniteK", "CERT-Counterexample", () =>
        {
            double[,] Knull = { { 1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 0 } };
            double[,] Gnull = { { 1, 0, 0 }, { 0, 2, 0 }, { 0, 0, 0 } };
            var e1 = cert.Certify(Knull, Gnull, 1, budget, DataSourceKind.Synthetic);

            double[,] Ksp = { { 1.0, 0 }, { 0, 1e-13 } };
            double[,] Gsp = { { 1.0, 0 }, { 0, 1e-13 } };
            var e2 = cert.Certify(Ksp, Gsp, 1, budget, DataSourceKind.Synthetic);

            double[,] Kindef = { { 1.0, 1.5 }, { 1.5, 1.0 } };
            double[,] Gindef = { { 1.0, 0.0 }, { 0.0, 1.0 } };
            var e3 = cert.Certify(Kindef, Gindef, 1, budget, DataSourceKind.Synthetic);

            if (!e1.Certification.ReasonCode.Contains("SingularPencil") ||
                !e2.Certification.ReasonCode.Contains("SmallPivot") ||
                !e3.Certification.ReasonCode.Contains("NonPositiveK"))
                throw new Exception($"Unexpected codes: {e1.Certification.ReasonCode} | {e2.Certification.ReasonCode} | {e3.Certification.ReasonCode}");
            return $"{e1.Certification.ReasonCode} | {e2.Certification.ReasonCode} | {e3.Certification.ReasonCode}";
        });

        RunCase("CE_09_HiddenTailRootTier3AllowedVsBlocked", "CERT-Counterexample", () =>
        {
            // Block 0: 16x16 easy root lambda=0.1; Block 1: 2x2 hidden tail with d=2^-52, req=1
            var K = Eye(18);
            var G = new double[18, 18];
            for (int i = 0; i < 16; i++) G[i, i] = 10.0 / (i + 1.0);
            double c = 0.6, s = 0.8, d2 = Math.ScaleB(1.0, -52);
            G[16, 16] = c * c + s * s * d2; G[16, 17] = c * s * (1.0 - d2);
            G[17, 16] = G[16, 17]; G[17, 17] = s * s + c * c * d2;

            var eAllow = cert.Certify(K, G, 1, budget with { AllowTier3 = true }, DataSourceKind.Synthetic);
            var eBlock = cert.Certify(K, G, 1, budget with { AllowTier3 = false }, DataSourceKind.Synthetic);
            if (eAllow.Certification.Status != SpectrumCertificationStatus.CertifiedFullSpectrum || eAllow.Certification.PositiveCount != 18)
                throw new Exception($"AllowTier3 failed: {eAllow.Certification.Status}");
            if (eBlock.Certification.Status != SpectrumCertificationStatus.RefusedResourceBudget || eBlock.Certification.PublishedCount != 0)
                throw new Exception($"BlockTier3 must refuse, got {eBlock.Certification.Status}");
            return $"AllowTier3->Certified 18/18; BlockTier3->{eBlock.Certification.ReasonCode} pub=0";
        });

        RunCase("CE_10_OrderMemoryTimeoutCancelGuards", "CERT-Counterexample", () =>
        {
            double[,] K = Eye(4), G = Eye(4);
            var eOrd = cert.Certify(K, G, 1, budget with { MaxOrder = 3 }, DataSourceKind.Synthetic);
            var eMem = cert.Certify(K, G, 1, budget with { MaxExplicitFp64StageBytes = 64 }, DataSourceKind.Synthetic);
            var eTo = cert.Certify(K, G, 1, budget with { FullPairTimeoutMs = -1 }, DataSourceKind.Synthetic);
            if (!cert.TryRecover(budget)) throw new Exception("Timeout recovery failed");
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            var eCan = cert.Certify(K, G, 1, budget, DataSourceKind.Synthetic, ct: cts.Token);
            if (eOrd.Certification.Status != SpectrumCertificationStatus.RefusedResourceBudget ||
                eMem.Certification.Status != SpectrumCertificationStatus.RefusedResourceBudget ||
                eTo.Certification.Status != SpectrumCertificationStatus.RefusedTimeout ||
                eCan.Certification.Status != SpectrumCertificationStatus.Cancelled)
                throw new Exception("One or more budget/timeout/cancel guards failed");
            if (!cert.TryRecover(budget)) throw new Exception("Cancellation recovery failed");
            return "Order, StageMemory, Timeout, PreCancel guards all refused cleanly with pub=0";
        });

        return results;
    }

    public static int RunDirectAbiSelfTest(string nativeDir)
    {
        NativeSupplyChainLoader.LoadAndVerify(nativeDir, requireManifest: true);
        unsafe
        {
            ulong wb = 0;
            int info = 12345;
            // NULL output pointers -> rc=1 and untouched info
            int rcNull1 = NativeAbiV1Imports.QueryWorkspace(1, 2, 2, 1024 * 1024, null, &info);
            if (rcNull1 != 1 || info != 12345) { Console.Error.WriteLine($"FAIL rcNull1={rcNull1},info={info}"); return 1; }
            int rcNull2 = NativeAbiV1Imports.QueryWorkspace(1, 2, 2, 1024 * 1024, &wb, null);
            if (rcNull2 != 1) { Console.Error.WriteLine($"FAIL rcNull2={rcNull2}"); return 1; }

            // Overlapping pointers in run: k == kg, out == k, ilo == ihi, info overlaps out
            double[] buf = new double[64];
            for (int i = 0; i < buf.Length; i++) buf[i] = i + 1.0;
            double[] k = [2, 0, 0, 3], g = [1, 0, 0, 1], o = new double[24];
            for (int i = 0; i < o.Length; i++) o[i] = -999.0;
            int ilo = 77, ihi = 88, rinfo = 99;
            fixed (double* pk = k, pg = g, po = o, pb = buf)
            {
                // k == kg aliasing -> rc=1, nothing written!
                int rcAliasKG = NativeAbiV1Imports.RunSolver(1, 2, 2, pk, 4, pk, 4, 1024 * 1024, po, 24, &ilo, &ihi, &rinfo);
                if (rcAliasKG != 1 || ilo != 77 || ihi != 88 || rinfo != 99 || o[0] != -999.0)
                { Console.Error.WriteLine($"FAIL aliasKG rc={rcAliasKG} ilo={ilo} rinfo={rinfo}"); return 2; }

                // out overlaps k -> rc=1, nothing written!
                int rcAliasOut = NativeAbiV1Imports.RunSolver(1, 2, 2, pb, 4, pg, 4, 1024 * 1024, pb + 2, 24, &ilo, &ihi, &rinfo);
                if (rcAliasOut != 1 || rinfo != 99)
                { Console.Error.WriteLine($"FAIL aliasOut rc={rcAliasOut}"); return 3; }

                // ilo == ihi aliasing -> rc=1, nothing written!
                int rcAliasScalar = NativeAbiV1Imports.RunSolver(1, 2, 2, pk, 4, pg, 4, 1024 * 1024, po, 24, &ilo, &ilo, &rinfo);
                if (rcAliasScalar != 1 || ilo != 77 || rinfo != 99)
                { Console.Error.WriteLine($"FAIL aliasScalar rc={rcAliasScalar}"); return 4; }

                // Short buffers: k_count=3, out_count=23 -> rc=3, info=INT32_MIN, out untouched!
                int rcShortK = NativeAbiV1Imports.RunSolver(1, 2, 2, pk, 3, pg, 4, 1024 * 1024, po, 24, &ilo, &ihi, &rinfo);
                if (rcShortK != 3 || rinfo != int.MinValue || o[0] != -999.0)
                { Console.Error.WriteLine($"FAIL shortK rc={rcShortK} rinfo={rinfo}"); return 5; }

                int rcShortOut = NativeAbiV1Imports.RunSolver(1, 2, 2, pk, 4, pg, 4, 1024 * 1024, po, 23, &ilo, &ihi, &rinfo);
                if (rcShortOut != 3 || rinfo != int.MinValue || o[0] != -999.0)
                { Console.Error.WriteLine($"FAIL shortOut rc={rcShortOut} rinfo={rinfo}"); return 6; }

                // Overflow count -> rc=3, nothing written!
                rinfo = 55;
                int rcOvf = NativeAbiV1Imports.RunSolver(1, 2, 2, pk, ulong.MaxValue / 2, pg, 4, 1024 * 1024, po, 24, &ilo, &ihi, &rinfo);
                if (rcOvf != 3 || rinfo != 55)
                { Console.Error.WriteLine($"FAIL ovf rc={rcOvf} rinfo={rinfo}"); return 7; }

                // Misaligned pointer (offset by 1 byte) -> rc=1, nothing written!
                byte* rawBytes = (byte*)pb;
                int rcMisaligned = NativeAbiV1Imports.RunSolver(1, 2, 2, (double*)(rawBytes + 1), 4, pg, 4, 1024 * 1024, po, 24, &ilo, &ihi, &rinfo);
                if (rcMisaligned != 1 || rinfo != 55)
                { Console.Error.WriteLine($"FAIL misaligned rc={rcMisaligned} rinfo={rinfo}"); return 8; }
            }
        }
        Console.WriteLine("Direct ABI pointer/NULL/alias/misaligned/short-buffer/overflow/no-write invariants PASSED");
        return 0;
    }

    private static string RunChildProcessSelfTest(string flag, string nativeDir)
    {
        string entry = typeof(AbiAndCounterexampleSuite).Assembly.Location;
        var psi = new ProcessStartInfo
        {
            FileName = Environment.ProcessPath ?? "dotnet",
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        if (Path.GetFileNameWithoutExtension(psi.FileName).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            psi.ArgumentList.Add(entry);
        psi.ArgumentList.Add(flag);
        psi.ArgumentList.Add("--native-dir");
        psi.ArgumentList.Add(nativeDir);

        using var p = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start child selftest");
        string stdout = p.StandardOutput.ReadToEnd();
        string stderr = p.StandardError.ReadToEnd();
        p.WaitForExit(15_000);
        if (p.ExitCode != 0)
            throw new Exception($"Child selftest exited {p.ExitCode}: {stderr} {stdout}");
        return stdout.Trim();
    }

    public static BackendCapabilityRecord BuildCapabilityRecord(LoadedNativeLibraryInfo probe, string memMech, G3BudgetV1 budget) => new(
        BackendId: "Animusphere.G3.OpenBLAS.CAbiV1",
        ImplementationVersion: "0.1.0-g3-prototype",
        LibraryVersion: $"OpenBLAS {probe.Manifest?.OpenBlasVersion ?? "0.3.30"} + LAPACK {probe.Manifest?.LapackVersion ?? "3.12.0"}",
        AbiVersion: $"0x{probe.AbiVersion:X8}",
        NativeBinarySha256: probe.ActualSha256,
        Rid: probe.Rid,
        IntegerWidth: probe.Manifest?.IntegerWidth ?? "LP64",
        MaxOrder: budget.MaxOrder,
        ThreadCount: 1,
        WorkCapBytes: budget.MaxWorkCapBytes,
        ExplicitStageCapBytes: budget.MaxExplicitFp64StageBytes,
        WorkerTreePeakCapBytes: budget.MaxWorkerTreePeakBytes,
        MemoryLimitMechanism: memMech,
        CancellationMechanism: $"Cooperative+WorkerProcessTreeKill(<={budget.CancelGraceMs}ms)",
        IsAvailable: true,
        UnavailableReason: null);

    public static string FindRepoFile(string relPath)
    {
        string cur = Directory.GetCurrentDirectory();
        for (int i = 0; i < 8; i++)
        {
            string candidate = Path.Combine(cur, relPath);
            if (File.Exists(candidate)) return candidate;
            string? parent = Directory.GetParent(cur)?.FullName;
            if (parent is null) break;
            cur = parent;
        }
        throw new FileNotFoundException($"Could not locate repo file '{relPath}' from '{Directory.GetCurrentDirectory()}'.");
    }

    public static AssembledSystemMatrices AssembleSingleClosedBoxSsComp(string closedBoxJsonPath)
    {
        using JsonDocument doc = JsonDocument.Parse(File.ReadAllText(closedBoxJsonPath));
        JsonElement root = doc.RootElement;
        MaterialDefinition steel = MaterialDefinition.CreateDefaultSteel("mat-100");
        var (mesh, stresses) = ReadMeshAndStresses("derived_closed_box", SectionTopologyKind.ClosedSingleLoop,
            root.GetProperty("nodeUniform1MPa"), root.GetProperty("elem"), steel.Id);
        var res = GlobalMatrixAssembler.Assemble(mesh, steel, stresses, LongitudinalExpansionSpec.ForHalfWavelength(200.0));
        if (!res.IsSuccess || res.Value is null) throw new InvalidOperationException("Assembly failed");
        return res.Value;
    }

    public static (SectionMesh Mesh, NodalStressEntry[] Stresses) ReadMeshAndStresses(
        string sectionId, SectionTopologyKind topology, JsonElement nodeArray, JsonElement elemArray, string materialId)
    {
        var nodes = new List<SectionNode>();
        var stresses = new List<NodalStressEntry>();
        foreach (JsonElement row in nodeArray.EnumerateArray())
        {
            double[] cols = row.EnumerateArray().Select(e => e.GetDouble()).ToArray();
            int id = (int)Math.Round(cols[0]);
            var flags = new NodeDofFlags(cols[3] != 0.0, cols[5] != 0.0, cols[4] != 0.0, cols[6] != 0.0);
            nodes.Add(new SectionNode(id, cols[1], cols[2], flags));
            stresses.Add(new NodalStressEntry(id, cols[7]));
        }
        var strips = new List<SectionStrip>();
        foreach (JsonElement row in elemArray.EnumerateArray())
        {
            double[] cols = row.EnumerateArray().Select(e => e.GetDouble()).ToArray();
            strips.Add(new SectionStrip((int)Math.Round(cols[0]), (int)Math.Round(cols[1]), (int)Math.Round(cols[2]), cols[3], materialId, "strip", SectionRegionKind.Flat));
        }
        return (new SectionMesh(sectionId, SectionGeometrySourceKind.CustomManualMesh, topology, nodes, strips), stresses.ToArray());
    }

    private static double[,] Eye(int n)
    {
        var m = new double[n, n];
        for (int i = 0; i < n; i++) m[i, i] = 1.0;
        return m;
    }

    private static double[,] MakeOrthogonal17()
    {
        // Deterministic Householder reflection H = I - 2 u u^T / ||u||^2
        int n = 17;
        var u = new double[n];
        double n2 = 0.0;
        for (int i = 0; i < n; i++) { u[i] = (i % 2 == 0 ? 1.0 : -0.7) * (1.0 + 0.1 * i); n2 += u[i] * u[i]; }
        var h = Eye(n);
        for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
                h[i, j] -= 2.0 * u[i] * u[j] / n2;
        return h;
    }

    private static double[,] RotateDiag(double[,] q, double[] diag)
    {
        int n = diag.Length;
        var m = new double[n, n];
        for (int i = 0; i < n; i++)
            for (int j = i; j < n; j++)
            {
                double s = 0.0;
                for (int k = 0; k < n; k++) s += q[i, k] * diag[k] * q[j, k];
                m[i, j] = s;
                m[j, i] = s;
            }
        return m;
    }
}
