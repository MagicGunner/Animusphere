# Requires Windows x64, pwsh 7, locked .NET 10 SDK, MATLAB and archived G3-R deployment files.
param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [Parameter(Mandatory)][string]$NativeDirectory,
    [string]$UpstreamRepository = 'D:/00-Code/cufsm-git'
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
if (Test-Path -LiteralPath $OutputDirectory) { throw 'Choose a fresh evidence directory.' }
$out = [IO.Directory]::CreateDirectory($OutputDirectory).FullName
$native = (Resolve-Path -LiteralPath $NativeDirectory).Path
$source = (Resolve-Path -LiteralPath $UpstreamRepository).Path
$pin = 'ab449cef8d05bb489df591d2e5b4e74571a793f5'
Push-Location "$PSScriptRoot/../.."
try {
    git rev-parse HEAD | Set-Content "$out/source-head.txt"
    git status --short | Set-Content "$out/source-status.txt"
    git -C $source archive --format=zip "--output=$out/upstream.zip" $pin
    Expand-Archive -LiteralPath "$out/upstream.zip" -DestinationPath "$out/upstream"
    dotnet --version
    dotnet restore Animusphere.slnx --locked-mode
    dotnet test tests/Animusphere.Cufsm.Tests -c Release --no-restore --filter FullyQualifiedName~OctagonalAssemblyTests
    dotnet build src/Animusphere.Desktop -c Release --no-restore -p:IntermediateOutputPath=obj/OctagonalHost/ `
        "-p:CustomAfterMicrosoftCommonTargets=$PSScriptRoot/Check.targets" -o "$out/host"
    $dst = [IO.Directory]::CreateDirectory("$out/host/native/win-x64").FullName
    Copy-Item -LiteralPath "$native/native-manifest.json","$native/animusphere_g3_abi_v1.dll" -Destination $dst
    $hostProcess = Start-Process -FilePath "$out/host/Animusphere.Desktop.exe" -ArgumentList "`"$out/observations`"" `
        -WindowStyle Hidden -Wait -PassThru
    if ($hostProcess.ExitCode) { throw "G3 verification failed. See $out/observations/progress.txt." }
    $folder = $out.Replace("'","''").Replace('\','/')
    matlab -wait -singleCompThread -logfile "$out/matlab.log" -batch "addpath(fullfile(pwd,'tools','octagonal'));disp(version); verify_octagonal('$folder')"
    Get-ChildItem -LiteralPath "$out/observations" -File | Get-FileHash | Export-Csv "$out/sha256.csv"
} finally { Pop-Location }
