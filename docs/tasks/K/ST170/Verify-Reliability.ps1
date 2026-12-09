#requires -Version 7
param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$History='D:/00-Code/Animusphere-Evidence/K2-ST170/3ab1fd7-core-run1',
    [string]$Upstream='D:/00-Code/cufsm-git'
)
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$true
if([IO.Path]::GetPathRoot([IO.Path]::GetFullPath($OutputDirectory)) -ne 'D:\'){throw 'Use the D drive for numerical evidence.'}
if(Test-Path -LiteralPath $OutputDirectory){throw 'Use a new evidence directory.'}
$out=(New-Item -ItemType Directory $OutputDirectory).FullName
$env:TEMP=(New-Item -ItemType Directory "$out/temp").FullName
$env:TMP=$env:TEMP
$env:DOTNET_ROOT='D:/00-Code/Animusphere-Toolchain/dotnet'
$env:PATH="$env:DOTNET_ROOT;$env:PATH"
$repo=(Resolve-Path (Join-Path $PSScriptRoot '../../../..')).Path
Start-Transcript "$out/replay.log"
try {
    git -C $repo rev-parse HEAD
    git -C $repo archive --format=zip "--output=$out/source.zip" HEAD
    Expand-Archive "$out/source.zip" "$out/source"
    git -C $Upstream archive --format=zip "--output=$out/upstream.zip" ab449cef8d05bb489df591d2e5b4e74571a793f5
    Expand-Archive "$out/upstream.zip" "$out/upstream"
    Push-Location "$out/source"
    try {
        if((dotnet --version) -ne '10.0.116'){throw 'Locked SDK required.'}
        $doc=(Resolve-Path docs/tasks/K/ST170).Path
        dotnet restore Animusphere.slnx --locked-mode
        dotnet build src/Animusphere.Desktop -c Release --no-restore "-p:CustomAfterMicrosoftCommonTargets=$doc/Check.targets" -o "$out/host"
    } finally {Pop-Location}
    $native="$History/host5/native/win-x64"
    if((Get-FileHash "$native/animusphere_g3_abi_v1.dll").Hash -ne 'c77ed74d1dba7be55c6f51ecf8dffb6156a9c3f9792ab4422a3efdbbf3793c50'){throw 'DLL identity mismatch'}
    New-Item -ItemType Directory "$out/host/native/win-x64","$out/final" | Out-Null
    Copy-Item "$native/animusphere_g3_abi_v1.dll","$native/native-manifest.json" "$out/host/native/win-x64/"
    function RunHost([string]$folder,[string[]]$options) {
        $argv=@("$out/$folder")+$options | ForEach-Object {'"'+$_+'"'}
        $p=Start-Process "$out/host/Animusphere.Desktop.exe" -ArgumentList $argv -Wait -PassThru -WindowStyle Hidden
        if($p.ExitCode){throw "Host $options exit $($p.ExitCode)"}
    }
    RunHost baseline @('trace')
    RunHost historical-traces @('matrix-trace',"$History/actual")
    python "$doc/compare_reliability.py" $History $out baseline
    $m=$out.Replace('\','/').Replace("'","''")
    $h=$History.Replace('\','/').Replace("'","''")
    $d=$doc.Replace('\','/').Replace("'","''")
    matlab -batch "addpath('$d'); reference('$m/upstream','$m/reference',1:5); reference('$m/upstream','$m/reference',1,2,true); reference('$m/upstream','$m/straight-only',3,4); reference('$m/upstream','$m/corner-only',2,6); allocation_check('$m'); convergence('$m/reference','$m/final',5)"
    foreach($suite in 'mixed','pure','fixed-thickness','fine','guards','witness'){RunHost actual @($suite)}
    RunHost actual @('initial',(Get-Content "$out/reference/critical-N.txt" -Raw).Trim())
    RunHost minimum/actual @('mesh-minimum')
    New-Item -ItemType Directory "$out/minimum/reference" | Out-Null
    Get-ChildItem "$out/minimum/actual/*.json" | ForEach-Object {
        Copy-Item "$out/reference/$($_.BaseName).mat" "$out/minimum/reference/"
    }
    matlab -batch "addpath('$d'); audit('$m/minimum','$m/minimum/final')"
    RunHost prefix-replay @('prefix-replay',"$out/actual","$History/actual")
    RunHost historical-stages @('stages',"$History/actual")
    RunHost stage-vectors @('stages',"$out/actual")
    RunHost editor @('editor')
    RunHost editor @('reopen')
    matlab -batch "addpath('$d'); audit('$m','$m/final'); raw_reference('$m'); reliability_diagnostics('$m','$h'); prefix_residuals('$m')"
    python "$doc/compare_reliability.py" $History $out actual
    python "$doc/summarize_reliability.py" $out
    python "$doc/check_evidence.py" $out --reliability
} finally {Stop-Transcript}
