param([Parameter(Mandatory)][string]$Evidence)
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $Evidence).Path
$rows=foreach($batch in '.','supplement'){
    $comparison=Join-Path $root "$batch/comparison.csv"
    foreach($row in Import-Csv -LiteralPath $comparison){
        $relative="$batch/actual/$($row.id).json"
        $actual=Get-Content -Raw -LiteralPath (Join-Path $root $relative) | ConvertFrom-Json
        $mode=$actual.modes | Select-Object -First 1
        $row | Add-Member -NotePropertyMembers ([ordered]@{
            reducedOrder=$actual.size.ReducedOrder
            referenceN=$actual.VariableStress.ReferenceAxialForceN
            referenceMxNmm=$actual.VariableStress.ReferenceMomentXMxNmm
            referenceMzNmm=$actual.VariableStress.ReferenceMomentZMzNmm
            fixedN=$actual.FixedAxialForceN
            criticalN=$mode.CriticalAxialForceN
            criticalMxNmm=$mode.CriticalMomentXMxNmm
            criticalMzNmm=$mode.CriticalMomentZMzNmm
            evidence=$relative
        }) -PassThru
    }
}
$rows | Export-Csv -LiteralPath "$root/points.csv" -NoTypeInformation -UseQuotes AsNeeded -Encoding utf8
$paths=@($rows.evidence)+@('comparison.csv','supplement/comparison.csv','refinement.csv','points.csv',
    'save.json','reopen.json','member.animusphere','deadline/open-3-SS-600-1-axial.json',
    'missing-native/open-3-SS-600-1-axial.json','host/native/win-x64/animusphere_g3_abi_v1.dll','host/native/win-x64/native-manifest.json')
$paths | ForEach-Object {
    $hash=Get-FileHash -LiteralPath (Join-Path $root $_) -Algorithm SHA256
    "$($hash.Hash.ToLowerInvariant())  $_"
} | Set-Content -LiteralPath "$root/SHA256SUMS" -Encoding utf8
