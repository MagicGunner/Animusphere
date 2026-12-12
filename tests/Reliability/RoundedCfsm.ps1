using namespace Microsoft.Extensions.DependencyInjection
using namespace Animusphere.Desktop
using namespace Animusphere.Desktop.Workspace

# Replay a saved autonomous rounded-section result. Only the test's recent-file list is written.
param(
    [Parameter(Mandatory)][string]$Project,
    [string]$DesktopDirectory = "$PSScriptRoot/../../src/Animusphere.Desktop/bin/Release/net10.0"
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
foreach ($assembly in 'Microsoft.Extensions.DependencyInjection.Abstractions', 'Microsoft.Extensions.DependencyInjection',
                      'MathNet.Numerics', 'Avalonia.Base', 'Avalonia.Controls', 'Animusphere.Cufsm', 'Animusphere.Desktop') {
    [void][Reflection.Assembly]::LoadFrom((Resolve-Path (Join-Path $DesktopDirectory "$assembly.dll")).Path)
}

$registrations = [ServiceCollection]::new()
[void][Animusphere.Desktop.Bootstrap.DesktopCompositionRoot]::ConfigureServices($registrations)
$recent = [IO.Path]::GetFullPath("$PSScriptRoot/../../artifacts/rounded-cfsm/recent")
$options = [Animusphere.Desktop.Storage.ProjectStorageOptions]@{RecentFilesDirectory = $recent}
[void][ServiceCollectionServiceExtensions]::AddSingleton($registrations, $options.GetType(), $options)
$services = [ServiceCollectionContainerBuilderExtensions]::BuildServiceProvider($registrations)
try {
    $workspace = $services.GetService([IActiveProjectWorkspace])
    $curves = $services.GetService([Animusphere.Desktop.Curves.CurveWorkspaceViewModel])
    $modes = $services.GetService([Animusphere.Desktop.Modes.Mode3DViewModel])
    $ct = [Threading.CancellationToken]::None
    $opened = $workspace.OpenProjectAsync((Resolve-Path $Project).Path, $ct).GetAwaiter().GetResult()
    if (!$opened.IsSuccess -or !$workspace.HasCurrentUsableResult) {
        throw "No current autonomous results. $($opened.Diagnostics | Out-String)"
    }
    if (!$curves.TrySelectByOriginalIndices(0, 1)) { throw 'First certified mode unavailable' }
    $key = $workspace.ActiveSelection
    $pair = $workspace.TryResolveSelectedEigenpair().Value
    if ($null -eq $pair -or !$modes.HasActiveScene) { throw 'Ordinary mode shape unavailable' }
    foreach ($panel in $curves.CfsmEvidence, $modes.CfsmEvidence) {
        if (!$panel.RefreshEvidenceAsync($ct).GetAwaiter().GetResult() -or
            !$panel.IsDecompositionNotSupported -or $panel.HasContributions -or
            !$panel.CanEditManualAnnotation -or $panel.Diagnostics[0].Code -ne 'CfsmBasis.Rounded' -or
            $panel.RootScopeSummaryText -notmatch '圆角|[Rr]ounded') {
            throw "Unsupported curved section must show the reason and manual annotation. $($panel.RootScopeSummaryText)"
        }
    }
    $modes.CfsmEvidence.SelectManualJudgment('Unclassified')
    $modes.CfsmEvidence.ManualReasonText = 'Review ordinary mode separately from unsupported rounded cFSM.'
    if (!$modes.CfsmEvidence.SaveManualAnnotationAsync($ct).GetAwaiter().GetResult() -or
        !$curves.CfsmEvidence.HasSavedManualAnnotation -or $workspace.ActiveSelection -ne $key -or
        $workspace.ActiveResult.SummaryClassificationStatus -ne 'Unclassified' -or
        !$modes.HasActiveScene -or $modes.HasOverlayCfsmShapeLine -or
        $workspace.TryResolveSelectedEigenpair().Value.Mode.LoadFactorLambda -ne $pair.Mode.LoadFactorLambda) {
        throw 'Manual note must be separate from the original eigenpair and classification'
    }
    Write-Output "Passed $($workspace.ActiveResult.AnalysisResult.Points.Count) saved points, mode 1, lambda $($pair.Mode.LoadFactorLambda), $($modes.CfsmEvidence.RootScopeSummaryText)"
}
finally {
    $services.Dispose()
}
