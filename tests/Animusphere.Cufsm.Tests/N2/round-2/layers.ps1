param([Parameter(Mandatory)]$RepoRoot,[Parameter(Mandatory)]$Work,[Parameter(Mandatory)]$PythonExe,[Parameter(Mandatory)]$Archive)
$ErrorActionPreference='Stop'
Set-Location $RepoRoot
$base=Split-Path $PSScriptRoot
$env:PYTHONPATH=$base
$env:OPENBLAS_NUM_THREADS='1'
$env:OMP_NUM_THREADS='1'
# Replay exact involution lifting, J-vs-MATLAB, C-R k=8 and all ten gap/control checks.
# The two old defect assertions changed polarity. The index-specific checks live in witness.py.
$source=Get-Content "$base/forensics.py" -Raw
$oldCluster='probe[1]["dimensions"]==[2]'
$oldLeft='assert independent > ft.arb("1e-8")'
if(!$source.Contains($oldCluster) -or !$source.Contains($oldLeft)){throw 'Expected first-round witness code'}
$source.Replace($oldCluster,'probe[1]["dimensions"]==[1,1]').Replace($oldLeft,'assert independent <= ft.arb("1e-8")') | Set-Content "$Work/recheck-layers.py"
& $PythonExe -B "$Work/recheck-layers.py" $RepoRoot $Work $Archive "$Work/layer-witness.json" *> "$Work/layer-witness.log"
$rc=$LASTEXITCODE
$rc > "$Work/layer-witness.exit"
if($rc){exit $rc}
dotnet test Animusphere.slnx -c Release --no-build --filter 'FullyQualifiedName~Tests.J.|FullyQualifiedName~J01ForensicTests|FullyQualifiedName~A01RPrincipalAxis' --logger 'trx;LogFileName=layers.trx' --results-directory "$Work/layer-trx" *> "$Work/layers.log"
$rc=$LASTEXITCODE
$rc > "$Work/layers.exit"
if($rc){exit $rc}
$trx=[xml](Get-Content "$Work/layer-trx/layers.trx" -Raw)
$cases=@($trx.TestRun.Results.UnitTestResult)
if($cases.Count -ne 59 -or @($cases | Where-Object outcome -ne 'Passed').Count){throw 'Layer tests'}
