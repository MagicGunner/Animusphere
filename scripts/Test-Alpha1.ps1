param([Parameter(Mandatory)][string]$Root)
$ErrorActionPreference='Stop'
Set-Location $Root
$env:PATH="$env:SystemRoot\System32;$env:SystemRoot"
$env:DOTNET_ROOT=$env:DOTNET_ROOT_X64="$PWD/no-runtime"
$env:DOTNET_MULTILEVEL_LOOKUP='0'
foreach ($case in @(
    @('Editor/Animusphere.Desktop.exe','--smoke-test'),
    @('Curve/Animusphere.BucklingCurve.Prototype.exe','--screenshots proof/curve'),
    @('Mode/Animusphere.ModePreview3D.App.exe','--ui-verify --out proof --screenshots proof/mode'))) {
    $p=Start-Process -FilePath "$PWD/$($case[0])" -ArgumentList $case[1] -WorkingDirectory $PWD -PassThru -Wait -WindowStyle Hidden
    Write-Output "$($case[0]) exit $($p.ExitCode)"
    if ($p.ExitCode) { throw 'Trial failed' }
}
