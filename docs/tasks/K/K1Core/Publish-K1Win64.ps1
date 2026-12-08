#requires -Version 7
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Output,
    [Parameter(Mandatory)][string]$Evidence,
    [string]$Revision = 'HEAD',
    [switch]$K2Integration,
    [switch]$K2R2,
    [switch]$K2R3,
    [switch]$K2Signature,
    [switch]$K2Adaptive,
    [switch]$K2R31,
    [switch]$K2R32,
    [string]$FrozenWindowsPackage = 'D:/00-Code/Animusphere-Evidence/releases/B-Production-c10f2d1-win-x64'
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$root = (Resolve-Path -LiteralPath "$PSScriptRoot/../../../..").Path
$sha = git -C $root rev-parse --verify "$Revision^{commit}"
if ($LASTEXITCODE) { throw 'Invalid source revision.' }

$Output = [IO.Path]::GetFullPath($Output)
$Evidence = [IO.Path]::GetFullPath($Evidence)
foreach ($path in $Output, $Evidence, "$Output.zip", "$Output.zip.sha256") {
    if (Test-Path -LiteralPath $path) { throw "Use a new path: $path" }
}
if ($Evidence.StartsWith("$Output\", [StringComparison]::OrdinalIgnoreCase) -or
    $Output.StartsWith("$Evidence\", [StringComparison]::OrdinalIgnoreCase) -or $Output -eq $Evidence) {
    throw 'Use separate sibling directories for package and evidence.'
}
[void][IO.Directory]::CreateDirectory($Output)
[void][IO.Directory]::CreateDirectory($Evidence)
$stage = Join-Path ([IO.Path]::GetTempPath()) ('as-k1-' + [guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($stage)

function Record-Step([string]$Name, [string]$Exe, [string[]]$Argv, [int]$Code) {
    @{ name = $Name; cwd = $PWD.Path; exe = $Exe; args = $Argv; exit = $Code } |
        ConvertTo-Json -Compress | Add-Content -LiteralPath "$Evidence/commands.jsonl"
    if ($Code) { throw "$Name exit $Code. See $Evidence" }
}

function Invoke-Step([string]$Name, [string]$Exe, [string[]]$Argv) {
    & $Exe @Argv *> "$Evidence/$Name.log"
    Record-Step $Name $Exe $Argv $LASTEXITCODE
}

Invoke-Step archive git @('-C', $root, 'archive', '--format=tar', '-o', "$stage/source.tar", $sha)
Invoke-Step extract tar @('-xf', "$stage/source.tar", '-C', $stage)
Push-Location -LiteralPath $stage
try {
    Invoke-Step sdk dotnet @('--version')
    Invoke-Step restore dotnet @('restore', 'Animusphere.slnx', '--locked-mode')
    Invoke-Step build dotnet @('build', 'Animusphere.slnx', '-c', 'Release', '--no-restore')
    Invoke-Step test dotnet @('test', 'Animusphere.slnx', '-c', 'Release', '--no-build',
        '--logger', 'trx;LogFileName=K1-Win64.trx', '--results-directory', $Evidence)

    # RID-specific runtime packs add a restore target only in the disposable source export.
    $locks = @{}
    foreach ($lock in Get-ChildItem -Recurse -Filter packages.lock.json) {
        $locks[$lock.FullName] = (Get-Content -Raw -LiteralPath $lock.FullName | ConvertFrom-Json -AsHashtable).dependencies
    }
    Invoke-Step publish dotnet @('publish', 'src/Animusphere.Desktop', '-c', 'Release', '-r', 'win-x64',
        '--self-contained', 'true', '-p:RestoreLockedMode=false', "-p:SourceRevisionId=$sha", '-o', "$Output/Editor")
    foreach ($path in $locks.Keys) {
        $restored = (Get-Content -Raw -LiteralPath $path | ConvertFrom-Json -AsHashtable).dependencies
        foreach ($framework in $locks[$path].Keys) {
            foreach ($id in $locks[$path][$framework].Keys) {
                $expected = $locks[$path][$framework][$id].contentHash
                if ($expected -and $restored[$framework][$id].contentHash -cne $expected) {
                    throw "Package lock drift at $path for $framework/$id."
                }
            }
        }
    }

    $assetManifest = Join-Path $FrozenWindowsPackage 'SHA256SUMS'
    $assetManifestHash = '61bd2c08d93a7449d4049689b00517983e609f91f7131c4158b4c5dcd117f0eb'
    if ((Get-FileHash -LiteralPath $assetManifest).Hash -ine $assetManifestHash) {
        throw 'Frozen B package manifest SHA-256 mismatch.'
    }
    $assetCount = 0
    foreach ($line in Get-Content -LiteralPath $assetManifest) {
        $hash, $relative = $line -split '  ', 2
        if ($relative -notmatch '^(Editor/native/win-x64/(animusphere_g3_abi_v1\.dll|native-manifest\.json)|notices/[^/\\]+)$') { continue }
        $source = Join-Path $FrozenWindowsPackage $relative
        if ((Get-FileHash -LiteralPath $source).Hash -ine $hash) { throw "Frozen asset hash mismatch: $relative" }
        $destination = Join-Path $Output $relative
        [void][IO.Directory]::CreateDirectory((Split-Path $destination))
        Copy-Item -LiteralPath $source -Destination $destination
        $assetCount++
    }
    if ($assetCount -lt 3) { throw 'Missing frozen native files or license notices.' }
    [void][IO.Directory]::CreateDirectory("$Output/benchmarks/fixtures")
    Copy-Item -Recurse -LiteralPath 'benchmarks/fixtures/official_batchcufsm5' -Destination "$Output/benchmarks/fixtures"
    $sha | Set-Content -LiteralPath "$Output/SOURCE.txt"
    $assetManifestHash | Set-Content -LiteralPath "$Output/FROZEN-B-MANIFEST-SHA256.txt"
    if ($K2R3) {
        Copy-Item -LiteralPath 'docs/tasks/K/K2Core/R3/INTEGRATION-START.md' -Destination "$Output/START.md"
        [void][IO.Directory]::CreateDirectory("$Output/examples")
        $version = if ($K2R32) { "K2-R3.2 Long Wavelength Verification " } elseif ($K2R31) { "K2-R3.1 Signature Curve Verification " } elseif ($K2Adaptive) { "K2-R3 Adaptive Signature Curve " } elseif ($K2Signature) { "K2-R3 Signature Curve " } else { "K2-R3 internal verification " }
        ($version + $sha.Substring(0, 7)) | Set-Content -LiteralPath "$Output/VERSION.txt"
    }
    elseif ($K2R2) {
        Copy-Item -LiteralPath 'docs/tasks/K/K2Core/R2/INTEGRATION-START.md' -Destination "$Output/START.md"
        [void][IO.Directory]::CreateDirectory("$Output/examples")
        Copy-Item -LiteralPath 'docs/tasks/K/K2Core/R2/evidence/r2-points.csv' -Destination "$Output/examples/K2-R2-comparison.csv"
        ("K2-R2 internal verification " + $sha.Substring(0, 7)) | Set-Content -LiteralPath "$Output/VERSION.txt"
    }
    elseif ($K2Integration) {
        Copy-Item -LiteralPath 'docs/tasks/K/K2Core/INTEGRATION-START.md' -Destination "$Output/START.md"
        [void][IO.Directory]::CreateDirectory("$Output/examples")
        Copy-Item -LiteralPath 'docs/tasks/K/K2Core/evidence/points.csv' -Destination "$Output/examples/K2-R1-comparison.csv"
        ("K2-R1 internal verification " + $sha.Substring(0, 7)) | Set-Content -LiteralPath "$Output/VERSION.txt"
    }
    else {
        Copy-Item -LiteralPath 'docs/tasks/K/K1Core/START.md' -Destination "$Output/START.md"
    }
    @('@echo off', 'cd /d "%~dp0"', 'start "" "Editor\Animusphere.Desktop.exe"') |
        Set-Content -LiteralPath "$Output/Editor.cmd" -Encoding ascii
}
finally {
    Pop-Location
}

Push-Location -LiteralPath $Output
try {
    $exe = Join-Path $Output 'Editor/Animusphere.Desktop.exe'
    if ($K2R31 -and !($K2R3 -and $K2Adaptive -and $K2Signature)) { throw "K2R31 requires the R3 and Adaptive publish switches." }
    $checks = @(@('--verify-k1-core', 'k1-core'), @('--verify-product', 'desktop-reference'))
    if ($K2Integration -or $K2R2 -or $K2R3) {
        $checks += ,@('--verify-k2-core', 'k2-core')
        $checks += ,@('--verify-b-production', 'production-lock')
    }
    if ($K2R2 -or $K2R3) { $checks += ,@('--verify-k2-r2-core', 'k2-r2-core') }
    if ($K2R3) { $checks += ,@('--verify-k2-r3-integration', 'k2-r3-integration') }
    if ($K2Adaptive) { $checks += ,@('--verify-k2-r3-adaptive', 'k2-r3-adaptive') }
    if ($K2R31) { $checks += ,@('--verify-k2-r31', 'k2-r31') }
    if ($K2R32) {
        if (!$K2R3 -or !$K2Signature -or !$K2Adaptive) { throw 'R3.2 requires K2R3, K2Signature and K2Adaptive' }
        $checks += ,@('--verify-k2-r32-product', 'k2-r32-product')
    }
    foreach ($check in $checks) {
        $argv = @($check[0], ('"' + (Join-Path $Evidence $check[1]) + '"'))
        if ($check[0] -eq '--verify-k2-r31') {
            $process = Start-Process -FilePath $exe -WorkingDirectory $Output -ArgumentList $argv -PassThru -WindowStyle Hidden
            $samples = Join-Path $Evidence 'r31-worker-samples.jsonl'
            while (!$process.WaitForExit(250)) {
                foreach ($child in Get-CimInstance Win32_Process -Filter "ParentProcessId = $($process.Id)") {
                    if ($child.CommandLine -notmatch ' --worker --native-path ') { continue }
                    $worker = Get-Process -Id $child.ProcessId -ErrorAction SilentlyContinue
                    if (!$worker -or $worker.HasExited) { continue }
                    try {
                        $row = @{ time = [DateTimeOffset]::UtcNow; workerId = $worker.Id
                            privateBytes = $worker.PrivateMemorySize64; peakWorkingSetBytes = $worker.PeakWorkingSet64
                            cpuMs = $worker.TotalProcessorTime.TotalMilliseconds }
                    }
                    catch [InvalidOperationException] { continue }
                    $row | ConvertTo-Json -Compress | Add-Content -LiteralPath $samples
                }
            }
        }
        else {
            $process = Start-Process -FilePath $exe -WorkingDirectory $Output -ArgumentList $argv -Wait -PassThru -WindowStyle Hidden
        }
        if ($process.ExitCode -and (Test-Path -LiteralPath "$Evidence/$($check[1])/failure.txt")) {
            Get-Content -LiteralPath "$Evidence/$($check[1])/failure.txt" | Write-Output
        }
        Record-Step $check[1] $exe $argv $process.ExitCode
    }
}
finally {
    Pop-Location
}

foreach ($path in "$Evidence/k1-core/k1-core-check.json", "$Evidence/desktop-reference/verified.txt") {
    if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing verification evidence: $path" }
}
if ($K2R3) {
    Copy-Item -LiteralPath "$Evidence/k2-r3-integration/K2-R3-Channel.animusphere" -Destination "$Output/examples"
    if ($K2Signature) {
        Copy-Item -LiteralPath "$Evidence/k2-r3-integration/K2-R3-Signature.animusphere" -Destination "$Output/examples"
        if ($K2Adaptive) {
            Copy-Item -LiteralPath "$Evidence/k2-r3-integration/K2-R3-Adaptive.animusphere" -Destination "$Output/examples"
            Copy-Item -LiteralPath "$PSScriptRoot/../K2Core/R3/ADAPTIVE-START.md" -Destination "$Output/ADAPTIVE-START.md"
        }
        Copy-Item -LiteralPath "$PSScriptRoot/../K2Core/R3/SIGNATURE-START.md" -Destination "$Output/SIGNATURE-START.md"
    }
}
if ($K2R31) {
    Copy-Item -LiteralPath "$PSScriptRoot/../K2Core/R3/R31-START.md" -Destination "$Output/R31-START.md"
    [void][IO.Directory]::CreateDirectory("$Output/examples/R31")
    Copy-Item -Path "$Evidence/k2-r31/*.animusphere" -Destination "$Output/examples/R31"
}
if ($K2R32) {
    Copy-Item -LiteralPath "$PSScriptRoot/../K2Core/R32/INTEGRATION-START.md" -Destination "$Output/R32-START.md"
    [void][IO.Directory]::CreateDirectory("$Output/examples/R32")
    Get-ChildItem -LiteralPath "$Evidence/k2-r32-product" -Recurse -Filter '*.animusphere' -File |
        Copy-Item -Destination "$Output/examples/R32"
}
Get-ChildItem -LiteralPath $Output -Recurse -File | Sort-Object FullName | ForEach-Object {
    (Get-FileHash -LiteralPath $_.FullName).Hash.ToLowerInvariant() + '  ' +
        [IO.Path]::GetRelativePath($Output, $_.FullName).Replace('\', '/')
} | Set-Content -LiteralPath "$Output/SHA256SUMS"

[IO.Compression.ZipFile]::CreateFromDirectory($Output, "$Output.zip")
(Get-FileHash -LiteralPath "$Output.zip").Hash.ToLowerInvariant() | Set-Content -LiteralPath "$Output.zip.sha256"
Write-Output "Package $Output.zip"
Write-Output "Evidence $Evidence"
