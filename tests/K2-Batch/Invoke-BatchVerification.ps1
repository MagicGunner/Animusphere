param(
    [Parameter(Mandatory)][string] $NativeDirectory,
    [Parameter(Mandatory)][string] $OutputDirectory,
    [string] $Dotnet = 'D:/00-Code/Animusphere-Toolchain/dotnet/dotnet.exe',
    [switch] $RequireMembers
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$native = (Resolve-Path -LiteralPath $NativeDirectory).Path
$dotnetExe = (Resolve-Path -LiteralPath $Dotnet).Path
$output = New-Item -ItemType Directory -Path $OutputDirectory
$hostPath = Join-Path $output.FullName 'host'
$hostSource = [Security.SecurityElement]::Escape((Join-Path $PSScriptRoot 'BatchVerification.cs'))
$targets = Join-Path $output.FullName 'BatchVerification.targets'
@"
<Project>
  <PropertyGroup Condition="'`$(MSBuildProjectName)' == 'Animusphere.Desktop'">
    <StartupObject>Animusphere.Desktop.K2BatchVerification.BatchVerification</StartupObject>
    <OutputType>Exe</OutputType>
  </PropertyGroup>
  <ItemGroup Condition="'`$(MSBuildProjectName)' == 'Animusphere.Desktop'">
    <Compile Include="$hostSource" />
  </ItemGroup>
</Project>
"@ | Set-Content -Encoding utf8 -LiteralPath $targets

Push-Location -LiteralPath $root
try {
    & $dotnetExe restore Animusphere.slnx --locked-mode
    if ($LASTEXITCODE -ne 0) { throw "Locked restore failed ($LASTEXITCODE)." }
    & $dotnetExe build src/Animusphere.Desktop/Animusphere.Desktop.csproj -c Release --no-restore -o $hostPath "-p:CustomAfterMicrosoftCommonTargets=$targets"
    if ($LASTEXITCODE -ne 0) { throw "Controlled host build failed ($LASTEXITCODE)." }

    $nativeTarget = New-Item -ItemType Directory -Path (Join-Path $hostPath 'native/win-x64')
    foreach ($name in @('animusphere_g3_abi_v1.dll', 'native-manifest.json')) {
        Copy-Item -LiteralPath (Join-Path $native $name) -Destination $nativeTarget.FullName
    }

    $previousDotnetRoot = $env:DOTNET_ROOT
    try {
        $env:DOTNET_ROOT = Split-Path -Parent $dotnetExe
        $arguments = @(Join-Path $output.FullName 'results')
        if ($RequireMembers) { $arguments += '--require-members' }
        & (Join-Path $hostPath 'Animusphere.Desktop.exe') @arguments
        if ($LASTEXITCODE -ne 0) { throw "Controlled host verification failed ($LASTEXITCODE)." }
    }
    finally {
        $env:DOTNET_ROOT = $previousDotnetRoot
    }
}
finally {
    Pop-Location
}
