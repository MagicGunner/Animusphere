param(
    [Parameter(Mandatory = $false)]
    [string]$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..\..")).Path,
    [Parameter(Mandatory = $false)]
    [string]$NativeDir = (Join-Path $env:TEMP "Animusphere-G3-build\native-out\win-x64"),
    [Parameter(Mandatory = $false)]
    [string]$FaultDll,
    [Parameter(Mandatory = $false)]
    [string]$G2Archive = "D:\00-Code\Animusphere-Evidence\G2\8ce38ef",
    [Parameter(Mandatory = $false)]
    [string]$OutDir = "D:\00-Code\Animusphere-Evidence\G3-R-resource-guard-r3"
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

New-Item -ItemType Directory -Force -Path $OutDir | Out-Null
$proj = Join-Path $RepoRoot "experiments\G3\src\Animusphere.Experiments.G3\Animusphere.Experiments.G3.csproj"
$appDir = Join-Path $OutDir 'app'
$exe = Join-Path $appDir 'Animusphere.Experiments.G3.exe'


if (!$FaultDll) {
    $cmake = Get-Command cmake -ErrorAction SilentlyContinue
    if (!$cmake) {
        $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio/Installer/vswhere.exe'
        $cmake = & $vswhere -latest -products '*' -find 'Common7/IDE/CommonExtensions/Microsoft/CMake/CMake/bin/cmake.exe' | Select-Object -First 1
    } else {
        $cmake = $cmake.Source
    }
    $fixtureBuild = Join-Path $OutDir 'fixture-build'
    & $cmake -S $PSScriptRoot -B $fixtureBuild -A x64
    if ($LASTEXITCODE) { exit $LASTEXITCODE }
    & $cmake --build $fixtureBuild --config Release
    if ($LASTEXITCODE) { exit $LASTEXITCODE }
    $FaultDll = Join-Path $fixtureBuild 'Release/query_fault_fixture.dll'
}

Write-Host "=== [1/2] Building Animusphere.Experiments.G3 (Release) ==="
dotnet build $proj -c Release -o $appDir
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
