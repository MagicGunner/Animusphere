#requires -Version 7
param([Parameter(Mandatory)][string]$Evidence,
      [Parameter(Mandatory)][string]$NativeDirectory,
      [string]$UpstreamRepo='D:/00-Code/cufsm-git')
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$true
if(Test-Path -LiteralPath $Evidence){throw 'Choose a new evidence directory.'}
$out=(New-Item -ItemType Directory -Path $Evidence).FullName.Replace('\','/')
$doc=$PSScriptRoot.Replace('\','/')
$repo=(Resolve-Path "$doc/../../../..").Path
New-Item -ItemType Directory "$out/actual" | Out-Null
Set-Content "$out/paired-member.txt" 'PhysicalMemberMethodVersion 1.2.0-member'
Push-Location $repo
try {
    if ((dotnet --version) -ne '10.0.116') {throw 'SDK mismatch'}
    dotnet restore Animusphere.slnx --locked-mode
    dotnet build Animusphere.slnx -c Release --no-restore
    dotnet test Animusphere.slnx -c Release --no-build --no-restore
    dotnet build src/Animusphere.Desktop -c Release --no-restore "-p:CustomAfterMicrosoftCommonTargets=$doc/Check.targets" -o "$out/host"
    & "$doc/GuardChecks.ps1" -HostDirectory "$out/host" -Evidence $out -NativeDirectory $NativeDirectory
    $p=Start-Process "$out/host/Animusphere.Desktop.exe" -ArgumentList @("`"$doc/cases.csv`"","`"$out/actual`"") -WindowStyle Hidden -Wait -PassThru -RedirectStandardError "$out/host-errors.txt"
    if ($p.ExitCode){throw "Verification host exited $($p.ExitCode)"}
    New-Item -ItemType Directory "$out/supplement/actual" | Out-Null
    Copy-Item "$out/paired-member.txt" "$out/supplement/paired-member.txt"
    $p=Start-Process "$out/host/Animusphere.Desktop.exe" -ArgumentList @("`"$doc/supplement.csv`"","`"$out/supplement/actual`"") -WindowStyle Hidden -Wait -PassThru
    if ($p.ExitCode){throw "Supplement exited $($p.ExitCode)"}
    foreach ($action in 'save','reopen') {
        $p=Start-Process "$out/host/Animusphere.Desktop.exe" -ArgumentList @($action,"`"$out`"") -WindowStyle Hidden -Wait -PassThru
        if ($p.ExitCode){throw "Project $action exited $($p.ExitCode)"}
    }
    git -C $UpstreamRepo archive --format=zip "--output=$out/upstream.zip" ab449cef8d05bb489df591d2e5b4e74571a793f5
    Expand-Archive "$out/upstream.zip" "$out/upstream"
    matlab -singleCompThread -batch "addpath('$doc');audit('$out/upstream','$out','$doc/cases.csv');audit('$out/upstream','$out/supplement','$doc/supplement.csv')"
    & "$doc/IndexEvidence.ps1" -Evidence $out
} finally {Pop-Location}
