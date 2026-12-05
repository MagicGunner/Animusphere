[CmdletBinding()]
param(
    [string]$CufsmRoot = $(if ($env:CUFSM_ROOT) { $env:CUFSM_ROOT } else { "D:\00-Code\cufsm-git" }),
    [string]$PyCufsmRoot = $(if ($env:PYCUFSM_ROOT) { $env:PYCUFSM_ROOT } else { "D:\00-Code\pyCUFSM" }),
    [string]$RepoRoot = (Resolve-Path (Join-Path $PSScriptRoot "..\..\..")).Path,
    [string]$OutputDir = "",
    [string]$WorkDir = "",
    [string]$MatlabExe = "matlab",
    [string]$PythonPathExtra = "",
    [switch]$AllowRepoOutput,
    [switch]$SkipAuxiliarySciPy,
    [switch]$KeepWorkDir
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$LockedCommit = "ab449cef8d05bb489df591d2e5b4e74571a793f5"
$FrozenManifestSha = "ba143be4736c3a604cafd52eb3f1f4fcc857e96b92bd566e2f7b5a1c25e64d94"

$RepoRootFull = (Resolve-Path $RepoRoot).Path
$CufsmRootFull = (Resolve-Path $CufsmRoot).Path

if (-not $OutputDir) {
    $OutputDir = Join-Path ([IO.Path]::GetTempPath()) ("animusphere-cr-v1-" + [guid]::NewGuid())
}
if (-not $WorkDir) {
    $stamp = Get-Date -Format "yyyyMMdd-HHmmss"
    $WorkDir = Join-Path ([IO.Path]::GetTempPath()) ("animusphere-cr-work-$stamp-" + [guid]::NewGuid().ToString("N").Substring(0, 8))
}

$OutputDirFull = [IO.Path]::GetFullPath($OutputDir)
$WorkDirFull = [IO.Path]::GetFullPath($WorkDir)

# Validate WorkDir is always a fresh ordinary directory outside all repositories
if ((Test-Path -LiteralPath $WorkDirFull) -or $WorkDirFull.Contains("'") -or
    [System.Management.Automation.WildcardPattern]::ContainsWildcardCharacters($WorkDirFull)) {
    throw "WorkDir must be a fresh literal path: $WorkDirFull"
}
$wParent = [IO.Directory]::GetParent($WorkDirFull)
if (-not $wParent.Exists) { throw "WorkDir parent must already exist: $WorkDirFull" }
while ($wParent) {
    if (($wParent.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        (Test-Path -LiteralPath (Join-Path $wParent.FullName ".git")) -or
        $wParent.FullName -in @($CufsmRootFull, $RepoRootFull)) {
        throw "WorkDir must lie outside all repositories: $WorkDirFull"
    }
    $wParent = $wParent.Parent
}

# Validate OutputDir: by default must be outside repos; if -AllowRepoOutput, ONLY benchmarks/supplements/CR-v1 is permitted
$AllowedCandidateDir = [IO.Path]::GetFullPath((Join-Path $RepoRootFull "benchmarks\supplements\CR-v1"))
if ($AllowRepoOutput) {
    if (-not $OutputDirFull.Equals($AllowedCandidateDir, [StringComparison]::OrdinalIgnoreCase)) {
        throw "With -AllowRepoOutput, OutputDir MUST be exactly $AllowedCandidateDir (got $OutputDirFull)"
    }
} else {
    if ((Test-Path -LiteralPath $OutputDirFull) -or $OutputDirFull.Contains("'") -or
        [System.Management.Automation.WildcardPattern]::ContainsWildcardCharacters($OutputDirFull)) {
        throw "OutputDir must be a fresh literal path: $OutputDirFull"
    }
    $oParent = [IO.Directory]::GetParent($OutputDirFull)
    if (-not $oParent.Exists) { throw "OutputDir parent must already exist: $OutputDirFull" }
    while ($oParent) {
        if (($oParent.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
            (Test-Path -LiteralPath (Join-Path $oParent.FullName ".git")) -or
            $oParent.FullName -in @($CufsmRootFull, $RepoRootFull)) {
            throw "Use an ordinary directory outside all repositories (or pass -AllowRepoOutput for benchmarks/supplements/CR-v1): $OutputDirFull"
        }
        $oParent = $oParent.Parent
    }
}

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

function Assert-FrozenManifestUnchanged {
    param([string]$AnimRepo)
    $mPath = Join-Path $AnimRepo "benchmarks\fixtures\manifest.json"
    $actual = (Get-FileHash -Algorithm SHA256 -LiteralPath $mPath).Hash.ToLowerInvariant()
    if ($actual -ne $FrozenManifestSha) {
        throw "Frozen benchmarks/fixtures/manifest.json SHA-256 changed! expected=$FrozenManifestSha actual=$actual"
    }
}

function Get-SanitizedLogText {
    param([string]$RawText, [string[]]$SecretPrefixes)
    $clean = $RawText
    foreach ($pair in $SecretPrefixes) {
        $parts = $pair -split '\|', 2
        if ($parts[0]) {
            $clean = $clean.Replace($parts[0], $parts[1])
            $clean = $clean.Replace(($parts[0] -replace '\\', '/'), $parts[1])
        }
    }
    return ($clean -replace "\r\n", "`n")
}

Write-Host "[1/7] Verifying read-only CUFSM repo and frozen 71-file baseline ..."
Assert-CufsmReadOnly -RootPath $CufsmRootFull -AnimRepo $RepoRootFull
Assert-FrozenManifestUnchanged -AnimRepo $RepoRootFull

Write-Host "[2/7] Creating isolated git archive copies in $WorkDirFull (Run 1 and Run 2) ..."
New-Item -ItemType Directory -Path $WorkDirFull | Out-Null
$archiveZip = Join-Path $WorkDirFull "cufsm_locked.zip"
git -C $CufsmRootFull archive --format=zip --output=$archiveZip $LockedCommit
if ($LASTEXITCODE -ne 0) { throw "git archive failed on $CufsmRootFull" }

$patcherPy = Join-Path $RepoRootFull "benchmarks\matlab\apply_observer_patch.py"
$frozenBoxJson = Join-Path $RepoRootFull "benchmarks\fixtures\derived_small_suite\closed_box.json"
$frozenBoxPosix = ($frozenBoxJson -replace '\\', '/')
$scriptDirPosix = ($PSScriptRoot -replace '\\', '/')

$runDirs = @("run1", "run2")
$runOutPaths = @{}
$runEnvPaths = @{}
$runSummaryPaths = @{}
$runLogPaths = @{}
$patchOutPath = Join-Path $WorkDirFull "stripmain_observer.patch"

foreach ($rName in $runDirs) {
    $rBase = Join-Path $WorkDirFull $rName
    $origCopy = Join-Path $rBase "orig_copy"
    $obsCopy = Join-Path $rBase "obs_copy"
    $rOut = Join-Path $rBase "out"
    New-Item -ItemType Directory -Path $rBase, $rOut -Force | Out-Null
    Expand-Archive -Path $archiveZip -DestinationPath $origCopy -Force
    Expand-Archive -Path $archiveZip -DestinationPath $obsCopy -Force

    if ($rName -eq "run1") {
        python $patcherPy patch-observer --file (Join-Path $obsCopy "analysis\stripmain.m") --diff-out $patchOutPath
    } else {
        python $patcherPy patch-observer --file (Join-Path $obsCopy "analysis\stripmain.m")
    }
    if ($LASTEXITCODE -ne 0) { throw "Failed to apply observer patch for $rName" }

    $runOutPaths[$rName] = $rOut
    $runEnvPaths[$rName] = Join-Path $rBase "env.json"
    $runSummaryPaths[$rName] = Join-Path $rBase "summary.json"
    $runLogPaths[$rName] = Join-Path $rBase "matlab_$rName.log"
}

Write-Host "[3/7] Running isolated MATLAB R2026b export (Run 1) ..."
foreach ($rName in $runDirs) {
    if ($rName -eq "run2") {
        Write-Host "[4/7] Running independent repeat isolated MATLAB R2026b export (Run 2) ..."
    }
    $rBase = Join-Path $WorkDirFull $rName
    $origPosix = ((Join-Path $rBase "orig_copy") -replace '\\', '/')
    $obsPosix = ((Join-Path $rBase "obs_copy") -replace '\\', '/')
    $outPosix = ($runOutPaths[$rName] -replace '\\', '/')
    $envPosix = ($runEnvPaths[$rName] -replace '\\', '/')
    $sumPosix = ($runSummaryPaths[$rName] -replace '\\', '/')

    $cmd = "restoredefaultpath; addpath('$scriptDirPosix'); export_cr_supplement('$origPosix','$obsPosix','$frozenBoxPosix','$outPosix','$envPosix','$sumPosix');"
    $rawLog = & $MatlabExe -batch $cmd 2>&1 | Out-String
    $mExit = $LASTEXITCODE
    [IO.File]::WriteAllText($runLogPaths[$rName], $rawLog, (New-Object Text.UTF8Encoding($false)))
    if ($mExit -ne 0) {
        Write-Host $rawLog
        throw "MATLAB export $rName failed with exit code $mExit"
    }
    Write-Host "  $rName completed with exit code 0."
}

Write-Host "[5/7] Staging candidate supplement into $OutputDirFull ..."
if (Test-Path -LiteralPath $OutputDirFull) {
    Remove-Item -LiteralPath $OutputDirFull -Recurse -Force
}
New-Item -ItemType Directory -Path $OutputDirFull | Out-Null
Copy-Item -Path (Join-Path $runOutPaths["run1"] "*") -Destination $OutputDirFull -Recurse -Force

$logsDest = Join-Path $OutputDirFull "logs"
New-Item -ItemType Directory -Path $logsDest -Force | Out-Null
$scrubPairs = @(
    "$WorkDirFull|<ISOLATED_WORK_DIR>",
    "$RepoRootFull|<REPO_ROOT>",
    "$CufsmRootFull|<CUFSM_ROOT>",
    "$env:USERPROFILE|<USER_PROFILE>"
)
$log1Clean = Get-SanitizedLogText -RawText (Get-Content -LiteralPath $runLogPaths["run1"] -Raw) -SecretPrefixes $scrubPairs
$log2Clean = Get-SanitizedLogText -RawText (Get-Content -LiteralPath $runLogPaths["run2"] -Raw) -SecretPrefixes $scrubPairs
$logBundle = [ordered]@{
    schemaVersion = "1.0.0"
    note = "Stored as LF-normalized JSON (*.json text eol=lf) so cross-platform Git checkouts preserve exact SHA-256."
    run1EqualsRun2 = ($log1Clean -ceq $log2Clean)
    run1Lines = @($log1Clean.TrimEnd("`n") -split "`n")
    run2Lines = @($log2Clean.TrimEnd("`n") -split "`n")
}
$logJson = ($logBundle | ConvertTo-Json -Depth 5) -replace "\r\n", "`n"
[IO.File]::WriteAllText((Join-Path $logsDest "matlab_runs.json"), ($logJson + "`n"), (New-Object Text.UTF8Encoding($false)))

Write-Host "[6/7] Running auxiliary SciPy + analytical D4 + optional pyCUFSM cross-check ..."
$auxJson = Join-Path $OutputDirFull "auxiliary_verification.json"
if (-not $SkipAuxiliarySciPy) {
    $prevPyPath = $env:PYTHONPATH
    $prevOpenBlas = $env:OPENBLAS_NUM_THREADS
    $prevOmp = $env:OMP_NUM_THREADS
    try {
        if ($PythonPathExtra) {
            $env:PYTHONPATH = if ($prevPyPath) { "$PythonPathExtra;$prevPyPath" } else { $PythonPathExtra }
        }
        $env:OPENBLAS_NUM_THREADS = "1"
        $env:OMP_NUM_THREADS = "1"
        $auxPy = Join-Path $PSScriptRoot "verify_cr_auxiliary.py"
        $auxArgs = @("-B", $auxPy, "--supplement-dir", $OutputDirFull, "--out-json", $auxJson)
        if ($PyCufsmRoot -and (Test-Path -LiteralPath $PyCufsmRoot)) {
            $auxArgs += @("--pycufsm-root", $PyCufsmRoot)
        }
        & python @auxArgs
        if ($LASTEXITCODE -ne 0) {
            throw "verify_cr_auxiliary.py failed with exit code $LASTEXITCODE"
        }
    } finally {
        $env:PYTHONPATH = $prevPyPath
        $env:OPENBLAS_NUM_THREADS = $prevOpenBlas
        $env:OMP_NUM_THREADS = $prevOmp
    }
}

Write-Host "[7/7] Generating CR-v1 candidate manifest.json and re-verifying read-only repos & 71 frozen hashes ..."
$finalizePy = Join-Path $PSScriptRoot "finalize_cr_manifest.py"
$finArgs = @(
    "-B", $finalizePy,
    "--repo-root", $RepoRootFull,
    "--supplement-dir", $OutputDirFull,
    "--run1-dir", $runOutPaths["run1"],
    "--run2-dir", $runOutPaths["run2"],
    "--env-json", $runEnvPaths["run1"],
    "--run1-summary-json", $runSummaryPaths["run1"],
    "--cufsm-root", $CufsmRootFull,
    "--observer-patch-path", $patchOutPath
)
if (Test-Path -LiteralPath $auxJson) {
    $finArgs += @("--aux-json", $auxJson)
}
& python @finArgs
if ($LASTEXITCODE -ne 0) { throw "finalize_cr_manifest.py failed with exit code $LASTEXITCODE" }

Assert-CufsmReadOnly -RootPath $CufsmRootFull -AnimRepo $RepoRootFull
Assert-FrozenManifestUnchanged -AnimRepo $RepoRootFull

if (-not $KeepWorkDir) {
    Remove-Item -LiteralPath $WorkDirFull -Recurse -Force
    Write-Host "Cleaned up isolated work directory: $WorkDirFull"
} else {
    Write-Host "Kept isolated work directory: $WorkDirFull"
}

Write-Host "Task C-R candidate supplement export completed cleanly -> $OutputDirFull"
