param($RepoRoot,$Work,$NativeDir,$Archive,[switch]$BasesOnly,[switch]$ResourcesOnly)
$ErrorActionPreference='Stop'
Set-Location $RepoRoot
$stage=Join-Path $Work 'capture-build'
New-Item -ItemType Directory -Force $stage | Out-Null
$bin=Join-Path $RepoRoot 'experiments/G3/src/Animusphere.Experiments.G3/bin/Release/net10.0'
Copy-Item "$PSScriptRoot/capture.cs.in" "$stage/Program.cs"
@"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup>
  <ItemGroup>
    <Reference Include="Animusphere.Experiments.G3"><HintPath>$bin/Animusphere.Experiments.G3.dll</HintPath></Reference>
    <Reference Include="Animusphere.Cufsm"><HintPath>$bin/Animusphere.Cufsm.dll</HintPath></Reference>
  </ItemGroup>
</Project>
"@ | Set-Content "$stage/Observer.csproj"
dotnet build "$stage/Observer.csproj" -c Release *> "$Work/capture-build.log"
if($LASTEXITCODE){exit $LASTEXITCODE}
foreach($name in @('Animusphere.Experiments.G3.dll','Animusphere.Cufsm.dll')){
  if((Get-FileHash "$bin/$name").Hash -ne (Get-FileHash "$stage/bin/Release/net10.0/$name").Hash){throw $name}
}
$argv=@($NativeDir,$Work,$RepoRoot,$Archive)
if($BasesOnly){$argv += "bases"}
if($ResourcesOnly){$argv += "resources"}
& "$stage/bin/Release/net10.0/Observer.exe" @argv
exit $LASTEXITCODE
