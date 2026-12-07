param([Parameter(Mandatory)][string]$Work,[string]$BasePython='C:/Python/3.11/python.exe')
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$true
$w=Join-Path $Work 'wheels'
New-Item -ItemType Directory $w | Out-Null
$pins=@(
    @('numpy','2.4.6','numpy-2.4.6-cp311-cp311-win_amd64.whl'),
    @('scipy','1.17.1','scipy-1.17.1-cp311-cp311-win_amd64.whl'),
    @('python-flint','0.9.0','python_flint-0.9.0-cp310-abi3-win_amd64.whl'),
    @('psutil','7.2.2','psutil-7.2.2-cp37-abi3-win_amd64.whl'),
    @('threadpoolctl','3.8.0','threadpoolctl-3.8.0-py3-none-any.whl'))
foreach ($p in $pins) {
    $uri="https://pypi.org/pypi/$($p[0])/$($p[1])/json"
    $release=Invoke-RestMethod $uri
    $f=@($release.urls | Where-Object filename -eq $p[2])
    if ($f.Count -ne 1 -or ([uri]$f[0].url).Host -ne 'files.pythonhosted.org'){throw $uri}
    $file=Join-Path $w $f[0].filename
    Invoke-WebRequest $f[0].url -OutFile $file
    if ((Get-FileHash $file).Hash -ne $f[0].digests.sha256){throw $file}
    "$uri $($f[0].url) $($f[0].digests.sha256)" | Add-Content "$Work/wheels.log"
}
& $BasePython -I -m venv "$Work/env"
& "$Work/env/Scripts/python.exe" -I -m pip --isolated install --no-index --find-links $w numpy==2.4.6 scipy==1.17.1 python-flint==0.9.0 psutil==7.2.2 threadpoolctl==3.8.0 *> "$Work/install.log"
exit $LASTEXITCODE
