param([Parameter(Mandatory)][string]$Work)
$ErrorActionPreference = "Stop"
$PSNativeCommandUseErrorActionPreference = $true
$base = (Resolve-Path "$Work/base").Path
if ((Test-Path "$base/.git") -or !(Test-Path "$Work/base.tar")) { throw 'Expected temporary archive' }
$env:N_PENCILS = (Resolve-Path "$Work/pairs.jsonl").Path
$env:G2_OUT = Join-Path (Resolve-Path $Work).Path 'managed.jsonl'
if (Test-Path $env:G2_OUT) { throw 'Output exists' }
# Adapt N's transport only in the disposable snapshot. Both solvers unchanged.
$dir = "$base/tests/Animusphere.Cufsm.Tests/N"
$code = Get-Content "$dir/Probe.cs.in" -Raw
$code = $code.Replace('var solver = new RefinedEigenSolver();', @"
using var file = new StreamWriter(Environment.GetEnvironmentVariable("G2_OUT")!);
        output.WriteLine("Exporting both historical solvers");
        foreach (var solver in new IGeneralizedEigenSolver[]{new ReciprocalEigenSolver(),new RefinedEigenSolver()})
"@)
$code = $code.Replace('output.WriteLine("NPROBE " + ', 'file.WriteLine(')
$code = $code.Replace('name = row.', 'backend = solver is RefinedEigenSolver ? "GR1" : "G1", name = row.')
$code = $code.Replace('double.IsPositiveInfinity(x.RealPart)', '!double.IsFinite(x.RealPart)')
Set-Content "$dir/Probe.cs" $code -Encoding utf8NoBOM
Push-Location $base
try {
    dotnet build Animusphere.slnx -c Release --no-restore
    dotnet test Animusphere.slnx -c Release --no-build --filter FullyQualifiedName~N.Probe
} finally { Pop-Location }
