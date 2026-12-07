#requires -Version 7
param([Parameter(Mandatory)][string]$Out, [string]$Revision = 'HEAD')
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$root = Split-Path $PSScriptRoot
$sha = git -C $root rev-parse --verify "$Revision^{commit}"
$Out = [IO.Path]::GetFullPath($Out)
if ((Test-Path $Out) -or (Test-Path "$Out.zip") -or (Test-Path "$Out.zip.sha256")) { throw 'Destination must be new' }
$stage = Join-Path ([IO.Path]::GetTempPath()) ('as-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory $stage | Out-Null
Write-Host "Build copy: $stage"
git -C $root archive --format=tar -o "$stage/src.tar" $sha
tar -xf "$stage/src.tar" -C $stage
Push-Location $stage
try {
    $projects = [ordered]@{
        Editor = 'src/Animusphere.Desktop'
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
    $sha | Set-Content "$Out/SOURCE.txt"
    foreach ($k in $projects.Keys) {
        $exe = Split-Path $projects[$k] -Leaf
        @('@echo off','cd /d "%~dp0"',('start "" "'+$k+'\'+$exe+'.exe"')) | Set-Content "$Out/$k.cmd" -Encoding ascii
    }
} finally { Pop-Location }
$Root=$Out
New-Item -ItemType Directory "$Root/notices"|Out-Null
Copy-Item "$stage/reference/licenses/CUFSM-MIT.txt" "$Root/notices"
New-Item -ItemType Directory "$Root/benchmarks/fixtures" | Out-Null
Copy-Item -Recurse "$stage/benchmarks/fixtures/official_batchcufsm5" "$Root/benchmarks/fixtures"

Copy-Item "$stage/docs/reviews/alpha2/PRODUCT-TRIAL.md" "$Root/README.txt"
$p=Start-Process "$Root/Editor/Animusphere.Desktop.exe" -WorkingDirectory $Root -ArgumentList '--verify-product screenshots' -Wait -PassThru -WindowStyle Hidden
if($p.ExitCode -or !(Test-Path "$Root/screenshots/verified.txt") -or !(Test-Path "$Root/screenshots/mode-en.png")){throw "Desktop check failed"}
$cache=if($env:NUGET_PACKAGES){$env:NUGET_PACKAGES}else{"$HOME/.nuget/packages"}
$packages=foreach($d in 'Editor'){
    $deps=Get-Content -Raw "$Root/$d/Animusphere*.deps.json" | ConvertFrom-Json -AsHashtable
    foreach($k in $deps.libraries.Keys){
        if($deps.libraries[$k].type -in 'package','runtimepack'){ $k -replace '^runtimepack\.','' }
    }
}
$packages|Sort-Object -Unique | ForEach-Object {
    $pkg=$_
    $folder=Join-Path $cache $pkg
    if(Test-Path $folder){
        Get-ChildItem $folder -File | Where-Object Name -match 'licen[cs]e|notice|copying|\.nuspec$' | ForEach-Object {
            Copy-Item $_.FullName "$Root/notices/$($pkg.Replace('/','-'))-$($_.Name)"
        }
    }
    $pkg
} | Set-Content "$Root/notices/packages.txt"
$files=Get-ChildItem $Root -Recurse -File | Sort-Object FullName
$files|ForEach-Object {
    (Get-FileHash $_.FullName).Hash.ToLowerInvariant()+'  '+[IO.Path]::GetRelativePath($Root,$_.FullName).Replace('\','/')
} | Set-Content "$Root/SHA256SUMS"
[IO.Compression.ZipFile]::CreateFromDirectory($Root,"$Root.zip")
(Get-FileHash "$Root.zip").Hash.ToLowerInvariant() | Set-Content "$Root.zip.sha256"
