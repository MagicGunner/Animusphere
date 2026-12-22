using namespace Animusphere.Desktop.Editor
using namespace Animusphere.Desktop.Storage
using namespace Animusphere.Desktop.Workspace

# Run in PowerShell 7.6+ after a locked Release build.
param(
    [string]$DesktopDirectory = "$PSScriptRoot/../../src/Animusphere.Desktop/bin/Release/net10.0",
    [string]$EvidenceDirectory = (Join-Path ([IO.Path]::GetTempPath()) "octagon-$(New-Guid)")
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
foreach ($assembly in 'MathNet.Numerics', 'Animusphere.Cufsm', 'Animusphere.Desktop') {
    [void][Reflection.Assembly]::LoadFrom((Resolve-Path (Join-Path $DesktopDirectory "$assembly.dll")).Path)
}
function Assert-Octagon([bool]$Success, [string]$Description) {
    if (!$Success) { throw $Description }
}

$labels = [EditorLabels]::new($null)
$section = [PresetSectionEditorViewModel]::new($labels)
$analysis = [AnalysisModeEditorViewModel]::new($labels)
$editor = [DesktopEditorViewModel]::new(
    [MaterialEditorViewModel]::new($labels),
    $section,
    [LoadingEditorViewModel]::new($labels, $null),
    $analysis,
    [EditorResultStateTracker]::new(),
    $labels, $null, $null)
$analysis.SelectedAnalysisType = 'SignatureCurve'
$storageDirectory = (New-Item -ItemType Directory -Path $EvidenceDirectory).FullName
$storage = [ProjectStoragePort]::new([ProjectStorageOptions]@{ RecentFilesDirectory = $storageDirectory })

function Test-OctagonPackage([string]$Name) {
    $draft = [EditorDraftSnapshot]::Capture($editor)
    $frozen = $editor.ValidateAndFreeze().FrozenSnapshot
    Assert-Octagon ($null -ne $frozen) "Freeze $Name"
    $path = Join-Path $storageDirectory "$Name.animusphere"
    $request = [SaveProjectRequest]::new((New-Guid), $Name, $path, $draft, $frozen.AnalysisInput,
        $frozen.CanonicalInputHash, $null, $null, $false)
    $saved = $storage.SaveAsync($request, [Threading.CancellationToken]::None).GetAwaiter().GetResult()
    Assert-Octagon ($saved.IsSuccess -and $saved.Value.Manifest.PackageSchemaVersion -eq '1.5.0') "Save $Name $($saved.Diagnostics)"
    $section.SelectedPreset = 'Channel'
    $opened = $storage.OpenAsync($path, [Threading.CancellationToken]::None).GetAwaiter().GetResult()
    Assert-Octagon $opened.IsSuccess "Open $Name $($opened.Diagnostics)"
    $opened.Value.EditorDraft.ApplyTo($editor)
    $restored = $editor.ValidateAndFreeze().FrozenSnapshot
    Assert-Octagon ($restored.CanonicalInputHash -eq $frozen.CanonicalInputHash -and
        $section.LinkRegularDimensions -eq $draft.Octagon.LinkRegularDimensions -and
        $section.RotationDegreesText -eq $draft.Octagon.RotationDegreesText) "Round trip $Name"
}

$section.ClosedPresetIndex = 2
Assert-Octagon ($section.IsValid -and $section.SelectedPreset -eq 'RegularOctagonalTube' -and
    $editor.MeshBudgetSummary.Contains('192/240') -and $section.OctagonAreaSummary.Contains('mesh area')) 'Regular defaults'
$section.VertexUpCommand.Execute($null)
Assert-Octagon ($section.RotationDegreesText -eq '22.5') 'Vertex up'
$editor.IsMeshEditing = $true
$adjust = $editor.GetType().GetMethod('AdjustMeshSubdivision', [Reflection.BindingFlags]'Instance,NonPublic')
$strip = $section.BuiltMesh.Strips[0]
$adjust.Invoke($editor, @($strip.Id, 1))
Assert-Octagon ($section.BuiltMesh.Strips.Count -eq 49 -and $editor.MeshRegionSummary.Contains('Flat 1')) 'Increase flat'
$adjust.Invoke($editor, @($strip.Id, -1))
Assert-Octagon ($section.BuiltMesh.Strips.Count -eq 48) 'Decrease flat'
$corner = $section.BuiltMesh.CornerStripIds[0]
$adjust.Invoke($editor, @($corner, 1))
Assert-Octagon ($section.BuiltMesh.Strips.Count -eq 49) 'Increase corner'
Test-OctagonPackage 'regular-local'
$section.CornerRadiusText = '0'
Assert-Octagon ($section.BuiltMesh.Strips.Count -eq 32) 'Sharp after edited corner'
Test-OctagonPackage 'sharp'
$section.ClosedPresetIndex = 3
$section.LinkRegularDimensions = $true
$section.PrimaryHeightOrSideText = '174'
$section.RotationDegreesText = '-33.5'
Assert-Octagon ($section.SecondaryWidthText -eq '174' -and $section.ChamferXText -eq $section.ChamferYText -and
    [Math]::Abs([double]$section.ChamferXText - 87*(1 - [Math]::Tan([Math]::PI/8))) -lt 1e-9) 'Regular link'
Test-OctagonPackage 'linked'
$section.LinkRegularDimensions = $false
$section.SecondaryWidthText = '172'
$section.ChamferXText = '37'
$section.ChamferYText = '29'
$section.LengthUnit = 'Meter'
Assert-Octagon ($section.ChamferXText -eq '0.037' -and $section.ChamferYText -eq '0.029') 'Display units'
Test-OctagonPackage 'independent'
$section.RotationDegreesText = 'NaN'
Assert-Octagon (!$section.IsValid) 'Reject invalid rotation'
$section.RotationDegreesText = '-33.5'
$section.ChamferYText = '0.1'
Assert-Octagon (!$section.IsValid -and !$section.OctagonAreaSummary) 'Reject invalid cut'
$section.ChamferYText = '0.03'
$section.StraightSubdivisionsText = '6'
Assert-Octagon ($section.IsValid -and $editor.MeshBudgetSummary.Contains('256/240') -and
    $section.StraightSubdivisionsText -eq '6') 'Over-limit warning without coarsening'
Write-Output "Passed octagonal editor, mesh interaction and four package round trips at $storageDirectory."
