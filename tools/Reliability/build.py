"""Build an isolated instrumented Desktop. No probe is compiled into the distributable."""
from pathlib import Path
import shutil
import subprocess
import sys

root = Path(__file__).resolve().parents[2]
out = root / "artifacts" / sys.argv[1]
if not out.name.isascii() or not out.name.replace("-", "").isalnum() or out.parent != root / "artifacts":
    raise ValueError("Use a fresh short run name")
out.mkdir(parents=True, exist_ok=False)
g = Path("experiments/G3/src/Animusphere.Experiments.G3")
d = Path("src/Animusphere.Desktop")
rev = sys.argv[3] if len(sys.argv) > 3 else "HEAD"
sha = subprocess.check_output(["git", "rev-parse", "--verify", rev + "^{commit}"], text=True, cwd=root).strip()
(out / "revision.txt").write_text(sha + "\n", encoding="ascii")
subprocess.run(["git", "archive", "--format=tar", "-o", out / "src.tar", sha,
                "src", str(g), "docs/tasks/L/R33/reference", "*.props", "global.json", "NuGet.Config"], cwd=root, check=True)
subprocess.run(["tar", "-xf", "src.tar"], cwd=out, check=True)
shutil.copyfile(Path(__file__).with_name("Benchmark.cs"), out / d / "Benchmark.cs")


def patch(path, old, new):
    file = out / path
    text = file.read_text(encoding="utf-8-sig")
    if text.count(old) != 1:
        raise RuntimeError(f"Expected one instrumentation site {old} in {file}")
    file.write_text(text.replace(old, new), encoding="utf-8")


patch(d / "Bootstrap/Program.cs", 'if (args is ["--worker"', '''if (args is ["--bench", ..])
            return Benchmark.Run(args);
        if (args is ["--worker"''')
patch(g / "CompanionModels.cs", "ReleasePermissionRecord Permissions);",
      "ReleasePermissionRecord Permissions) { public Dictionary<string,double>? Profile { get; init; } }")
worker = g / "WorkerProcessHost.cs"
patch(worker, "var env = workerCert.CertifyInProcess(", "Probe.Reset(); var env = workerCert.CertifyInProcess(")
patch(worker, "string envJson = JsonSerializer.Serialize(env, IpcJsonOpts);",
      "string envJson = JsonSerializer.Serialize(env with { Profile = Probe.Ms }, IpcJsonOpts);")
patch(worker, "stageRc = NativeAbiV1Imports.RunSolver(", 'using var nativeTime = Probe.Time("lapack"); Probe.Calls++; stageRc = NativeAbiV1Imports.RunSolver(')
patch(worker, "string envJson = JsonSerializer.Serialize(env with", 'Probe.Ms["nativeCalls"] = Probe.Calls; string envJson = JsonSerializer.Serialize(env with')
online = g / "OnlineCertifier.cs"
patch(worker, "nativeInvocationCount++;", "Probe.HostNativeCalls++; nativeInvocationCount++;")
patch(online, "LastEnvelope = env;", "LastEnvelope = env; Probe.Capture(env);")
patch(online, "var posComps = blockResults", 'long filter = Probe.Start(); var posComps = blockResults')
patch(online, "var (st, pCount, ambigBlocks, groupsOut)", 'Probe.End("positive",filter); var (st, pCount, ambigBlocks, groupsOut)')
patch(online, "int totalPos = posComps.Sum", 'using var boundary = Probe.Time("completion"); int totalPos = posComps.Sum')
patch(online, "// Walk forward across chained clusters", '''// Only the isolated measurement copy can omit forward chaining.
                if (Environment.GetEnvironmentVariable("BENCH_SKIP_CHAIN") == "1")
                    return VerifyPrefixInternalRelations(groups.Take(gIdx + 1).ToList(), cum);
                // Walk forward across chained clusters''')
patch(online, "var (partOk, clusters) = Partition", 'using var audit = Probe.Time("clusterAudit"); var (partOk, clusters) = Partition')
patch(online, "int n = rightMat.GetLength(0);", 'using var rank = Probe.Time("rank"); int n = rightMat.GetLength(0);')
patch(online, "int posCount = allComps", 'long classify = Probe.Start(); int posCount = allComps')
patch(online, "if (posCount + negCount", 'Probe.End("positive",classify); if (posCount + negCount')
dense = g / "DenseVerificationMath.cs"
for method, key in [("HomogeneousResidualsScaled", "residual"), ("HomogeneousResiduals", "residual"),
                    ("CertifyGershgorinBlock", "enclosure"), ("VerifiedLdlInertia", "inertia")]:
    src = (out / dense).read_text(encoding="utf-8-sig")
    start = src.index(method + "(")
    header = src[start:src.index("{", start)+1]
    patch(dense, header, header + '\n        using var measure = Probe.Time("' + key + '");')
service = d / "Bootstrap/InternalFsmAnalysisService.cs"
patch(service, "var assembled = GlobalMatrixAssembler.", "Probe.BeginPoint(a); var assembled = GlobalMatrixAssembler.")
patch(service, "var point = K2CertifiedPoint.Solve", "Probe.Assembled(system.ReducedSystem.ReducedElasticStiffness.RowCount); var point = K2CertifiedPoint.Solve")
patch(service, "points.Add(a, point.Value);", "Probe.Finish(point.Value); points.Add(a, point.Value);")
project = d / "Animusphere.Desktop.csproj"
subprocess.run(["dotnet", "restore", str(project), "--locked-mode", "-p:NuGetAudit=false"], cwd=out, check=True)
subprocess.run(["dotnet", "build", str(project), "-c", "Release", "--no-restore"], cwd=out, check=True)
target = out / d / "bin/Release/net10.0"
shutil.copytree(sys.argv[2], target / "native/win-x64", dirs_exist_ok=True)
print(target / "Animusphere.Desktop.exe")
