param(
    [string]$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path,
    [string]$PythonExe = (Join-Path $env:TEMP "Animusphere-G2-725b1e3\env\Scripts\python.exe"),
    [string]$OutDir = (Join-Path $env:TEMP ("Animusphere-JR-run-" + [guid]::NewGuid().ToString("N").Substring(0, 8))),
    [switch]$SkipCheckJArchive
)

$ErrorActionPreference = "Stop"
$PSNativeCommandUseErrorActionPreference = $true
$env:OPENBLAS_NUM_THREADS = "1"
$env:OMP_NUM_THREADS = "1"
$env:DOTNET_PROCESSOR_COUNT = "1"
$env:PYTHONDONTWRITEBYTECODE = "1"
$env:PYTHONUTF8 = "1"

if (-not (Test-Path -LiteralPath $PythonExe)) {
    throw "Scientific Python environment not found at '$PythonExe'. Provide -PythonExe with numpy, scipy, python-flint, and mpmath."
}

New-Item -ItemType Directory -Path $OutDir -Force | Out-Null
$exportDir = Join-Path $OutDir "j_export"
$resultsDir = Join-Path $OutDir "results"

Push-Location $RepoRoot
try {
    Write-Host "=== 1. Git & Toolchain Check ==="
    git status --short --branch
    git rev-parse HEAD
    dotnet --version

    Write-Host "=== 2. Locked Restore & Release Build ==="
    dotnet restore Animusphere.slnx --locked-mode
    dotnet build Animusphere.slnx -c Release --no-restore

    Write-Host "=== 3. Export Task J Layer 0-5 Snapshots via J-R xUnit Suite ==="
    $env:ANIMUSPHERE_JR_EXPORT_DIR = $exportDir
    try {
        dotnet test tests/Animusphere.Cufsm.Tests/Animusphere.Cufsm.Tests.csproj -c Release --no-build --filter "FullyQualifiedName~Animusphere.Cufsm.Tests.JR" --logger "console;verbosity=normal"
    } finally {
        Remove-Item Env:ANIMUSPHERE_JR_EXPORT_DIR -ErrorAction SilentlyContinue
    }

    Write-Host "=== 4. Run J-R Layered Forensics, Causal Swaps & Exact 96-Root Certification ==="
    & $PythonExe -X utf8 (Join-Path $PSScriptRoot "forensic_j01.py") --repo $RepoRoot --j-export $exportDir --out $resultsDir

    if (-not $SkipCheckJArchive) {
        Write-Host "=== 5. Reproduce Alpha 1 check_j.py Verbatim in Disposable Archive ==="
        $archDir = Join-Path $OutDir "check_j_archive"
        New-Item -ItemType Directory -Path $archDir -Force | Out-Null
        git archive --format=tar HEAD | tar -xf - -C $archDir
        Push-Location $archDir
        try {
            python -X utf8 docs/reviews/alpha1/check_j.py
        } finally {
            Pop-Location
        }
    }

    Write-Host "=== Completed J-R Forensic Suite. Outputs in: $OutDir ==="
} finally {
    Pop-Location
}
