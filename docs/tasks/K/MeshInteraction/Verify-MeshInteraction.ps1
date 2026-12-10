#requires -Version 7
param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$Upstream = 'D:/00-Code/cufsm-git',
    [string]$Sdk = 'D:/00-Code/Animusphere-Toolchain/dotnet',
    [string]$PreviousRun = 'D:/00-Code/Animusphere-Evidence/K2-ST170/reliability-d4a9dc4-run1'
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
if (Test-Path -LiteralPath $OutputDirectory) { throw 'Choose a new evidence directory.' }
$out = (New-Item -ItemType Directory $OutputDirectory).FullName
$env:DOTNET_ROOT = $Sdk
$env:PATH = "$Sdk;$env:PATH"
Push-Location (Resolve-Path "$PSScriptRoot/../../../..")
try {
    Start-Transcript "$out/commands.log"
    git rev-parse HEAD
    git status --short --branch
    git --version
    $PSVersionTable.PSVersion
    [Runtime.InteropServices.RuntimeInformation]::OSDescription
    if ((dotnet --version) -ne '10.0.116') { throw 'Locked SDK required.' }
    dotnet restore Animusphere.slnx --locked-mode
    dotnet build Animusphere.slnx -c Release --no-restore
    dotnet test Animusphere.slnx -c Release --no-build
    dotnet build src/Animusphere.Desktop -c Release --no-restore "-p:IntermediateOutputPath=obj/MeshInteraction/" "-p:CustomAfterMicrosoftCommonTargets=$PSScriptRoot/Check.targets" -o "$out/host"

    $native = "$PreviousRun/win-x64/Editor/native/win-x64"
    if ((Get-FileHash "$native/animusphere_g3_abi_v1.dll").Hash -ne 'c77ed74d1dba7be55c6f51ecf8dffb6156a9c3f9792ab4422a3efdbbf3793c50') {
        throw 'Frozen DLL identity mismatch.'
    }
    $dest = New-Item -ItemType Directory "$out/host/native/win-x64" -Force
    Copy-Item "$native/animusphere_g3_abi_v1.dll","$native/native-manifest.json" $dest
    $legacy = "$PreviousRun/editor/trial.animusphere"
    Get-FileHash $legacy
    function RunHost([string[]]$arguments) {
        $quoted = $arguments | ForEach-Object { '"' + $_ + '"' }
        $process = Start-Process "$out/host/Animusphere.Desktop.exe" -ArgumentList $quoted -WindowStyle Hidden -PassThru -Wait
        if ($process.ExitCode) { throw "Host exit $($process.ExitCode): $arguments" }
    }
    RunHost @("$out/legacy", $legacy)
    RunHost @("$out/actual")
    git -C $Upstream archive --format=zip "--output=$out/upstream.zip" ab449cef8d05bb489df591d2e5b4e74571a793f5
    Expand-Archive "$out/upstream.zip" "$out/upstream"
    $m = $out.Replace('\','/').Replace("'","''")
    matlab -batch "disp(version); addpath('docs/tasks/K/MeshInteraction'); mesh_reference('$m/upstream','$m/reference'); mesh_audit('$m')"
} finally {
    Stop-Transcript
    Pop-Location
}
$files = Get-ChildItem -LiteralPath $out -Recurse -File | Sort-Object FullName
$files | ForEach-Object {
    [pscustomobject]@{ Path = [IO.Path]::GetRelativePath($out, $_.FullName); Sha256 = (Get-FileHash -LiteralPath $_.FullName).Hash }
} | ConvertTo-Csv -NoTypeInformation | Set-Content -Encoding utf8 "$out/files.csv"
