[CmdletBinding()]
param(
    [string]$CufsmRoot = $(if ($env:CUFSM_ROOT) { $env:CUFSM_ROOT } else { "D:\00-Code\cufsm-git" }),
    [string]$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path,
    [string]$OutputDir = "",
    [string]$WorkDir = "",
    [string]$MatlabExe = "matlab",
    [switch]$KeepWorkDir
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$LockedCommit = "ab449cef8d05bb489df591d2e5b4e74571a793f5"

if (-not $OutputDir) {
    $OutputDir = Join-Path ([IO.Path]::GetTempPath()) ("animusphere-results-" + [guid]::NewGuid())
}
if (-not $WorkDir) {
    $stamp = Get-Date -Format "yyyyMMdd-HHmmss"
    $WorkDir = Join-Path ([System.IO.Path]::GetTempPath()) "animusphere-cufsm-isolated-$stamp"
}

$RepoRootFull = (Resolve-Path $RepoRoot).Path
$CufsmRootFull = (Resolve-Path $CufsmRoot).Path
$WorkDirFull = [System.IO.Path]::GetFullPath($WorkDir)

$OutputDir = [System.IO.Path]::GetFullPath($OutputDir)
foreach ($dir in @($WorkDirFull, $OutputDir)) {
    if ((Test-Path -LiteralPath $dir) -or $dir.Contains("'") -or
        [System.Management.Automation.WildcardPattern]::ContainsWildcardCharacters($dir)) {
        throw "Use a fresh, literal path: $dir"
    }
    $parent = [System.IO.Directory]::GetParent($dir)
    if (-not $parent.Exists) { throw "Parent must already exist: $dir" }
    while ($parent) {
        if (($parent.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            (Test-Path -LiteralPath (Join-Path $parent.FullName ".git")) -or
            $parent.FullName -in @($CufsmRootFull, $RepoRootFull)) {
            throw "Use an ordinary directory outside all repositories: $dir"
        }
        $parent = $parent.Parent
    }
}
if ($OutputDir -eq $WorkDirFull) { throw "Output and work paths must differ." }

function Assert-CufsmReadOnly {
    param([string]$RootPath, [string]$AnimRepo)
    $head = (git -C $RootPath rev-parse HEAD).Trim()
    if ($head -ne $LockedCommit) {
        throw "CUFSM HEAD mismatch: expected $LockedCommit, got $head"
    }
    $status = (git -C $RootPath --no-optional-locks status --porcelain --untracked-files=no)
    if ($status) {
        throw "CUFSM working tree is not clean: $status"
    }
    $auditPy = Join-Path $AnimRepo "reference\manifests\audit.py"
    python $auditPy $RootPath | Out-Null
    if ($LASTEXITCODE -ne 0) {
        throw "reference/manifests/audit.py failed on $RootPath"
    }
}

Write-Host "[1/6] Verifying read-only CUFSM reference repository at $CufsmRootFull ..."
Assert-CufsmReadOnly -RootPath $CufsmRootFull -AnimRepo $RepoRootFull

Write-Host "[2/6] Creating clean isolated copies outside repo in $WorkDirFull ..."
New-Item -ItemType Directory -Path $WorkDirFull | Out-Null
New-Item -ItemType Directory -Path $OutputDir | Out-Null
Write-Host "Export destination: $OutputDir"
$archiveZip = Join-Path $WorkDirFull "cufsm_locked.zip"
git -C $CufsmRootFull archive --format=zip --output=$archiveZip $LockedCommit
if ($LASTEXITCODE -ne 0) {
    throw "git archive failed on $CufsmRootFull"
}

$origCopy = Join-Path $WorkDirFull "orig_copy"
$obsCopy = Join-Path $WorkDirFull "obs_copy"
$origRunDir = Join-Path $WorkDirFull "orig_run"
$origSeed42Dir = Join-Path $WorkDirFull "orig_run_seed42"
Expand-Archive -Path $archiveZip -DestinationPath $origCopy -Force
Expand-Archive -Path $archiveZip -DestinationPath $obsCopy -Force
New-Item -ItemType Directory -Path $origRunDir, $origSeed42Dir -Force | Out-Null

Write-Host "[3/6] Applying auditable isolation patches and exporting unified diffs ..."
$patcherPy = Join-Path $PSScriptRoot "apply_observer_patch.py"
$patchesDir = Join-Path $WorkDirFull "patches"
New-Item -ItemType Directory -Path $patchesDir -Force | Out-Null

python $patcherPy patch-batch `
    --file (Join-Path $origCopy "examples\batchcufsm5.m") `
    --isolated-root $origCopy `
    --diff-out (Join-Path $patchesDir "batchcufsm5_location_only.patch")
if ($LASTEXITCODE -ne 0) { throw "Failed to patch orig_copy batchcufsm5.m" }

python $patcherPy patch-batch `
    --file (Join-Path $obsCopy "examples\batchcufsm5.m") `
    --isolated-root $obsCopy
if ($LASTEXITCODE -ne 0) { throw "Failed to patch obs_copy batchcufsm5.m" }

python $patcherPy patch-observer `
    --file (Join-Path $obsCopy "analysis\stripmain.m") `
    --diff-out (Join-Path $patchesDir "stripmain_observer.patch")
if ($LASTEXITCODE -ne 0) { throw "Failed to patch obs_copy stripmain.m" }

$origCopyPosix = ($origCopy -replace '\\', '/')
$obsCopyPosix = ($obsCopy -replace '\\', '/')
$origRunPosix = ($origRunDir -replace '\\', '/')
$origSeed42Posix = ($origSeed42Dir -replace '\\', '/')
$scriptDirPosix = ($PSScriptRoot -replace '\\', '/')
$outDirPosix = ($OutputDir -replace '\\', '/')
$origEnvJson = Join-Path $WorkDirFull "orig_env.json"
$obsEnvJson = Join-Path $WorkDirFull "obs_env.json"
$summaryJson = Join-Path $WorkDirFull "verification_summary.json"
$origEnvPosix = ($origEnvJson -replace '\\', '/')
$obsEnvPosix = ($obsEnvJson -replace '\\', '/')
$summaryPosix = ($summaryJson -replace '\\', '/')

Write-Host "[4/6] Running unmodified isolated batchcufsm5.m (default seed + seed 42 repeatability) ..."
$origBatchCmd = "restoredefaultpath; set(0,'DefaultFigureVisible','off'); cd('$origRunPosix'); addpath('$origCopyPosix/examples','-end'); batchcufsm5; addpath('$scriptDirPosix','-end'); capture_orig_env('$origCopyPosix','$origEnvPosix');"
& $MatlabExe -batch $origBatchCmd
if ($LASTEXITCODE -ne 0) { throw "Unmodified isolated batchcufsm5.m run failed (exit $LASTEXITCODE)" }

$origSeed42Cmd = "restoredefaultpath; set(0,'DefaultFigureVisible','off'); rng(42,'twister'); cd('$origSeed42Posix'); addpath('$origCopyPosix/examples','-end'); batchcufsm5;"
& $MatlabExe -batch $origSeed42Cmd
if ($LASTEXITCODE -ne 0) { throw "Seed-42 repeatability batchcufsm5.m run failed (exit $LASTEXITCODE)" }

Write-Host "[5/6] Running instrumented observation export, SI unit check, derived suite, and A-01 asymmetric audit ..."
$origMatPosix = "$origRunPosix/batchcufsm5results.mat"
$origSeed42MatPosix = "$origSeed42Posix/batchcufsm5results.mat"
$obsExportCmd = "restoredefaultpath; addpath('$scriptDirPosix'); export_benchmarks('$obsCopyPosix','$origMatPosix','$origSeed42MatPosix','$outDirPosix','$obsEnvPosix','$summaryPosix');"
& $MatlabExe -batch $obsExportCmd
if ($LASTEXITCODE -ne 0) { throw "Observation benchmark export failed (exit $LASTEXITCODE)" }

Write-Host "[6/6] Finalizing manifest.json with SHA-256 hashes and re-verifying read-only CUFSM repo ..."
$finalizePy = Join-Path $PSScriptRoot "finalize_manifest.py"
python $finalizePy `
    --fixtures-dir $OutputDir `
    --orig-env-json $origEnvJson `
    --obs-env-json $obsEnvJson `
    --summary-json $summaryJson `
    --cufsm-root $CufsmRootFull `
    --patches-dir $patchesDir
if ($LASTEXITCODE -ne 0) { throw "finalize_manifest.py failed" }

Assert-CufsmReadOnly -RootPath $CufsmRootFull -AnimRepo $RepoRootFull

if (-not $KeepWorkDir) {
    Remove-Item -LiteralPath $WorkDirFull -Recurse -Force
    Write-Host "Cleaned up temporary isolated work directory: $WorkDirFull"
} else {
    Write-Host "Kept temporary isolated work directory: $WorkDirFull"
}

Write-Host "Task C benchmark export and manifest generation completed cleanly."
