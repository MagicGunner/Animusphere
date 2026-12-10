param([Parameter(Mandatory)][string]$EvidenceRoot, [string]$Output = $PSScriptRoot)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath $EvidenceRoot).Path
$review = Join-Path $root 'p3-mesh-review'
$helper = Join-Path $review 'p3_mesh_study.m'
$expected = @{
    'p3_mesh_study.m' = 'A79CC95B119B32571A10F9C1E374366A6C2E448CD72888A46ECD0EAC19793BC4'
    'layout-anchors.csv' = '162DA4D0F30B9F91743FA75CED2C6073E3AE42441DD58A86F5FC1EDB3DC28D93'
    'held-loads.csv' = '1457597F9922559DE87B481110E5EA10E6F5942A96D044208B2667DAB3F98C9E'
}
foreach ($file in $expected.Keys) {
    if ((Get-FileHash -LiteralPath (Join-Path $review $file)).Hash -ne $expected[$file]) {
        throw "P3 input hash mismatch for $file"
    }
}
$src = Get-Content -Raw -Encoding utf8 -LiteralPath $helper
$start = $src.IndexOf('function m=model(')
$end = $src.IndexOf('function layoutFollowup(')
$driver = Get-Content -Raw -Encoding utf8 -LiteralPath (Join-Path $PSScriptRoot 'middle_points.m')
# Bind the pinned local MATLAB functions in a temporary copy of the driver.
$dir = [System.IO.Directory]::CreateTempSubdirectory('k2-middle-')
try {
    $driver + [Environment]::NewLine + $src.Substring($start,$end-$start) |
        Set-Content -Encoding utf8 -LiteralPath (Join-Path $dir.FullName 'middle_points.m')
    $paths = @($dir.FullName, (Join-Path $root 'run-01/upstream'), $review, (Resolve-Path $Output).Path) |
        ForEach-Object { $_.Replace("'","''") }
    matlab -wait -singleCompThread -batch "cd('$($paths[0])'); middle_points('$($paths[1])','$($paths[2])','$($paths[3])')"
    if ($LASTEXITCODE -ne 0) { throw "MATLAB exited $LASTEXITCODE" }
} finally {
    Remove-Item -LiteralPath (Join-Path $dir.FullName 'middle_points.m') -ErrorAction SilentlyContinue
    $dir.Delete()
}
