# Windows PowerShell 5.1 (ruling R-52): both halves compile as net11.0 projects through Invoke-Contract.ps1 instead of
# Add-Type. The spawn fixture keeps its own engine doubles in its own assembly; the Civic project references it.
. (Join-Path $PSScriptRoot '..\DataFolder.ps1')
try {
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/Invoke-Contract.ps1"
$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$rp = "$root/Code/Roleplay"
$modern = $PSVersionTable.PSVersion.Major -ge 7
$work = Join-Path ([IO.Path]::GetTempPath()) 'drn-qa/contracts'
New-Item -ItemType Directory -Force -Path $work | Out-Null
function Get-Literal([string] $text) { '@"' + ($text -replace '"', '""') + '"' }
function Get-FileLiteral([string] $path) { Get-Literal ([IO.File]::ReadAllText((Resolve-Path -LiteralPath $path).Path)) }
function Get-ArrayLiteral([string[]] $items) { 'new string[] { ' + ((@($items) | ForEach-Object { Get-Literal $_ }) -join ', ') + ' }' }
$manager = Get-Content -Raw "$root/Code/GameLoop/GameManager.cs"
$start = $manager.IndexOf('public Player SpawnPlayer( Connection')
$end = $manager.IndexOf('void Global.ISaveEvents.AfterLoad', $start)
if ($start -lt 0 -or $end -le $start) { throw 'Review player lifecycle boundaries' }
$fixture = Get-Content -Raw "$PSScriptRoot/Civic/SpawnChecks.cs"
$asyncSpawn = Get-Content -Raw "$root/Code/GameLoop/GameManager.Spawn.cs"
$method = $asyncSpawn.IndexOf('private static async Task<bool> SpawnAndUndo(')
$boundary = $asyncSpawn.LastIndexOf('}')
if ($method -lt 0 -or $boundary -le $method) { throw 'Review SpawnAndUndo boundaries' }
$delayed = Get-Content -Raw "$PSScriptRoot/Civic/DelayedSpawn.cs"
$fixture += "`n" + $delayed.Replace('// LINK_ASYNC_SPAWN', $asyncSpawn.Substring($method,$boundary-$method))
$rules = Get-Content -Raw "$rp/Modules/BuildAccess/Shared/DrnSpawnRules.cs"
$rule = [regex]::Match($rules, '(?s)private static DrnBuildRefusal\? Spawn\( Connection player, ISpawner spawner \).*?\r?\n\t\}').Value
if (-not $rule) { throw 'Review the spawn rule boundaries' }
$fixture = $fixture.Replace('// LINK_SPAWN_RULE', $rule.Replace('private static', 'internal static').Replace('DrnSpawnPolicy.', 'DarkRPNext.DrnSpawnPolicy.'))
$turretRule = [regex]::Match((Get-Content -Raw "$rp/Modules/Turrets/Shared/DrnTurretSpawns.cs"), '(?s)private static bool Refuses\( Connection player, ISpawner spawner \).*?\r?\n\t\}').Value
if (-not $turretRule) { throw 'Review the turret rule boundaries' }
$fixture = $fixture.Replace('// LINK_TURRET_RULE', $turretRule.Replace('private static', 'internal static').Replace('DrnSpawnPolicy.', 'DarkRPNext.DrnSpawnPolicy.'))
# DuplicatorSpawner.Paste.cs went with the Codex Sandbox edits (54b4c49f); DelayedSpawn.cs keeps the DuplicatorSpawner stand-in.
$spawnSource = Join-Path $work 'CivicSpawn.fixture.cs'
[IO.File]::WriteAllText($spawnSource, $fixture.Replace('// PRODUCTION_SPAWN', $manager.Substring($start,$end-$start)))
$spawnSources = @(
    $spawnSource
    "$PSScriptRoot/Civic/SpawnPolicyBindings.cs"
    "$rp/Modules/BuildAccess/Shared/DrnSpawnPolicy.cs"
    "$rp/Modules/BuildAccess/Shared/DrnToolPolicy.cs"
)
Invoke-DrnContract -Name CivicSpawn -Sources $spawnSources -Defines SERVER -Main 'SpawnFixture.Runner.Check();'
$spawnAssembly = Join-Path $work 'CivicSpawn/bin/Debug/net11.0/CivicSpawn.dll'
if (!(Test-Path -LiteralPath $spawnAssembly)) { throw "Spawn fixture assembly missing: $spawnAssembly" }
$sources = @(
    "$PSScriptRoot/../../Code/Roleplay/Core/Shared/DrnMoney.cs"
    "$PSScriptRoot/../../Code/Roleplay/Client/Interface/HUD/DrnNotifyQueue.cs"
    "$PSScriptRoot/../../Code/Roleplay/Core/Server/GameManager.ReplyHints.Server.cs"
    "$PSScriptRoot/HostData.cs"
    "$PSScriptRoot/Delivery/Doubles.cs"
    "$PSScriptRoot/Commerce/Engine.cs"
    "$PSScriptRoot/Civic/Polls.cs"
    "$PSScriptRoot/Civic/EquipmentBindings.cs"
    "$PSScriptRoot/Civic/CommunicationBindings.cs"
    "$PSScriptRoot/Civic/JobBindings.cs"
    "$PSScriptRoot/Civic/VehicleBindings.cs"
    "$rp/Modules/Parties/Shared/DrnParty.cs"
    "$rp/Modules/Communication/Shared/DrnComms.cs"
    "$PSScriptRoot/Civic/Elections.cs"
    "$rp/Configuration/ElectionPolicy.Server.cs"
    "$rp/Modules/Voting/Server/GameManager.Election.Server.cs"
    "$rp/Modules/Voting/Shared/GameManager.Election.cs"
    "$rp/Modules/Voting/Shared/GameManager.Nominations.cs"
    "$PSScriptRoot/Civic/Agendas.cs"
    "$rp/Configuration/JobAgendaApprovals.Server.cs"
    "$rp/Extensions/JobAgendaResource.cs"
    "$rp/Extensions/JobAgendaCatalog.cs"
    "$rp/Modules/Jobs/Server/GameManager.Agenda.Server.cs"
    "$rp/Modules/Jobs/Shared/GameManager.Agenda.cs"
    "$PSScriptRoot/Civic/Transitions.cs"
    "$PSScriptRoot/Civic/Jobs.cs"
    "$PSScriptRoot/Civic/Custody.cs"
    "$rp/Extensions/CustodyPointCatalog.Server.cs"
    "$rp/Extensions/CustodyPointMarker.cs"
    "$rp/Extensions/CustodyAdmission.Server.cs"
    "$rp/Extensions/CustodyEvents.Server.cs"
    "$PSScriptRoot/Civic/CustodyEvents.cs"
    "$rp/Configuration/CustodyPolicy.Server.cs"
    "$rp/Modules/Custody/Server/GameManager.CustodyAuthority.Server.cs"
    "$rp/Modules/Custody/Server/GameManager.CustodyPreflight.Server.cs"
    "$rp/Modules/Custody/Server/GameManager.CustodyFallback.Server.cs"
    "$rp/Modules/Custody/Server/GameManager.CustodyExit.Server.cs"
    "$rp/Modules/Custody/Server/GameManager.CustodyRecovery.Server.cs"
    "$rp/Modules/Custody/Server/GameManager.CustodyLifecycle.Server.cs"
    "$PSScriptRoot/Civic/CustodyLifecycle.cs"
    "$PSScriptRoot/Civic/Recovery.cs"
    "$PSScriptRoot/Civic/CustodyPreflight.cs"
    "$rp/Modules/Custody/Server/GameManager.CustodyLocation.Server.cs"
    "$rp/Modules/Custody/Server/CustodyLedger.Server.cs"
    "$rp/Modules/Custody/Server/CustodyTransitions.Server.cs"
    "$rp/Modules/Custody/Server/CustodyRecovery.Server.cs"
    "$PSScriptRoot/Civic/JobSpawns.cs"
    "$PSScriptRoot/Inspection/Scene.cs"
    "$rp/Extensions/JobSpawnMarker.cs"
    "$rp/Extensions/JobSpawnCatalog.Server.cs"
    "$rp/Modules/Jobs/Server/GameManager.JobSpawns.Server.cs"
    "$rp/Core/Server/GameManager.SpawnPlacement.Server.cs"
    "$PSScriptRoot/Civic/Salaries.cs"
    "$rp/Configuration/SalaryPolicy.Server.cs"
    "$rp/Configuration/SalaryTaxPolicy.Server.cs"
    "$rp/Modules/Economy/Server/Salary/GameManager.Salary.Server.cs"
    "$rp/Modules/Economy/Server/Salary/SalarySchedule.Server.cs"
    "$rp/Modules/Economy/Server/Salary/SalarySettlement.Server.cs"
    "$rp/Modules/Economy/Server/Salary/SalaryRotation.Server.cs"
    "$rp/Extensions/SalaryEvents.Server.cs"
    "$rp/Modules/Economy/Server/Salary/GameManager.SalaryTick.Server.cs"
    "$PSScriptRoot/Civic/SalaryTicks.cs"
    "$rp/Modules/Economy/Shared/GameManager.Salary.cs"
    "$PSScriptRoot/Civic/Admission.cs"
    "$PSScriptRoot/Civic/JobContinuity.cs"
    "$PSScriptRoot/Civic/Staff.cs"
    "$PSScriptRoot/Civic/Chat.cs"
    "$rp/Configuration/CityBulletinPolicy.Server.cs"
    "$rp/Configuration/EmoteMenuPolicy.Server.cs"
    "$rp/Configuration/CityEventPolicy.Server.cs"
    "$rp/Modules/Communication/Server/GameManager.CityEvent.Server.cs"
    "$rp/Modules/Communication/Server/GameManager.CityBulletin.Server.cs"
    "$PSScriptRoot/Civic/StaffMessages.cs"
    "$rp/Configuration/StaffMessagePolicy.Server.cs"
    "$rp/Modules/Moderation/Server/GameManager.StaffMessages.Server.cs"
    "$PSScriptRoot/Civic/Reports.cs"
    "$PSScriptRoot/Civic/Vehicles.cs"
    "$PSScriptRoot/Civic/Garage.cs"
    "$PSScriptRoot/Civic/PersonalActions.cs"
    "$rp/Modules/Commerce/Server/InventoryPage.Server.cs"
    "$rp/Modules/Commerce/Server/GameManager.InventoryDiscard.Server.cs"
    "$rp/Modules/Commerce/Server/GameManager.InventoryGive.Server.cs"
    "$rp/Modules/Characters/Shared/Appearance.cs"
    "$rp/Api/AppearancePresets.cs"

    "$rp/Core/Server/GameManager.AppearanceSession.Server.cs"
    "$rp/Core/Server/GameManager.GarageSession.Server.cs"
    "$rp/Core/Server/GameManager.InventorySession.Server.cs"
    "$rp/Modules/Characters/Server/GameManager.Appearance.Server.cs"
    "$rp/Modules/Vehicles/Server/GarageBindings.Server.cs"
    "$rp/Modules/Vehicles/Server/GarageBindings.Startup.Server.cs"
    "$rp/Modules/Vehicles/Server/GarageBindings.Preview.Server.cs"
    "$rp/Modules/Vehicles/Shared/GarageVehicleMarker.cs"
    "$rp/Modules/Vehicles/Shared/GarageDriverSeat.cs"
    "$rp/Modules/Vehicles/Server/GameManager.GarageDriver.Server.cs"
    "$rp/Modules/Vehicles/Server/GameManager.GarageGuest.Server.cs"
    "$rp/Modules/Vehicles/Server/GarageBindings.GuestLifetime.Server.cs"
    "$rp/Modules/Vehicles/Server/GameManager.Garage.Server.cs"
    "$rp/Modules/Vehicles/Server/GameManager.GaragePlacement.Server.cs"
    "$PSScriptRoot/Civic/Laws.cs"
    "$rp/Configuration/LawPolicy.Server.cs"
    "$rp/Configuration/LawTemplateApprovals.Server.cs"
    "$rp/Extensions/LawTemplateResource.cs"
    "$rp/Extensions/LawTemplateCatalog.cs"
    "$rp/Modules/Law/Server/GameManager.Laws.Server.cs"
    "$rp/Modules/Law/Shared/GameManager.Laws.cs"
    "$rp/Modules/Law/Shared/GameManager.LawLookup.cs"
    "$rp/Modules/Law/Shared/GameManager.LawIndex.cs"
    "$rp/Modules/Vehicles/Server/GameManager.Vehicles.Server.cs"
    "$rp/Modules/Vehicles/Server/VehicleListings.Server.cs"
    "$rp/Modules/Vehicles/Shared/GameManager.Vehicles.cs"
    "$rp/Modules/Vehicles/Shared/GameManager.VehicleBudget.cs"
    "$rp/Extensions/VehicleModelCatalog.cs"
    "$rp/Extensions/VehicleModelResource.cs"
    "$rp/Extensions/AddonMetadata.cs"
    "$rp/Extensions/AddonReplacements.cs"
    "$rp/Extensions/AddonReplacements.Server.cs"
    "$rp/Configuration/VehiclePrices.Server.cs"
    "$rp/Configuration/VehicleLabels.Server.cs"
    "$rp/Configuration/InventoryLabels.Server.cs"
    "$rp/Configuration/PurchasePriceRules.Server.cs"
    "$rp/Modules/Moderation/Server/SessionReports.Server.cs"
    "$rp/Modules/Moderation/Server/GameManager.Reports.Server.cs"
    "$rp/Core/Server/GameManager.ReadPace.Server.cs"
    "$rp/Configuration/PolicyValidation.Server.cs"
    "$rp/Configuration/ReportPolicy.Server.cs"
    "$rp/Configuration/RoleplayChatPolicy.Server.cs"
    "$rp/Modules/Communication/Server/GameManager.Chat.Server.cs"
    "$rp/Core/Server/DrnChatChannels.Server.cs"
    "$rp/Configuration/ModerationRoles.Server.cs"
    "$rp/Modules/Moderation/Server/StaffAccess.Server.cs"
    "$rp/Api/CityEvents.Server.cs"
    "$rp/Api/Emotes.Server.cs"
    "$rp/Api/Clinics.Server.cs"
    "$rp/Api/Needs.Server.cs"
    "$rp/Api/Staff.Server.cs"
    "$rp/Modules/Jobs/Server/GameManager.JobTransitions.Server.cs"
    "$rp/Modules/Jobs/Shared/GameManager.JobWait.cs"
    "$rp/Configuration/JobBriefConfig.Server.cs"
    "$rp/Modules/Jobs/Shared/GameManager.JobBrief.cs"
    "$rp/Modules/Jobs/Server/GameManager.JobBrief.Server.cs"
    "$rp/Extensions/JobChangeEvents.Server.cs"
    "$rp/Configuration/JobSwitchPolicy.Server.cs"
    "$rp/Modules/Jobs/Server/GameManager.AddonJobs.Server.cs"
    "$rp/Modules/Jobs/Server/GameManager.JobWatch.Server.cs"
    "$rp/Modules/Jobs/Shared/GameManager.AddonJobs.cs"
    "$rp/Modules/Jobs/Server/GameManager.OpenJobs.Server.cs"
    "$rp/Modules/Jobs/Shared/GameManager.OpenJobs.cs"
    "$rp/Modules/Jobs/Shared/GameManager.CourierSeats.cs"
    "$rp/Extensions/AddonJobCatalog.cs"
    "$rp/Extensions/CompiledJobs.Server.cs"
    "$rp/Extensions/JobAdmission.Server.cs"
    "$rp/Extensions/DenyRuleRegistry.cs"
    "$rp/Core/Server/JobCatalogStartup.Server.cs"
    "$rp/Core/Server/CityJobs.Server.cs"
    "$rp/Configuration/JobApprovals.Server.cs"
    "$root/Examples/Addons/Compiled/PressJobs.Server.cs"
    "$root/Examples/Addons/Compiled/ArchiveJobs.Server.cs"
    "$root/Examples/Addons/Compiled/CustodySummary.Server.cs"
    "$rp/Modules/Voting/Server/CivicBallot.Server.cs"
    "$rp/Modules/Voting/Server/CivicBallots.Server.cs"
    "$rp/Modules/Voting/Server/GameManager.Voting.Server.cs"
    "$rp/Modules/Voting/Shared/GameManager.Voting.cs"
    "$rp/Modules/Voting/Shared/GameManager.PollResult.cs"
    "$rp/Modules/Voting/Server/GameManager.Ballot.Server.cs"
    "$rp/Extensions/CivicProposalResource.cs"
    "$rp/Extensions/CivicProposalCatalog.cs"
    "$rp/Configuration/ProposalApprovals.Server.cs"
    "$rp/Configuration/BallotReminderPolicy.Server.cs"
    "$rp/Configuration/ShopPrices.Server.cs"
    "$rp/Configuration/RpConfig.ShopPrices.Server.cs"
    "$rp/Configuration/RpConfig.Server.cs"
    "$rp/Configuration/RpSettings.Server.cs"
    "$rp/Api/CurrentJob.Server.cs"
    "$rp/Extensions/BuiltinAvailability.Server.cs"
    "$rp/Modules/Jobs/Server/GameManager.CurrentJob.Server.cs"
    "$rp/Api/Jobs.cs"
    "$rp/Api/CharacterNames.cs"
    "$rp/Api/CivilianGestures.cs"
    "$rp/Configuration/GesturePolicy.Server.cs"
    "$rp/Modules/Characters/Server/GameManager.Gestures.Server.cs"
    "$PSScriptRoot/Civic/Gestures.cs"
    "$PSScriptRoot/Civic/Activity.cs"
    "$rp/Modules/Characters/Server/ActivityReminder.Server.cs"
    "$rp/Configuration/ActivityPolicy.Server.cs"
    "$rp/Configuration/RestPolicy.Server.cs"
    "$rp/Core/Server/GameManager.Activity.Server.cs"
    "$rp/Api/DeliveryEvents.Server.cs"
    "$rp/Api/InventorySearch.cs"
    "$rp/Core/Server/GameManager.Roleplay.Server.cs"
    "$PSScriptRoot/Civic/CharacterNames.cs"
    "$rp/Modules/Characters/Server/CharacterNames.Server.cs"
    "$rp/Core/Server/GameManager.CharacterNames.Server.cs"
    "$rp/Core/Shared/GameManager.CharacterNameRules.cs"
    "$rp/Modules/Characters/Server/GameManager.Identify.Server.cs"
    "$rp/Modules/Characters/Server/GameManager.TipTarget.Server.cs"
    "$rp/Configuration/TipPolicy.Server.cs"
    "$rp/Core/Server/GameManager.Tips.Server.cs"
    "$rp/Core/Shared/GameManager.Payments.cs"
    "$rp/Core/Server/GameManager.Payments.Server.cs"
    "$rp/Modules/Economy/Server/PaymentQuotes.Server.cs"
    "$rp/Configuration/CharacterNamePolicy.Server.cs"
    "$PSScriptRoot/Civic/Clinic.cs"
    # Retired (R-61): postcards are letters on the Messages page; Civic/Postcards.cs, PostcardPolicy and GameManager.Postcards are deleted
    "$PSScriptRoot/Civic/Needs.cs"
    "$rp/Core/Server/GameManager.Needs.Server.cs"
    "$rp/Core/Server/GameManager.Food.Server.cs"
    "$rp/Core/Server/GameManager.FoodInfo.Server.cs"
    "$rp/Core/Shared/GameManager.Food.cs"
    "$rp/Modules/Commerce/Shared/GameManager.Purchases.cs"
    "$rp/Modules/Commerce/Server/GameManager.Purchases.Server.cs"
    "$rp/Modules/Commerce/Server/PurchaseQuotes.Server.cs"
    "$rp/Modules/Commerce/Server/ShopCatalog.Server.cs"
    "$rp/Extensions/PurchaseAdmission.Server.cs"
    "$rp/Extensions/PurchaseEvents.Server.cs"
    "$rp/Core/Server/GameManager.HeldItems.Server.cs"
    "$rp/Core/Server/GameManager.HeldFood.Server.cs"
    "$rp/Configuration/NeedsSetup.Server.cs"
    "$rp/Configuration/ClinicPolicy.Server.cs"
    "$rp/Configuration/NeedsPolicy.Server.cs"
    "$rp/Configuration/FoodApprovals.Server.cs"
    "$rp/Extensions/ProductResource.cs"
    "$rp/Extensions/ProductCatalog.cs"
    "$rp/Modules/Needs/Server/GameManager.Clinic.Server.cs"
    "$rp/Modules/Needs/Server/RestSession.Server.cs"
    "$rp/Modules/Needs/Server/HungerState.Server.cs"
    "$rp/Modules/Needs/Server/HungerSession.Server.cs"
    "$rp/Modules/Needs/Server/NeedsController.Server.cs"
    "$rp/Modules/Needs/Server/NeedsRoster.Server.cs"
    "$rp/Modules/Needs/Server/NeedsLifecycle.Server.cs"
    "$rp/Modules/Needs/Server/FoodPreview.Server.cs"
    "$rp/Modules/Jobs/Server/GameManager.BuiltinJobs.Server.cs"
    "$rp/Configuration/BuiltinJobPolicy.Server.cs"
    "$rp/Configuration/RpConfig.BuiltinTints.Server.cs"
    "$rp/Configuration/CourierChallengePolicy.Server.cs"
    "$rp/Configuration/CourierRunPolicy.Server.cs"
    "$rp/Modules/Jobs/Server/GameManager.CourierChallenge.Server.cs"
    "$rp/Modules/Jobs/Server/GameManager.CourierRun.Server.cs"
    "$rp/Core/Server/GameManager.Reader.Server.cs"
    "$PSScriptRoot/Reader.cs"
    "$rp/Extensions/PostCommitEvents.cs"
    "$rp/Modules/Jobs/Server/Delivery.Server.cs"
    "$rp/Core/Server/Accounts/ProfileContracts.Server.cs"
    "$rp/Core/Server/Accounts/ProfileJournal.Server.cs"
    "$rp/Core/Server/Accounts/TransferJournal.Server.cs"
    "$rp/Core/Server/Accounts/Purchase.Server.cs"
    "$root/ServerTests/Gameplay/TestJournal.cs"
    "$PSScriptRoot/Civic/LinkedSalaries.cs"
    "$PSScriptRoot/Civic/SalaryBatches.cs"
    "$rp/Modules/Economy/Server/Salary/SalaryReconciliation.Server.cs"
    "$rp/Modules/Economy/Server/Salary/SalaryRecoveryEvidence.Server.cs"
    "$rp/Modules/Characters/Server/Profiles.Server.cs"
    "$rp/Modules/Characters/Server/Profiles.Equipment.Server.cs"
    "$rp/Core/Server/Accounts/Rewards.Server.cs"
    "$rp/Core/Server/Accounts/Transfer.Server.cs"
    # Split out of the files above since the Codex port
    "$rp/Core/Server/Accounts/ProfileJournal.Processing.Server.cs"
    "$rp/Core/Server/Accounts/ProfileJournal.Cash.Server.cs"
    "$rp/Core/Server/Accounts/ProfileJournal.Items.Server.cs"
    "$rp/Core/Server/Accounts/ProfileJournal.Rolling.Server.cs"
    "$rp/Modules/Needs/Shared/StaminaMeter.cs"
    "$rp/Modules/Needs/Shared/DrnConsumables.cs"
    "$rp/Configuration/NeedsPolicy.Consumables.Server.cs"
    "$rp/Modules/Moderation/Server/StaffGroups.Server.cs"
    "$rp/Modules/Moderation/Shared/DrnStaffAdmin.Types.cs"
    "$rp/Configuration/RpConfig.Bank.Server.cs"
    "$rp/Configuration/RpConfig.Live.Server.cs"
    "$rp/Configuration/RpSettings.Addons.Server.cs"
    "$rp/Configuration/RpSettings.Bank.Server.cs"
    "$rp/Configuration/RpSettings.Loadout.Server.cs"
    "$rp/Configuration/RpSettings.Vehicles.Server.cs"
    "$rp/Configuration/AddonSettingsResource.cs"
    "$PSScriptRoot/Civic/EngineTime.cs"
)
# Capture the actual broadcasts in a disposable copy. Their SERVER bodies are empty.
$appearance = Get-Content -Raw "$rp/Modules/Characters/Shared/GameManager.AppearanceStatus.cs"
$chat = Get-Content -Raw "$rp/Modules/Communication/Shared/GameManager.Chat.cs"
$chatSignature = 'private void ReceiveChatTimeRemaining( Guid recipient, Guid request, long seconds )'
$chatIndex = $chat.IndexOf($chatSignature)
if ($chatIndex -lt 0 -or $chatIndex -ne $chat.LastIndexOf($chatSignature)) { throw "Review receiver signature $chatSignature" }
$chatBody = $chat.IndexOf('{', $chatIndex)
if ($chatBody -lt 0) { throw "Review receiver body $chatSignature" }
$chat = $chat.Insert($chatBody + 1, 'chatRemaining.Add((Rpc.Recipient,recipient,request,seconds));')
$asideSignature = 'private void ReceiveAsideWindow( Guid recipient, Guid request, int seconds )'
$asideIndex = $chat.IndexOf($asideSignature)
if ($asideIndex -lt 0 -or $asideIndex -ne $chat.LastIndexOf($asideSignature)) { throw "Review receiver signature $asideSignature" }
$asideBody = $chat.IndexOf('{', $asideIndex)
if ($asideBody -lt 0) { throw "Review receiver body $asideSignature" }
$chat = $chat.Insert($asideBody + 1, 'asideWindows.Add((Rpc.Recipient,recipient,request,seconds));')
$captures = @{
    'private void ReceiveCharacterSnapshot( Guid recipient, Guid request, string rpName, string job, int tint )' =
        'characterSnapshots.Add((Rpc.Recipient,recipient,request,rpName,job,tint));'
    'private void ReceiveTintPairReadiness( Guid recipient, Guid request, int first, int second, int allowedMask, int waitMs )' =
        'tintPairs.Add((Rpc.Recipient,recipient,request,first,second,allowedMask,waitMs));'
    'private void ReceiveTintReadiness( Guid recipient, Guid request, int preset, bool permitted, int remaining )' =
        'tintReadiness.Add((Rpc.Recipient,recipient,request,preset,permitted,remaining));'
    'private void ReceiveTintPaletteStatus( Guid recipient, Guid request, int mask, int waitMilliseconds )' =
        'tintStatuses.Add((Rpc.Recipient,recipient,request,mask,waitMilliseconds));'
    'private void ReceiveTintOptions( Guid recipient, Guid request, int mask )' =
        'tintMasks.Add((Rpc.Recipient,recipient,request,mask));'
}
foreach ($signature in $captures.Keys) {
    $index = $appearance.IndexOf($signature)
    if ($index -lt 0 -or $index -ne $appearance.LastIndexOf($signature)) { throw "Review receiver signature $signature" }
    $body = $appearance.IndexOf('{', $index)
    if ($body -lt 0) { throw "Review receiver body $signature" }
    $appearance = $appearance.Insert($body + 1, $captures[$signature])
}
$tintSource = Join-Path $work 'Civic.tint.cs'
$chatSource = Join-Path $work 'Civic.chat.cs'
[IO.File]::WriteAllText($chatSource, $chat)
[IO.File]::WriteAllText($tintSource, $appearance)
# Use the production inventory debit in the Needs contract without starting the movement or HUD tick.
$survival = Get-Content -Raw "$rp/Modules/Needs/Server/GameManager.Survival.Server.cs"
$consumeSignature = 'internal bool TryConsumeItem( Connection owner, string productId, out string status )'
$consume = $survival.IndexOf($consumeSignature)
if ($consume -lt 0 -or $consume -ne $survival.LastIndexOf($consumeSignature)) {
    throw 'Review the inventory consume contract boundary'
}
$consumeEnd = $survival.IndexOf("`n}", $consume)
if ($consumeEnd -lt 0) { throw 'Review the inventory consume contract boundary' }
$consumeSource = Join-Path $work 'Civic.consume.cs'
[IO.File]::WriteAllText($consumeSource, "public sealed partial class GameManager {`n" + $survival.Substring($consume,$consumeEnd-$consume) + "`n}")
$docs = "$root/Docs/Configuration"
$clerk = "$root/Examples/Addons/Harbor/Assets/harbor/jobs/dock_clerk.drnjob"
$approved = "$docs/job-approvals.example.json"
$disabled = "$docs/job-approvals.disabled.json"
# Compare-JobApprovals.ps1 runs here in PowerShell; its report goes into the program as a literal.
$jobReports = New-Object System.Collections.Generic.List[string]
# Compare-JobApprovals.ps1 (Settings, Docs/Configuration) requires PowerShell 7; on 5.1 the comparison is skipped and said so.
function Test-JobReport([string]$before, [string]$candidate, [string[]]$assets, [string[]]$definitions) {
    if (!$modern) { return }
    $rows = @(& "$docs/Compare-JobApprovals.ps1" -Before $before -Candidate $candidate -Definitions $definitions)
    $ids = @(foreach ($file in $definitions) { (Get-Content -LiteralPath $file -Raw | ConvertFrom-Json).JobId })
    $jobReports.Add("GameManager.CheckJobComparison( $(Get-ArrayLiteral $assets), $(Get-Literal (Get-Content -LiteralPath $before -Raw)), $(Get-Literal (Get-Content -LiteralPath $candidate -Raw)), $(Get-ArrayLiteral $ids), $(Get-Literal (ConvertTo-Json -InputObject $rows -Compress)) );")
}
$harbor = Get-Content -LiteralPath $clerk -Raw
foreach ($pair in @(@($approved,$disabled), @($disabled,$approved), @($approved,$approved))) {
    Test-JobReport $pair[0] $pair[1] @($harbor) @($clerk)
    Test-JobReport $pair[0] $pair[1] @($harbor) @()
}
# The two removed definitions had different policy outcomes. Only the retained rule is an orphan.
$originalJobs = @($harbor,
    '{"SchemaVersion":1,"JobId":"elmbridge.archivist","DisplayName":"Archivist"}',
    '{"SchemaVersion":1,"JobId":"quayside.packer","DisplayName":"Packer"}')
$baseline = [IO.Path]::GetTempFileName()
$proposal = [IO.Path]::GetTempFileName()
try {
    Set-Content -LiteralPath $baseline -Value '{"harbor.dock_clerk":{"MaxOccupants":2},"quayside.packer":{"MaxOccupants":4},"elmbridge.archivist":{"MaxOccupants":1}}'
    Set-Content -LiteralPath $proposal -Value '{"harbor.dock_clerk":{"MaxOccupants":1},"quayside.packer":{"MaxOccupants":4}}'
    Test-JobReport $baseline $proposal $originalJobs @($clerk)
    Set-Content -LiteralPath $proposal -Value '{"harbor.dock_clerk":{"MaxOccupants":1}}'
    Test-JobReport $baseline $proposal $originalJobs @($clerk)
} finally {
    Remove-Item -LiteralPath $baseline,$proposal
}
$fleet = "$root/Examples/Addons/Millhaven/Assets/millhaven/fleet"
$charter = "$root/Examples/Addons/Reedport/Assets/reedport/charter"
if (!$modern) { Write-Host 'SKIP job approval comparison: Compare-JobApprovals.ps1 requires PowerShell 7 (Settings owns it)' }
Invoke-DrnContract -Name Civic -Sources ($sources + $tintSource + $chatSource + $consumeSource) -Defines SERVER, HOST_DATA, JOB_SPAWNS `
    -References $spawnAssembly -Usings System -Main @"
// Bridge the isolated lifecycle and job fixtures without sharing their engine doubles.
GameManager.ReplaceCourier = SpawnFixture.Runner.ReplaceCourier;
GameManager.Place = SpawnFixture.Runner.Place;
GameManager.CheckPolls( $(Get-FileLiteral "$root/Examples/Addons/WillowQuay/Assets/willowquay/polls/riverside.drnpoll"), $(Get-FileLiteral "$docs/proposal-approvals.example.json") );
GameManager.CheckElections();
GameManager.CheckCustodyTimers();
GameManager.CheckCustodyPoints();
GameManager.CheckCustodyRules();
GameManager.CheckCustodyLocation();
GameManager.CheckCustodyAccess();
GameManager.CheckCustodyEvents();
GameManager.CheckCustodyTransitions();
GameManager.CheckCustodyRecovery();
GameManager.CheckBuiltinJobs( $(Get-FileLiteral "$docs/builtin-jobs.disabled.json") );
$($jobReports -join "`n")
GameManager.CheckJobs( $(Get-FileLiteral $clerk), $(Get-FileLiteral $approved),
    $(Get-FileLiteral "$root/Examples/Addons/HarborAgenda/Assets/harboragenda/briefs/dock_clerk.drnbrief"),
    $(Get-FileLiteral "$docs/job-agenda-approvals.example.json") );
GameManager.CheckCharacterNames();
GameManager.CheckGestures();
GameManager.CheckActivity();
GameManager.CheckClinic();
// GameManager.CheckPostcards() retired with the postcard contract (R-61)
GameManager.CheckNeeds();
GameManager.CheckPersonalActions();
GameManager.CheckSalaryTicks();
GameManager.CheckLinkedSalaries();
GameManager.CheckJobContinuity();
GameManager.CheckStaff( $(Get-FileLiteral "$docs/moderation-roles.example.json") );
GameManager.CheckChat( $(Get-FileLiteral "$docs/roleplay-chat.example.json") );
GameManager.CheckReports();
GameManager.CheckStaffMessages();
GameManager.CheckVehicles( $(Get-FileLiteral "$fleet/market_cart.drnveh"), $(Get-FileLiteral "$fleet/survey_pod.drnveh"), $(Get-FileLiteral "$docs/vehicle-prices.example.json") );
GameManager.CheckLaws( $(Get-FileLiteral "$charter/arcade.drnlaw"), $(Get-FileLiteral "$charter/ferry.drnlaw"),
    $(Get-FileLiteral "$docs/law-template-approvals.example.json"), $(Get-FileLiteral "$docs/law-policy.example.json") );
"@
# The pack scripts use PowerShell 7 (ConvertFrom-Json -AsHashtable); as before ($IsWindows), they are skipped on 5.1.
if ($modern) {
    # Invoke-DrnContract runs out of process. The pack checks call the compiled readers in this shell.
    Add-Type -Path $spawnAssembly
    Add-Type -Path (Join-Path $work 'Civic/bin/Debug/net11.0/Civic.dll')
    & "$PSScriptRoot/Civic/CheckAgendaPack.ps1" -Root $root
    & "$PSScriptRoot/Civic/CheckVehiclePack.ps1" -Root $root
    & "$PSScriptRoot/Civic/CheckLawPack.ps1" -Root $root -Charter $charter
    & "$PSScriptRoot/Civic/CheckPollPack.ps1" -Root $root
}
} finally { Restore-DrnTemp $drnTempOld }
