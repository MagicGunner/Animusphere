<#
.SYNOPSIS
    Reproducible offline/verified build script for Animusphere G3 native C ABI v1 shim on win-x64.
    Builds OpenBLAS v0.3.30 (LP64, single-threaded, C_LAPACK, /fp:precise, no ReLAPACK/OpenMP/ILP64)
    from the B2-locked source archive and links animusphere_g3_abi_v1.dll.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$WorkDir,

    [string]$TarballPath = "",

    [string]$VsDevCmd = "",

    [switch]$BuildFaultFixture
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

$ExpectedTarballSha = '27342cff518646afb4c2b976d809102e368957974c250a25ccc965e53063c95d'
$ExpectedTarballSize = 24699801L

$WorkDir = [System.IO.Path]::GetFullPath($WorkDir)
New-Item -ItemType Directory -Force $WorkDir | Out-Null

if ([string]::IsNullOrWhiteSpace($TarballPath)) {
    $TarballPath = Join-Path $WorkDir 'OpenBLAS-0.3.30.tar.gz'
}

if (-not (Test-Path -LiteralPath $TarballPath)) {
    throw "Locked OpenBLAS v0.3.30 archive not found at '$TarballPath'. Download https://codeload.github.com/OpenMathLib/OpenBLAS/tar.gz/refs/tags/v0.3.30 and verify SHA-256 $ExpectedTarballSha first."
}

$item = Get-Item -LiteralPath $TarballPath
if ($item.Length -ne $ExpectedTarballSize) {
    throw "OpenBLAS tarball size mismatch: expected $ExpectedTarballSize, got $($item.Length)."
}
$actualSha = (Get-FileHash -LiteralPath $TarballPath -Algorithm SHA256).Hash.ToLowerInvariant()
if ($actualSha -ne $ExpectedTarballSha) {
    throw "OpenBLAS tarball SHA-256 mismatch: expected $ExpectedTarballSha, got $actualSha."
}

if ([string]::IsNullOrWhiteSpace($VsDevCmd)) {
    $vsw = 'C:\Program Files (x86)\Microsoft Visual Studio\Installer\vswhere.exe'
    if (-not (Test-Path -LiteralPath $vsw)) {
        throw "vswhere.exe not found; pass -VsDevCmd pointing to vcvars64.bat."
    }
    $vsRoot = & $vsw -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
    if (-not $vsRoot) {
        throw "No Visual Studio installation with x64 MSVC tools found."
    }
    $VsDevCmd = Join-Path $vsRoot 'VC\Auxiliary\Build\vcvars64.bat'
}
if (-not (Test-Path -LiteralPath $VsDevCmd)) {
    throw "vcvars64.bat not found at '$VsDevCmd'."
}

$vsInstallRoot = Split-Path (Split-Path (Split-Path (Split-Path $VsDevCmd -Parent) -Parent) -Parent) -Parent
$cmake = Join-Path $vsInstallRoot 'Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe'
$ninja = Join-Path $vsInstallRoot 'Common7\IDE\CommonExtensions\Microsoft\CMake\Ninja\ninja.exe'
if (-not (Test-Path -LiteralPath $cmake)) { $cmake = (Get-Command cmake).Source }
if (-not (Test-Path -LiteralPath $ninja)) { $ninja = (Get-Command ninja).Source }

$srcRoot = Join-Path $WorkDir 'src'
$obSrc = Join-Path $srcRoot 'OpenBLAS-0.3.30'
New-Item -ItemType Directory -Force $srcRoot | Out-Null
if (-not (Test-Path -LiteralPath (Join-Path $obSrc 'CMakeLists.txt'))) {
    tar.exe -xzf $TarballPath -C $srcRoot
}

$expectedFiles = @{
    'LICENSE'                        = '190b5a9c8d9723fe958ad33916bd7346d96fab3c5ea90832bb02d854f620fcff'
    'lapack-netlib/LICENSE'          = '978539245c405775bf347b1256c36df4daf8b69a64b099e94b1d53742201621e'
    'lapack-netlib/LAPACKE/LICENSE'  = '871f415ebd2fd06c7ab8cc3c0016aa2d26b918622345116e2d0c740b688d4843' # Exact archive hash (B2 native.md line 20 has 1-char typo 2d6c vs 2d0c)
    'reference/LICENSE'              = 'c1ceeff23f242ddac805ba9d332f58b559454ec00447e65540c0e818f7de69da'
    'lapack-netlib/INSTALL/ilaver.f' = '23bd25e2d3dae59da0ae2913ab02c034cc3408433a04bdf6de263d5ed53ce00a'
}
foreach ($kv in $expectedFiles.GetEnumerator()) {
    $fp = Join-Path $obSrc $kv.Key
    $h = (Get-FileHash -LiteralPath $fp -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($h -ne $kv.Value) {
        throw "B2 locked file hash mismatch for $($kv.Key): expected $($kv.Value), got $h."
    }
}

$obBuild = Join-Path $WorkDir 'openblas-win-x64'
$obInst = Join-Path $WorkDir 'install-win-x64'
$shimBuild = Join-Path $WorkDir 'shim-win-x64'
$outDir = Join-Path $WorkDir 'native-out\win-x64'
$logsDir = Join-Path $WorkDir 'logs'
New-Item -ItemType Directory -Force $outDir, $logsDir | Out-Null

$obCfgCmd = "`"$VsDevCmd`" && `"$cmake`" -G Ninja -DCMAKE_MAKE_PROGRAM=`"$ninja`" -S `"$obSrc`" -B `"$obBuild`" -DCMAKE_BUILD_TYPE=Release -DCMAKE_INSTALL_PREFIX=`"$obInst`" -DCMAKE_C_COMPILER=cl.exe -DCMAKE_C_FLAGS=`"/fp:precise /GL-`" -DBUILD_SHARED_LIBS=OFF -DC_LAPACK=ON -DNOFORTRAN=1 -DTARGET=GENERIC -DDYNAMIC_ARCH=OFF -DUSE_THREAD=0 -DUSE_OPENMP=0 -DNUM_THREADS=1 -DINTERFACE64=0 -DBUILD_RELAPACK=OFF -DBUILD_WITHOUT_LAPACK=OFF -DBUILD_WITHOUT_LAPACKE=OFF -DBUILD_TESTING=OFF -DBUILD_BENCHMARKS=OFF -DBUILD_SINGLE=OFF -DBUILD_DOUBLE=ON -DBUILD_COMPLEX=OFF -DBUILD_COMPLEX16=OFF -DMSVC_STATIC_CRT=OFF"
cmd /c $obCfgCmd 2>&1 | Tee-Object -FilePath (Join-Path $logsDir 'openblas-configure.log') | Out-Null

$obBldCmd = "`"$VsDevCmd`" && `"$cmake`" --build `"$obBuild`" --target openblas_static -j 12 && `"$cmake`" --install `"$obBuild`" --prefix `"$obInst`""
cmd /c $obBldCmd 2>&1 | Tee-Object -FilePath (Join-Path $logsDir 'openblas-build.log') | Out-Null

$faultOpt = if ($BuildFaultFixture) { 'ON' } else { 'OFF' }
$shimCmd = "`"$VsDevCmd`" && `"$cmake`" -G Ninja -DCMAKE_MAKE_PROGRAM=`"$ninja`" -S `"$PSScriptRoot`" -B `"$shimBuild`" -DCMAKE_BUILD_TYPE=Release -DOPENBLAS_INSTALL_DIR=`"$obInst`" -DAS_G3_BUILD_FAULT_FIXTURE=$faultOpt && `"$cmake`" --build `"$shimBuild`" -j 12"
cmd /c $shimCmd 2>&1 | Tee-Object -FilePath (Join-Path $logsDir 'shim-build.log') | Out-Null

$dllSrc = Join-Path $shimBuild 'animusphere_g3_abi_v1.dll'
$mapSrc = Join-Path $shimBuild 'animusphere_g3_abi_v1.map'
$dllDst = Join-Path $outDir 'animusphere_g3_abi_v1.dll'
Copy-Item -LiteralPath $dllSrc -Destination $dllDst -Force
Copy-Item -LiteralPath $mapSrc -Destination (Join-Path $logsDir 'animusphere_g3_abi_v1.map') -Force
if ($BuildFaultFixture) {
    $faultDir = Join-Path $WorkDir 'native-fault\win-x64'
    New-Item -ItemType Directory -Force $faultDir | Out-Null
    Copy-Item -LiteralPath (Join-Path $shimBuild 'animusphere_g3_abi_fault_fixture.dll') -Destination (Join-Path $faultDir 'animusphere_g3_abi_fault_fixture.dll') -Force
}

$dumpCmd = "`"$VsDevCmd`" && dumpbin /HEADERS `"$dllDst`" && dumpbin /EXPORTS `"$dllDst`" && dumpbin /DEPENDENTS `"$dllDst`" && dumpbin /IMPORTS `"$dllDst`""
cmd /c $dumpCmd 2>&1 | Out-File -FilePath (Join-Path $logsDir 'dumpbin-win-x64.txt') -Encoding utf8

$dllHash = (Get-FileHash -LiteralPath $dllDst -Algorithm SHA256).Hash.ToLowerInvariant()
$dllLen = (Get-Item -LiteralPath $dllDst).Length
$sig = Get-AuthenticodeSignature -FilePath $dllDst

$manifest = [ordered]@{
    schemaVersion = '1.0.0'
    rid = 'win-x64'
    abiVersion = '0x00010000'
    libraryFileName = 'animusphere_g3_abi_v1.dll'
    sha256 = $dllHash
    byteLength = $dllLen
    architecture = 'x86_64'
    integerWidth = 'LP64'
    threading = 'SingleThreadSequential'
    openBlasVersion = '0.3.30'
    openBlasTarballSha256 = $ExpectedTarballSha
    lapackVersion = '3.12.0'
    authenticodeStatus = $sig.Status.ToString()
    allowedSystemDependents = @(
        'KERNEL32.dll',
        'VCRUNTIME140.dll',
        'api-ms-win-crt-heap-l1-1-0.dll',
        'api-ms-win-crt-math-l1-1-0.dll',
        'api-ms-win-crt-stdio-l1-1-0.dll',
        'api-ms-win-crt-string-l1-1-0.dll',
        'api-ms-win-crt-convert-l1-1-0.dll',
        'api-ms-win-crt-runtime-l1-1-0.dll'
    )
}
$manifest | ConvertTo-Json -Depth 5 | Set-Content -Path (Join-Path $outDir 'native-manifest.json') -Encoding utf8

Write-Output "Built win-x64 native shim: $dllDst ($dllLen bytes, SHA-256: $dllHash, Signature: $($sig.Status))"
