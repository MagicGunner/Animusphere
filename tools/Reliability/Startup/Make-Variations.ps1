using namespace Microsoft.Extensions.DependencyInjection
using namespace Animusphere.Desktop.Workspace
using namespace Animusphere.Desktop.Shell.Settings

# Generate input-only examples in an isolated pwsh 7 (.NET 10) process, without GUI or user settings.
param(
    [string]$DesktopDirectory = "$PSScriptRoot/../../../src/Animusphere.Desktop/bin/Release/net10.0",
    [string]$Destination = "$PSScriptRoot/../../../artifacts/examples"
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$desktop = (Resolve-Path -LiteralPath $DesktopDirectory).Path
foreach ($assembly in 'Microsoft.Extensions.DependencyInjection.Abstractions', 'Microsoft.Extensions.DependencyInjection',
                      'MathNet.Numerics', 'Avalonia.Base', 'Avalonia.Controls', 'Animusphere.Cufsm', 'Animusphere.Desktop') {
    [void][Reflection.Assembly]::LoadFrom((Join-Path $desktop "$assembly.dll"))
}
$isolated = [IO.Path]::GetFullPath("$PSScriptRoot/../../../artifacts/example-checks/$([guid]::NewGuid().ToString('N'))")
$destination = [IO.Directory]::CreateDirectory($Destination).FullName
$ct = [Threading.CancellationToken]::None

function New-ExampleServices {
    $services = [ServiceCollection]::new()
    $prefs = [JsonShellSettingsStore]::new("$isolated/settings.json")
    [void][ServiceCollectionServiceExtensions]::AddSingleton($services, [IShellSettingsStore], $prefs)
    [void][Animusphere.Desktop.Bootstrap.DesktopCompositionRoot]::ConfigureServices($services)
    $version = (Get-Item -LiteralPath "$desktop/Animusphere.Desktop.dll").VersionInfo.ProductVersion
    $options = [Animusphere.Desktop.Storage.ProjectStorageOptions]@{
        RecentFilesDirectory = "$isolated/recent"
        CreatedByVersion = "Animusphere/$version"
    }
    [void][ServiceCollectionServiceExtensions]::AddSingleton($services, $options.GetType(), $options)
    return [ServiceCollectionContainerBuilderExtensions]::BuildServiceProvider($services)
}

# Derived models, independent of saved user projects. Measurements in mm and kN.
function New-Scan([string]$Name,[int]$H,[int]$B,[int]$Lip,[double]$T,[double]$R,[int]$P,[int]$Q,[string]$Load,[double]$N,[bool]$Long=$false) {
    $file = Join-Path $destination "$Name.animusphere"
    if (Test-Path -LiteralPath $file) { throw "Refusing to replace $file" }
    $services = New-ExampleServices
    try {
        $workspace = $services.GetService([IActiveProjectWorkspace])
        $editor = $services.GetService([Animusphere.Desktop.Editor.DesktopEditorViewModel])
        if (!$workspace.NewProjectAsync($Name, $ct).GetAwaiter().GetResult().IsSuccess) { throw $Name }
        $s = $editor.Section
        if ($Lip -gt 0) {
            $editor.SwitchToOpenPresetCommand.Execute($null)
            $s.SelectedPreset = 'LippedChannel'
            $s.SecondaryWidthText = "$B"
            $s.LipLengthText = "$Lip"
        } else {
            $editor.SwitchToClosedPresetCommand.Execute($null)
            $s.SelectedPreset = 'RoundedCornerSquareTube'
        }
        $s.SectionId = $s.SectionName = $editor.CaseId = $Name
        $editor.CaseOrigin = 'Derived'
        $s.PrimaryHeightOrSideText = "$H"
        $s.ThicknessText = "$T"
        $s.CornerRadiusText = "$R"
        $s.StraightSubdivisionsText = "$P"
        $s.CornerSubdivisionsText = "$Q"
        $l = $editor.Loading
        $l.UseK2LoadCaseMode = $true
        $l.SelectedLoadCase = if ($Load -eq 'pure') { 'PureBending' } else { 'CompressionBending' }
        $l.SelectedLoadingPath = if ($Load -eq 'fixed') { 'FixedAxialForce' } else { 'Proportional' }
        $l.SelectedBendingAxis = 'SectionHorizontalX'
        $l.BendingDirection = 1
        $l.ForceUnit = 'Kilonewton'
        $l.MomentUnit = 'KilonewtonMeter'
        $l.K2AxialForceText = "$N"
        $l.K2ReferenceMomentMagnitudeText = '1'
        $mode = $editor.AnalysisMode
        $mode.SelectedAnalysisType = 'SignatureCurve'
        $mode.RequestedModeCountText = '10'
        $mode.LongitudinalTermsText = '1'
        $mode.LogSweepMinText = '40'
        $mode.LogSweepMaxText = if ($Long) { '10000' } else { '6000' }
        $mode.LogSweepPointCountText = if ($Long) { '48' } else { '6' }
        $mode.GenerateLogHalfWavelengths()
        if (!$Long) { $mode.HalfWavelengthsText='40, 120, 300, 750, 2400, 6000' }
        $inputCase = $editor.ValidateAndFreeze().FrozenSnapshot.AnalysisInput
        $order = 4 * $inputCase.Mesh.Nodes.Count
        $expected = if ($Lip -gt 0) { 4*(5*$P+4*$Q+1) } else { 16*($P+$Q) }
        if ($order -ne $expected -or ($Load -eq 'fixed' -and $inputCase.FixedAxialForceN -ne $N*1000)) { throw "$Name unexpected input $order" }
        $save = $workspace.SaveProjectAsync($file,$false,$ct).GetAwaiter().GetResult()
        if (!$save.IsSuccess) { throw "Save failed $Name" }
        "$Name $order"
    } finally { $services.Dispose() }
}

New-Scan C184 210 100 50 2 4 5 5 fixed 10 $true
New-Scan C240 210 100 50 2 4 7 6 fixed 10
New-Scan Cheight 211 100 50 2 4 4 3 fixed 10
New-Scan Cwidth 210 102 50 2 4 4 3 fixed 10
New-Scan Clip 210 100 42 2 4 4 3 fixed 10
New-Scan Ct 210 100 50 2.2 4 4 3 fixed 10
New-Scan Cr 210 100 50 2 6 4 3 fixed 10
New-Scan Cforce 210 100 50 2 4 4 3 fixed 12
New-Scan Cpure 210 100 50 2 4 4 3 pure 0
New-Scan Cprop 210 100 50 2 4 4 3 prop 10
New-Scan Qside 175 0 0 2 4 4 4 pure 0
New-Scan Qt 170 0 0 2.5 4 4 4 pure 0
New-Scan Qr 170 0 0 2 5 4 4 pure 0
New-Scan Qmesh 170 0 0 2 4 5 5 pure 0
New-Scan Q240 170 0 0 2 4 7 8 pure 0
New-Scan Qfixed 170 0 0 2 4 4 4 fixed 10
New-Scan Qprop 170 0 0 2 4 4 4 prop 10
