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

function New-AnalysisExample([string]$Name, [int]$Order, [int]$Count, [int]$Maximum, [string]$Case='PureCompression') {
    $file = Join-Path $destination "$Name.animusphere"
    if (Test-Path -LiteralPath $file) { throw "Refusing to replace $file" }
    $services = New-ExampleServices
    try {
        $workspace = $services.GetService([IActiveProjectWorkspace])
        $editor = $services.GetService([Animusphere.Desktop.Editor.DesktopEditorViewModel])
        $created = $workspace.NewProjectAsync($Name, $ct).GetAwaiter().GetResult()
        if (!$created.IsSuccess) { throw "Cannot prepare $Name" }
        $section = $editor.Section
        if ($Order -eq 148) {
            $editor.SwitchToOpenPresetCommand.Execute($null)
            $section.SelectedPreset = 'LippedChannel'
            $section.SectionId = 'C'
            $section.SectionName = 'C200x75x20x2.5 R5'
            $section.PrimaryHeightOrSideText = '200'
            $section.SecondaryWidthText = '75'
            $section.LipLengthText = '20'
            $section.ThicknessText = '2.5'
            $section.CornerRadiusText = '5'
            $section.CornerSubdivisionsText = '4'
        } elseif ($Order -eq 84) {
            $editor.SwitchToOpenPresetCommand.Execute($null)
            $section.SelectedPreset = 'LippedChannel'
            $section.SectionId = 'A'
            $section.SectionName = 'C121x81x15.5x1 R0'
            $section.PrimaryHeightOrSideText = '121'
            $section.SecondaryWidthText = '81'
            $section.LipLengthText = '15.5'
            $section.ThicknessText = '1'
            $section.CornerRadiusText = '0'
            $section.CornerSubdivisionsText = '0'
        } else {
            $section.St170ThicknessTenthsText = '40'
            $section.ApplySt170Command.Execute($null)
            $section.PrimaryHeightOrSideText = '170'
            $section.ThicknessText = '4'
            $section.CornerRadiusText = '40'
            $section.SectionId = 'B'
            $section.CornerSubdivisionsText = '8'
        }
        $section.StraightSubdivisionsText = '4'
        $editor.CaseId = $section.SectionId
        $editor.CaseOrigin = 'Derived'
        $editor.Loading.UseK2LoadCaseMode = $true
        $bending = $Case -ne 'PureCompression'
        $editor.Loading.SelectedLoadCase = $Case
        if ($bending) {
            $editor.Loading.SelectedLoadingPath = 'Proportional'
            $editor.Loading.SelectedBendingAxis = 'SectionHorizontalX'
            $editor.Loading.BendingDirection = 1
            $editor.Loading.ForceUnit = 'Kilonewton'
            $editor.Loading.MomentUnit = 'KilonewtonMeter'
            $editor.Loading.K2AxialForceText = '10'
            $editor.Loading.K2ReferenceMomentMagnitudeText = '1'
        }
        $mode = $editor.AnalysisMode
        $mode.SelectedAnalysisType = 'SignatureCurve'
        $mode.RequestedModeCountText = '10'
        $mode.LongitudinalTermsText = '1'
        $mode.LogSweepMinText = '40'
        $mode.LogSweepMaxText = "$Maximum"
        $mode.LogSweepPointCountText = "$Count"
        $mode.GenerateLogHalfWavelengths()
        # Compression uses Benchmark.cs points. Bending uses the editor precision.
        $format = if ($bending) { 'G12' } else { 'R' }
        $lengths = for ($i = 0; $i -lt $Count; $i++) {
            $a = if ($i -eq $Count - 1) { [double]$Maximum } else { 40 * [Math]::Pow($Maximum / 40.0, $i / ($Count - 1)) }
            $a.ToString($format, [Globalization.CultureInfo]::InvariantCulture)
        }
        $mode.HalfWavelengthsText = $lengths -join ', '
        $before = $editor.ValidateAndFreeze()
        if (!$before.FrozenSnapshot) { throw "Cannot freeze $Name. $($before | Out-String)" }
        $saved = $workspace.SaveProjectAsync($file, $false, $ct).GetAwaiter().GetResult()
        if (!$saved.IsSuccess) { throw "Cannot save $Name. $($saved.Diagnostics | Out-String)" }
    } finally { $services.Dispose() }

    $services = New-ExampleServices
    try {
        $workspace = $services.GetService([IActiveProjectWorkspace])
        $opened = $workspace.OpenProjectAsync($file, $ct).GetAwaiter().GetResult()
        if (!$opened.IsSuccess -or $workspace.HasCurrentUsableResult -or $null -ne $workspace.ActiveResult) {
            throw "Expected editable input only. $($opened.Diagnostics | Out-String)"
        }
        $editor = $services.GetService([Animusphere.Desktop.Editor.DesktopEditorViewModel])
        $request = $editor.ValidateAndFreeze().FrozenSnapshot.AnalysisInput
        $admission = $services.GetService([IInternalFsmAnalysisService]).EvaluateAdmission($request)
        if (!$admission.IsAllowed) { throw "$($admission.Code) $($admission.Reason)" }
        $sweep = $request.SignatureSweep
        $a = $sweep.HalfWavelengthsMm
        $load = $request.Loading.CentroidalLoading
        $area = [Animusphere.Cufsm.Section.SectionPropertiesCalculator]::ComputeProperties($request.Mesh).Value.AreaMm2
        if ($request.CaseId -ne $request.Mesh.SectionId -or $request.CaseOrigin -ne 'Derived' -or
            $request.InputHash -ne $before.FrozenSnapshot.AnalysisInput.InputHash -or
            $request.Mesh.Nodes.Count * 4 -ne $Order -or $request.Precision.RequestedModeCount -ne 10 -or
            $sweep.EndCondition -ne 'SimplySupported' -or ($sweep.LongitudinalTerms -join ',') -ne '1' -or
            $a.Count -ne $Count -or $a[0] -ne 40 -or $a[$Count - 1] -ne $Maximum -or
            $load.MomentZMzNmm -or
            ($Case -eq 'PureBending' -and ($load.AxialForceN -ne 0 -or $load.MomentXMxNmm -le 0)) -or
            ($Case -eq 'CompressionBending' -and ($load.AxialForceN -ne 10000 -or $load.MomentXMxNmm -ne 1000000)) -or
            (!$bending -and ([Math]::Abs($load.AxialForceN / $area - 1) -gt 1e-12 -or $load.MomentXMxNmm)) -or
            (!$bending -and $Order -eq 192 -and [Math]::Abs($a[19] - 303.219032552149) -gt 1e-7)) {
            throw "Unexpected round trip for $Name. $($request | Out-String)"
        }
        for ($i = 0; $i -lt $Count; $i++) {
            if ($a[$i] -ne [double]::Parse($lengths[$i], [Globalization.CultureInfo]::InvariantCulture)) {
                throw "Half-wavelength mismatch at $i"
            }
        }
        Write-Output "$file $($admission.Code) order=$Order count=$Count a[19]=$($a[19]) area=$area hash=$($request.Mesh.ContentHash)"
    } finally { $services.Dispose() }
}

# EvaluateAdmission resolves the native deployment relative to the host's application directory.
$oldBase = [AppContext]::GetData('APP_CONTEXT_BASE_DIRECTORY')
try {
    [AppContext]::SetData('APP_CONTEXT_BASE_DIRECTORY', $desktop)
    New-AnalysisExample '卷边C型钢_纯压' 84 60 10000
    New-AnalysisExample 'ST170_纯压' 192 48 6000
    New-AnalysisExample '圆角C200_纯弯' 148 48 10000 'PureBending'
    New-AnalysisExample 'ST170_纯弯' 192 48 10000 'PureBending'
    New-AnalysisExample 'ST170_等比例压弯' 192 48 10000 'CompressionBending'
} finally {
    [AppContext]::SetData('APP_CONTEXT_BASE_DIRECTORY', $oldBase)
}
