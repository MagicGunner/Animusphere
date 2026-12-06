#requires -Version 7
param([Parameter(Mandatory)][string]$Root)
$ErrorActionPreference='Stop'
$Root=(Resolve-Path $Root).Path
$repo=Split-Path $PSScriptRoot
if ((Test-Path "$Root.zip") -or (Test-Path "$Root-proof")) { throw 'Existing delivery' }
foreach($d in 'screenshots','notices'){ New-Item -ItemType Directory "$Root/$d"|Out-Null }
Copy-Item "$repo/docs/reviews/alpha1/TRIAL.md" "$Root/README.txt"
Copy-Item "$repo/reference/licenses/CUFSM-MIT.txt" "$Root/notices"
foreach ($s in 'editor.png','viewport.png','curve/02-selected-candidate-tooltip.png','curve/07-export-png.png','mode/01-ui-frozen-official-c-local.png','mode/03-ui-synthetic-st170-closed-local.png'){
    $name=(Split-Path $s -Leaf).Replace('-local.','-unclassified.')
    Copy-Item "$Root/proof/$s" "$Root/screenshots/$name"
}
# Keep raw automation measurements separately from user examples.
$proof=(Resolve-Path "$Root/proof").Path
if ($proof -ne (Join-Path $Root 'proof') -or (Get-Item $proof).LinkType) {throw 'Unexpected proof directory'}
Move-Item -LiteralPath $proof -Destination "$Root-proof"
$cache=if($env:NUGET_PACKAGES){$env:NUGET_PACKAGES}else{"$HOME/.nuget/packages"}
$packages=foreach($d in 'Editor','Curve','Mode'){
    $deps=Get-Content -Raw "$Root/$d/Animusphere*.deps.json" | ConvertFrom-Json -AsHashtable
    foreach($k in $deps.libraries.Keys){
        if($deps.libraries[$k].type -in 'package','runtimepack'){ $k -replace '^runtimepack\.','' }
    }
}
$packages|Sort-Object -Unique | ForEach-Object {
    $pkg=$_
    $folder=Join-Path $cache $pkg
    if(Test-Path $folder){
        Get-ChildItem $folder -File | Where-Object Name -match 'licen[cs]e|notice|copying|\.nuspec$' | ForEach-Object {
            Copy-Item $_.FullName "$Root/notices/$($pkg.Replace('/','-'))-$($_.Name)"
        }
    }
    $pkg
} | Set-Content "$Root/notices/packages.txt"
$files=Get-ChildItem $Root -Recurse -File | Sort-Object FullName
$files|ForEach-Object {
    (Get-FileHash $_.FullName).Hash.ToLowerInvariant()+'  '+[IO.Path]::GetRelativePath($Root,$_.FullName).Replace('\','/')
} | Set-Content "$Root/SHA256SUMS"
[IO.Compression.ZipFile]::CreateFromDirectory($Root,"$Root.zip")
(Get-FileHash "$Root.zip").Hash.ToLowerInvariant() | Set-Content "$Root.zip.sha256"
