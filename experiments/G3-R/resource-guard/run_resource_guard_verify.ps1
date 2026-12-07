param(
    [Parameter(Mandatory = $false)]
    [string]$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..\..")).Path,
    [Parameter(Mandatory = $false)]
    [string]$NativeDir = (Join-Path $env:TEMP "Animusphere-G3-build\native-out\win-x64"),
    [Parameter(Mandatory = $false)]
    [string]$FaultDll = (Join-Path $env:TEMP "Animusphere-G3-build\native-fault\win-x64\animusphere_g3_abi_fault_fixture.dll"),
    [Parameter(Mandatory = $false)]
    [string]$G2Archive = "D:\00-Code\Animusphere-Evidence\G2\8ce38ef",
    [Parameter(Mandatory = $false)]
    [string]$OutDir = "D:\00-Code\Animusphere-Evidence\G3-R-resource-guard"
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$proj = Join-Path $RepoRoot "experiments\G3\src\Animusphere.Experiments.G3\Animusphere.Experiments.G3.csproj"
$exe = Join-Path $RepoRoot "experiments\G3\src\Animusphere.Experiments.G3\bin\Release\net10.0\Animusphere.Experiments.G3.exe"

Write-Host "=== [1/2] Building Animusphere.Experiments.G3 (Release) ==="
dotnet build $proj -c Release
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "=== [2/2] Running R1-R4 Resource Guard Verification Suite ==="
Push-Location $RepoRoot
try {
    & $exe verify-resource-guard `
        --native-dir $NativeDir `
        --fault-dll $FaultDll `
        --g2-archive $G2Archive `
        --out $OutDir
    $rc = $LASTEXITCODE
} finally {
    Pop-Location
}

exit $rc
