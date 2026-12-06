# Run from the N2-PRE checkout. All regenerated evidence goes to a fresh temp tree.
param(
    [Parameter(Mandatory)][string]$Python,
    [string]$Archive = 'D:/00-Code/Animusphere-Evidence/G2/8ce38ef',
    [string]$CufsmRoot = 'D:/00-Code/cufsm-git'
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$env:OPENBLAS_NUM_THREADS = '1'
$env:PYTHONUTF8 = '1'
$env:PYTHONDONTWRITEBYTECODE = '1'
$t = 'aaf7ec3584cbba1ca1074bc106249eced41533ae'
if ((git rev-parse 'refs/tags/alpha2-plan-base^{commit}') -ne $t) { throw 'Wrong tag' }
git diff --exit-code $t -- . ':(exclude)tests/Animusphere.Cufsm.Tests/N2-PRE' ':(exclude)docs/tasks/N2-PRE' ':(exclude)benchmarks/reports/N2-PRE'
$work = Join-Path ([IO.Path]::GetTempPath()) ('N2PRE-' + [guid]::NewGuid())
New-Item -Type Directory $work | Out-Null
Write-Host "Replay at $work"
$out = Join-Path $work 'results'
$env:N2_WORK = $work
$env:N2_ARCHIVE = (Resolve-Path $Archive).Path
$env:N2_SCRIPTS = $PSScriptRoot
pwsh -NoProfile -File benchmarks/matlab/CR/run_cr_export.ps1 -CufsmRoot $CufsmRoot -SkipAuxiliarySciPy -KeepWorkDir -OutputDir "$work/cr" -WorkDir "$work/source"
& $Python -B "$PSScriptRoot/common.py" $work $Archive $out
matlab -batch "addpath(getenv('N2_SCRIPTS'));capture(getenv('N2_WORK'),getenv('N2_ARCHIVE'));addpath(getenv('N2_SCRIPTS'));rotation(getenv('N2_WORK'))"
New-Item -Type Directory "$work/j" | Out-Null
git archive --output="$work/j.tar" $t
tar -xf "$work/j.tar" -C "$work/j"
Push-Location "$work/j"
try {
    dotnet restore Animusphere.slnx --locked-mode
    & $Python -B -c "import runpy,shutil;shutil.copytree(runpy.run_path('docs/reviews/alpha1/check_j.py')['out'],'../probe')"
} finally { Pop-Location }
foreach ($check in 'compression','r40','bending','classification') {
    & $Python -B "$PSScriptRoot/$check.py" $work $Archive $out
    Write-Host "Completed $check"
}
Write-Host "N2-PRE evidence at $out"
