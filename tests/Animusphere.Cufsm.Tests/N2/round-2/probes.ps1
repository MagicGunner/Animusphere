param([Parameter(Mandatory)]$RepoRoot,[Parameter(Mandatory)]$Work,[Parameter(Mandatory)]$NativeDir,[Parameter(Mandatory)]$Archive,[Parameter(Mandatory)]$FaultDll)
$ErrorActionPreference='Stop'
Set-Location $RepoRoot
$stage="$Work/budget-build"
New-Item -Force -ItemType Directory $stage | Out-Null
$bin="$RepoRoot/experiments/G3/src/Animusphere.Experiments.G3/bin/Release/net10.0"
Copy-Item "$PSScriptRoot/budget.cs.in" "$stage/Program.cs"
@"
<Project Sdk="Microsoft.NET.Sdk">
<PropertyGroup><TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup>
<ItemGroup><Reference Include="Animusphere.Experiments.G3"><HintPath>$bin/Animusphere.Experiments.G3.dll</HintPath></Reference><Reference Include="Animusphere.Cufsm"><HintPath>$bin/Animusphere.Cufsm.dll</HintPath></Reference></ItemGroup>
</Project>
"@ | Set-Content "$stage/Budget.csproj"
dotnet build "$stage/Budget.csproj" -c Release *> "$Work/budget-build.log"
$rc=$LASTEXITCODE
$rc > "$Work/budget-build.exit"
if($rc){exit $rc}
foreach($name in @('Animusphere.Experiments.G3.dll','Animusphere.Cufsm.dll')){
    if((Get-FileHash "$bin/$name").Hash -ne (Get-FileHash "$stage/bin/Release/net10.0/$name").Hash){throw $name}
}
& "$stage/bin/Release/net10.0/Budget.exe" $NativeDir $Work $Archive $FaultDll
exit $LASTEXITCODE
