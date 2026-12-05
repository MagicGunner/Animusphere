[CmdletBinding()]
param(
    [string]$ScriptPath = (Join-Path (Split-Path -Parent $PSScriptRoot) "Get-AnimusphereStatus.ps1")
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

$testRoot = Join-Path ([IO.Path]::GetTempPath()) ("animusphere-status-tests-" + [Guid]::NewGuid().ToString("N"))
$sourceRepo = Join-Path $testRoot "source"
$linkedWorktree = Join-Path $testRoot "feature"
$NewLine = [Environment]::NewLine

function Assert-True {
    param([bool]$Condition, [string]$Message)
    if (-not $Condition) {
        throw "Assertion failed: $Message"
    }
}

function Invoke-GitTest {
    param([string[]]$Arguments)
    $output = & git @Arguments 2>&1
    if ($LASTEXITCODE -ne 0) {
        throw "git $($Arguments -join ' ') failed: $($output -join $NewLine)"
    }
    return @($output | ForEach-Object { "$_" })
}

try {
    New-Item -ItemType Directory -Path $testRoot | Out-Null
    Invoke-GitTest @("init", "-b", "main", $sourceRepo) | Out-Null
    Push-Location $sourceRepo
    try {
        Invoke-GitTest @("config", "user.name", "Status Tool Test") | Out-Null
        Invoke-GitTest @("config", "user.email", "status-tool@example.invalid") | Out-Null
        Set-Content -LiteralPath "tracked.txt" -Value "base" -Encoding utf8
        Set-Content -LiteralPath "deleted.txt" -Value "remove me" -Encoding utf8
        Invoke-GitTest @("add", ".") | Out-Null
        Invoke-GitTest @("commit", "-m", "baseline") | Out-Null
        $baseline = (Invoke-GitTest @("rev-parse", "HEAD") | Select-Object -First 1).Trim()

        Invoke-GitTest @("worktree", "add", "-b", "feature/status", $linkedWorktree) | Out-Null
    } finally {
        Pop-Location
    }

    Push-Location $linkedWorktree
    try {
        Set-Content -LiteralPath "tracked.txt" -Value "feature" -Encoding utf8
        Remove-Item -LiteralPath "deleted.txt"
        Set-Content -LiteralPath "added.txt" -Value "added" -Encoding utf8
        Invoke-GitTest @("add", "-A") | Out-Null
        Invoke-GitTest @("commit", "-m", "feature commit") | Out-Null

        Add-Content -LiteralPath "tracked.txt" -Value "unstaged"
        Set-Content -LiteralPath "staged.txt" -Value "staged" -Encoding utf8
        Invoke-GitTest @("add", "staged.txt") | Out-Null
        Set-Content -LiteralPath "untracked.txt" -Value "untracked" -Encoding utf8
    } finally {
        Pop-Location
    }

    $allWorktreesPath = Join-Path $testRoot "all-worktrees.json"
    & $ScriptPath `
        -Repository $linkedWorktree `
        -Format Json `
        -OutputPath $allWorktreesPath | Out-Null
    $allWorktrees = Get-Content -LiteralPath $allWorktreesPath -Raw | ConvertFrom-Json
    Assert-True ($allWorktrees.Worktrees.Count -eq 2) "All registered worktrees should be discovered by default."
    Assert-True (@($allWorktrees.Worktrees | Where-Object IsMainRepository).Count -eq 1) "Exactly one main repository should be identified."

    $jsonPath = Join-Path $testRoot "report.json"
    & $ScriptPath `
        -Repository $sourceRepo `
        -Baseline $baseline `
        -Task "feature/status" `
        -Format Json `
        -OutputPath $jsonPath | Out-Null
    $report = Get-Content -LiteralPath $jsonPath -Raw | ConvertFrom-Json

    Assert-True ($report.ReadOnlyMode -eq $true) "The default report must be read-only."
    Assert-True ($report.Worktrees.Count -eq 1) "Task filtering should select only the feature worktree."
    Assert-True ($report.Worktrees[0].Branch -eq "feature/status") "The selected branch was incorrect."
    Assert-True ($report.Worktrees[0].Status.UntrackedFiles -eq 1) "Untracked count was incorrect."
    Assert-True ($report.Worktrees[0].Status.StagedFiles -eq 1) "Staged count was incorrect."
    Assert-True ($report.Worktrees[0].Status.UnstagedFiles -eq 1) "Unstaged count was incorrect."
    Assert-True ($report.Worktrees[0].Status.IsClean -eq $false) "Dirty state was not detected."
    Assert-True ($report.Worktrees[0].BaselineComparison.Ahead -eq 1) "Baseline ahead count was incorrect."
    Assert-True ($report.Worktrees[0].BaselineComparison.AddedFiles -eq 1) "Added file count was incorrect."
    Assert-True ($report.Worktrees[0].BaselineComparison.DeletedFiles -eq 1) "Deleted file count was incorrect."
    Assert-True ($report.Worktrees[0].BaselineComparison.ModifiedFiles -eq 1) "Modified file count was incorrect."
    Assert-True ($report.Worktrees[0].OptionalChecks.Count -eq 0) "Optional checks must be disabled by default."

    $markdownPath = Join-Path $testRoot "report.md"
    & $ScriptPath `
        -Repository $sourceRepo `
        -Worktree "main" `
        -Format Markdown `
        -OutputPath $markdownPath | Out-Null
    $markdown = Get-Content -LiteralPath $markdownPath -Raw
    Assert-True ($markdown -match "# Animusphere project status") "Markdown heading was missing."
    Assert-True ($markdown -match "\| main \|") "Worktree filtering did not select the main branch."
    Assert-True (-not ($markdown -match "feature/status")) "Markdown report included a filtered-out worktree."

    $defaultReportOutput = @(& $ScriptPath `
        -Repository $sourceRepo `
        -Worktree "main" `
        -Format Json)
    $defaultReportPath = "$($defaultReportOutput[-1])"
    Assert-True `
        -Condition ([IO.Path]::GetFullPath($defaultReportPath).StartsWith([IO.Path]::GetFullPath([IO.Path]::GetTempPath()))) `
        -Message "Default output path must be under the system temporary directory."
    Assert-True `
        -Condition (-not (Test-Path -LiteralPath (Join-Path $sourceRepo "animusphere-status"))) `
        -Message "Default report polluted the repository."

    Write-Output "Passed: 20 assertions"
} finally {
    if (Test-Path -LiteralPath $testRoot) {
        Remove-Item -LiteralPath $testRoot -Recurse -Force
    }
}
