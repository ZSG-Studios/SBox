# Run in CheckCivic's isolated reader fixture with simulated model handles.
param([string]$Root)
. (Join-Path $PSScriptRoot '..\..\DataFolder.ps1')
try {
$ErrorActionPreference = 'Stop'
$scratch = [IO.Directory]::CreateTempSubdirectory('qa-fleet-').FullName
try {
    $docs = "$Root/Docs/Configuration"
    $fleet = "$Root/Examples/Addons/Millhaven/Assets/millhaven/fleet"
    $cart = Get-Content -LiteralPath "$fleet/market_cart.drnveh" -Raw | ConvertFrom-Json
    $generator = "$Root/Docs/Addons/New-VehiclePack.ps1"
    $fields = @{ Workspace=$scratch; VehicleId=$cart.VehicleId; DisplayName=$cart.DisplayName; Model=$cart.Model }
    $pack = & $generator @fields
    & "$Root/ServerTests/AssertPackDestination.ps1" $generator $fields
    $manifest = Get-Content -LiteralPath "$pack/millhaven_fleet.sbproj" -Raw | ConvertFrom-Json
    if ($pack -cne [IO.Path]::Combine($scratch,'millhaven_fleet') -or $manifest.Ident -cne 'millhaven_fleet' -or $manifest.Type -cne 'addon' -or
        $manifest.Metadata.ParentPackage -cne 'local.darkrp_next' -or $manifest.IncludeSourceFiles -isnot [bool] -or
        $manifest.IncludeSourceFiles -or $manifest.Resources -cne 'millhaven/fleet/market_cart.drnveh' -or
        @(Get-ChildItem -LiteralPath $pack -File -Recurse -Force).Count -ne 2) { throw 'Invalid generated vehicle pack' }
    $asset = "$pack/Assets/$($manifest.Resources)"
    $prior = "$docs/vehicle-prices.example.json"
    $proposal = "$scratch/proposal.json"
    Set-Content -LiteralPath $proposal -Value '{"millhaven.market_cart":{"Price":1},"millhaven\u002emarket_cart":{"Price":2}}'
    $duplicate = $false
    try { & "$docs/Compare-VehiclePrices.ps1" -Before $prior -Candidate $proposal -Definitions @($asset) | Out-Null }
    catch { $duplicate = $_.Exception.Message -eq 'Candidate contains a duplicate key.' }
    if (!$duplicate) { throw 'Expected rejection of escaped duplicate millhaven.market_cart' }
    $reports = foreach ($mode in 'missing','withdrawn','blocked','omitted') {
        $next = Get-Content -LiteralPath $prior -Raw | ConvertFrom-Json -AsHashtable
        $next[$cart.VehicleId].Price = 1
        if ($mode -ne 'missing') { $next.Remove('millhaven.survey_pod') }
        if ($mode -eq 'blocked') { $next[$cart.VehicleId] = @{ Purchasable = $false } }
        if ($mode -eq 'omitted') { $next.Clear() }
        $next | ConvertTo-Json | Set-Content -LiteralPath $proposal
        $rows = @(& "$docs/Compare-VehiclePrices.ps1" -Before $prior -Candidate $proposal -Definitions @($asset))
        @{ Mode = $mode; Rows = $rows; Policy = Get-Content -LiteralPath $proposal -Raw }
    }
    [GameManager]::CheckGeneratedFleet((Get-Content -LiteralPath $asset -Raw),
        (Get-Content -LiteralPath "$fleet/market_cart.drnveh" -Raw),
        (Get-Content -LiteralPath "$fleet/survey_pod.drnveh" -Raw),
        (Get-Content -LiteralPath $prior -Raw),($reports | ConvertTo-Json -Depth 5))
} finally {
    $resolved = (Resolve-Path -LiteralPath $scratch).Path
    if ($resolved -ne $scratch -or (Split-Path $resolved -Parent) -ne [IO.Path]::GetTempPath().TrimEnd('\') -or
        (Get-Item -LiteralPath $resolved).LinkType) { throw 'Unexpected vehicle cleanup path' }
    Remove-Item -LiteralPath $resolved -Recurse -Force
}
} finally { Restore-DrnTemp $drnTempOld }
