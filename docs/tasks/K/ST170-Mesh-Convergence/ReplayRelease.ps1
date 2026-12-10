#requires -Version 7
param([Parameter(Mandatory)][string]$EvidenceRoot,
      [Parameter(Mandatory)][string]$Output)
$ErrorActionPreference = 'Stop'
if (Test-Path -LiteralPath $Output) { throw 'Choose a fresh output directory.' }
$out = (New-Item -ItemType Directory -Path $Output).FullName
New-Item -ItemType Directory (Join-Path $out 'actual'),(Join-Path $out 'reference') | Out-Null
$original = (Resolve-Path (Join-Path $EvidenceRoot 'run-01')).Path
$manifest = Join-Path $PSScriptRoot 'release-cases.csv'
$env:DOTNET_ROOT = 'D:/00-Code/Animusphere-Toolchain/dotnet'
$exe = Join-Path $original 'host/Animusphere.Desktop.exe'
$process = Start-Process -FilePath $exe -ArgumentList @("`"$manifest`"", "`"$out/actual`"", 'M') -WorkingDirectory $out -WindowStyle Hidden -PassThru -Wait
if ($process.ExitCode -ne 0) { throw "Release host exited $($process.ExitCode)" }
$paths = @($PSScriptRoot,$original,$out,$manifest) | ForEach-Object { $_.Replace("'","''") }
matlab -wait -singleCompThread -batch "addpath('$($paths[0])/../ST170-Parametric');parametric_reference('$($paths[1])/upstream','$($paths[2])','$($paths[3])','M');addpath('$($paths[0])/../ST170');audit('$($paths[2])','$($paths[2])/report')"
if ($LASTEXITCODE -ne 0) { throw "CUFSM audit exited $LASTEXITCODE" }
$points = @(Import-Csv (Join-Path $out 'report/points.csv'))
if ($points.Count -ne 4 -or @($points | Where-Object { $_.status -ne 'Passed' -or $_.order -ne 240 }).Count) {
    throw "Release regression failed. See $out/report/points.csv"
}
