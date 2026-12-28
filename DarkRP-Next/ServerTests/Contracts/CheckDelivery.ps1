param([switch] $EngineCompile)
. (Join-Path $PSScriptRoot '..\DataFolder.ps1')
try {
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/Invoke-Contract.ps1"
$rp = Join-Path $PSScriptRoot '../../Code/Roleplay'
$sources = @(
    "$PSScriptRoot/../../Code/Roleplay/Core/Shared/DrnMoney.cs"
    "$PSScriptRoot/../../Code/Roleplay/Core/Server/GameManager.ReplyHints.Server.cs"
    "$PSScriptRoot/Delivery/Doubles.cs"
    "$PSScriptRoot/Delivery/DeliveryResources.cs"
    "$PSScriptRoot/Civic/EngineTime.cs"
    "$PSScriptRoot/HostData.cs"
    "$PSScriptRoot/Delivery/Checks.cs"
    "$PSScriptRoot/Delivery/PairedCourier.cs"
    "$PSScriptRoot/Delivery/Welcome.cs"
    "$PSScriptRoot/../Gameplay/JournalBenchmark.cs"
    "$PSScriptRoot/../Gameplay/TestJournal.cs"
    "$rp/Core/Server/Accounts/ProfileJournal.Server.cs"
    "$rp/Core/Server/Accounts/ProfileJournal.Cash.Server.cs"
    "$rp/Core/Server/Accounts/ProfileJournal.Receipts.Server.cs"
    "$rp/Core/Server/Accounts/ProfileJournal.Processing.Server.cs"
    "$rp/Core/Server/Accounts/ProfileJournal.Rolling.Server.cs"
    "$rp/Core/Server/Accounts/ProfileJournal.Items.Server.cs"
    "$rp/Core/Server/Accounts/TransferJournal.Server.cs"
    "$rp/Core/Server/Accounts/Purchase.Server.cs"
    "$rp/Api/Jobs.cs"
    "$rp/Api/DeliveryEvents.Server.cs"
    "$rp/Api/InventorySearch.cs"
    "$rp/Core/Server/GameManager.Roleplay.Server.cs"
    "$rp/Core/Server/GameManager.CourierGuide.Server.cs"
    "$rp/Configuration/CourierGuidePolicy.Server.cs"
    "$rp/Modules/Jobs/Server/GameManager.BuiltinJobs.Server.cs"
    "$rp/Configuration/BuiltinJobPolicy.Server.cs"
    "$rp/Configuration/CourierChallengePolicy.Server.cs"
    "$rp/Modules/Jobs/Server/GameManager.CourierChallenge.Server.cs"
    "$rp/Configuration/PolicyValidation.Server.cs"
    "$rp/Api/CourierChallenges.Server.cs"
    "$rp/Configuration/AddonSettingsResource.cs"
    "$rp/Extensions/AddonMetadata.cs"
    "$rp/Extensions/PostCommitEvents.cs"
    "$rp/Modules/Jobs/Server/Delivery.Server.cs"
    "$rp/Core/Server/Accounts/ProfileContracts.Server.cs"
    (Get-ChildItem "$rp/Modules/Characters/Server/Profiles*.Server.cs").FullName
    "$rp/Core/Server/Accounts/Rewards.Server.cs"
    "$rp/Core/Server/Accounts/Transfer.Server.cs"
    (Get-ChildItem "$rp/Configuration/RpSettings*.Server.cs").FullName
)
$doc = Get-Content -LiteralPath "$PSScriptRoot/../../Docs/DeliveryEvents.md" -Raw
$blocks = [regex]::Matches($doc, '(?ms)^```csharp\r?\n(.*?)^```\r?$')
if ($blocks.Count -ne 1) { throw 'Expected one C# example in Docs/DeliveryEvents.md' }
$snippet = $blocks[0].Groups[1].Value
$example = Join-Path ([IO.Path]::GetTempPath()) ("delivery-" + [guid]::NewGuid() + ".Server.cs")
try {
    Set-Content -LiteralPath $example -Encoding utf8 -Value "public sealed class DeliveryExample {`n$snippet`n}"
    $sources += "$PSScriptRoot/../../Examples/Addons/Compiled/MarketActivity.cs"
    $sources += $example
    if ($EngineCompile) {
        if (!$env:FACEPUNCH_ENGINE) { throw 'Set FACEPUNCH_ENGINE to the installed engine game directory.' }
        $refs = (Get-ChildItem "$PSHOME/ref/*.dll","$env:FACEPUNCH_ENGINE/bin/managed/Sandbox.*.dll").FullName
        $output = "$example.dll"
        $shell = @"
global using System;
global using System.Collections.Generic;
global using Sandbox;
global using static Sandbox.Internal.GlobalGameNamespace;
using DarkRPNext;
using DarkRPNext.Api;
public sealed partial class GameManager {
    internal static GameManager Get(Scene scene) => null;
    internal PostCommitEvents<DeliveryCompleted> DeliveryEvents => null;
}
public sealed class DeliveryExample {
$snippet
}
"@
        Set-Content -LiteralPath $example -Encoding utf8 -Value $shell
        $api = @($example, "$rp/Api/Jobs.cs", "$rp/Configuration/BuiltinJobPolicy.Server.cs",
            "$rp/Modules/Jobs/Server/GameManager.BuiltinJobs.Server.cs", "$rp/Extensions/AddonMetadata.cs", "$rp/Api/DeliveryEvents.Server.cs", "$rp/Extensions/PostCommitEvents.cs",
            "$PSScriptRoot/../../Examples/Addons/Compiled/MarketActivity.cs")
        try {
            Add-Type -Path $api -ReferencedAssemblies $refs -OutputAssembly $output
            'PASS engine-reference compile with manager shell'
        } finally {
            if (Test-Path -LiteralPath $output) { Remove-Item -LiteralPath $output }
        }
        return
    }
    Invoke-DrnContract -Name Delivery -Sources $sources -Defines SERVER -Main @"
System.Console.WriteLine( "PASS compiled documentation example and MarketActivity with isolated engine doubles" );
GameManager.RunChecks();
GameManager.CheckPairedCourier();
GameManager.CheckCourierGuides();
GameManager.CheckCourierChallenge();
"@
} finally {
    if (Test-Path -LiteralPath $example) { Remove-Item -LiteralPath $example }
}


} finally { Restore-DrnTemp $drnTempOld }
