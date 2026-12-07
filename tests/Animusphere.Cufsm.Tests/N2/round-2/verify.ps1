param([Parameter(Mandatory)]$RepoRoot,[Parameter(Mandatory)]$Work,[Parameter(Mandatory)]$NativeDir,[Parameter(Mandatory)]$FaultDll,[Parameter(Mandatory)]$Archive,[Parameter(Mandatory)]$PythonExe)
$ErrorActionPreference='Stop'
Set-Location $RepoRoot
$env:OPENBLAS_NUM_THREADS='1'
$env:OMP_NUM_THREADS='1'
$env:PYTHONDONTWRITEBYTECODE='1'
$base=Split-Path $PSScriptRoot
function Run($name,$exe,[object[]]$argv){
    & $exe @argv *> "$Work/$name.log"
    $rc=$LASTEXITCODE
    [ordered]@{name=$name;exe=$exe;args=$argv;exit=$rc} | ConvertTo-Json -Compress | Add-Content "$Work/independent.jsonl"
    if ($rc -ne 0){throw "$name exit $rc"}
}
# Reuse first-round ABI and TRX checks. Only the signed boundary-suite count changed.
$original=Get-Content "$base/check-suites.ps1" -Raw
$old="gaps/g3r_boundary_suite.json',11"
if (!$original.Contains($old)){throw 'Unexpected suite wrapper'}
$original.Replace($old,"gaps/g3r_boundary_suite.json',16") | Set-Content "$Work/check-suites.ps1"
Run separate pwsh @('-NoProfile','-File',"$Work/check-suites.ps1",$RepoRoot,"$Work/separate",$NativeDir,$FaultDll,$Archive)
$observer=@('-NoProfile','-File',"$base/capture.ps1",'-RepoRoot',$RepoRoot,'-Work',$Work,'-NativeDir',$NativeDir,'-Archive',$Archive)
Run capture pwsh $observer
Run bases pwsh ($observer + '-BasesOnly')
Run resources pwsh ($observer + '-ResourcesOnly')
Run compare $PythonExe @('-B',"$base/compare.py",$RepoRoot,$Work,$Archive,"$Work/pairs.json")
