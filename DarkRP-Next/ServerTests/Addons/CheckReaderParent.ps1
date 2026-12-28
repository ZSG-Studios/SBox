#Requires -Version 7.4
# The caller supplies an isolated stock client or SDK fixture and a separately retained test digest.
param(
    [Parameter(Mandatory)][string] $ParentAssembly,
    [Parameter(Mandatory)][string] $ExpectedHash,
    [Parameter(Mandatory)][string] $EngineRoot,
    [string] $WithAdapter
)
. (Join-Path $PSScriptRoot '..\DataFolder.ps1')
. (Join-Path $PSScriptRoot 'OutsideScratch.ps1')
try {
$ErrorActionPreference = 'Stop'
$examples = Join-Path $PSScriptRoot '../../Examples/Addons'
$check = Join-Path $examples 'CheckReaderParent.ps1'
$stock = @{ ParentAssembly = $ParentAssembly; ApprovedParentHash = $ExpectedHash; EngineRoot = $EngineRoot }

function Assert-ReaderReport($arguments, $packs) {
    $report = & $check @arguments | ConvertFrom-Json -AsHashtable
    if ($report.status -cne 'offline-csharp-only' -or $report.parentAssemblySha256 -ne $arguments.ApprovedParentHash -or
        $report.readerSha256.Count -ne $packs.Count) { throw 'Unexpected parent or reader set' }
    foreach ($pack in $packs) {
        $path = "$pack/Assets/$($pack.ToLowerInvariant())/$($pack)Reader.csx"
        if ($report.readerSha256[$path] -cne (Get-FileHash -LiteralPath "$examples/$path").Hash) {
            throw "Mismatched reader digest for $path"
        }
    }
}
function Assert-ReaderRefusal($arguments, $reason) {
    try { & $check @arguments | Out-Null }
    catch {
        if ($_.Exception.Message -notmatch $reason) { throw }
        return
    }
    throw "Expected reader refusal matching $reason"
}

$packs = 'AshPier','PineSteps','BellSquare'
Assert-ReaderReport $stock $packs
$stale = $stock.Clone()
$stale.ApprovedParentHash = $(if ($ExpectedHash.StartsWith('0')) { '1' } else { '0' }) + $ExpectedHash.Substring(1)
Assert-ReaderRefusal $stale 'Compiled parent revision mismatch'
$optional = $stock.Clone()
$optional.IncludeAlderYard = $true
Assert-ReaderRefusal $optional 'Missing optional Alder Yard adapter CityExamples\.AlderYardPresentation'
if ($WithAdapter) {
    $optional.ParentAssembly = $WithAdapter
    $optional.ApprovedParentHash = (Get-FileHash -LiteralPath $WithAdapter).Hash
    Assert-ReaderReport $optional ($packs + 'AlderYard')
}
$parent = (Resolve-Path ([IO.Path]::GetTempPath())).Path
$scratch = Join-Path $parent ("qa-readers-" + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $scratch | Out-Null
try {
    $staged = $stock.Clone()
    $staged.VerifyStage = Join-Path $scratch 'base'
    & "$examples/StageLocal.ps1" -Destination $staged.VerifyStage | Out-Null
    $baseline = & $check @staged
    if (($baseline | ConvertFrom-Json).verifiedStage -cne 'base') { throw 'Base stage missing' }
    foreach ($pack in 'AshPier','PineSteps') {
        $relative = "$pack/Assets/$($pack.ToLowerInvariant())/$($pack)Reader.csx"
        $file = Join-Path $staged.VerifyStage $relative
        $bytes = [IO.File]::ReadAllBytes($file)
        $source = [IO.File]::ReadAllText($file)
        $legacy = $source.Replace('DrawHeldPreview(', 'DrawPreview(')
        if ($source -ceq $legacy) { throw "Stale fixture needs update for $relative" }
        [IO.File]::WriteAllText($file, $legacy)
        Assert-ReaderRefusal $staged ('hash mismatch at ' + [regex]::Escape($relative))
        [IO.File]::WriteAllBytes($file, $bytes)
        if ((& $check @staged) -cne $baseline) { throw "Reader report changed after restoring $relative" }
    }
    'PASS private stale Ash and Pine reader refusals and exact restoration'
} finally {
    $resolved = (Resolve-Path -LiteralPath $scratch).Path
    if ($resolved -ne $scratch -or (Split-Path $resolved -Parent) -ne $parent.TrimEnd('\') -or
        (Get-Item -LiteralPath $resolved).LinkType) { throw 'Unexpected reader cleanup path' }
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
if ((Get-FileHash -LiteralPath $ParentAssembly).Hash -ne $ExpectedHash) { throw 'Parent changed during check' }
'PASS isolated reader parent hashes, stale digest and missing optional adapter'
} finally { Remove-DrnOutsideScratch; Restore-DrnTemp $drnTempOld }
