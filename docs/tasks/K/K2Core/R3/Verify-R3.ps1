param([Parameter(Mandatory)][string]$OutputDirectory, [Parameter(Mandatory)][string]$NativeDirectory,
    [string]$UpstreamRepository='D:/00-Code/cufsm-git')
$ErrorActionPreference='Stop'
if (Test-Path -LiteralPath $OutputDirectory) {throw 'Choose a new evidence directory.'}
$out=[IO.Directory]::CreateDirectory($OutputDirectory).FullName
$log=Join-Path $out 'commands.jsonl'
$repo=(Resolve-Path (Join-Path $PSScriptRoot '../../../../..')).Path
$native=(Resolve-Path -LiteralPath $NativeDirectory).Path
function Record($file,$arguments,$code) {
    [pscustomobject]@{command=$file;arguments=$arguments;exitCode=$code} | ConvertTo-Json -Compress | Add-Content $log
    if ($code -ne 0) {throw "$file exited with $code"}
}
function Run($file,[string[]]$arguments) {
    & $file @arguments
    Record $file $arguments $LASTEXITCODE
}
function Deploy($bin) {
    $lib=Join-Path $native 'animusphere_g3_abi_v1.dll'
    if ((Get-FileHash $lib).Hash -ne 'c77ed74d1dba7be55c6f51ecf8dffb6156a9c3f9792ab4422a3efdbbf3793c50') {throw 'DLL digest mismatch'}
    $dest=[IO.Directory]::CreateDirectory((Join-Path $bin 'native/win-x64')).FullName
    Copy-Item -LiteralPath $lib,(Join-Path $native 'native-manifest.json') -Destination $dest
}
function HostCheck($bin,[string[]]$arguments) {
    $file=Join-Path $bin 'Animusphere.Desktop.exe'
    $p=Start-Process $file -ArgumentList ($arguments | ForEach-Object {'"'+$_+'"'}) -WindowStyle Hidden -Wait -PassThru
    Record $file $arguments $p.ExitCode
}
Push-Location $repo
try {
    Run git @('rev-parse','HEAD')
    Run dotnet @('--version')
    Run dotnet @('restore','Animusphere.slnx','--locked-mode')
    Run dotnet @('build','Animusphere.slnx','-c','Release','--no-restore','-t:Rebuild')
    Run dotnet @('test','Animusphere.slnx','-c','Release','--no-build','--results-directory',$out,'--logger','trx;LogFileName=R3.trx')
    $bin=Join-Path $repo 'src/Animusphere.Desktop/bin/Release/net10.0'
    Deploy $bin
    foreach ($name in 'verify-b-production','verify-k2-core','verify-k2-r2-core') {
        HostCheck $bin @("--$name",(Join-Path $out $name))
    }
    $hostBin=Join-Path $out 'check-host'
    Run dotnet @('build','src/Animusphere.Desktop','-c','Release','--no-restore',
        '-p:IntermediateOutputPath=obj/R3Verification/',
        "-p:CustomAfterMicrosoftCommonTargets=$PSScriptRoot/Check.targets",'-o',$hostBin)
    Deploy $hostBin
    HostCheck $hostBin @((Join-Path $out 'actual'))
    $pin='ab449cef8d05bb489df591d2e5b4e74571a793f5'
    Run git @('-C',$UpstreamRepository,'archive','--format=zip',"--output=$out/upstream.zip",$pin)
    Expand-Archive -LiteralPath "$out/upstream.zip" -DestinationPath "$out/upstream"
    $m=$out.Replace('\','/').Replace("'","''")
    $helpers=$PSScriptRoot.Replace('\','/').Replace("'","''")
    Run matlab @('-batch',"addpath('$helpers'); compare_r3('$m/upstream','$m/actual','$m/reference')")
} finally {Pop-Location}
