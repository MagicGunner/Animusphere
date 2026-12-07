param(
    [Parameter(Mandatory = $false)]
    [string]$WorkDir = (Join-Path $env:TEMP 'Animusphere-G3-R-recheck'),

    [Parameter(Mandatory = $false)]
    [string]$NativeDir = (Join-Path $env:TEMP 'Animusphere-G3-build/native-out/win-x64'),

    [Parameter(Mandatory = $false)]
    [string]$FaultDll = (Join-Path $env:TEMP 'Animusphere-G3-build/native-fault/win-x64/animusphere_g3_abi_fault_fixture.dll'),

    [Parameter(Mandatory = $false)]
    [string]$RepoRoot = (Get-Location).Path,

    [Parameter(Mandatory = $false)]
    [string]$G2Archive = 'D:/00-Code/Animusphere-Evidence/G2/8ce38ef',

    [Parameter(Mandatory = $false)]
    [string]$PythonExe = (Join-Path $env:TEMP 'Animusphere-G2-725b1e3/env/Scripts/python.exe')
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

Set-Location $RepoRoot
New-Item -ItemType Directory -Force -Path $WorkDir | Out-Null

Write-Host '=== Step 1: Verify locked SDK & production solution (unchanged) ==='
dotnet --version
dotnet restore Animusphere.slnx --locked-mode
dotnet build Animusphere.slnx -c Release --no-restore
dotnet test Animusphere.slnx -c Release --no-build --logger 'console;verbosity=minimal'

Write-Host '=== Step 2: Build isolated G3-R C# prototype ==='
$g3Proj = 'experiments/G3/src/Animusphere.Experiments.G3/Animusphere.Experiments.G3.csproj'
dotnet build $g3Proj -c Release

Write-Host '=== Step 3: Probe native ABI v1 & supply-chain manifest ==='
dotnet run --project $g3Proj -c Release --no-build -- probe --native-dir $NativeDir

Write-Host '=== Step 4: Run 33 ABI/fault/crash/cancel/offline-loading regressions ==='
$abiOut = Join-Path $WorkDir 'abi'
dotnet run --project $g3Proj -c Release --no-build -- verify-abi --native-dir $NativeDir --fault-dll $FaultDll --out $abiOut

Write-Host '=== Step 5: Run G3-R primitives, extended boundary/refusal suite & 9 locked gap inputs ==='
$gapsOut = Join-Path $WorkDir 'gaps'
dotnet run --project $g3Proj -c Release --no-build -- verify-g3r --native-dir $NativeDir --repo-root $RepoRoot --g2-archive $G2Archive --out $gapsOut

Write-Host '=== Step 6: Run full blind certification (11 Task J, 2 C-R candidates, 179 G2 archived pairs) ==='
$fullOut = Join-Path $WorkDir 'full_run'
dotnet run --project $g3Proj -c Release --no-build -- certify-all --native-dir $NativeDir --repo-root $RepoRoot --g2-archive $G2Archive --out $fullOut

Write-Host '=== Step 7: Run independent Python blindness & post-hoc verification audit ==='
& $PythonExe experiments/G3-R/audit_g3r.py `
    --repo $RepoRoot `
    --archive $G2Archive `
    --full-run $fullOut `
    --gaps-run $gapsOut `
    --abi-json (Join-Path $abiOut 'abi_and_counterexamples.json') `
    --out-audit-json (Join-Path $WorkDir 'g3r_independent_audit.json') `
    --out-gaps-csv (Join-Path $WorkDir 'g3r_9_gaps_old_vs_new.csv')

Write-Host '=== G3-R FULL REPRODUCTION PASSED ==='
