#requires -Version 7
[CmdletBinding()]
param(
    [string]$DotnetRoot = 'D:/00-Code/Animusphere-Toolchain/dotnet',
    [string]$NativeDirectory = 'D:/00-Code/Animusphere-Evidence/N2/73c06ce-round-4-win-x64-32dfc4ff/signed-native/native-out/win-x64',
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Debug',
    [switch]$Verify,
    [string]$RiderPath
)
$ErrorActionPreference = 'Stop'
if (!$IsWindows -or [Runtime.InteropServices.RuntimeInformation]::ProcessArchitecture -ne 'X64') {
    throw 'Run in Windows x64 PowerShell.'
}
$repo = (Resolve-Path -LiteralPath "$PSScriptRoot/../../..").Path
$dotnet = (Resolve-Path -LiteralPath "$DotnetRoot/dotnet.exe").Path
$native = (Resolve-Path -LiteralPath $NativeDirectory).Path
$expected = @{
    'animusphere_g3_abi_v1.dll' = 'c77ed74d1dba7be55c6f51ecf8dffb6156a9c3f9792ab4422a3efdbbf3793c50'
    'native-manifest.json' = '01576af2556212cb42acfc3b3e64e2d7c54f2f5f504df312c4562d3f67f4c1f5'
}
foreach ($name in $expected.Keys) {
    if ((Get-FileHash -LiteralPath "$native/$name").Hash -ne $expected[$name]) {
        throw "Wrong frozen G3-R source hash for $name."
    }
}
$oldPath = $env:PATH
$oldRoot = $env:DOTNET_ROOT
$oldX64 = $env:DOTNET_ROOT_X64
Push-Location $repo
try {
    $env:DOTNET_ROOT = $env:DOTNET_ROOT_X64 = Split-Path $dotnet
    $env:PATH = "$env:DOTNET_ROOT;$env:PATH"
    $version = & $dotnet --version
    if ($LASTEXITCODE -or $version -notlike '10.0.1??') { throw "Check global.json and SDK. Found $version." }
    [xml]$profile = Get-Content -LiteralPath '.run/Animusphere.Desktop.run.xml' -Raw
    $run = $profile.component.configuration
    $target = $run.SelectSingleNode("option[@name='PROJECT_PATH']").value
    if ($run.type -ne 'DotNetProject' -or $target -cne '$PROJECT_DIR$/src/Animusphere.Desktop/Animusphere.Desktop.csproj') {
        throw 'The shared Rider configuration must target Animusphere.Desktop.'
    }
    & $dotnet restore Animusphere.slnx --locked-mode
    if ($LASTEXITCODE) { throw 'Locked restore failed.' }
    & $dotnet build src/Animusphere.Desktop -c $Configuration --no-restore
    if ($LASTEXITCODE) { throw 'Desktop build failed.' }
    $output = "$repo/src/Animusphere.Desktop/bin/$Configuration/net10.0"
    $app = (Get-Item -LiteralPath "$output/Animusphere.Desktop.exe")
    foreach ($folder in "$output/native", "$output/native/win-x64") {
        if (!(Test-Path -LiteralPath $folder)) { New-Item -ItemType Directory -Path $folder | Out-Null }
        if ((Get-Item -LiteralPath $folder).Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw "Refusing redirected native directory $folder."
        }
    }
    foreach ($name in $expected.Keys) {
        $dest = "$output/native/win-x64/$name"
        if (!(Test-Path -LiteralPath $dest)) { [IO.File]::Copy("$native/$name", $dest, $false) }
        if ((Get-FileHash -LiteralPath $dest).Hash -ne $expected[$name]) {
            throw "Wrong G3-R output hash. Check $dest before rebuilding."
        }
    }
    Write-Output "$($app.FullName) $($app.VersionInfo.ProductVersion) SDK $version"
    if ($Verify) {
        $evidence = "$repo/artifacts/startup/$Configuration-$([guid]::NewGuid().ToString('N'))"
        New-Item -ItemType Directory -Path $evidence | Out-Null
        Write-Output "Evidence $evidence"
        foreach ($item in @(@('--verify-b-production','backend/b-product-check.json'), @('--verify-product','desktop/verified.txt'))) {
            $file = Join-Path $evidence $item[1]
            $arguments = @($item[0], ('"' + (Split-Path $file) + '"'))
            $result = Start-Process -FilePath $app.FullName -ArgumentList $arguments -WorkingDirectory $repo -WindowStyle Hidden -PassThru -Wait
            Write-Output "$($item[0]) exit $($result.ExitCode)"
            if ($result.ExitCode -or !(Test-Path -LiteralPath $file)) { throw "Missing successful verification of $file" }
        }
    }
    if ($RiderPath) {
        $rider = (Resolve-Path -LiteralPath $RiderPath).Path
        if ((Split-Path -Leaf $rider) -ne 'rider64.exe') { throw 'Specify rider64.exe.' }
        Start-Process -FilePath $rider -ArgumentList ('"' + (Join-Path $repo 'Animusphere.slnx') + '"') -WorkingDirectory $repo
    }
}
finally {
    Pop-Location
    $env:PATH = $oldPath
    $env:DOTNET_ROOT = $oldRoot
    $env:DOTNET_ROOT_X64 = $oldX64
}
