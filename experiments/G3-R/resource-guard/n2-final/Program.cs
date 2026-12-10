using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using Animusphere.Experiments.G3;

if (args[0] == "--worker")
    return IsolatedNativeWorkerClient.RunWorkerMain(args[2], args.Contains("--allow-fault-fixture"));
var (archive, output) = (Path.GetFullPath(args[0]), Path.GetFullPath(args[1]));
Directory.CreateDirectory(output);
var budget = new G3BudgetV1();
var scalar = new double[,] { { 1 } };
var k = Matrix("K");
var kg = Matrix("Kg");
var results = new List<object>();
string original = Path.Combine(archive, "signed-native/native-out/win-x64");
string slow = Path.Combine(archive, "query-fixture/Release/query_fault_fixture.dll");
string alloc = Path.Combine(archive, "n2-fault-build/Release/n2_solve_fault_fixture.dll");

double[,] Matrix(string key)
{
    var a = new double[8,8];
    Buffer.BlockCopy(File.ReadAllBytes(Path.Combine(archive, "inputs", $"connected-8-{key}.bin")), 0, a, 0, 512);
    return a;
}
void Check(string id, bool pass, object evidence)
{
    results.Add(new { id, pass, evidence });
    if (!pass) Console.Error.WriteLine($"Failed: {id}");
}
G3OnlineCertifier Solver(IsolatedNativeWorkerClient c) =>
    new(c, AbiAndCounterexampleSuite.BuildCapabilityRecord(c.CapabilityProbe()!, c.MemoryLimitMechanism, budget));
static bool Empty(G3CertificationEnvelope value) =>
    value.Certification.Status != SpectrumCertificationStatus.CertifiedFullSpectrum &&
    value.Certification.PublishedCount == 0 && value.Certification.PublishedLambdas is null &&
    value.Certification.PublishedVectorsColMajor is null && value.Certification.FullLambdas is null;
static object Brief(G3CertificationEnvelope e) => new { status = e.Certification.Status.ToString(),
    e.Certification.ReasonCode, e.Certification.PublishedCount, e.Certification.PublishedLambdas };
const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
static Process Hold(IsolatedNativeWorkerClient c)
{
    int pid = (int)typeof(IsolatedNativeWorkerClient).GetProperty("ActiveWorkerPid", hidden)!.GetValue(c)!;
    var p = Process.GetProcessById(pid);
    _ = p.Handle;
    return p;
}

foreach (var (mode, tier, expectedTrace) in new[] {
    ("first", 1, "1,8,4"), ("second", 2, "1,8,6;2,8,4"), ("subblock", 3, "1,8,6;2,8,6;1,4,4") })
{
    string trace = Path.Combine(output, $"alloc-{mode}-{Guid.NewGuid():N}.csv");
    using var client = new IsolatedNativeWorkerClient(alloc, budget, false, true,
        new() { ["N2_FAIL_STAGE"] = mode, ["N2_FAULT_LOG"] = trace });
    var e = Solver(client).Certify(k, kg, 1, budget);
    var last = e.Attempts.Last();
    var detail = last.NativeFailure;
    var calls = string.Join(";", File.ReadAllLines(trace));
    Check($"allocation-{mode}", Empty(e) && e.Certification.Status == SpectrumCertificationStatus.RefusedNativeAllocation &&
        last.Tier == (tier == 3 ? CertificationTier.Tier3IExactInvolution : (CertificationTier)tier) &&
        detail?.Stage == "Solve" && detail.StageBudgetBytes == budget.MaxExplicitFp64StageBytes &&
        detail.FailedAllocationGrantedBytes == 0 && last.AbiReturnCode == 4 && last.LapackInfo == int.MinValue &&
        calls == expectedTrace, new { result = Brief(e), last, calls, fixtureHeapLimitBytes = 65536, fixtureRequestedBytes = 131072 });
}
// A certified scalar block precedes the failing connected block.
var k9 = new double[9,9];
var g9 = new double[9,9];
k9[0,0] = g9[0,0] = 1;
for (int i = 0; i < 8; i++)
    for (int j = 0; j < 8; j++)
    {
        k9[i + 1,j + 1] = k[i,j];
        g9[i + 1,j + 1] = kg[i,j];
    }
using (var client = new IsolatedNativeWorkerClient(alloc, budget, false, true,
    new() { ["N2_FAIL_STAGE"] = "first", ["N2_FAULT_LOG"] = Path.Combine(output, "partial.csv") }))
{
    var partial = Solver(client).Certify(k9, g9, 1, budget);
    Check("no-partial-publication", Empty(partial) && partial.Certification.Status == SpectrumCertificationStatus.RefusedNativeAllocation &&
        partial.Attempts.Last().AbiReturnCode == 4, new { result = Brief(partial), partial.Attempts });
}
using (var client = new IsolatedNativeWorkerClient(original, budget))
{
    var cert = Solver(client);
    using var held = Hold(client);
    var confirm = typeof(IsolatedNativeWorkerClient).GetProperty("ConfirmExit", hidden)!;
    confirm.SetValue(client, (Func<Process,bool>)(_ => false));
    var switchLimit = cert.Certify(k, kg, 1, budget with { MaxWorkerTreePeakBytes = 256UL << 20 });
    var retry = cert.Certify(scalar, scalar, 1, budget);
    bool blocked = !cert.TryRecover(budget);
    confirm.SetValue(client, (Func<Process,bool>)(process => process.WaitForExit(0)));
    bool recovered = cert.TryRecover(budget);
    Check("job-switch-unconfirmed-exit", Empty(switchLimit) && held.WaitForExit(0) && Empty(retry) && blocked && recovered &&
        cert.Certify(k, kg, 1, budget).Certification.PublishedCount == 1,
        new { held.Id, switchLimit = Brief(switchLimit), retry = Brief(retry), blocked, recovered });
}
using (var client = new IsolatedNativeWorkerClient(slow, budget, false, true, new() { ["AS_G3_FAULT_MODE"] = "31" }))
{
    var s = Solver(client);
    var confirm = typeof(IsolatedNativeWorkerClient).GetProperty("ConfirmExit", hidden)!;
    for (int i = 0; i < 8; ++i)
    {
        client.CapabilityProbe();
        using var child = Hold(client);
        bool denyEvidence = i % 2 == 0;
        confirm.SetValue(client, (Func<Process,bool>)(process => !denyEvidence && process.WaitForExit(0)));
        var timeout = s.Certify(k, kg, 1, budget with { SingleFp64TimeoutMs = 100 });
        var timeline = client.LastCallTimeline;
        var one = s.Certify(scalar, scalar, 1, budget);
        var eight = s.Certify(k, kg, 1, budget);
        bool cannotRecover = !denyEvidence || !s.TryRecover(budget);
        bool blockedAfterFailedReset = !denyEvidence || Empty(s.Certify(scalar, scalar, 1, budget));
        confirm.SetValue(client, (Func<Process,bool>)(process => process.WaitForExit(0)));
        bool accountingRejected = !s.TryRecover(budget with { MaxWorkerTreePeakBytes = 120 });
        bool recovered = s.TryRecover(budget);
        var healthy = s.Certify(scalar, scalar, 1, budget);
        Check($"same-certifier-timeout-{i}", Empty(timeout) && timeout.Certification.Status == SpectrumCertificationStatus.RefusedTimeout &&
            child.WaitForExit(0) && timeline?.WorkerReaped == !denyEvidence && Empty(one) && Empty(eight) &&
            cannotRecover && blockedAfterFailedReset && accountingRejected && recovered &&
            healthy.Certification.PublishedLambdas is [1.0], new { child.Id, exited = child.HasExited, timeline,
                timeout = Brief(timeout), scalarRetry = Brief(one), matrixRetry = Brief(eight), cannotRecover, accountingRejected,
                recovered, healthy = Brief(healthy) });
    }
}
using (var client = new IsolatedNativeWorkerClient(original, budget))
{
    var cert = Solver(client);
    using var child = Hold(client);
    child.Kill();
    child.WaitForExit();
    var e = cert.Certify(scalar, scalar, 1, budget);
    bool recovered = cert.TryRecover(budget);
    Check("unexpected-exit", Empty(e) && recovered && cert.Certify(k, kg, 1, budget).Certification.PublishedCount == 1,
        new { child.Id, refused = Brief(e), recovered });
}
using (var client = new IsolatedNativeWorkerClient(slow, budget, false, true, new() { ["AS_G3_FAULT_MODE"] = "30" }))
{
    var cert = Solver(client);
    var crash = client.Run(NativeOp.Dsygvd, 8, 8, DenseVerificationMath.ToColMajor(k),
        DenseVerificationMath.ToColMajor(kg), budget.MaxWorkCapBytes, 5000);
    var scalarRetry = cert.Certify(scalar, scalar, 1, budget);
    bool recovered = cert.TryRecover(budget);
    Check("native-client-crash", crash.ReturnCode != 0 && crash.OutputBuffer is null && Empty(scalarRetry) && recovered &&
        cert.Certify(scalar, scalar, 1, budget).Certification.PublishedLambdas is [1.0],
        new { crash.ReturnCode, retry = Brief(scalarRetry), recovered });
}
using (var client = new IsolatedNativeWorkerClient(original, budget))
using (var delayed = new DelayedResponse(client))
using (var cancel = new CancellationTokenSource())
{
    var cap = AbiAndCounterexampleSuite.BuildCapabilityRecord(client.CapabilityProbe()!, client.MemoryLimitMechanism, budget);
    var cert = new G3OnlineCertifier(delayed, cap);
    var active = Task.Run(() => cert.Certify(k, kg, 1, budget, ct: cancel.Token));
    if (!delayed.Completed.Wait(10000)) throw new TimeoutException("Missing native completion");
    var busy = cert.Certify(scalar, scalar, 1, budget);
    cancel.Cancel();
    bool recoveryExcluded = !cert.TryRecover(budget);
    delayed.Release.Set();
    var stale = await active;
    var retry = cert.Certify(scalar, scalar, 1, budget);
    Check("concurrent-and-late-native-success", delayed.Success && Empty(busy) && recoveryExcluded &&
        Empty(stale) && stale.Certification.Status == SpectrumCertificationStatus.Cancelled && Empty(retry),
        new { delayed.Success, busy = Brief(busy), recoveryExcluded, stale = Brief(stale), retry = Brief(retry) });
}
File.WriteAllText(Path.Combine(output, "witnesses.json"), JsonSerializer.Serialize(results, new JsonSerializerOptions { WriteIndented = true }));
return results.All(r => JsonSerializer.SerializeToElement(r).GetProperty("pass").GetBoolean()) ? 0 : 1;

// Hold a real successful native response until after cancellation and a concurrent scalar submission.
sealed class DelayedResponse(IsolatedNativeWorkerClient inner) : INativeAbiRunner
{
    internal ManualResetEventSlim Completed { get; } = new();
    internal ManualResetEventSlim Release { get; } = new();
    internal bool Success { get; private set; }
    public LoadedNativeLibraryInfo? CapabilityProbe(CancellationToken ct = default) => inner.CapabilityProbe(ct);
    public NativeQueryResponse Query(NativeOp op, int n, int ld, ulong cap, CancellationToken ct = default) => inner.Query(op,n,ld,cap,ct);
    public NativeRunResponse Run(NativeOp op, int n, int ld, ReadOnlySpan<double> k, ReadOnlySpan<double> g,
        ulong cap, int ms, CancellationToken ct = default)
    {
        var response = inner.Run(op,n,ld,k,g,cap,ms,ct);
        Success = response.ReturnCode == 0 && response.OutputBuffer != null;
        Completed.Set();
        if (!Release.Wait(10000)) throw new TimeoutException("Late-response witness stalled");
        return response;
    }
    public void Dispose() { Completed.Dispose(); Release.Dispose(); }
}
