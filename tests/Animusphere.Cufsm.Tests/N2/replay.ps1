param([Parameter(Mandatory)][string]$Work,[Parameter(Mandatory)][string]$RepoRoot,[Parameter(Mandatory)][string]$NativeDir,[Parameter(Mandatory)][string]$FaultDll,[Parameter(Mandatory)][string]$PythonExe,[string]$Archive='D:/00-Code/Animusphere-Evidence/G2/8ce38ef')
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$true
Set-Location $RepoRoot
$env:PYTHONDONTWRITEBYTECODE='1'
$env:OPENBLAS_NUM_THREADS='1'
$env:OMP_NUM_THREADS='1'
$exe=(Get-Command dotnet.exe).Source
New-Item -ItemType Directory $Work -ErrorAction Stop | Out-Null
function dotnet {
  $argv=@($args)
  & $exe @argv
  $rc=$LASTEXITCODE
  [ordered]@{exe=$exe;args=$argv;exit=$rc} | ConvertTo-Json -Compress | Add-Content "$Work/commands.jsonl"
  if($rc){throw "dotnet exit $rc"}
}
& "$RepoRoot/experiments/G3-R/run_g3r_reproduce.ps1" -WorkDir "$Work/developer" -NativeDir $NativeDir -FaultDll $FaultDll -RepoRoot $RepoRoot -G2Archive $Archive -PythonExe $PythonExe
[ordered]@{exe=$PythonExe;args=@('experiments/G3-R/audit_g3r.py','--repo',$RepoRoot,'--archive',$Archive,'--full-run',"$Work/developer/full_run",'--gaps-run',"$Work/developer/gaps",'--abi-json',"$Work/developer/abi/abi_and_counterexamples.json",'--out-audit-json',"$Work/developer/g3r_independent_audit.json",'--out-gaps-csv',"$Work/developer/g3r_9_gaps_old_vs_new.csv");exit=$LASTEXITCODE} | ConvertTo-Json -Compress | Add-Content "$Work/commands.jsonl"
