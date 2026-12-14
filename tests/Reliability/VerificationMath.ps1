using namespace Animusphere.Experiments.G3

# Run after a locked Release build in a fresh PowerShell 7.6+ process.
param(
    [string]$DesktopDirectory = "$PSScriptRoot/../../src/Animusphere.Desktop/bin/Release/net10.0",
    [string]$Python = 'python'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if (![BitConverter]::IsLittleEndian) { throw 'The fixture protocol uses little-endian binary64.' }
foreach ($assembly in 'MathNet.Numerics', 'Animusphere.Cufsm', 'Animusphere.Desktop') {
    [void][Reflection.Assembly]::LoadFrom((Resolve-Path (Join-Path $DesktopDirectory "$assembly.dll")).Path)
}

# Two independent odd components with a paired reversal, plus a pair
# of joined components. The latter contribute two more fixed indices.
$witness = [DenseVerificationMath].Assembly.GetType('Animusphere.Experiments.G3.ReflectedNullity', $true)
$check = $witness.GetMethod('LowerBound', [Reflection.BindingFlags]'Static,NonPublic')
$matrix = [double[,]]::new(12,12)
foreach ($i in 0,1,6,7) {
    $matrix[$i,$i] = 1
    $matrix[($i+4),($i+4)] = -1
    $matrix[$i,($i+2)] = 2
    $matrix[($i+4),($i+2)] = -2
}
# Join the last two odd components into a single even component.
$matrix[6,7] = 1
$matrix[10,11] = -1
if ($check.Invoke($null, (,$matrix)) -ne 4) { throw 'Wrong reflected kernel bound.' }
$matrix[10,11] = [Math]::BitIncrement(-1.0)
if ($check.Invoke($null, (,$matrix)) -ne 0) { throw 'One-ulp perturbation must invalidate reflection.' }
$matrix[10,11] = -1
$matrix[0,2] = $matrix[4,2] = 0
$matrix[2,2] = [double]::Epsilon
if ($check.Invoke($null, (,$matrix)) -ne 0) { throw 'A tiny nonzero diagonal cannot be discarded.' }

# Preserve all bits (including subnormals and signed zero) across the process boundary.
function ConvertTo-MatrixPayload([double[,]]$Matrix) {
    $bytes = [byte[]]::new([Buffer]::ByteLength($Matrix))
    [Buffer]::BlockCopy($Matrix, 0, $bytes, 0, $bytes.Length)
    [Convert]::ToBase64String($bytes)
}

function Write-MatrixCases {
    $rng = [Random]::new(123456)
    foreach ($id in 0..139) {
        $n = 2 + ($id % 5)
        $kind = $id % 4
        $matrices = [Collections.Generic.List[object]]::new()
        foreach ($which in 0..2) {
            $matrix = [double[,]]::new($n, $n)
            for ($i = 0; $i -lt $n; $i++) {
                for ($j = 0; $j -lt $n; $j++) {
                    $x = 2 * $rng.NextDouble() - 1
                    $exponent = switch ($kind) {
                        0 { $rng.Next(-16, 16) }    # Near-cancelling pairs below.
                        1 { $rng.Next(-334, 334) }  # Wide dynamic range.
                        2 { if ($which -eq 1) { $rng.Next(-1010, -970) } else { $rng.Next(-55, 10) } }
                        3 { if ($which -eq 1) { $rng.Next(-540, -480) } else { $rng.Next(-545, -530) } }
                    }
                    $matrix[$i, $j] = [Math]::ScaleB($x, $exponent)
                }
            }
            $matrices.Add($matrix)
        }
        $a = $matrices[0]
        $b = $matrices[1]
        $c = $matrices[2]
        if ($kind -eq 0) {
            for ($i = 0; $i -lt $n; $i++) {
                $b[$i, 1] = $b[$i, 0]
                $c[1, $i] = -[Math]::BitIncrement($c[0, $i])
            }
        }
        $bound = [DenseVerificationMath]::TripleBound($a, $b, $c, $true)
        @{
            id = $id
            a = ConvertTo-MatrixPayload $a
            b = ConvertTo-MatrixPayload $b
            c = ConvertTo-MatrixPayload $c
            value = ConvertTo-MatrixPayload $bound.Item1
            error = ConvertTo-MatrixPayload $bound.Item2
        } | ConvertTo-Json -Compress
    }

    # Scalar tails and both sides of the 4096-byte hasher buffer boundary.
    foreach ($width in 1, 3, 4, 5, 7, 8, 9, 63, 64, 65, 84, 192, 240) {
        $a = [double[,]]::new(6, 8)
        $b = [double[,]]::new(8, $width)
        foreach ($matrix in $a, $b) {
            for ($i = 0; $i -lt $matrix.GetLength(0); $i++) {
                for ($j = 0; $j -lt $matrix.GetLength(1); $j++) {
                    $matrix[$i, $j] = [Math]::ScaleB(2 * $rng.NextDouble() - 1, $rng.Next(-30, 30))
                }
            }
        }
        $a[0, 1] = 0.0
        $b[0, 0] = -0.0
        $b[1, 0] = [double]::Epsilon
        @{
            width = $width
            a = ConvertTo-MatrixPayload $a
            b = ConvertTo-MatrixPayload $b
            value = ConvertTo-MatrixPayload ([DenseVerificationMath]::MatMul($a, $b))
            absolute = ConvertTo-MatrixPayload ([DenseVerificationMath]::MatMulAbs($a, $b))
            rows = [DenseVerificationMath]::Sha256RowMajorStreaming($b)
            columns = [DenseVerificationMath]::Sha256ColMajorStreaming($b)
        } | ConvertTo-Json -Compress
    }
}

Write-Output "Certifier $([G3OnlineCertifier]::CertifierVersion), SIMD $([Numerics.Vector]::IsHardwareAccelerated), lanes $([Numerics.Vector[double]]::Count)"
Write-MatrixCases | & $Python "$PSScriptRoot/verification_math.py"
if ($LASTEXITCODE -ne 0) { throw "Independent matrix checks failed ($LASTEXITCODE)." }
