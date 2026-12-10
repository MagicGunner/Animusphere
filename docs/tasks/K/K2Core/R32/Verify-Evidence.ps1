param([Parameter(Mandatory)][string]$OutputDirectory, [switch]$Numerical)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $OutputDirectory).Path
$path = Join-Path $root $(if ($Numerical) { 'P3-NUMERICAL-SHA256' } else { 'EVIDENCE-SHA256' })
$required = @('actual/axial-crossing.json','reference/section.mat','audit/summary.json','commands.jsonl',
    'R32.trx','guards.json','upstream.zip')
if (!$Numerical) { $required += 'verify-k2-r3-adaptive/checks.json','verify-k2-r31/long-branch.json' }
foreach ($name in $required) {
    if (!(Test-Path -LiteralPath (Join-Path $root $name) -PathType Leaf)) { throw "Missing $name" }
}
if ($Numerical) {
    $log = Join-Path $root 'numerical-commands.jsonl'
    if (!(Test-Path -LiteralPath $log)) {
        Get-Content (Join-Path $root 'commands.jsonl') | Where-Object { $_ -notmatch '"--verify-k2-r3' } | Set-Content -LiteralPath $log -Encoding utf8
    }
    $files = @(foreach ($dir in 'actual','reference','audit') { Get-ChildItem -File -Force -Recurse -LiteralPath (Join-Path $root $dir) })
    $files += @(foreach ($name in 'source-head.txt','R32.trx','guards.json','upstream.zip','numerical-commands.jsonl') {
        Get-Item -LiteralPath (Join-Path $root $name)
    })
} else {
    $files = @(Get-ChildItem -File -Force -Recurse -LiteralPath $root | Where-Object FullName -ne $path)
}
if (!(Test-Path -LiteralPath $path)) {
    $lines = foreach ($file in $files | Sort-Object FullName) {
        $relative = [IO.Path]::GetRelativePath($root,$file.FullName).Replace('\','/')
        "$( (Get-FileHash -LiteralPath $file.FullName).Hash.ToLowerInvariant() )  $relative"
    }
    [IO.File]::WriteAllLines($path, [string[]]$lines)
}
$entries = Get-Content -LiteralPath $path
if ($files.Count -ne $entries.Count) { throw 'Evidence file count changed' }
$unique = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($line in $entries) {
    $hash, $relative = $line -split '  ',2
    $full = [IO.Path]::GetFullPath((Join-Path $root $relative))
    if (!$full.StartsWith($root + [IO.Path]::DirectorySeparatorChar,[StringComparison]::OrdinalIgnoreCase) -or
        !$unique.Add($full) -or $hash -ne (Get-FileHash -LiteralPath $full).Hash) { throw "Evidence mismatch $relative" }
}
[pscustomobject]@{files=$files.Count; bytes=($files | Measure-Object Length -Sum).Sum; manifestSha256=(Get-FileHash $path).Hash.ToLowerInvariant()}
