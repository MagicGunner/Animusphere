param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [Parameter(Mandatory)][string]$NativeDirectory,
    [string]$UpstreamRepository = 'D:/00-Code/cufsm-git'
)
$ErrorActionPreference = 'Stop'
if (Test-Path -LiteralPath $OutputDirectory) { throw 'Use a fresh evidence directory.' }
$out = [IO.Directory]::CreateDirectory($OutputDirectory).FullName
$repo = (Resolve-Path (Join-Path $PSScriptRoot '../../../..')).Path
$pin = 'ab449cef8d05bb489df591d2e5b4e74571a793f5'
function Run($command, [string[]]$arguments) {
    & $command @arguments
    $code = $LASTEXITCODE
    [pscustomobject]@{ command=$command; arguments=$arguments; exitCode=$code } |
        ConvertTo-Json -Compress | Add-Content "$out/commands.jsonl"
    if ($code -ne 0) { throw "$command exited $code" }
}
function MatlabPath($p) { $p.Replace('\','/').Replace("'","''") }
Push-Location $repo
try {
    Run git @('rev-parse','HEAD')
    Run dotnet @('--version')
    Run dotnet @('restore','Animusphere.slnx','--locked-mode')
    Run dotnet @('build','Animusphere.slnx','-c','Release','--no-restore')
    Run dotnet @('test','Animusphere.slnx','-c','Release','--no-build','--results-directory',$out,'--logger','trx;LogFileName=R33.trx')
    Run git @('-C',$UpstreamRepository,'archive','--format=zip',"--output=$out/upstream.zip",$pin)
    Expand-Archive -LiteralPath "$out/upstream.zip" -DestinationPath "$out/frozen"
    foreach ($line in Get-Content "$PSScriptRoot/UPSTREAM-SHA256") {
        $expected, $relative = $line -split '  ',2
        if ((Get-FileHash (Join-Path "$out/frozen" $relative)).Hash -ne $expected) {
            throw "Upstream digest mismatch for $relative"
        }
    }
    $m = MatlabPath $out
    $scripts = MatlabPath $PSScriptRoot
    Run matlab @('-batch',"addpath('$scripts'); export_reference('$m/frozen','$m/reference')")
    $hostDir = Join-Path $out 'host'
    Run dotnet @('build','src/Animusphere.Desktop','-c','Release','--no-restore',
        '-p:IntermediateOutputPath=obj/R33Host/',"-p:CustomAfterMicrosoftCommonTargets=$PSScriptRoot/Check.targets",'-o',$hostDir)
    $dto = [IO.Directory]::CreateDirectory("$hostDir/native/win-x64").FullName
    $dll = Join-Path $NativeDirectory 'animusphere_g3_abi_v1.dll'
    $manifest = Join-Path $NativeDirectory 'native-manifest.json'
    if ((Get-FileHash $dll).Hash -ne 'c77ed74d1dba7be55c6f51ecf8dffb6156a9c3f9792ab4422a3efdbbf3793c50' -or
        (Get-FileHash $manifest).Hash -ne '01576af2556212cb42acfc3b3e64e2d7c54f2f5f504df312c4562d3f67f4c1f5') { throw 'Frozen native digest mismatch.' }
    Copy-Item -LiteralPath $dll,$manifest -Destination $dto
    $argv = @("$PSScriptRoot/reference","$out/actual.json")
    $p = Start-Process -FilePath "$hostDir/Animusphere.Desktop.exe" -ArgumentList ($argv | ForEach-Object { '"' + $_ + '"' }) -WindowStyle Hidden -Wait -PassThru -RedirectStandardError "$out/host.err"
    [pscustomobject]@{command='Animusphere.Desktop.exe';arguments=$argv;exitCode=$p.ExitCode} | ConvertTo-Json -Compress | Add-Content "$out/commands.jsonl"
    if ($p.ExitCode -ne 0) { throw (Get-Content -Raw "$out/host.err") }
    Run matlab @('-batch',"addpath('$scripts'); compare_actual('$m/frozen','$m/actual.json','$m/reference','$m/same-vector.json')")
} finally { Pop-Location }
