param($RepoRoot,$Work,$Intake)
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$true
Set-Location $RepoRoot
function Hash($file) { (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant() }
function CheckTree($base,$rows) {
  $total=0L
  foreach ($item in $rows) {
    $file=Join-Path $base $item.path
    if ((Get-Item -LiteralPath $file).Length -ne [long]$item.bytes -or (Hash $file) -ne $item.sha256){throw $file}
    $total += [long]$item.bytes
  }
  [ordered]@{count=$rows.Count;bytes=$total}
}
$meta=Get-Content docs/tasks/G3/supply-chain-manifest.json -Raw | ConvertFrom-Json
$cache="$env:TEMP/Animusphere-G3-build"
$main="$cache/native-out/win-x64/animusphere_g3_abi_v1.dll"
$fault="$Work/native/native-fault/win-x64/animusphere_g3_abi_fault_fixture.dll"
if ((Hash $main) -ne $meta.rids.'win-x64'.nativeManifest.sha256 -or (Hash "$cache/OpenBLAS-0.3.30.tar.gz") -ne $meta.upstreamSource.tarballSha256){throw 'locked G3 source or primary'}
if ((Get-Content "$Work/native-build.exit") -ne 'native-build 0'){throw 'fault build'}
$vs=& 'C:/Program Files (x86)/Microsoft Visual Studio/Installer/vswhere.exe' -latest -property installationPath
$dump=(Get-ChildItem "$vs/VC/Tools/MSVC/*/bin/Hostx64/x64/dumpbin.exe" | Sort-Object FullName | Select-Object -Last 1).FullName
$pe=@()
foreach($f in @($main,$fault)){
  $dep=@(& $dump /nologo /dependents $f | Where-Object {$_ -match '^\s+[\w.-]+\.dll\s*$'} | ForEach-Object {$_.Trim()})
  $allowed=@($meta.rids.'win-x64'.peDependents); if($f -eq $fault){$allowed += 'api-ms-win-crt-environment-l1-1-0.dll'}; if (!$dep.Count -or ($dep | Where-Object {$_ -notin $allowed})){throw "PE dependencies $dep"}
  $exports=& $dump /nologo /exports $f
  if (($exports -match 'as_g3_').Count -ne 3){throw "exports $f"}
  $pe+=@{path=$f;sha256=(Hash $f);bytes=(Get-Item $f).Length;dependencies=$dep;exports=@($exports -match 'as_g3_')}
}
if ((Hash $Intake) -ne 'e0c17f02f0667076b19610d6e7f12dea44939e0e2e1fc6c3f09d56492ad189f5'){throw 'intake manifest'}
$dev='D:/00-Code/Animusphere-Evidence/G3-R'
$files=Get-Content $Intake -Raw | ConvertFrom-Json
if ($files.Count -ne 209 -or (Get-ChildItem $dev -File -Recurse).Count -ne 209){throw 'intake count'}
$intakeAudit=CheckTree $dev $files
$g2=CheckTree 'D:/00-Code/Animusphere-Evidence/G2/8ce38ef' @(Import-Csv docs/tasks/G2/files.csv)
$py="$Work/env/Scripts/python.exe"
$bs='C:/Python/3.11'
foreach($f in @("$bs/python.exe","$bs/python311.dll",$py)){
  $sig=Get-AuthenticodeSignature $f
  if($sig.Status -ne 'Valid' -or $sig.SignerCertificate.Subject -notlike '*Python Software Foundation*'){throw "Python signature $f"}
}
$blas=@()
foreach($row in (Get-Content docs/tasks/G2/libs.json -Raw | ConvertFrom-Json)){
  $f=@(Get-ChildItem "$Work/env/Lib/site-packages" -File -Filter $row.filepath -Recurse)
  if ($f.Count -ne 1 -or (Hash $f[0].FullName) -ne $row.sha256){throw $row.filepath}
  $blas+=@{path=$f[0].FullName;sha256=$row.sha256}
}
$env:OPENBLAS_NUM_THREADS=1
$env:OMP_NUM_THREADS=1
$versions=& $py -I -c "import sys,numpy,scipy,flint,threadpoolctl,psutil; print(sys.version,numpy.__version__,scipy.__version__,flint.__version__,flint.__FLINT_VERSION__,psutil.__version__,threadpoolctl.__version__); assert sys.version_info[:3]==(3,11,9) and (numpy.__version__,scipy.__version__,flint.__version__,psutil.__version__,threadpoolctl.__version__)==('2.4.6','1.17.1','0.9.0','7.2.2','3.8.0')"
& $py -I -m pip check
$nativeFiles=@(Get-ChildItem "$Work/env/Lib/site-packages" -Recurse -File -Include *.dll,*.pyd | ForEach-Object {@{file=$_.FullName.Substring($Work.Length+1);sha256=(Hash $_.FullName)}})
$nativeFiles | ConvertTo-Json | Set-Content "$Work/python-native-hashes.json"
[ordered]@{head=(git rev-parse HEAD);parents=(git show -s --format=%P HEAD);tag=(git rev-parse 'p3-b-n^{}');rid='win-x64';os=[Environment]::OSVersion.VersionString;pwsh=$PSVersionTable.PSVersion.ToString();git=(git --version);sdk=(dotnet --version);dotnet=(dotnet --list-runtimes);native=$pe;source=(Hash "$cache/OpenBLAS-0.3.30.tar.gz");nativeManifest=(Hash "$cache/native-out/win-x64/native-manifest.json");freshPrimary=(Hash "$Work/native/native-out/win-x64/animusphere_g3_abi_v1.dll");python=$py;pythonSha=(Hash $py);baseSha=(Hash "$bs/python.exe");pythonDllSha=(Hash "$bs/python311.dll");versions=$versions;wheels=@(Get-Content "$Work/wheels.log");blas=$blas;nativeModules=$nativeFiles.Count;pythonNativeManifest=(Hash "$Work/python-native-hashes.json");developerIntake=$intakeAudit;g2=$g2} | ConvertTo-Json -Depth 8 | Set-Content "$Work/preflight.json"
