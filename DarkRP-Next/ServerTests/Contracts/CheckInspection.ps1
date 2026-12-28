. (Join-Path $PSScriptRoot '..\DataFolder.ps1')
try {
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/Invoke-Contract.ps1"
$root = Join-Path $PSScriptRoot '../..'
$rp = "$root/Code/Roleplay"
$sources = @(
    "$PSScriptRoot/../../Code/Roleplay/Core/Shared/DrnMoney.cs"
    "$PSScriptRoot/../../Code/Roleplay/Core/Server/GameManager.ReplyHints.Server.cs"
    "$PSScriptRoot/HostData.cs"
    "$PSScriptRoot/Delivery/Doubles.cs"
    "$PSScriptRoot/Commerce/Engine.cs"
    "$PSScriptRoot/Inspection/Scene.cs"
    "$PSScriptRoot/Inspection/Checks.cs"
    "$PSScriptRoot/Inspection/Grants.cs"
    "$PSScriptRoot/Inspection/Vacancies.cs"
    "$PSScriptRoot/Inspection/Quotes.cs"
    "$PSScriptRoot/Inspection/TitleAccess.cs"
    "$PSScriptRoot/Inspection/DoorInteraction.cs"
    "$PSScriptRoot/Inspection/ClockLane.cs"
    "$root/Examples/Addons/Compiled/ClockLaneDoors.Server.cs"
    "$root/Examples/Addons/Compiled/ClockLaneDoors.Interactive.Server.cs"
    "$rp/Modules/Property/Shared/PropertyDoorInteraction.cs"
    "$rp/Modules/Property/Shared/PropertyDoorInteraction.Status.cs"
    "$rp/Core/Shared/DrnPropertyDoors.cs"
    "$rp/Core/Shared/DrnPropertyDoorStatus.cs"
    "$PSScriptRoot/Inspection/ExternalDoorRights.cs"
    "$rp/Api/Property.Server.cs"
    "$PSScriptRoot/Inspection/RecoveryLocks.cs"
    "$PSScriptRoot/Inspection/Cancellation.cs"
    "$rp/Core/Server/PropertyRecoveryLocks.Server.cs"
    "$rp/Core/Server/PropertySettlement.Server.cs"
    "$rp/Core/Server/PropertySettlementRecovery.Server.cs"
    "$rp/Core/Server/Accounts/ProfileJournal.Server.cs"
    "$rp/Core/Server/Accounts/ProfileJournal.Processing.Server.cs"
    "$rp/Core/Server/Accounts/ProfileJournal.Rolling.Server.cs"
    "$rp/Core/Server/Accounts/ProfileJournal.Cash.Server.cs"
    "$rp/Core/Server/Accounts/ProfileJournal.Items.Server.cs"
    "$rp/Core/Server/Accounts/TransferJournal.Server.cs"
    "$rp/Core/Server/Accounts/Purchase.Server.cs"
    "$PSScriptRoot/../Gameplay/TestJournal.cs"
    "$rp/Core/Server/GameManager.PropertyReservation.Server.cs"
    "$rp/Core/Server/GameManager.PropertyQuotes.Server.cs"
    "$rp/Core/Server/GameManager.PropertyPurchase.Server.cs"
    "$PSScriptRoot/Inspection/PurchaseStart.cs"
    "$PSScriptRoot/Inspection/Boards.cs"
    "$rp/Modules/Communication/Server/GameManager.Noticeboard.Server.cs"
    "$rp/Modules/Communication/Shared/GameManager.Noticeboard.cs"
    "$rp/Extensions/NoticeAdmission.Server.cs"
    "$rp/Extensions/DenyRuleRegistry.cs"
    "$rp/Extensions/NoticeboardResource.cs"
    "$rp/Extensions/AddonMetadata.cs"
    "$rp/Extensions/AddonReplacements.cs"
    "$rp/Extensions/AddonReplacements.Server.cs"
    "$rp/Extensions/NoticeboardCatalog.cs"
    "$rp/Extensions/NoticeboardBinding.cs"
    "$rp/Extensions/NoticeboardMarker.cs"
    "$PSScriptRoot/Inspection/Intents.cs"
    "$PSScriptRoot/Inspection/Funds.cs"
    "$rp/Modules/Economy/Server/PropertyIntents/PropertyIntentFunds.Server.cs"
    "$PSScriptRoot/Inspection/Replay.cs"
    "$rp/Modules/Economy/Server/PropertyIntents/PropertyIntentReplay.Server.cs"
    "$PSScriptRoot/Inspection/Boundary.cs"
    "$PSScriptRoot/Inspection/FundingBoundary.cs"
    "$rp/Core/Server/PropertyRecoveryBoundary.Server.cs"
    "$PSScriptRoot/Inspection/Recovery.cs"
    "$rp/Modules/Economy/Server/PropertyIntents/PropertyIntentRecovery.Server.cs"
    "$PSScriptRoot/Inspection/Reconciliation.cs"
    "$rp/Modules/Economy/Server/PropertyIntents/PropertyIntentReconciliation.Server.cs"
    "$rp/Modules/Economy/Server/PropertyIntents/PropertyIntentJournal.Server.cs"
    "$rp/Modules/Economy/Server/PropertyIntents/PropertyFundsJournal.Server.cs"
    "$rp/Modules/Economy/Server/PropertyIntents/PropertyFundsStore.Server.cs"
    "$rp/Modules/Economy/Server/PropertyIntents/PropertyIntentStore.Server.cs"
    "$rp/Configuration/PropertySharingPolicy.Server.cs"
    "$rp/Core/Server/GameManager.PropertyGrants.Server.cs"
    "$rp/Core/Shared/GameManager.PropertyGrants.cs"
    "$rp/Core/Shared/GameManager.PropertyAccessList.cs"
    "$rp/Core/Shared/GameManager.MyPropertyRights.cs"
    "$rp/Modules/Parties/Shared/DrnParty.cs"
    "$rp/Modules/Property/Server/GameManager.AccessList.Server.cs"
    "$rp/Modules/Property/Server/GameManager.MyRights.Server.cs"
    "$rp/Modules/Property/Server/LocalPropertyJournal.Server.cs"
    "$rp/Modules/Property/Server/PropertyAccess.Server.cs"
    "$rp/Modules/Property/Server/PropertyAcquisition.Server.cs"
    "$rp/Modules/Property/Server/PropertyCancellation.Server.cs"
    "$rp/Modules/Property/Server/PropertyContinuity.Server.cs"
    "$rp/Modules/Property/Server/PropertyContinuitySet.Server.cs"
    "$rp/Modules/Property/Server/PropertyDoorInteraction.Server.cs"
    "$rp/Modules/Property/Server/PropertyJournal.Server.cs"
    "$rp/Modules/Property/Server/PropertyOwners.Server.cs"
    "$rp/Modules/Property/Server/PropertyPreHold.Server.cs"
    "$rp/Modules/Property/Server/PropertyProvisioning.Server.cs"
    "$rp/Modules/Property/Server/PropertyRecoveryAccess.Server.cs"
    "$rp/Modules/Property/Server/PropertyRelease.Server.cs"
    "$rp/Modules/Property/Server/PropertySnapshot.Server.cs"
    "$rp/Modules/Property/Server/PropertyTitleLookup.Server.cs"
    "$rp/Modules/Property/Server/PropertyUnusedHold.Server.cs"
    "$rp/Modules/Property/Server/PropertyVacancy.Server.cs"
    "$rp/Core/Server/PropertyBindings.Server.cs"
    "$rp/Core/Server/GameManager.Property.Server.cs"
    "$rp/Core/Shared/GameManager.Property.cs"
    "$rp/Extensions/PropertyDoorMarker.cs"
    "$rp/Extensions/PropertyGroupCatalog.cs"
    "$rp/Extensions/PropertyGroupResource.cs"
    "$rp/Configuration/PropertyPrices.Server.cs"
    "$rp/Configuration/PolicyValidation.Server.cs"
    "$rp/Configuration/PropertyLabels.Server.cs"
    "$rp/Configuration/PropertyDirectory.Server.cs"
    "$rp/Configuration/PurchasePriceRules.Server.cs"
    "$rp/Configuration/ShopPrices.Server.cs"
    "$rp/Configuration/AddonSettingsResource.cs"
    "$PSScriptRoot/Civic/EngineTime.cs"
    "$rp/Configuration/RpConfig.Bank.Server.cs"
    "$rp/Configuration/RpConfig.BuiltinTints.Server.cs"
    "$rp/Configuration/RpConfig.Live.Server.cs"
    "$rp/Configuration/RpConfig.Server.cs"
    "$rp/Configuration/RpConfig.ShopPrices.Server.cs"
    "$rp/Configuration/RpSettings.Addons.Server.cs"
    "$rp/Configuration/RpSettings.Bank.Server.cs"
    "$rp/Configuration/RpSettings.Loadout.Server.cs"
    "$rp/Configuration/RpSettings.Server.cs"
    "$rp/Configuration/RpSettings.Vehicles.Server.cs"
    "$rp/Api/Jobs.cs"
    "$rp/Api/DeliveryEvents.Server.cs"
    "$rp/Api/InventorySearch.cs"
    "$rp/Core/Server/GameManager.Roleplay.Server.cs"
    "$rp/Modules/Jobs/Server/GameManager.BuiltinJobs.Server.cs"
    "$rp/Configuration/BuiltinJobPolicy.Server.cs"
    "$rp/Core/Server/GameManager.Reader.Server.cs"
    "$PSScriptRoot/Reader.cs"
    "$rp/Extensions/PostCommitEvents.cs"
    "$rp/Modules/Jobs/Server/Delivery.Server.cs"
    "$rp/Core/Server/Accounts/ProfileContracts.Server.cs"
    "$rp/Modules/Characters/Server/Profiles.Admission.Server.cs"
    "$rp/Modules/Characters/Server/Profiles.Equipment.Server.cs"
    "$rp/Modules/Characters/Server/Profiles.Items.Server.cs"
    "$rp/Modules/Characters/Server/Profiles.Processing.Server.cs"
    "$rp/Modules/Characters/Server/Profiles.Rolling.Server.cs"
    "$rp/Modules/Characters/Server/Profiles.Server.cs"
    "$rp/Core/Server/Accounts/Rewards.Server.cs"
    "$rp/Core/Server/Accounts/Transfer.Server.cs"
)
# Exercise the client recovery hook against the actual adapter and simulated host.
$player = Get-Content -LiteralPath "$root/Code/Player/Player.cs" -Raw
# The hook lives in DarkRP Next's own client-only Player partial since the upstream restore (Player.cs stays unedited).
$doorPartial = Get-Content -LiteralPath "$rp/Modules/Property/Shared/Player.PropertyDoor.cs" -Raw
$hook = [regex]::Match($doorPartial, '(?s)\A#if !SERVER\b.*?(internal bool HasPropertyDoorAim\(.*?void PlayerController\.IEvents\.FailPressing\(\).*?)\r?\n\}\s*#endif\s*\z')
$local = [regex]::Match($player, 'public bool IsLocalPlayer => [^;]+;')
if (!$hook.Success -or !$local.Success) { throw 'Review local door input hook boundaries' }
$inputFixture = Get-Content -LiteralPath "$PSScriptRoot/Inspection/DoorInput.cs" -Raw
$generated = [IO.Path]::Combine([IO.Path]::GetTempPath(), "qa-door-$([guid]::NewGuid()).cs")
# Compile the shared adapter again in its client branch, with an inert RPC body.
$direct = [IO.Path]::ChangeExtension($generated,'client.cs')
$adapter = Get-Content -LiteralPath "$rp/Modules/Property/Shared/PropertyDoorInteraction.cs" -Raw
$clientAdapter = $adapter.Replace('namespace DarkRPNext;', 'namespace DarkRPNext.DoorClient; using Player = global::DoorPlayer;')
$hookBody = $hook.Groups[1].Value
$pressMarker = 'void PlayerController.IEvents.FailPressing()'
$pressAt = $hookBody.IndexOf($pressMarker, [StringComparison]::Ordinal)
if ($pressAt -le 0 -or $hookBody.LastIndexOf($pressMarker, [StringComparison]::Ordinal) -ne $pressAt) {
    throw 'Review generated client door aim boundary'
}
$aim = $hookBody.Substring(0, $pressAt)
$aimParameter = '(\bHasPropertyDoorAim\(\s*)(?:DarkRPNext\.)?PropertyDoorInteraction(?=\s+interaction\b)'
if ([regex]::Matches($aim, $aimParameter).Count -ne 1) { throw 'Review generated client door aim parameter' }
$aim = [regex]::Replace($aim, $aimParameter, '${1}DarkRPNext.DoorClient.PropertyDoorInteraction')
try {
    [IO.File]::WriteAllText($direct, "#undef SERVER`n$clientAdapter")
    $inputFixture += "`nsealed partial class DoorPlayer { $aim }"
    [IO.File]::WriteAllText($generated, $inputFixture.Replace('// PLAYER_INPUT', $local.Value + [Environment]::NewLine + $hook.Groups[1].Value))
    $groups = "$root/Examples/Addons/ClockLane/Assets/clocklane/groups"
    function ConvertTo-CSharpLiteral([string] $value) { '@"' + ($value -replace '"', '""') + '"' }
    function Get-Literal([string] $path) { ConvertTo-CSharpLiteral ([IO.File]::ReadAllText((Resolve-Path -LiteralPath $path).Path)) }

    # Authoring requires PS 7.4, while the Inspection runner can stay in Windows PowerShell.
    $packScript = Join-Path $PSScriptRoot 'Inspection/CheckGroupPack.ps1'
    # Without PowerShell 7.4 only the generated property-group checks are skipped, and the run says so.
    $packShell = Get-Command pwsh -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    $encodedPack = $null
    if ($PSVersionTable.PSVersion -ge [version]'7.4') {
        $encodedPack = @(& $packScript -Root $root)
    } elseif ($packShell) {
        $encodedPack = @(& $packShell.Source -NoProfile -NonInteractive -File $packScript -Root $root)
        if ($LASTEXITCODE -ne 0) { throw "Property-group generation failed (pwsh exit $LASTEXITCODE)." }
    }
    $groupChecks = ''
    if ($null -ne $encodedPack) {
        if ($encodedPack.Count -ne 1) { throw 'Expected one generated property-group payload.' }
        $packJson = [Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($encodedPack[0]))
        $pack = ConvertFrom-Json -InputObject $packJson
        foreach ($field in 'Local','Foreign','Before','Reports') {
            if ($pack.$field -isnot [string] -or [string]::IsNullOrWhiteSpace($pack.$field)) {
                throw "Missing generated property-group field $field."
            }
        }
        $groupChecks = "GameManager.CheckGeneratedGroups( $(ConvertTo-CSharpLiteral $pack.Local), $(ConvertTo-CSharpLiteral $pack.Foreign),`n" +
            "    $(ConvertTo-CSharpLiteral $pack.Before), $(ConvertTo-CSharpLiteral $pack.Reports) );"
    } else {
        Write-Host 'SKIPPED: generated property-group checks need PowerShell 7.4 or newer (pwsh), which is not installed.'
    }
    # Windows PowerShell 5.1 (ruling R-52): compiled as a net11.0 project, not Add-Type.
    Invoke-DrnContract -Name Inspection -Sources ($sources + $generated + $direct) -Defines SERVER, HOST_DATA, INSPECTION -Main @"
GameManager.CheckBoundary();
GameManager.CheckFundingBoundary();
GameManager.CheckInspection( $(Get-Literal "$groups/loft.drnprop"), $(Get-Literal "$groups/studio.drnprop"),
    $(Get-Literal "$root/Docs/Configuration/property-prices.example.json") );
GameManager.CheckIntents();
GameManager.CheckBoards( $(Get-Literal "$root/Examples/Addons/Quayside/Assets/quayside/boards/market.drnboard") );
GameManager.CheckReconciliation();
GameManager.CheckRecovery();
GameManager.CheckFunds();
$groupChecks
"@
} finally { [IO.File]::Delete($generated); [IO.File]::Delete($direct) }
# The Downtown checks are their own suite (dotnet run --project ServerTests/Downtown/Downtown.csproj); it is
# kept out of this run until Downtown's survey is re-pinned (Docs/QA/OfflineChecks.md).
} finally { Restore-DrnTemp $drnTempOld }
