param([string]$HostDirectory,[string]$Evidence,[string]$NativeDirectory)
$ErrorActionPreference='Stop'
$manifest=Join-Path $Evidence 'guard-input.csv'
Get-Content "$PSScriptRoot/cases.csv" -TotalCount 2 | Set-Content $manifest
function Check([string]$name,[string]$expected) {
    $folder=(New-Item -ItemType Directory "$Evidence/$name").FullName
    $p=Start-Process "$HostDirectory/Animusphere.Desktop.exe" -ArgumentList @("`"$manifest`"","`"$folder`"",$name) -WindowStyle Hidden -Wait -PassThru -RedirectStandardError "$folder/stderr.txt"
    if ($p.ExitCode){throw "$name host exited $($p.ExitCode)"}
    $result=Get-Content -Raw (Join-Path $folder 'open-3-SS-600-1-axial.json') | ConvertFrom-Json
    if($result.status -ne $expected -or $result.modes){throw "$name leaked a point or returned $($result.status)"}
    if($name -eq 'missing-native' -and $result.diagnostics.Code -notcontains 'G3_PACKAGE_INCOMPLETE'){
        throw 'Expected the deployment check to reject the missing package.'
    }
}
Check 'missing-native' 'Failed'
New-Item -ItemType Directory "$HostDirectory/native/win-x64" | Out-Null
Copy-Item "$NativeDirectory/animusphere_g3_abi_v1.dll","$NativeDirectory/native-manifest.json" "$HostDirectory/native/win-x64"
Check 'deadline' 'Cancelled'
