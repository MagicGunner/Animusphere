using namespace Animusphere.Desktop.Editor

# Run in a fresh PowerShell 7.6+ process after a locked Release build.
param([string]$DesktopDirectory = "$PSScriptRoot/../../src/Animusphere.Desktop/bin/Release/net10.0")

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
foreach ($assembly in 'MathNet.Numerics', 'Animusphere.Cufsm', 'Animusphere.Desktop') {
    [void][Reflection.Assembly]::LoadFrom((Resolve-Path (Join-Path $DesktopDirectory "$assembly.dll")).Path)
}

function Assert-MeshCondition([bool]$Success, [string]$Description) {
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
$section.SelectedPreset = 'LippedChannel'
$section.ThicknessText = '3'
$section.CornerRadiusText = '6'
$section.SecondaryWidthText = '100'
$section.StraightSubdivisionsText = '8'
$section.CornerSubdivisionsText = '8'
Assert-MeshCondition ($section.BuiltMesh.Nodes.Count -eq 73) 'Rounded C geometry'
Assert-MeshCondition ($editor.MeshBudgetSummary -match '292/240' -and
    $editor.MeshBudgetSummary -match '5 straight and 5 corner') 'Capacity diagnosis'
$hash = $section.BuiltMesh.ContentHash
$analysis.SelectedAnalysisType = 'GeneralBoundaryMember'
$analysis.LongitudinalTermsText = '1, 2, 3, 4, 5, 6, 7'
Assert-MeshCondition ($editor.MeshBudgetSummary -match '2044/240' -and
    !$section.ApplyCoarseMeshCommand.CanExecute($null)) 'No feasible uniform subdivision'
$section.ApplyCoarseMeshCommand.Execute($null)
$analysis.LongitudinalTermsText = ''
Assert-MeshCondition (!$section.ApplyStandardMeshCommand.CanExecute($null) -and
    $editor.MeshBudgetSummary -notmatch '/240') 'Invalid terms cannot imply one term'
$analysis.SelectedAnalysisType = 'SignatureCurve'
Assert-MeshCondition ($hash -eq $section.BuiltMesh.ContentHash) 'Analysis changes must not coarsen the mesh'
$section.ApplyStandardMeshCommand.Execute($null)
Assert-MeshCondition ($editor.MeshBudgetSummary -match '184/240') 'Rounded C standard'
$section.CornerRadiusText = '0'
$section.ApplyStandardMeshCommand.Execute($null)
Assert-MeshCondition ($editor.MeshBudgetSummary -match '84/240' -and
    $section.CornerSubdivisionsText -eq '0') 'Sharp C standard'
$section.SelectedPreset = 'RoundedCornerSquareTube'
$section.ApplyStandardMeshCommand.Execute($null)
Assert-MeshCondition ($editor.MeshBudgetSummary -match '192/240') 'ST170 standard'

# Compare the displayed order of every enabled option against the generated mesh.
$verified = 0
foreach ($shape in $section.AvailablePresets) {
    $section.SelectedPreset = $shape
    $rounded = $shape -eq 'RoundedCornerSquareTube'
    $radii = if ($rounded) { '40' } else { '0', '8' }
    foreach ($radius in $radii) {
        $section.CornerRadiusText = $radius
        foreach ($terms in 1, 2, 3, 5, 7, 8) {
            $analysis.SelectedAnalysisType = 'GeneralBoundaryMember'
            $analysis.LongitudinalTermsText = (1..$terms) -join ', '
            if ($terms -eq 1) { $analysis.SelectedAnalysisType = 'SignatureCurve' }
            $prior = 0
            $choices = 0
            foreach ($level in 'Coarse', 'Standard', 'Fine') {
                $action = $section."Apply${level}MeshCommand"
                if (!$action.CanExecute($null)) { continue }
                $caption = $section."${level}MeshLabel"
                $action.Execute($null)
                $order = 4 * $terms * $section.BuiltMesh.Nodes.Count
                $context = "$shape R$radius, $terms terms, $caption"
                Assert-MeshCondition ($order -gt $prior -and $order -le 240) "$context order $order"
                Assert-MeshCondition ($caption.EndsWith(" $order DOFs") -and
                    $editor.MeshBudgetSummary.Contains(" $order/240")) "$context order mismatch"
                $prior = $order
                $verified++
                $choices++
            }
            if ($terms -eq 1) { Assert-MeshCondition ($choices -eq 3) "$shape single-term choices" }
        }
    }
}
Write-Output "Passed $verified mesh options, order diagnostics, and preservation of custom counts."
