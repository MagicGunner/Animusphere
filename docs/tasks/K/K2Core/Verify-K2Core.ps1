param(
    [Parameter(Mandatory)][string]$NativeDirectory,
    [string]$OutputDirectory = (Join-Path ([IO.Path]::GetTempPath()) ("Animusphere-K2-" + [guid]::NewGuid()))
)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '../../../..')).Path
$nativeSource = (Resolve-Path -LiteralPath $NativeDirectory).Path
if (Test-Path -LiteralPath $OutputDirectory) { throw 'Use a new evidence directory to preserve previous observations.' }
$output = [IO.Directory]::CreateDirectory($OutputDirectory).FullName
Write-Output "Evidence $output"
Push-Location $repo
try {
    function Invoke-Recorded([string]$File, [string[]]$Arguments) {
        & $File @Arguments
        $code = $LASTEXITCODE
        [pscustomobject]@{ command=$File; arguments=$Arguments; exitCode=$code } |
            ConvertTo-Json -Compress | Add-Content -Encoding utf8 (Join-Path $output 'commands.jsonl')
        if ($code -ne 0) { throw "$File exited with $code" }
    }
    Invoke-Recorded git @('rev-parse','HEAD')
    Invoke-Recorded dotnet @('--version')
    Invoke-Recorded dotnet @('restore','Animusphere.slnx','--locked-mode')
    Invoke-Recorded dotnet @('build','Animusphere.slnx','-c','Release','--no-restore')
    Invoke-Recorded dotnet @('test','Animusphere.slnx','-c','Release','--no-build','--logger','trx;LogFileName=K2-Core.trx','--results-directory',$output)
    $bin = Join-Path $repo 'src/Animusphere.Desktop/bin/Release/net10.0'
    $deploy = [IO.Directory]::CreateDirectory((Join-Path $bin 'native/win-x64')).FullName
    $dll = Join-Path $nativeSource 'animusphere_g3_abi_v1.dll'
    $expected = 'c77ed74d1dba7be55c6f51ecf8dffb6156a9c3f9792ab4422a3efdbbf3793c50'
    if ((Get-FileHash -LiteralPath $dll).Hash -ne $expected) { throw 'Frozen native binary SHA-256 mismatch.' }
    Copy-Item -LiteralPath $dll,(Join-Path $nativeSource 'native-manifest.json') -Destination $deploy
    $exe = Join-Path $bin 'Animusphere.Desktop.exe'
    foreach ($check in 'verify-b-production','verify-k2-core') {
        $argsText = "--$check `"$(Join-Path $output $check)`""
        $p = Start-Process -FilePath $exe -ArgumentList $argsText -WindowStyle Hidden -PassThru -Wait
        [pscustomobject]@{ command='Animusphere.Desktop.exe'; arguments=$argsText; exitCode=$p.ExitCode } |
            ConvertTo-Json -Compress | Add-Content -Encoding utf8 (Join-Path $output 'commands.jsonl')
        if ($p.ExitCode -ne 0) { throw "$check exited with $($p.ExitCode)" }
    }
    $scriptDir = $PSScriptRoot.Replace("'","''")
    $outputArg = $output.Replace("'","''")
    Invoke-Recorded matlab @('-batch',"addpath('$scriptDir'); compare_reference(fullfile('$outputArg','verify-k2-core'),fullfile('$outputArg','comparison'))")
} finally {
    Pop-Location
}
