<#
.SYNOPSIS
    End-to-end reproducible verification script for Animusphere G3 isolated prototype (win-x64).
    Executes outside-repo native build, supply-chain/SBOM audit, isolated .NET 10 Release build,
    ABI/fault/cancellation/offline-loading verification, solver comparison (DSYGVD/DGGEVX-N/DGGEV),
    and blind online certification over Task J, C-R, and G2 179 pairs.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$WorkDir,

    [string]$RepoRoot = "",
    [string]$G2Archive = "D:/00-Code/Animusphere-Evidence/G2/8ce38ef",
    [string]$PythonExe = ""
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

if ([string]::IsNullOrWhiteSpace($RepoRoot)) {
    $RepoRoot = [System.IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..\..'))
}
$WorkDir = [System.IO.Path]::GetFullPath($WorkDir)
$ResultsDir = Join-Path $WorkDir 'results'
New-Item -ItemType Directory -Force $WorkDir, $ResultsDir | Out-Null

$env:OPENBLAS_NUM_THREADS = '1'
$env:OMP_NUM_THREADS = '1'
$env:DOTNET_PROCESSOR_COUNT = '1'

Push-Location $RepoRoot
try {
    Write-Output "=== 1. Baseline locked restore, Release build, and test ==="
    dotnet --version
    dotnet restore Animusphere.slnx --locked-mode
    dotnet build Animusphere.slnx -c Release --no-restore
    dotnet test Animusphere.slnx -c Release --no-build --logger "console;verbosity=minimal"

    Write-Output "=== 2. Build locked OpenBLAS v0.3.30 + C ABI v1 shim (win-x64) ==="
    pwsh -NoProfile -File experiments/G3/native/build-win-x64.ps1 -WorkDir $WorkDir -BuildFaultFixture

    Write-Output "=== 3. Build isolated .NET 10 G3 CLI (Release, 0 warnings) ==="
    dotnet build experiments/G3/src/Animusphere.Experiments.G3/Animusphere.Experiments.G3.csproj -c Release

    $nativeDir = Join-Path $WorkDir 'native-out\win-x64'
    $faultDll = Join-Path $WorkDir 'native-fault\win-x64\animusphere_g3_abi_fault_fixture.dll'

    Write-Output "=== 4. Probe & ABI / Fault / Cancellation / Offline-Load / Boundary / Counterexample Suite ==="
    dotnet run --project experiments/G3/src/Animusphere.Experiments.G3/Animusphere.Experiments.G3.csproj -c Release --no-build -- probe --native-dir $nativeDir
    dotnet run --project experiments/G3/src/Animusphere.Experiments.G3/Animusphere.Experiments.G3.csproj -c Release --no-build -- verify-abi --native-dir $nativeDir --fault-dll $faultDll --out $ResultsDir

    Write-Output "=== 5. Solver Comparison (DSYGVD vs DGGEVX-N vs DGGEV) ==="
    dotnet run --project experiments/G3/src/Animusphere.Experiments.G3/Animusphere.Experiments.G3.csproj -c Release --no-build -- compare --native-dir $nativeDir --repo-root $RepoRoot --g2-archive $G2Archive --out $ResultsDir

    Write-Output "=== 6. Full Blind Online Certification (Task J + C-R + G2 179 pairs) ==="
    dotnet run --project experiments/G3/src/Animusphere.Experiments.G3/Animusphere.Experiments.G3.csproj -c Release --no-build -- certify-all --native-dir $nativeDir --repo-root $RepoRoot --g2-archive $G2Archive --out $ResultsDir

    if (-not [string]::IsNullOrWhiteSpace($PythonExe) -and (Test-Path -LiteralPath $PythonExe)) {
        Write-Output "=== 7. Post-hoc Independent Audit against G2 Inventory & CERT Reference ==="
        & $PythonExe experiments/G3/scripts/audit_g3_results.py --repo $RepoRoot --g3-results $ResultsDir --out-json (Join-Path $ResultsDir 'g3_posthoc_audit.json')
    }
}
finally {
    Pop-Location
}
