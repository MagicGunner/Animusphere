param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [Parameter(Mandatory)][string]$NativeDirectory,
    [Parameter(Mandatory)][string]$HistoricalLongBranch,
    [string]$UpstreamRepository = 'D:/00-Code/cufsm-git'
)
$ErrorActionPreference = 'Stop'
if (Test-Path -LiteralPath $OutputDirectory) { throw 'Choose a fresh local evidence directory.' }
$out = [IO.Directory]::CreateDirectory($OutputDirectory).FullName
$repo = (Resolve-Path (Join-Path $PSScriptRoot '../../../../..')).Path
$pin = 'ab449cef8d05bb489df591d2e5b4e74571a793f5'
$native = (Resolve-Path -LiteralPath $NativeDirectory).Path
$prior = (Resolve-Path -LiteralPath $HistoricalLongBranch).Path
function Record($command, $arguments, $code, $start) {
    [pscustomobject]@{command=$command;arguments=$arguments;exitCode=$code;startUtc=$start;endUtc=[datetime]::UtcNow} |
        ConvertTo-Json -Compress | Add-Content -LiteralPath "$out/commands.jsonl"
    if ($code -ne 0) { throw "$command exited with $code." }
}
function Invoke-Tool($command, [string[]]$arguments) {
    $start = [datetime]::UtcNow
    & $command @arguments
    Record $command $arguments $LASTEXITCODE $start
}
function Invoke-Host($bin, [string[]]$arguments) {
    $start = [datetime]::UtcNow
    $exe = Join-Path $bin 'Animusphere.Desktop.exe'
    $process = Start-Process -FilePath $exe -ArgumentList ($arguments | ForEach-Object { '"' + $_ + '"' }) -WindowStyle Hidden -PassThru -Wait
    Record $exe $arguments $process.ExitCode $start
}
function Deploy($bin) {
    $dst = [IO.Directory]::CreateDirectory((Join-Path $bin 'native/win-x64')).FullName
    Copy-Item -LiteralPath "$native/native-manifest.json","$native/animusphere_g3_abi_v1.dll" -Destination $dst
}
function MatlabPath($path) { $path.Replace('\','/').Replace("'","''") }
Push-Location $repo
try {
    if ((Get-FileHash "$native/native-manifest.json").Hash -ne '01576af2556212cb42acfc3b3e64e2d7c54f2f5f504df312c4562d3f67f4c1f5' -or
        (Get-FileHash "$native/animusphere_g3_abi_v1.dll").Hash -ne 'c77ed74d1dba7be55c6f51ecf8dffb6156a9c3f9792ab4422a3efdbbf3793c50' -or
        (Get-FileHash $prior).Hash -ne 'd17a18a9a77da789e86739cca2e3a85e87d9f2cd227af940e8db273d5fd0e6d6') { throw 'Frozen input digest mismatch.' }
    git rev-parse HEAD | Set-Content "$out/source-head.txt"
    git status --short | Set-Content "$out/source-status.txt"
    Invoke-Tool dotnet @('--version')
    Invoke-Tool dotnet @('restore','Animusphere.slnx','--locked-mode')
    Invoke-Tool dotnet @('build','Animusphere.slnx','-c','Release','--no-restore')
    Invoke-Tool dotnet @('test','Animusphere.slnx','-c','Release','--no-build','--results-directory',$out,'--logger','trx;LogFileName=R32.trx')
    Invoke-Tool dotnet @('build','src/Animusphere.Desktop','-c','Release','--no-restore',
        '-p:IntermediateOutputPath=obj/R32Host/',"-p:CustomAfterMicrosoftCommonTargets=$PSScriptRoot/Check.targets",'-o',"$out/host")
    Deploy "$out/host"
    Invoke-Host "$out/host" @("$out/actual",'baseline')
    Invoke-Tool python @("$PSScriptRoot/verify_results.py",'baseline',$out,$prior)
    foreach ($band in 'bands','valley','witness','torsion') { Invoke-Host "$out/host" @("$out/actual",$band) }
    Invoke-Tool git @('-C',$UpstreamRepository,'archive','--format=zip',"--output=$out/upstream.zip",$pin)
    Expand-Archive -LiteralPath "$out/upstream.zip" -DestinationPath "$out/upstream"
    $m = MatlabPath $out
    $scripts = MatlabPath $PSScriptRoot
    Invoke-Tool matlab @('-batch',"addpath('$scripts'); disp(version); reference_r32('$m/upstream','$m/actual','$m/reference'); audit_r32('$m/actual','$m/reference','$m/audit'); physics_r32('$m/actual','$m/reference','$m/audit'); export_near_r32('$m/actual','$m/reference','$m/audit')")
    Invoke-Tool python @("$PSScriptRoot/refine_near.py","$out/audit")
    Invoke-Tool python @("$PSScriptRoot/verify_results.py",'all',$out,$prior)
    $bin = Join-Path $repo 'src/Animusphere.Desktop/bin/Release/net10.0'
    Deploy $bin
    foreach ($name in 'verify-k2-r3-adaptive','verify-k2-r31') { Invoke-Host $bin @("--$name","$out/$name") }
} finally { Pop-Location }
