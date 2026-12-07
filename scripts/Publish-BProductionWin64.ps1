#requires -Version 7
param([Parameter(Mandatory)][string]$Output,[Parameter(Mandatory)][string]$Evidence,[string]$Revision='HEAD')
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$false
$repo=Split-Path $PSScriptRoot
$sha=git -C $repo rev-parse --verify "$Revision^{commit}"
if($LASTEXITCODE){throw 'Invalid source revision'}
$Output=[IO.Path]::GetFullPath($Output)
$Evidence=[IO.Path]::GetFullPath($Evidence)
foreach($target in $Output,$Evidence){
    if(Test-Path -LiteralPath $target){throw "Use a new directory: $target"}
}
if($Evidence.StartsWith($Output+'\',[StringComparison]::OrdinalIgnoreCase) -or
   $Output.StartsWith($Evidence+'\',[StringComparison]::OrdinalIgnoreCase) -or $Output -eq $Evidence){throw 'Package and evidence must be separate'}
New-Item -ItemType Directory -Path $Output,$Evidence | Out-Null
function Record([string]$Name,[string]$Exe,[string[]]$Argv,[int]$Code){
    [ordered]@{name=$Name;cwd=$PWD.Path;exe=$Exe;args=$Argv;exit=$Code} |
        ConvertTo-Json -Compress | Add-Content "$Evidence/commands.jsonl"
    if($Code){throw "$Name exit $Code. See $Evidence"}
}
function Invoke-Step([string]$Name,[string]$Exe,[string[]]$Argv){
    & $Exe @Argv *> "$Evidence/$Name.log"
    Record $Name $Exe $Argv $LASTEXITCODE
}
$stage=(New-Item -ItemType Directory -Path (Join-Path ([IO.Path]::GetTempPath()) ('as-b-'+[guid]::NewGuid().ToString('N')))).FullName
Invoke-Step archive git @('-C',$repo,'archive','--format=tar','-o',"$stage/source.tar",$sha)
Invoke-Step extract tar @('-xf',"$stage/source.tar",'-C',$stage)
Push-Location $stage
try {
    Invoke-Step sdk dotnet @('--version')
    Invoke-Step restore dotnet @('restore','Animusphere.slnx','--locked-mode')
    Invoke-Step build dotnet @('build','Animusphere.slnx','-c','Release','--no-restore')
    Invoke-Step test dotnet @('test','Animusphere.slnx','-c','Release','--no-build','--logger','trx;LogFileName=B-Windows.trx','--results-directory',$Evidence)
    $lock='src/Animusphere.Desktop/packages.lock.json'
    $original=(Get-Content -Raw $lock | ConvertFrom-Json -AsHashtable).dependencies
    Invoke-Step publish dotnet @('publish','src/Animusphere.Desktop','-c','Release','-r','win-x64','--self-contained','true',
        '-p:RestoreLockedMode=false',"-p:SourceRevisionId=$sha",'-o',"$Output/Editor")
    $restored=(Get-Content -Raw $lock | ConvertFrom-Json -AsHashtable).dependencies
    foreach($tf in $original.Keys){
        foreach($id in $original[$tf].Keys){
            $expected=$original[$tf][$id].contentHash
            if($expected -and $restored[$tf][$id].contentHash -cne $expected){throw "Package lock drift: $tf/$id"}
        }
    }
    $n2='D:/00-Code/Animusphere-Evidence/N2/73c06ce-round-4-win-x64-32dfc4ff'
    $indexPath="$n2/all-files.csv"
    if((Get-FileHash -LiteralPath $indexPath).Hash -ne '0fd045d88db112278e1d98b47e13cf4d71a5c55210b7c1ea2464e017aa0c891f'){throw 'N2 archive manifest SHA mismatch'}
    $index=Import-Csv -LiteralPath $indexPath
    $nativeOut=(New-Item -ItemType Directory -Path "$Output/Editor/native/win-x64").FullName
    foreach($name in 'animusphere_g3_abi_v1.dll','native-manifest.json'){
        $relative="signed-native/native-out/win-x64/$name"
        $entry=@($index | Where-Object path -eq $relative)
        if($entry.Count -ne 1 -or (Get-FileHash -LiteralPath "$n2/$relative").Hash -ne $entry[0].sha256){throw "N2 native artifact mismatch: $name"}
        Copy-Item -LiteralPath "$n2/$relative" -Destination $nativeOut
    }
    New-Item -ItemType Directory -Path "$Output/notices","$Output/benchmarks/fixtures" | Out-Null
    Copy-Item -LiteralPath 'reference/licenses/CUFSM-MIT.txt' -Destination "$Output/notices"
    Copy-Item 'docs/tasks/G3/notices/*.txt' -Destination "$Output/notices"
    Copy-Item -Recurse -LiteralPath 'benchmarks/fixtures/official_batchcufsm5' -Destination "$Output/benchmarks/fixtures"
    Copy-Item -LiteralPath 'docs/tasks/B/production/START.md' -Destination "$Output/START.md"
    $sha | Set-Content "$Output/SOURCE.txt"
    $deps=(Get-Content -Raw "$Output/Editor/Animusphere.Desktop.deps.json" | ConvertFrom-Json -AsHashtable).libraries
    $cacheLine=dotnet nuget locals global-packages --list
    if($LASTEXITCODE){throw 'Cannot locate NuGet global packages'}
    $cache=($cacheLine -split ': ',2)[1]
    foreach($key in $deps.Keys){
        if($deps[$key].type -notin 'package','runtimepack'){continue}
        $id=($key -replace '^runtimepack\.','').ToLowerInvariant()
        $pkg=Join-Path $cache $id
        if(Test-Path -LiteralPath $pkg){
            Get-ChildItem -LiteralPath $pkg -File | Where-Object Name -Match 'licen[cs]e|notice|copying|\.nuspec$' |
                ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination "$Output/notices/$($id.Replace('/','-'))-$($_.Name)" }
        }
    }
} finally { Pop-Location }

Push-Location $Output
try {
    foreach($run in @(@('--verify-b-production','backend'),@('--verify-product','screenshots'))){
        $exe=Join-Path $Output 'Editor/Animusphere.Desktop.exe'
        $target=Join-Path $Evidence $run[1]
        $argv=@($run[0],('"' + $target + '"'))
        $p=Start-Process -FilePath $exe -WorkingDirectory $Output -ArgumentList $argv -Wait -PassThru -WindowStyle Hidden
        Record $run[1] $exe $argv $p.ExitCode
    }
} finally { Pop-Location }
if(!(Test-Path -LiteralPath "$Evidence/backend/b-product-check.json") -or
   !(Test-Path -LiteralPath "$Evidence/screenshots/verified.txt")){throw 'Missing product evidence'}
Get-ChildItem -LiteralPath $Output -File -Recurse | Sort-Object FullName | ForEach-Object {
    (Get-FileHash -LiteralPath $_.FullName).Hash.ToLowerInvariant() + '  ' +
        [IO.Path]::GetRelativePath($Output,$_.FullName).Replace('\','/')
} | Set-Content "$Output/SHA256SUMS"
Write-Output "Package $Output"
Write-Output "Evidence $Evidence"
