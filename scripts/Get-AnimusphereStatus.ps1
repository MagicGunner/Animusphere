[CmdletBinding()]
param(
    [string]$Repository = (Get-Location).Path,
    [string]$Baseline = "",
    [ValidateSet("Markdown", "Json")]
    [string]$Format = "Markdown",
    [string]$OutputPath = "",
    [string[]]$Task = @(),
    [string[]]$Worktree = @(),
    [switch]$RunBuild,
    [switch]$RunTests
)

Set-StrictMode -Version Latest
$ErrorActionPreference = "Stop"

function Invoke-ExternalRead {
    param(
        [Parameter(Mandatory)]
        [string]$FilePath,
        [Parameter(Mandatory)]
        [string[]]$Arguments
    )

    $output = & $FilePath @Arguments 2>&1
    $exitCode = $LASTEXITCODE
    if ($exitCode -ne 0) {
        $detail = ($output | ForEach-Object { "$_" } | Select-Object -Last 1)
        if ($detail) {
            throw "$FilePath failed with exit code ${exitCode}: $detail"
        }
        throw "$FilePath failed with exit code $exitCode."
    }

    return @($output | ForEach-Object { "$_" })
}

function Invoke-Git {
    param(
        [Parameter(Mandatory)]
        [string]$Root,
        [Parameter(Mandatory)]
        [string[]]$Arguments
    )

    return Invoke-ExternalRead -FilePath "git" -Arguments (@("-C", $Root, "--no-optional-locks") + $Arguments)
}

function Get-FullPath {
    param([Parameter(Mandatory)][string]$Path)

    if (Test-Path -LiteralPath $Path) {
        return (Resolve-Path -LiteralPath $Path).Path
    }
    return [IO.Path]::GetFullPath($Path)
}

function Test-PathWithin {
    param(
        [Parameter(Mandatory)][string]$Path,
        [Parameter(Mandatory)][string]$Root
    )

    $fullPath = (Get-FullPath -Path $Path).TrimEnd([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar)
    $fullRoot = (Get-FullPath -Path $Root).TrimEnd([IO.Path]::DirectorySeparatorChar, [IO.Path]::AltDirectorySeparatorChar)
    $separator = [IO.Path]::DirectorySeparatorChar
    $comparison = if ($IsWindows) { [StringComparison]::OrdinalIgnoreCase } else { [StringComparison]::Ordinal }

    return $fullPath.Equals($fullRoot, $comparison) -or
        $fullPath.StartsWith($fullRoot + $separator, $comparison)
}

function Test-FilterMatch {
    param(
        [string[]]$Values,
        [string[]]$Patterns
    )

    if (-not $Patterns -or $Patterns.Count -eq 0) {
        return $true
    }

    foreach ($pattern in $Patterns) {
        $effectivePattern = if ([System.Management.Automation.WildcardPattern]::ContainsWildcardCharacters($pattern)) {
            $pattern
        } else {
            "*$pattern*"
        }

        foreach ($value in $Values) {
            if ($value -and $value -like $effectivePattern) {
                return $true
            }
        }
    }
    return $false
}

function Get-GitVersion {
    $lines = Invoke-ExternalRead -FilePath "git" -Arguments @("--version")
    return ($lines -join " ").Trim()
}

function Get-DotNetEnvironment {
    param([string]$Root)

    $dotnet = Get-Command dotnet -CommandType Application -ErrorAction SilentlyContinue
    if (-not $dotnet) {
        return [ordered]@{
            Available = $false
            Version = $null
            Sdks = @()
            Status = "Blocked"
            Message = "dotnet was not found on PATH."
        }
    }

    Push-Location -LiteralPath $Root
    try {
        $versionLines = Invoke-ExternalRead -FilePath "dotnet" -Arguments @("--version")
        $sdkLines = Invoke-ExternalRead -FilePath "dotnet" -Arguments @("--list-sdks")
    } finally {
        Pop-Location
    }

    return [ordered]@{
        Available = $true
        Version = ($versionLines -join " ").Trim()
        Sdks = @($sdkLines | ForEach-Object { "$_".Trim() } | Where-Object { $_ })
        Status = "Available"
        Message = $null
    }
}

function Get-EnvironmentReport {
    param([string]$Root)

    $globalJsonPath = Join-Path $Root "global.json"
    $expectedSdk = $null
    $rollForward = $null
    if (Test-Path -LiteralPath $globalJsonPath) {
        $globalJson = Get-Content -LiteralPath $globalJsonPath -Raw | ConvertFrom-Json
        if ($globalJson.sdk) {
            $expectedSdk = $globalJson.sdk.version
            $rollForward = $globalJson.sdk.rollForward
        }
    }

    $solutionPath = Join-Path $Root "Animusphere.slnx"
    [ordered]@{
        PowerShellVersion = $PSVersionTable.PSVersion.ToString()
        Platform = $PSVersionTable.Platform
        OperatingSystem = [Runtime.InteropServices.RuntimeInformation]::OSDescription
        Architecture = [Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString()
        Git = [ordered]@{
            Available = $true
            Version = Get-GitVersion
        }
        DotNet = Get-DotNetEnvironment -Root $Root
        ExpectedDotNetSdk = $expectedSdk
        DotNetRollForward = $rollForward
        Solution = [ordered]@{
            Name = "Animusphere.slnx"
            Exists = Test-Path -LiteralPath $solutionPath -PathType Leaf
        }
    }
}

function Get-RegisteredWorktrees {
    param(
        [string]$Root,
        [string]$MainRepository
    )

    $entries = @()
    $current = $null
    $lines = Invoke-Git -Root $Root -Arguments @("worktree", "list", "--porcelain")

    foreach ($line in $lines) {
        if ($line.StartsWith("worktree ")) {
            if ($null -ne $current) {
                $entries += $current
            }
            $current = [ordered]@{
                Path = $line.Substring("worktree ".Length)
                Head = $null
                BranchRef = $null
                State = "Attached"
            }
            continue
        }

        if ($null -eq $current) {
            continue
        }
        if ($line.StartsWith("HEAD ")) {
            $current.Head = $line.Substring("HEAD ".Length)
        } elseif ($line.StartsWith("branch ")) {
            $current.BranchRef = $line.Substring("branch ".Length)
        } elseif ($line -eq "detached") {
            $current.State = "Detached"
        } elseif ($line -eq "bare") {
            $current.State = "Bare"
        } elseif ($line.StartsWith("locked")) {
            $current.State = "Locked"
        } elseif ($line.StartsWith("prunable")) {
            $current.State = "Prunable"
        }
    }
    if ($null -ne $current) {
        $entries += $current
    }

    foreach ($entry in $entries) {
        $entry.Path = Get-FullPath -Path $entry.Path
        $entry.Branch = if ($entry.BranchRef) {
            $entry.BranchRef -replace '^refs/heads/', ''
        } else {
            $null
        }
        $entry.IsMainRepository = $entry.Path -eq $MainRepository
    }
    return $entries
}

function Get-StatusCounts {
    param([string]$Root)

    $staged = 0
    $unstaged = 0
    $untracked = 0
    $conflicts = 0
    $records = 0
    $lines = Invoke-Git -Root $Root -Arguments @("status", "--porcelain=v1", "--untracked-files=all")

    foreach ($line in $lines) {
        if (-not $line -or $line.Length -lt 2) {
            continue
        }
        $records++
        $x = $line[0]
        $y = $line[1]
        if ($x -eq '?' -and $y -eq '?') {
            $untracked++
            continue
        }
        if ($x -ne ' ') {
            $staged++
        }
        if ($y -ne ' ') {
            $unstaged++
        }
        if ($x -eq 'U' -or $y -eq 'U' -or
            "$x$y" -in @("AA", "DD")) {
            $conflicts++
        }
    }

    return [ordered]@{
        IsClean = $records -eq 0
        UncommittedFiles = $records
        StagedFiles = $staged
        UnstagedFiles = $unstaged
        UntrackedFiles = $untracked
        ConflictedFiles = $conflicts
    }
}

function Get-LatestCommit {
    param([string]$Root)

    $lines = Invoke-Git -Root $Root -Arguments @(
        "log",
        "-1",
        "--format=%H%n%an%n%aI%n%s"
    )
    return [ordered]@{
        Hash = $lines[0]
        Author = $lines[1]
        Date = $lines[2]
        Subject = $lines[3]
    }
}

function Get-BaselineComparison {
    param(
        [string]$Root,
        [string]$BaselineCommit
    )

    if (-not $BaselineCommit) {
        return $null
    }

    $counts = (Invoke-Git -Root $Root -Arguments @(
        "rev-list",
        "--left-right",
        "--count",
        "$BaselineCommit...HEAD"
    ) | Select-Object -First 1) -split '\s+'
    $nameStatus = Invoke-Git -Root $Root -Arguments @(
        "diff",
        "--name-status",
        "--find-renames",
        "$BaselineCommit..HEAD"
    )

    $added = 0
    $deleted = 0
    $modified = 0
    foreach ($record in $nameStatus) {
        if (-not $record) {
            continue
        }
        $code = ($record -split '\s+', 2)[0]
        switch -Regex ($code) {
            '^A' { $added++; continue }
            '^D' { $deleted++; continue }
            '^[MRCUT]' { $modified++; continue }
        }
    }

    return [ordered]@{
        Commit = $BaselineCommit
        Behind = [long]$counts[0]
        Ahead = [long]$counts[1]
        AddedFiles = $added
        DeletedFiles = $deleted
        ModifiedFiles = $modified
        TotalChangedFiles = $added + $deleted + $modified
    }
}

function Invoke-OptionalCheck {
    param(
        [Parameter(Mandatory)][string]$Name,
        [Parameter(Mandatory)][string]$Root,
        [Parameter(Mandatory)][string[]]$Arguments,
        [Parameter(Mandatory)][bool]$DotNetAvailable
    )

    if (-not $DotNetAvailable) {
        return [ordered]@{
            Name = $Name
            Status = "Blocked"
            ExitCode = $null
            DurationMilliseconds = 0
            Command = "dotnet " + ($Arguments -join " ")
            Message = "dotnet was not found on PATH."
        }
    }

    $started = [Diagnostics.Stopwatch]::StartNew()
    Push-Location -LiteralPath $Root
    try {
        $null = & dotnet @Arguments 2>&1
        $exitCode = $LASTEXITCODE
    } finally {
        Pop-Location
        $started.Stop()
    }

    return [ordered]@{
        Name = $Name
        Status = if ($exitCode -eq 0) { "Passed" } else { "Failed" }
        ExitCode = $exitCode
        DurationMilliseconds = $started.ElapsedMilliseconds
        Command = "dotnet " + ($Arguments -join " ")
        Message = if ($exitCode -eq 0) { $null } else { "dotnet exited with code $exitCode." }
    }
}

function Convert-MarkdownValue {
    param($Value)

    if ($null -eq $Value) {
        return ""
    }
    return ("$Value" -replace '\r?\n', ' ' -replace '\|', '\|')
}

function ConvertTo-MarkdownReport {
    param([Parameter(Mandatory)]$Report)

    $lines = [System.Collections.Generic.List[string]]::new()
    $lines.Add("# Animusphere project status")
    $lines.Add("")
    $lines.Add("- Generated: ``$($Report.GeneratedAt)``")
    $lines.Add("- Main repository: ``$(Convert-MarkdownValue $Report.MainRepository)``")
    $lines.Add("- Requested repository: ``$(Convert-MarkdownValue $Report.RequestedRepository)``")
    $lines.Add("- Baseline: ``$(Convert-MarkdownValue $Report.RequestedBaseline)``")
    $lines.Add("- Read-only mode: ``$($Report.ReadOnlyMode)``")
    $lines.Add("- Selected worktrees: ``$($Report.Worktrees.Count)``")
    $lines.Add("")
    $lines.Add("## Environment")
    $lines.Add("")
    $lines.Add("| Item | Value |")
    $lines.Add("|---|---|")
    $lines.Add("| PowerShell | $(Convert-MarkdownValue $Report.Environment.PowerShellVersion) |")
    $lines.Add("| Operating system | $(Convert-MarkdownValue $Report.Environment.OperatingSystem) |")
    $lines.Add("| Architecture | $(Convert-MarkdownValue $Report.Environment.Architecture) |")
    $lines.Add("| Git | $(Convert-MarkdownValue $Report.Environment.Git.Version) |")
    $lines.Add("| .NET | $(Convert-MarkdownValue $Report.Environment.DotNet.Version) |")
    $lines.Add("| Expected .NET SDK | $(Convert-MarkdownValue $Report.Environment.ExpectedDotNetSdk) |")
    $lines.Add("| Roll-forward | $(Convert-MarkdownValue $Report.Environment.DotNetRollForward) |")
    $lines.Add("| Solution present | $($Report.Environment.Solution.Exists) |")
    foreach ($sdk in $Report.Environment.DotNet.Sdks) {
        $lines.Add("| Installed SDK | $(Convert-MarkdownValue $sdk) |")
    }
    $lines.Add("")
    $lines.Add("## Worktrees")
    $lines.Add("")
    $lines.Add("| Path | Branch | HEAD | Clean | Unstaged | Staged | Untracked | Conflicts | Latest commit |")
    $lines.Add("|---|---|---|---:|---:|---:|---:|---:|---|")
    foreach ($worktree in $Report.Worktrees) {
        $latest = "$($worktree.LatestCommit.Hash) $($worktree.LatestCommit.Subject)"
        $branch = if ($worktree.Branch) { $worktree.Branch } else { "($($worktree.State))" }
        $lines.Add(
            "| $(Convert-MarkdownValue $worktree.Path) " +
            "| $(Convert-MarkdownValue $branch) " +
            "| ``$(Convert-MarkdownValue $worktree.Head)`` " +
            "| $($worktree.Status.IsClean) " +
            "| $($worktree.Status.UnstagedFiles) " +
            "| $($worktree.Status.StagedFiles) " +
            "| $($worktree.Status.UntrackedFiles) " +
            "| $($worktree.Status.ConflictedFiles) " +
            "| $(Convert-MarkdownValue $latest) |"
        )
    }

    if ($Report.RequestedBaseline) {
        $lines.Add("")
        $lines.Add("## Baseline comparison")
        $lines.Add("")
        $lines.Add("| Path | Behind | Ahead | Added | Deleted | Modified | Total |")
        $lines.Add("|---|---:|---:|---:|---:|---:|---:|")
        foreach ($worktree in $Report.Worktrees) {
            $comparison = $worktree.BaselineComparison
            $lines.Add(
                "| $(Convert-MarkdownValue $worktree.Path) " +
                "| $($comparison.Behind) " +
                "| $($comparison.Ahead) " +
                "| $($comparison.AddedFiles) " +
                "| $($comparison.DeletedFiles) " +
                "| $($comparison.ModifiedFiles) " +
                "| $($comparison.TotalChangedFiles) |"
            )
        }
    }

    $optionalChecks = @($Report.Worktrees | ForEach-Object { $_.OptionalChecks } | Where-Object { $_ })
    if ($optionalChecks.Count -gt 0) {
        $lines.Add("")
        $lines.Add("## Optional checks")
        $lines.Add("")
        $lines.Add("| Worktree | Check | Status | Exit | Duration (ms) |")
        $lines.Add("|---|---|---|---:|---:|")
        foreach ($worktree in $Report.Worktrees) {
            foreach ($check in $worktree.OptionalChecks) {
                $lines.Add(
                    "| $(Convert-MarkdownValue $worktree.Path) " +
                    "| $(Convert-MarkdownValue $check.Name) " +
                    "| $(Convert-MarkdownValue $check.Status) " +
                    "| $(Convert-MarkdownValue $check.ExitCode) " +
                    "| $($check.DurationMilliseconds) |"
                )
            }
        }
    }

    return $lines -join [Environment]::NewLine
}

if (-not (Get-Command git -CommandType Application -ErrorAction SilentlyContinue)) {
    throw "git was not found on PATH."
}

$requestedRepository = Get-FullPath -Path $Repository
$repositoryRoot = (Invoke-Git -Root $requestedRepository -Arguments @("rev-parse", "--show-toplevel") | Select-Object -First 1)
$repositoryRoot = Get-FullPath -Path $repositoryRoot
$commonGitDirectory = (Invoke-Git -Root $repositoryRoot -Arguments @("rev-parse", "--git-common-dir") | Select-Object -First 1)
if (-not [IO.Path]::IsPathRooted($commonGitDirectory)) {
    $commonGitDirectory = Join-Path $repositoryRoot $commonGitDirectory
}
$commonGitDirectory = Get-FullPath -Path $commonGitDirectory
$mainRepository = if ((Split-Path -Leaf $commonGitDirectory) -eq ".git") {
    Split-Path -Parent $commonGitDirectory
} else {
    $commonGitDirectory
}
$mainRepository = Get-FullPath -Path $mainRepository

$baselineCommit = $null
if ($Baseline) {
    $baselineCommit = (Invoke-Git -Root $repositoryRoot -Arguments @(
        "rev-parse",
        "--verify",
        "$Baseline^{commit}"
    ) | Select-Object -First 1)
}

$registeredWorktrees = @(Get-RegisteredWorktrees -Root $repositoryRoot -MainRepository $mainRepository)
$selectedWorktrees = @($registeredWorktrees | Where-Object {
    (Test-FilterMatch -Values @($_.Path, $_.Branch, $_.Head) -Patterns $Worktree) -and
    (Test-FilterMatch -Values @($_.Path, $_.Branch) -Patterns $Task)
})
if ($selectedWorktrees.Count -eq 0) {
    throw "No registered worktree matched the requested filters."
}

$environment = Get-EnvironmentReport -Root $mainRepository
$worktreeReports = @()
foreach ($registered in $selectedWorktrees) {
    $optionalChecks = @()
    if ($RunBuild) {
        $solution = Join-Path $registered.Path "Animusphere.slnx"
        $optionalChecks += Invoke-OptionalCheck `
            -Name "Build" `
            -Root $registered.Path `
            -Arguments @("build", $solution, "--configuration", "Release", "--nologo") `
            -DotNetAvailable $environment.DotNet.Available
    }
    if ($RunTests) {
        $testArguments = @("test", (Join-Path $registered.Path "Animusphere.slnx"), "--configuration", "Release", "--nologo")
        if ($RunBuild) {
            $testArguments += "--no-build"
        }
        $optionalChecks += Invoke-OptionalCheck `
            -Name "Tests" `
            -Root $registered.Path `
            -Arguments $testArguments `
            -DotNetAvailable $environment.DotNet.Available
    }

    $worktreeReports += [ordered]@{
        Path = $registered.Path
        IsMainRepository = $registered.IsMainRepository
        State = $registered.State
        Branch = $registered.Branch
        Head = $registered.Head
        Status = Get-StatusCounts -Root $registered.Path
        LatestCommit = Get-LatestCommit -Root $registered.Path
        BaselineComparison = Get-BaselineComparison -Root $registered.Path -BaselineCommit $baselineCommit
        OptionalChecks = $optionalChecks
    }
}

$report = [ordered]@{
    SchemaVersion = "1.0"
    GeneratedAt = (Get-Date).ToUniversalTime().ToString("o")
    RequestedRepository = $requestedRepository
    RepositoryRoot = $repositoryRoot
    MainRepository = $mainRepository
    RequestedBaseline = $Baseline
    BaselineCommit = $baselineCommit
    ReadOnlyMode = -not ($RunBuild -or $RunTests)
    Filters = [ordered]@{
        Task = $Task
        Worktree = $Worktree
    }
    Environment = $environment
    Worktrees = $worktreeReports
}

if ($OutputPath) {
    $reportPath = Get-FullPath -Path $OutputPath
    $reportDirectory = Split-Path -Parent $reportPath
} else {
    $reportDirectory = Join-Path ([IO.Path]::GetTempPath()) "animusphere-status"
    $reportDirectory = Get-FullPath -Path $reportDirectory
    if (Test-PathWithin -Path $reportDirectory -Root $mainRepository) {
        throw "The default temporary directory is inside the repository: $reportDirectory"
    }
    $extension = if ($Format -eq "Json") { "json" } else { "md" }
    $reportPath = Join-Path $reportDirectory ("animusphere-status-" + (Get-Date -Format "yyyyMMdd-HHmmss") + "-$([Guid]::NewGuid().ToString('N')).$extension")
}

if (-not (Test-Path -LiteralPath $reportDirectory)) {
    New-Item -ItemType Directory -Path $reportDirectory -Force | Out-Null
}

if ($Format -eq "Json") {
    $content = $report | ConvertTo-Json -Depth 12
} else {
    $content = ConvertTo-MarkdownReport -Report $report
}
Set-Content -LiteralPath $reportPath -Value $content -Encoding utf8

Write-Output $reportPath
