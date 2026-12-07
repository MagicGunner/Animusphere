#requires -Version 7
param([Parameter(Mandatory)][string]$Package,[Parameter(Mandatory)][string]$Evidence)
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$false
$repo=Split-Path $PSScriptRoot
$Package=[IO.Path]::GetFullPath($Package)
$Evidence=[IO.Path]::GetFullPath($Evidence)
if(Test-Path -LiteralPath $Evidence){throw 'Use a new replay directory'}
if($Evidence.StartsWith($Package+'\',[StringComparison]::OrdinalIgnoreCase) -or $Package -eq $Evidence){throw 'Keep replay output outside the package'}
New-Item -ItemType Directory -Path $Evidence | Out-Null
$n2='D:/00-Code/Animusphere-Evidence/N2/73c06ce-round-4-win-x64-32dfc4ff'
$g2='D:/00-Code/Animusphere-Evidence/G2/8ce38ef'
$editor="$Package/Editor"
$native="$editor/native/win-x64"
$indexPath="$n2/all-files.csv"
if((Get-FileHash -LiteralPath $indexPath).Hash -ne '0fd045d88db112278e1d98b47e13cf4d71a5c55210b7c1ea2464e017aa0c891f'){throw 'N2 archive manifest SHA mismatch'}
$index=Import-Csv -LiteralPath $indexPath
function Run([string]$Name,[string]$Exe,[string[]]$Argv){
    & $Exe @Argv *> "$Evidence/$Name.log"
    $code=$LASTEXITCODE
    [ordered]@{name=$Name;cwd=$PWD.Path;exe=$Exe;args=$Argv;exit=$code} |
        ConvertTo-Json -Compress | Add-Content "$Evidence/commands.jsonl"
    if($code){throw "$Name exit $code. See $Evidence/$Name.log"}
}
function Audit-Material([string]$Relative){
    $indexed=@($index | Where-Object path -eq $Relative)
    if($indexed.Count -ne 1 -or (Get-FileHash -LiteralPath "$n2/$Relative").Hash -ne $indexed[0].sha256){throw "Evidence SHA mismatch: $Relative"}
}
function Copy-Material([string]$Relative){
    Audit-Material $Relative
    $target=Join-Path $Evidence $Relative
    New-Item -ItemType Directory -Force (Split-Path $target) | Out-Null
    Copy-Item -LiteralPath "$n2/$Relative" -Destination $target
}
function Build-Observer([string]$Name,[string]$Code){
    $dir=(New-Item -ItemType Directory "$Evidence/$Name").FullName
    Set-Content -LiteralPath "$dir/Program.cs" -Value $Code
    $escaped=[Security.SecurityElement]::Escape($editor)
    @"
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable><ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <ItemGroup>
    <Reference Include="Animusphere.Desktop"><HintPath>$escaped/Animusphere.Desktop.dll</HintPath></Reference>
    <Reference Include="Animusphere.Cufsm"><HintPath>$escaped/Animusphere.Cufsm.dll</HintPath></Reference>
    <Reference Include="MathNet.Numerics"><HintPath>$escaped/MathNet.Numerics.dll</HintPath></Reference>
  </ItemGroup>
</Project>
"@ | Set-Content "$dir/$Name.csproj"
    Run "$Name-build" dotnet @('build',"$dir/$Name.csproj",'-c','Release')
    $bin="$dir/bin/Release/net10.0"
    foreach($item in 'Animusphere.Desktop.dll','Animusphere.Cufsm.dll'){
        $hash=(Get-FileHash -LiteralPath "$bin/$item").Hash
        if($hash -ne (Get-FileHash -LiteralPath "$editor/$item").Hash){throw "Replay assembly differs: $item"}
        "$Name $item $hash" | Add-Content "$Evidence/assembly-sha256.txt"
    }
    "$bin/$Name.exe"
}
Push-Location $repo
try {
    $fault='signed-native/native-fault/win-x64/animusphere_g3_abi_fault_fixture.dll'
    $queryFault='query-fixture/Release/query_fault_fixture.dll'
    $allocation='alloc-build/Release/n2_r4_alloc.dll'
    foreach($rel in $fault,$queryFault,$allocation,'env/Scripts/python.exe','evaluate.py','endpoints.json'){Audit-Material $rel}
    foreach($scope in 'inputs/connected-8-','j_inputs/','reference-v2/','independent-g2-roots/'){
        foreach($item in $index){if($item.path.StartsWith($scope)){Copy-Material $item.path}}
    }
    foreach($rel in 'R4Observer.cs','ExitChecks.cs','RecoveryException.cs','alloc-source/allocation-fixture.c'){Copy-Material $rel}
    $preflight=Get-Content -Raw "$n2/preflight.json" | ConvertFrom-Json
Audit-Material 'preflight.json'
$basePython=$preflight.base
if((Get-FileHash -LiteralPath $basePython).Hash -ne $preflight.baseSha){throw 'Python base SHA mismatch'}
$pythonDll=Join-Path (Split-Path $basePython) 'python311.dll'
if((Get-FileHash -LiteralPath $pythonDll).Hash -ne $preflight.pythonDllSha){throw 'Python DLL SHA mismatch'}
Run python-venv $basePython @('-m','venv',"$Evidence/python-env")
$python="$Evidence/python-env/Scripts/python.exe"
$wheelDirectory=(New-Item -ItemType Directory "$Evidence/wheels").FullName
$wheels=@(foreach($line in $preflight.wheels){
    $null,$url,$sha=$line -split ' '
    $uri=[uri]$url
    if($uri.Scheme -ne 'https' -or $uri.Host -ne 'files.pythonhosted.org'){throw 'Unexpected wheel source'}
    $target=Join-Path $wheelDirectory ([IO.Path]::GetFileName($uri.LocalPath))
    Invoke-WebRequest -Uri $uri -OutFile $target
    if((Get-FileHash -LiteralPath $target).Hash -ne $sha){throw "Wheel SHA mismatch: $target"}
    $target
})
Run python-install $python (@('-m','pip','install','--no-index','--no-deps') + $wheels)
    Run python-versions $python @('-B','-c','import sys,numpy,scipy,flint; print(sys.version,numpy.__version__,scipy.__version__,flint.__version__)')

    $launcher=Build-Observer Launcher @'
using System.Reflection;
using Animusphere.Experiments.G3;
var entry = typeof(G3OnlineCertifier).Assembly.GetType("Animusphere.Experiments.G3.Program", true)!;
return (int)entry.GetMethod("Main", BindingFlags.Static | BindingFlags.Public)!.Invoke(null, [args])!;
'@
    $observer=Build-Observer R4Observer (Get-Content -Raw "$Evidence/R4Observer.cs")
    $exitCheck=Build-Observer ExitChecks (Get-Content -Raw "$Evidence/ExitChecks.cs")
    $recover=Build-Observer RecoveryException (Get-Content -Raw "$Evidence/RecoveryException.cs")
    Run r4-observe $observer @($Evidence,"$Evidence/r4-raw",$native,"$n2/$queryFault","$n2/$allocation")
    Run normal-exit $exitCheck @($Evidence,$native)
    Run recovery-exception $recover @($Evidence,$native,"$n2/$queryFault")
    $judge=Get-Content -Raw "$n2/evaluate.py"
    $end=$judge.IndexOf('commands={')
    if($end -lt 0){throw 'N2 judge boundary not found'}
    $judge=$judge.Substring(0,$end)+@'

result = 'Pass' if all(x['result']=='Pass' for x in rows) else 'Failed'
(t/'b-lifecycle-decision.json').write_text(json.dumps({'result':result,'checks':rows},indent=2),encoding='utf-8')
print(result,len(rows),[(x['id'],x['checks']) for x in rows if x['result']!='Pass'])
sys.exit(int(result!='Pass'))
'@
    Set-Content -LiteralPath "$Evidence/judge-lifecycle.py" -Value $judge
    Run lifecycle-verdict $python @('-B',"$Evidence/judge-lifecycle.py",$Evidence,$n2)
    Audit-Material 'n2-fault-build/Release/n2_solve_fault_fixture.dll'
    if((Get-FileHash -LiteralPath "$native/animusphere_g3_abi_v1.dll").Hash -ne
       (Get-FileHash -LiteralPath "$n2/signed-native/native-out/win-x64/animusphere_g3_abi_v1.dll").Hash){
        throw 'Returned-witness native DLL differs from the packaged DLL'
    }
    $returned=Build-Observer Formal16 (Get-Content -Raw 'experiments/G3-R/resource-guard/n2-final/Program.cs')
    Run formal16 $returned @($n2,"$Evidence/formal16-results")
    $witnesses=@(Get-Content -Raw "$Evidence/formal16-results/witnesses.json" | ConvertFrom-Json)
    if($witnesses.Count -ne 16 -or @($witnesses | Where-Object {!$_.pass}).Count){throw 'Returned-witness replay failed'}

    Run resource28 $launcher @('verify-resource-guard','--native-dir',$native,'--fault-dll',"$n2/$queryFault",'--g2-archive',$g2,'--out',"$Evidence/resource")
    Run abi33 $launcher @('verify-abi','--native-dir',$native,'--fault-dll',"$n2/$fault",'--out',"$Evidence/abi")
    Run boundary16 $launcher @('verify-g3r','--native-dir',$native,'--repo-root',$repo,'--g2-archive',$g2,'--out',"$Evidence/gaps")
    $full="$Evidence/run/developer/full_run"
    Run certify192 $launcher @('certify-all','--native-dir',$native,'--repo-root',$repo,'--g2-archive',$g2,'--out',$full)
    Run endpoints $python @('-B','experiments/G3-R/resource-guard/compare_endpoints.py',$full,"$n2/endpoints.json")
    $capture=Build-Observer Capture (Get-Content -Raw 'tests/Animusphere.Cufsm.Tests/N2/capture.cs.in')
    Run capture192 $capture @($native,$Evidence,$repo,$g2)
    Run compare192 $python @('-B','tests/Animusphere.Cufsm.Tests/N2/compare.py',$repo,$Evidence,$g2,"$Evidence/pairs.json")
} finally { Pop-Location }
