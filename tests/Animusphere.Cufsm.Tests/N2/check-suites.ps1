param($RepoRoot,$Work,$NativeDir,$FaultDll,$Archive)
$ErrorActionPreference='Stop'
Set-Location $RepoRoot
$project='experiments/G3/src/Animusphere.Experiments.G3/Animusphere.Experiments.G3.csproj'
New-Item -ItemType Directory $Work | Out-Null
function Check([string]$name,[string[]]$argv){
  & dotnet @argv *> "$Work/$name.log"
  $rc=$LASTEXITCODE
  @{name=$name;exe='dotnet';args=$argv;exit=$rc} | ConvertTo-Json -Compress | Add-Content "$Work/commands.jsonl"
  if($rc -ne 0){throw "$name exit $rc"}
}
Check 'release' @('test','Animusphere.slnx','-c','Release','--no-build','--logger','trx;LogFileName=n2.trx','--results-directory',"$Work/trx")
Check 'abi' @('run','--project',$project,'-c','Release','--no-build','--','verify-abi','--native-dir',$NativeDir,'--fault-dll',$FaultDll,'--out',"$Work/abi")
Check 'boundary' @('run','--project',$project,'-c','Release','--no-build','--','verify-g3r','--native-dir',$NativeDir,'--repo-root',$RepoRoot,'--g2-archive',$Archive,'--out',"$Work/gaps")
$trx=[xml](Get-Content "$Work/trx/n2.trx" -Raw)
$results=@($trx.TestRun.Results.UnitTestResult)
if($results.Count -ne 292 -or @($results | Where-Object outcome -ne 'Passed').Count -ne 0){throw 'Release results'}
foreach($entry in @(@('abi/abi_and_counterexamples.json',33),@('gaps/g3r_boundary_suite.json',11))){
  $data=Get-Content (Join-Path $Work $entry[0]) -Raw | ConvertFrom-Json
  if($data.cases.Count -ne $entry[1] -or @($data.cases.Id | Sort-Object -Unique).Count -ne $entry[1] -or @($data.cases | Where-Object passed -ne $true).Count -ne 0){throw $entry[0]}
}
