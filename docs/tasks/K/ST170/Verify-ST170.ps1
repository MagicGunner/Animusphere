#requires -Version 7
param([Parameter(Mandatory)][string]$OutputDirectory,[Parameter(Mandatory)][string]$NativeDirectory,
    [string]$UpstreamRepository='D:/00-Code/cufsm-git')
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$true
if(Test-Path -LiteralPath $OutputDirectory){throw 'Select a new output directory.'}
$out=[IO.Directory]::CreateDirectory($OutputDirectory).FullName
$repo=(Resolve-Path (Join-Path $PSScriptRoot '../../../..')).Path
function HostRun([string]$target,[string[]]$arguments){
    $argv=@($target)+$arguments | ForEach-Object {'"'+$_+'"'}
    $p=Start-Process "$out/host/Animusphere.Desktop.exe" -ArgumentList $argv -WindowStyle Hidden -Wait -PassThru
    if($p.ExitCode){throw "Host $arguments exited $($p.ExitCode)"}
}
function MPath([string]$path){$path.Replace('\','/').Replace("'","''")}
Push-Location $repo
try{
    Start-Transcript "$out/replay.log"
    git rev-parse HEAD
    dotnet --version
    dotnet restore Animusphere.slnx --locked-mode
    dotnet build Animusphere.slnx -c Release --no-restore
    dotnet test Animusphere.slnx -c Release --no-build
    dotnet build src/Animusphere.Desktop -c Release --no-restore "-p:IntermediateOutputPath=obj/ST170-$([guid]::NewGuid().ToString('N'))/" -p:UseSharedCompilation=false "-p:CustomAfterMicrosoftCommonTargets=$PSScriptRoot/Check.targets" -o "$out/host"
    $dest=New-Item -Type Directory "$out/host/native/win-x64" -Force
    Copy-Item -LiteralPath "$NativeDirectory/animusphere_g3_abi_v1.dll","$NativeDirectory/native-manifest.json" -Destination $dest
    git -C $UpstreamRepository archive --format=zip "--output=$out/upstream.zip" ab449cef8d05bb489df591d2e5b4e74571a793f5
    Expand-Archive -LiteralPath "$out/upstream.zip" -DestinationPath "$out/upstream"
    $m=MPath $out
    $helper=MPath $PSScriptRoot
    matlab -batch "addpath('$helper'); reference('$m/upstream','$m/reference')"
    HostRun "$out/actual" @('pure')
    HostRun "$out/actual" @('mixed')
    HostRun "$out/actual" @('initial',(Get-Content "$out/reference/critical-N.txt" -Raw).Trim())
    HostRun "$out/actual" @('guards')
    HostRun "$out/actual" @('witness')
    HostRun "$out/editor" @('editor')
    HostRun "$out/editor" @('reopen')
    matlab -batch "addpath('$helper'); audit('$m','$m/final'); convergence('$m/reference','$m/final'); raw_reference('$m')"
    python "$PSScriptRoot/check_evidence.py" $out
}finally{Stop-Transcript;Pop-Location}
