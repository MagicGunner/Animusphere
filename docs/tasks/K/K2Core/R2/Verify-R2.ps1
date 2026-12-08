param(
    [Parameter(Mandatory)][string]$NativeDirectory,
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$UpstreamRepository = 'D:/00-Code/cufsm-git'
)
$ErrorActionPreference = 'Stop'
$repo = (Resolve-Path (Join-Path $PSScriptRoot '../../../../..')).Path
$native = (Resolve-Path -LiteralPath $NativeDirectory).Path
if (Test-Path -LiteralPath $OutputDirectory) { throw 'Choose a new observation directory.' }
$out = [IO.Directory]::CreateDirectory($OutputDirectory).FullName
$log = Join-Path $out 'commands.jsonl'
function Record([string]$file,[string[]]$arguments,[int]$code) {
    [pscustomobject]@{command=$file; arguments=$arguments; exitCode=$code} |
        ConvertTo-Json -Compress | Add-Content -LiteralPath $log -Encoding utf8
    if ($code -ne 0) { throw "$file exited with $code" }
}
function Run([string]$file,[string[]]$arguments) {
    & $file @arguments
    Record $file $arguments $LASTEXITCODE
}
Push-Location $repo
try {
    Run git @('rev-parse','HEAD')
    Run dotnet @('--version')
    Run dotnet @('restore','Animusphere.slnx','--locked-mode')
    Run dotnet @('build','Animusphere.slnx','-c','Release','--no-restore')
    Run dotnet @('test','Animusphere.slnx','-c','Release','--no-build','--logger','trx;LogFileName=R2.trx','--results-directory',$out)

    $bin = Join-Path $repo 'src/Animusphere.Desktop/bin/Release/net10.0'
    $dest = [IO.Directory]::CreateDirectory((Join-Path $bin 'native/win-x64')).FullName
    $dll = Join-Path $native 'animusphere_g3_abi_v1.dll'
    if ((Get-FileHash -LiteralPath $dll).Hash -ne 'c77ed74d1dba7be55c6f51ecf8dffb6156a9c3f9792ab4422a3efdbbf3793c50') {
        throw 'Frozen G3-R DLL digest mismatch.'
    }
    Copy-Item -LiteralPath $dll,(Join-Path $native 'native-manifest.json') -Destination $dest
    foreach ($check in 'verify-b-production','verify-k2-core','verify-k2-r2-core') {
        $dir = Join-Path $out $check
        $proc = Start-Process (Join-Path $bin 'Animusphere.Desktop.exe') -WindowStyle Hidden -PassThru -Wait -ArgumentList "--$check",('"' + $dir + '"')
        Record 'Animusphere.Desktop.exe' @("--$check",$dir) $proc.ExitCode
    }

    $pin = 'ab449cef8d05bb489df591d2e5b4e74571a793f5'
    $archive = Join-Path $out 'upstream.zip'
    Run git @('-C',$UpstreamRepository,'archive','--format=zip',"--output=$archive",$pin)
    Expand-Archive -LiteralPath $archive -DestinationPath (Join-Path $out 'upstream')
    [void][IO.Directory]::CreateDirectory((Join-Path $out 'reference'))
    $m = $out.Replace("'","''").Replace('\','/')
    $helpers = $PSScriptRoot.Replace("'","''").Replace('\','/')
    Run matlab @('-batch',"addpath('$helpers/..'); compare_reference('$m/verify-k2-core','$m/R1')")
    Run matlab @('-batch',"addpath('$helpers'); export_r2('$m/upstream','$m/reference')")
    Run matlab @('-batch',"addpath('$helpers'); compare_r2('$m/reference','$m/verify-k2-r2-core','$m/R2'); refinement_r2('$m/reference','$m/R2')")
} finally {
    Pop-Location
}
