param(
    [string]$CufsmRoot = "D:\00-Code\cufsm-git",
    [string]$RepoRoot = "",
    [string]$OutputDir = "",
    [switch]$AllowRepoOutput,
    [string]$FcReferenceCommit = "72267e76a9d9963efde9f77daab6a39bd73636db"
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$ExpectedCufsmCommit = "ab449cef8d05bb489df591d2e5b4e74571a793f5"
$ScriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
if ([string]::IsNullOrWhiteSpace($RepoRoot)) {
    $RepoRoot = (Resolve-Path (Join-Path $ScriptDir "..\..\..")).Path
}

if ([string]::IsNullOrWhiteSpace($OutputDir)) {
    $OutputDir = Join-Path $env:TEMP ("animusphere-fcb-export-" + (Get-Date -Format "yyyyMMdd-HHmmss"))
} else {
    $fullOut = [System.IO.Path]::GetFullPath($OutputDir)
    $fullRepo = [System.IO.Path]::GetFullPath($RepoRoot)
    if ($fullOut.StartsWith($fullRepo, [System.StringComparison]::OrdinalIgnoreCase) -and -not $AllowRepoOutput) {
        throw "Refusing to write inside repo without -AllowRepoOutput: $fullOut"
    }
}

Write-Host "=== Animusphere FC-B Isolated Two-Pass Candidate Export ==="
Write-Host "RepoRoot  : $RepoRoot"
Write-Host "CufsmRoot : $CufsmRoot"
Write-Host "OutputDir : $OutputDir"

# 1. Verify cufsm-git is locked & clean (read-only)
$actualCufsmHead = (git -C $CufsmRoot rev-parse HEAD).Trim()
if ($actualCufsmHead -ne $ExpectedCufsmCommit) {
    throw "cufsm-git HEAD mismatch! Expected $ExpectedCufsmCommit, got $actualCufsmHead"
}
$cufsmDirtyBefore = (git -C $CufsmRoot status --porcelain)
if ($cufsmDirtyBefore) {
    throw "cufsm-git working tree is not clean before export!"
}

$baseCommit = (git -C $RepoRoot rev-parse HEAD).Trim()
$matlabVersion = (matlab -batch "fprintf('%s\n', version);" | Select-Object -Last 1).Trim()
Write-Host "MATLAB    : $matlabVersion"

# 2. Prepare external isolated workspace for Run 1 & Run 2
$WorkRoot = Join-Path $env:TEMP ("animusphere-fcb-work-" + [System.Guid]::NewGuid().ToString("N").Substring(0, 8))
New-Item -ItemType Directory -Path $WorkRoot -Force | Out-Null

try {
    $archiveTar = Join-Path $WorkRoot "cufsm_locked.tar"
    git -C $CufsmRoot archive --format=tar --output="$archiveTar" $ExpectedCufsmCommit

    $runRecords = @()
    foreach ($runIdx in 1, 2) {
        $copyDir = Join-Path $WorkRoot "cufsm_copy_run$runIdx"
        $runOut  = Join-Path $WorkRoot "run$runIdx"
        New-Item -ItemType Directory -Path $copyDir -Force | Out-Null
        New-Item -ItemType Directory -Path $runOut  -Force | Out-Null
        tar -xf $archiveTar -C $copyDir

        $mCopy = $copyDir.Replace("\", "/")
        $mOut  = $runOut.Replace("\", "/")
        $mScr  = $ScriptDir.Replace("\", "/")
        $timingPath = "$mOut/logs/timing_benchmark.json"

        $cmd = "addpath('$mScr'); export_fcb_candidates('$mCopy', '$mOut', '$timingPath');"
        Write-Host "`n--- Running isolated MATLAB Pass $runIdx ---"
        $sw = [System.Diagnostics.Stopwatch]::StartNew()
        $stdoutPath = Join-Path $WorkRoot "matlab_run$runIdx.log"
        & matlab -batch $cmd *> $stdoutPath
        $exitCode = $LASTEXITCODE
        $sw.Stop()
        Get-Content $stdoutPath | Write-Host

        if ($exitCode -ne 0) {
            throw "MATLAB Pass $runIdx failed with exit code $exitCode"
        }

        $runRecords += [ordered]@{
            passNumber = $runIdx
            exitCode = $exitCode
            elapsedSeconds = [Math]::Round($sw.Elapsed.TotalSeconds, 3)
            matlabVersion = $matlabVersion
            maxNumCompThreads = 1
            rngSeed = 0
            commandTemplate = "matlab -batch `"addpath('<FC-B-scripts>'); export_fcb_candidates('<isolated-cufsm-copy>', '<pass-out>', '<timing-out>');`""
        }
    }

    # 3. Verify cufsm-git remained 100% untouched
    $cufsmDirtyAfter = (git -C $CufsmRoot status --porcelain)
    if ($cufsmDirtyAfter) {
        throw "cufsm-git was modified during export! Aborting."
    }

    # 4. Save sanitized run log JSON (LF)
    $runLogPath = Join-Path $WorkRoot "matlab_runs.json"
    $runLogObj = [ordered]@{
        cufsmLockedCommit = $ExpectedCufsmCommit
        cufsmReadOnlyVerified = $true
        passes = $runRecords
    }
    $runLogJson = ($runLogObj | ConvertTo-Json -Depth 6) -replace "`r`n", "`n"
    [System.IO.File]::WriteAllText($runLogPath, $runLogJson + "`n", [System.Text.UTF8Encoding]::new($false))

    # 5. Finalize manifest & independent pure-Python verification
    Write-Host "`n--- Finalizing SHA-256 manifest & independent Python verification ---"
    $pyScript = Join-Path $ScriptDir "finalize_fcb_manifest.py"
    & python $pyScript `
        --repo-root $RepoRoot `
        --cufsm-root $CufsmRoot `
        --run1-dir (Join-Path $WorkRoot "run1") `
        --run2-dir (Join-Path $WorkRoot "run2") `
        --output-dir $OutputDir `
        --matlab-version $matlabVersion `
        --base-commit $baseCommit `
        --fc-reference-commit $FcReferenceCommit `
        --run-log-json $runLogPath

    if ($LASTEXITCODE -ne 0) {
        throw "finalize_fcb_manifest.py failed with exit code $LASTEXITCODE"
    }

    Write-Host "`n=== FC-B Isolated Export & Verification Complete ==="
}
finally {
    if (Test-Path $WorkRoot) {
        Remove-Item -Path $WorkRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
}
