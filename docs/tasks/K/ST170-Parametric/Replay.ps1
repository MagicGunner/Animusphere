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
function Trial([string[]]$Arguments){
    $argv=$Arguments | ForEach-Object {'"'+$_+'"'}
    $p=Start-Process "$out/host/Animusphere.Desktop.exe" -ArgumentList $argv -Wait -PassThru -WindowStyle Hidden
    Write-Host "$Arguments -> $($p.ExitCode)"
    if($p.ExitCode){throw 'Verification host failed.'}
}
Push-Location $repo
Start-Transcript "$out/replay.log"
try{
    git rev-parse HEAD
    if((dotnet --version) -ne '10.0.116'){throw 'SDK mismatch'}
    dotnet restore Animusphere.slnx --locked-mode
    dotnet build Animusphere.slnx -c Release --no-restore
    dotnet test Animusphere.slnx -c Release --no-build --no-restore
    dotnet build src/Animusphere.Desktop -c Release --no-restore "-p:CustomAfterMicrosoftCommonTargets=$doc/Check.targets" -o "$out/host"
    if((Get-FileHash "$native/animusphere_g3_abi_v1.dll").Hash -ne 'c77ed74d1dba7be55c6f51ecf8dffb6156a9c3f9792ab4422a3efdbbf3793c50'){throw 'Frozen backend mismatch'}
    New-Item -ItemType Directory "$out/host/native/win-x64","$out/example","$out/service" | Out-Null
    Copy-Item "$native/animusphere_g3_abi_v1.dll","$native/native-manifest.json" "$out/host/native/win-x64/"
    git -C D:/00-Code/cufsm-git archive --format=zip "--output=$out/upstream.zip" ab449cef8d05bb489df591d2e5b4e74571a793f5
    Expand-Archive "$out/upstream.zip" "$out/upstream"
    foreach($manifest in 'samples.csv','boundary-samples.csv'){
        $folder=if($manifest -eq 'samples.csv'){$out}else{"$out/boundary"}
        New-Item -ItemType Directory "$folder/actual","$folder/reference","$folder/final","$folder/actual-replay","$folder/all-stages" | Out-Null
        foreach($batch in 'A','B','C'){
            Trial @("$doc/$manifest","$folder/actual",$batch)
            matlab -batch "addpath('$doc');parametric_reference('$out/upstream','$folder','$doc/$manifest','$batch');addpath('$doc/../ST170');audit('$folder','$folder/final');"
            if(Import-Csv "$folder/final/points.csv" | Where-Object status -ne 'Passed'){throw "Same-mesh failure in $batch"}
        }
        foreach($batch in 'A','B','C','guard'){Trial @("$doc/$manifest","$folder/actual-replay",$batch)}
        Trial @('stages',"$folder/all-stages","$folder/actual-replay")
        matlab -singleCompThread -batch "addpath('$doc');parametric_audit('$folder','$doc','$manifest','actual-replay');parametric_stages('$folder','actual-replay');"
    }
    $row=Import-Csv "$out/final/qualified-points.csv" | Where-Object id -eq 'axial-t4-s1-i0'
    $critical=([double]$row.area*[double]$row.refMin).ToString('R',[cultureinfo]::InvariantCulture)
    Trial @('service',"$out/service",$critical)
    python "$doc/verify_service.py" "$out/service"
    Trial @('editor',"$out/example")
    Trial @('reopen',"$out/example")
    matlab -singleCompThread -batch "addpath('$doc');parametric_convergence('$out/upstream','$out/convergence','$doc');parametric_valleys('$out/upstream','$out','$doc');parametric_paths('$out/upstream','$out','$doc');parametric_length_followup('$out/upstream','$out','$doc');"
} finally {Stop-Transcript;Pop-Location}
