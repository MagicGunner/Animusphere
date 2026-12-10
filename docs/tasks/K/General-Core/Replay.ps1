#requires -Version 7
param([Parameter(Mandatory)][string]$Evidence)
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$true
if(Test-Path -LiteralPath $Evidence){throw 'Use a new evidence directory.'}
$out=(New-Item -ItemType Directory -Path $Evidence).FullName.Replace('\','/')
$doc=$PSScriptRoot.Replace('\','/')
$repo=(Resolve-Path "$doc/../../../..").Path
$env:DOTNET_ROOT='D:/00-Code/Animusphere-Toolchain/dotnet'
$env:PATH="$env:DOTNET_ROOT;$env:PATH"
$native='D:/00-Code/Animusphere-Evidence/K2-ST170/3ab1fd7-core-run1/host5/native/win-x64'
Push-Location $repo
Start-Transcript "$out/replay.log"
try {
    git rev-parse HEAD
    git --version
    python --version
    dotnet --version
    if((dotnet --version) -ne '10.0.116'){throw 'SDK mismatch'}
    dotnet restore Animusphere.slnx --locked-mode
    dotnet build Animusphere.slnx -c Release --no-restore
    dotnet test Animusphere.slnx -c Release --no-build --no-restore --logger "trx;LogFileName=release.trx" --results-directory "$out/tests"
    dotnet build src/Animusphere.Desktop -c Release --no-restore "-p:CustomAfterMicrosoftCommonTargets=$doc/Check.targets" -o "$out/host"
    if((Get-FileHash "$native/animusphere_g3_abi_v1.dll").Hash -ne 'c77ed74d1dba7be55c6f51ecf8dffb6156a9c3f9792ab4422a3efdbbf3793c50'){throw 'Frozen backend mismatch'}
    New-Item -ItemType Directory "$out/host/native/win-x64","$out/actual","$out/reference" | Out-Null
    Copy-Item "$native/animusphere_g3_abi_v1.dll","$native/native-manifest.json" "$out/host/native/win-x64/"
    $p=Start-Process "$out/host/Animusphere.Desktop.exe" -ArgumentList @("`"$doc/samples.csv`"","`"$out/actual`"") -Wait -PassThru -WindowStyle Hidden -RedirectStandardError "$out/host-errors.txt"
    if($p.ExitCode){throw "Verification host exited $($p.ExitCode)"}
    New-Item -ItemType Directory "$out/examples" | Out-Null
    foreach($action in 'examples','reopen'){
        $p=Start-Process "$out/host/Animusphere.Desktop.exe" -ArgumentList @($action,"`"$doc/samples.csv`"","`"$out/examples`"") -Wait -PassThru -WindowStyle Hidden -RedirectStandardError "$out/$action-errors.txt"
        if($p.ExitCode){throw "Project $action failed with $($p.ExitCode)"}
    }
    python "$doc/verify_examples.py" "$out" "$doc/samples.csv"
    git -C D:/00-Code/cufsm-git archive --format=zip "--output=$out/upstream.zip" ab449cef8d05bb489df591d2e5b4e74571a793f5
    Expand-Archive "$out/upstream.zip" "$out/upstream"
    matlab -singleCompThread -batch "addpath('$doc');general_reference('$out/upstream','$out','$doc/samples.csv');general_audit('$out','$out/final','$doc/samples.csv');convergence('$out/upstream','$out','$doc/samples.csv');"
    python "$doc/summary.py" "$out"
} finally {Stop-Transcript;Pop-Location}
