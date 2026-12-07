#requires -Version 7
param([Parameter(Mandatory)][string]$Package,[Parameter(Mandatory)][string]$Evidence)
$ErrorActionPreference='Stop'
$Package=[IO.Path]::GetFullPath($Package)
$Evidence=[IO.Path]::GetFullPath($Evidence)
if(Test-Path -LiteralPath $Evidence){throw 'Use a fresh evidence directory'}
if($Evidence.StartsWith($Package+'\',[StringComparison]::OrdinalIgnoreCase) -or $Package -eq $Evidence){throw 'Keep output outside the package'}
New-Item -ItemType Directory $Evidence | Out-Null
$editor=Join-Path $Evidence 'Editor'
Copy-Item -Recurse -LiteralPath "$Package/Editor" -Destination $editor
$native="$editor/native/win-x64"
$source="$Package/Editor/native/win-x64"
$dll='animusphere_g3_abi_v1.dll'
$manifest='native-manifest.json'
$exe="$editor/Animusphere.Desktop.exe"

function Test-Refusal([string]$Case,[string]$Expected){
    $target=Join-Path $Evidence $Case
    $argv=@('--verify-b-deployment-refusal',('"'+$target+'"'),$Expected)
    $process=Start-Process -FilePath $exe -ArgumentList $argv -WorkingDirectory $Evidence -Wait -PassThru -WindowStyle Hidden
    [ordered]@{case=$Case;expected=$Expected;exe=$exe;args=$argv;exit=$process.ExitCode} |
        ConvertTo-Json -Compress | Add-Content "$Evidence/commands.jsonl"
    if($process.ExitCode -or !(Test-Path -LiteralPath "$target/b-product-check.json")){throw "Deployment refusal failed: $Case"}
}

Rename-Item -LiteralPath "$native/$dll" -NewName 'temporarily-missing.dll'
Test-Refusal missing G3_PACKAGE_INCOMPLETE
Rename-Item -LiteralPath "$native/temporarily-missing.dll" -NewName $dll
$original=Get-Content -Raw "$source/$manifest"
($original -replace '0x00010000','0x00020000') | Set-Content "$native/$manifest"
Test-Refusal wrong-abi G3_PACKAGE_ABI
($original -replace 'x86_64','x86') | Set-Content "$native/$manifest"
Test-Refusal wrong-manifest-architecture G3_PACKAGE_RID
Copy-Item -LiteralPath "$source/$manifest" -Destination "$native/$manifest" -Force
$bytes=[IO.File]::ReadAllBytes("$source/$dll")
$bytes[-1]=$bytes[-1] -bxor 1
[IO.File]::WriteAllBytes("$native/$dll",$bytes)
Test-Refusal tampered G3_PACKAGE_SHA256
$x86=Join-Path $env:WINDIR 'SysWOW64/kernel32.dll'
Copy-Item -LiteralPath $x86 -Destination "$native/$dll" -Force
Test-Refusal replaced-with-x86-binary G3_PACKAGE_SHA256
$fault='D:/00-Code/Animusphere-Evidence/N2/73c06ce-round-4-win-x64-32dfc4ff/signed-native/native-fault/win-x64/animusphere_g3_abi_fault_fixture.dll'
if((Get-FileHash -LiteralPath $fault).Hash -ne '4b085a9889196989fd82251867869b0924b201421b0cd95e71fda695b497f40b'){throw 'Unexpected test fault DLL'}
Copy-Item -LiteralPath $fault -Destination "$native/$dll" -Force
Test-Refusal replaced-with-fault-fixture G3_PACKAGE_SHA256
Copy-Item -LiteralPath "$source/$dll" -Destination "$native/$dll" -Force

$exe="$Package/Editor/Animusphere.Desktop.exe"
$p=Start-Process -FilePath $exe -WorkingDirectory $Package -WindowStyle Hidden -PassThru
try {
    if(!$p.WaitForInputIdle(12000)){throw 'Desktop startup timed out'}
    $watch=[Diagnostics.Stopwatch]::StartNew()
    do {
        $p.Refresh()
        if($p.HasExited){throw "Desktop exited $($p.ExitCode)"}
        if($p.MainWindowHandle -ne 0){break}
        Start-Sleep -Milliseconds 200
    }while($watch.ElapsedMilliseconds -lt 12000)
    if($p.MainWindowHandle -eq 0){throw 'No desktop window'}
    $title=$p.MainWindowTitle
    if(!$p.CloseMainWindow() -or !$p.WaitForExit(12000)){throw 'Desktop shutdown timed out'}
    [ordered]@{exe=$exe;pid=$p.Id;title=$title;exit=$p.ExitCode} |
        ConvertTo-Json | Set-Content "$Evidence/normal-launch.json"
    if($p.ExitCode){throw "Desktop exit $($p.ExitCode)"}
} finally {$p.Dispose()}
