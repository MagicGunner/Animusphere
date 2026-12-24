# Run after building the Windows desktop host. No project files or native engine are needed for builtin.
[CmdletBinding()]
param(
    [string]$Desktop = "$PSScriptRoot/../../src/Animusphere.Desktop/bin/Release/net10.0/Animusphere.Desktop.exe",
    [string]$Examples = 'builtin',
    [string]$EvidenceDirectory = (Join-Path ([IO.Path]::GetTempPath()) "Animusphere-ui-$([guid]::NewGuid())"),
    [switch]$RequireNative
)
$ErrorActionPreference = 'Stop'
$exe = (Resolve-Path -LiteralPath $Desktop).Path
if ($Examples -ne 'builtin') {
    $Examples = (Resolve-Path -LiteralPath $Examples).Path
}
$dir = [IO.Directory]::CreateDirectory($EvidenceDirectory).FullName
$report = Join-Path $dir 'ui-behavior-verification.json'
if (Test-Path -LiteralPath $report) { throw "Choose a new evidence directory. Report exists at $report" }

if ($RequireNative) {
    $expected = ([xml](Get-Content -LiteralPath "$PSScriptRoot/../../Directory.Build.props" -Raw)).Project.PropertyGroup.Version
    $desktopDir = Split-Path -Parent $exe
    foreach ($file in $exe, "$desktopDir/Animusphere.Desktop.dll", "$desktopDir/Animusphere.Cufsm.dll") {
        $actual = (Get-Item -LiteralPath $file).VersionInfo.ProductVersion.Split('+')[0]
        if ($actual -cne $expected) { throw "Expected $expected but found $actual in $file" }
    }
}

$start = [Diagnostics.ProcessStartInfo]::new($exe)
$start.UseShellExecute = $false
$start.WindowStyle = [Diagnostics.ProcessWindowStyle]::Hidden
foreach ($arg in '--verify-ui-behavior', $dir, $Examples) { $start.ArgumentList.Add($arg) }
$process = [Diagnostics.Process]::Start($start)
try {
    if (!$process.WaitForExit(180000)) {
        $process.Kill($true)
        throw "UI behavior check timed out after 180 seconds. See $dir"
    }
    if ($process.ExitCode -ne 0) {
        $log = Join-Path $dir 'behavior-failure.txt'
        if (Test-Path -LiteralPath $log) { Get-Content -LiteralPath $log }
        throw "UI behavior check exited with $($process.ExitCode). See $dir"
    }
} finally {
    $process.Dispose()
}
$result = Get-Content -LiteralPath $report -Raw | ConvertFrom-Json
$source = if ($Examples -eq 'builtin') { 'builtin' } else { 'files' }
if ($result.exampleSource -cne $source) { throw "Expected $source examples in $report" }
foreach ($check in 'p1_1_deleteAndUndoRedoContextScoping', 'p1_2_failureRejectionCancelPriorStaleRetry',
                   'p2_2_export3dAndPrefsSaveFailureFeedback', 'p2_3_customizeDialogCrossProcessOverflowAndTruncation') {
    if ($result.$check -cne 'Passed') { throw "Missing or failed $check in $report" }
}
if ($result.p2_1_octagonAnalyticVsMeshArea.status -cne 'Passed') { throw "Missing or failed area comparison in $report" }
if ($RequireNative -and $result.usedRealNativeG3 -ne $true) { throw "Native G3 was required. See $report" }
Write-Output "UI behavior passed. Examples=$Examples NativeG3=$($result.usedRealNativeG3) Report=$report"
