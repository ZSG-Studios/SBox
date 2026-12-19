$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/Invoke-Contract.ps1"
$root = Join-Path $PSScriptRoot '../..'
$rp = "$root/Code/Roleplay"
$sources = @(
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
    "$rp/Modules/Property/Shared/GameManager.PropertyMarket.cs"
    "$rp/Core/Server/GameManager.PropertyMarket.Server.cs"
    "$rp/Core/Server/GameManager.PropertyUpkeep.Server.cs"
    "$rp/Api/Property.Server.cs"
    "$PSScriptRoot/Inspection/RecoveryLocks.cs"
    "$PSScriptRoot/Inspection/Cancellation.cs"
    "$rp/Core/Server/PropertyRecoveryLocks.Server.cs"
    "$rp/Core/Server/PropertySettlement.Server.cs"
    "$rp/Core/Server/PropertySettlementRecovery.Server.cs"
    "$rp/Core/Server/Accounts/ProfileJournal.Server.cs"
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
    (Get-ChildItem "$rp/Modules/Property/Server/*.Server.cs").FullName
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
    (Get-ChildItem "$rp/Configuration/RpConfig*.Server.cs").FullName
    (Get-ChildItem "$rp/Configuration/RpSettings*.Server.cs").FullName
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
    (Get-ChildItem "$rp/Modules/Characters/Server/Profiles*.Server.cs").FullName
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
$aim = $hook.Groups[1].Value.Split('void PlayerController.IEvents.FailPressing')[0]
$aim = $aim.Replace('DarkRPNext.PropertyDoorInteraction','DarkRPNext.DoorClient.PropertyDoorInteraction')
try {
    [IO.File]::WriteAllText($direct, "#undef SERVER`n$clientAdapter")
    $inputFixture += "`nsealed partial class DoorPlayer { $aim }"
    [IO.File]::WriteAllText($generated, $inputFixture.Replace('// PLAYER_INPUT', $local.Value + [Environment]::NewLine + $hook.Groups[1].Value))
    $groups = "$root/Examples/Addons/ClockLane/Assets/clocklane/groups"
    function Get-Literal([string] $path) { '@"' + ([IO.File]::ReadAllText((Resolve-Path -LiteralPath $path).Path) -replace '"', '""') + '"' }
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
"@
} finally { [IO.File]::Delete($generated); [IO.File]::Delete($direct) }
& "$PSScriptRoot/Inspection/CheckGroupPack.ps1" -Root $root
# The Downtown contract runs on its own (dotnet run --project ServerTests/Contracts/Inspection/Downtown.csproj); it is
# kept out of this run until Downtown's survey is re-pinned (Docs/QA/OfflineChecks.md).