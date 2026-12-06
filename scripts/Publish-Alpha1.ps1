#requires -Version 7
param([Parameter(Mandatory)][string]$Out, [string]$Revision = 'HEAD')
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$root = Split-Path $PSScriptRoot
$sha = git -C $root rev-parse --verify "$Revision^{commit}"
$Out = [IO.Path]::GetFullPath($Out)
if (Test-Path $Out) { throw 'Destination must be new' }
$stage = Join-Path ([IO.Path]::GetTempPath()) ('as-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $stage | Out-Null
Write-Host "Build copy: $stage"
git -C $root archive --format=tar -o "$stage/src.tar" $sha
tar -xf "$stage/src.tar" -C $stage
Push-Location $stage
try {
    $projects = [ordered]@{
        Editor = 'src/Animusphere.Desktop'
        Curve = 'experiments/L-Preview/src/Animusphere.BucklingCurve.Prototype'
        Mode = 'experiments/M-Preview/src/Animusphere.ModePreview3D.App'
    }
    # RID adds a target in the disposable copy only. Check original package hashes.
    $locks = @{}
    foreach ($l in Get-ChildItem -Recurse -Filter packages.lock.json) {
        $locks[$l.FullName] = (Get-Content -Raw $l.FullName | ConvertFrom-Json -AsHashtable).dependencies
    }
    foreach ($entry in $projects.GetEnumerator()) {
        dotnet publish $entry.Value -c Release -r win-x64 --self-contained true -p:RestoreLockedMode=false -p:SourceRevisionId=$sha -o "$Out/$($entry.Key)" -v:q
    }
    foreach ($path in $locks.Keys) {
        $now = (Get-Content -Raw $path | ConvertFrom-Json -AsHashtable).dependencies
        foreach ($tf in $locks[$path].Keys) {
            foreach ($pkg in $locks[$path][$tf].Keys) {
                $before = $locks[$path][$tf][$pkg]
                if ($before.contentHash -and $now[$tf][$pkg].contentHash -cne $before.contentHash) {
                    throw "Lock drift in $path $tf $pkg"
                }
            }
        }
    }
    New-Item -ItemType Directory "$Out/benchmarks/fixtures" | Out-Null
    Copy-Item -Recurse benchmarks/fixtures/official_batchcufsm5 "$Out/benchmarks/fixtures"
    $sha | Set-Content "$Out/SOURCE.txt"
    foreach ($k in $projects.Keys) {
        $exe = Split-Path $projects[$k] -Leaf
        @('@echo off','cd /d "%~dp0"',('start "" "'+$k+'\'+$exe+'.exe"')) | Set-Content "$Out/$k.cmd" -Encoding ascii
    }
} finally { Pop-Location }
