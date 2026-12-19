param(
    [string]$OutputRoot = (Join-Path ([IO.Path]::GetTempPath()) "drn-checks"),
    [switch]$Full,
    [string]$AcceptanceReport
)
$ErrorActionPreference = 'Stop'
# Needs PowerShell 7 (pwsh): the assembly marker checks use System.Reflection.Metadata and -Full uses
# .NET 5+ APIs and runs sub-scripts with pwsh. Windows PowerShell 5.1 would fail only after a full build.
if ($PSVersionTable.PSEdition -ne 'Core') {
    throw 'Tools/Check.ps1 requires PowerShell 7. Run it with: pwsh -NoProfile -File Tools/Check.ps1 (see Docs/QA/OfflineChecks.md).'
}
if (!(Test-Path (Join-Path (Split-Path $PSScriptRoot) 'Code/darkrp_next.csproj'))) {
    throw 'Code/darkrp_next.csproj is missing. It is editor-generated and gitignored; see Docs/QA/OfflineChecks.md.'
}
if ($AcceptanceReport) {
    if (!$Full) { throw 'AcceptanceReport requires -Full' }
    $AcceptanceReport = (Resolve-Path -LiteralPath $AcceptanceReport -ErrorAction Stop).Path
}
Push-Location (Split-Path $PSScriptRoot)
function Get-DrnCheckFingerprint {
    $inputs = Get-ChildItem Code,ServerTests,ProjectSettings,Examples,Docs,Tools,Assets/scenes,Localization -File -Recurse |
        Where-Object { $_.FullName -notmatch '[\\/](obj|bin|\.drn-data)[\\/]|[\\/]Docs[\\/]Team[\\/]' }
    $inputs += Get-Item darkrp_next.sbproj
    $rows = foreach ($file in $inputs | Sort-Object FullName) {
        $relative = [IO.Path]::GetRelativePath($PWD.Path, $file.FullName)
        "$relative $((Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash)"
    }
    [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes(($rows -join "`n"))))
}
# Keep build workers local to this invocation, including child fixture processes.
$workerSettings = @{
    MSBUILDDISABLENODEREUSE = '1'
    UseSharedCompilation = 'false'
    DOTNET_CLI_USE_MSBUILD_SERVER = '0'
}
$priorSettings = @{}
$buildGate = [Threading.Mutex]::new($false, 'Local\DarkRPNextPrivateBuild')
$ownsGate = $false
try {
    try { $ownsGate = $buildGate.WaitOne(0) }
    catch [Threading.AbandonedMutexException] { $ownsGate = $true }
    if (!$ownsGate) { throw 'Another private build is running. Coordinate the next slot before starting.' }
    foreach ($key in $workerSettings.Keys) {
        $priorSettings[$key] = [Environment]::GetEnvironmentVariable($key, 'Process')
        [Environment]::SetEnvironmentVariable($key, $workerSettings[$key], 'Process')
    }
    if ($Full) { $before = Get-DrnCheckFingerprint }
    foreach ($side in 'client','server') {
        $dir = [IO.Directory]::CreateDirectory((Join-Path $OutputRoot $side)).FullName
        dotnet build Code/darkrp_next.csproj "-p:CustomAfterMicrosoftCommonTargets=$PSScriptRoot/Variants.targets" "-p:DrnSide=$side" "-p:BaseIntermediateOutputPath=$dir/obj/" "-p:OutputPath=$dir/bin/" "-p:DocumentationFile=$dir/bin/game.xml" --nologo -v:q *> "$dir/build.log"
        if ($LASTEXITCODE) {
            Get-Content "$dir/build.log" | Select-String 'error ' | Select-Object -First 8
            throw "$side build failed. See $dir/build.log"
        }
        $assembly = [Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes("$dir/bin/darkrp_next.dll"))
        # Validate server types by metadata name. A client handler like RequestFoodPreview
        # may contain the same substring without referencing the server implementation.
        $stream = [IO.File]::OpenRead("$dir/bin/darkrp_next.dll")
        try {
            $pe = [System.Reflection.PortableExecutable.PEReader]::new($stream)
            try {
                $metadata = [System.Reflection.Metadata.PEReaderExtensions]::GetMetadataReader($pe)
                $names = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
                foreach ($handle in $metadata.TypeDefinitions) {
                    $null = $names.Add($metadata.GetString($metadata.GetTypeDefinition($handle).Name))
                }
                # Shared requests and UI members can contain server names. Check the actual type and method definitions.
                $methods = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
                foreach ($handle in $metadata.MethodDefinitions) {
                    $null = $methods.Add($metadata.GetString($metadata.GetMethodDefinition($handle).Name))
                }
                foreach ($methodName in 'EnactLaw','EvaluateLaw','EvaluateLawCandidate','StartCityEvent','StopCityEvent','ReadCityEvent','EventAttendance','TryReadCityEvent','ShowMyStaffAccess') {
                    if ($methods.Contains($methodName) -ne ($side -eq 'server')) { throw "Unexpected $methodName visibility in $side" }
                }
                foreach ($typeName in 'StaffAccess','FoodPreview','FoodPreviewResult','NeedsLifecycle','NeedsSetup','NeedsStatus') {
                    if ($names.Contains($typeName) -ne ($side -eq 'server')) { throw "Unexpected $typeName visibility in $side" }
                }
            } finally { $pe.Dispose() }
        } finally { $stream.Dispose() }
        foreach ($symbol in 'HungerState','HungerSession','NeedsRoster','TryOpenExisting','TryGetOccupancy','TryReadJobOccupancy','CanEnterJob','NeedsController','NeedsConfig','NeedsPolicy','FoodApprovals','PostSalaryBatch','SalaryReconciliation','TryVerifyUnusedHold','TryCancelHeld','CapturePropertyCheckpoint','CaptureCustodyMap','CustodyMapGeneration','SalaryRecoveryEvidence','WithCancellationGuard','TryRestoreInstallation','UnusedHoldEvidence') {
            if ($assembly.Contains($symbol) -ne ($side -eq 'server')) { throw "Unexpected $symbol visibility in $side" }
        }
        foreach ($symbol in 'TryRecoverCustodyExit','ConstructionActor','PlaceSingle','PropertyTitleLookup','PropertyRecoveryBoundary','ProvisionVacant','TryGetPackOrder','PackManifestReader','PackDependencyValidator','CurrentPurchaseListing','ContinuityMatch','VacancyProvision','SalarySettlement','SalarySchedule','AdvanceSalaries','TryObserveSalaryPayments','SalaryEvents','PlaceDedicatedWheel','PropertyFundsJournal','TryPrepareFunding','TryQuoteProperty','TakePropertyQuote','StillAimingAtProperty','TryCustodySpawn','TryReleaseCustody','TryGetApprovedProducts','BuiltinJobConfig','ReloadBuiltinJobs','IsBuiltInAvailable','TryCustodyFallback','TryPrepareProcedural','CustodyTransitions','TryObserveCustodyChanges','TryPrepareCustody','TryCustodyLocation','CustodyEvents','ReserveBuilder','CanStartCustody','CustodyAdmissionRules','CustodyPolicy','CustodyLedger','TryStandingLocation','CustodyPointCatalog','SpawnBuilder','TryPrepareBuilder','TryJobSpawnLocation','JobSpawnCandidates','JobSpawnCatalog','ShowNearbyVendor','ShowVendorPage','JournalProfiler','VendorCatalog','ReplyReader','ReplyStatus','PurchaseAdmissionRules','PurchaseEvents','DropOutsideReferences','ReserveDupe','RpConfig','PropPolicy','RunRoleplay','JobCatalogStartup','MapSettingsStartup','TryObserveDeliveries','ShopCatalog','ShopStartup','ShowInventoryPage','IssuePaymentQuote','CompletePayment','ShowPropertyInspection','ShowPropertyAccessList','ShowMyPropertyRights','ShowVehicleBudget','ShowOpenJobs','ShowJobBrief','CheckJobWatch','ReadJobWatch','ShowJobWait','ShowCourierSeats','SendHeldFood','IssuePurchaseQuote','CompletePurchase','HasStaffCapability','ModerationRoles','HandleAddonJob','AdvancePoll','ShowPollResult','WithdrawNomination','ShowElectionStatus','PrepareAccess','ApplyAccess','RoleplayChatConfig','SessionReports','ReadReportPage','CloseReport','VehiclePrices','ShowVehiclePage','ShowNoticeboard','ShowLawById','ShowLawIndex','RepealLaw','LawTemplateApprovals','SnapshotLaws','LawInfo','ReportConfig','BeginElection','ElectionConfig','TryRegisterProduct','CompiledProducts') {
            if ($assembly.Contains($symbol) -ne ($side -eq 'server')) { throw "Unexpected $symbol visibility in $side" }
        }
        foreach ($symbol in 'RequestNearbyVendor','RequestVendorPage','ReceiveReader','RoleplayCommand','BrowseInventory','BrowseShop','QuotePayment','ConfirmPayment','InspectProperty','QuotePurchase','ConfirmPurchase','RequestPropertyAccess','ConfirmPropertyAccess','RequestReport','RequestReportPage','RequestReportResolution','ReceiveReportReply','RequestVehiclePage','RequestNoticeboard','RequestLaw','RequestNomination','RequestStaffMessage','ReceiveStaffMessage','RequestSalaryPreview','RequestBuilderConfirmation','RequestJobAgenda') {
            if (!$assembly.Contains($symbol)) { throw "Missing $symbol on $side" }
        }
        foreach ($symbol in 'OpenStaffComposer','PresentStaffMessage') {
            if ($assembly.Contains($symbol) -ne ($side -eq 'client')) { throw "Unexpected $symbol visibility in $side" }
        }
        Write-Output "$side build and assembly marker checks passed"
    }
    $failedSuites = @()
    foreach ($suite in Get-ChildItem ServerTests/*/*.csproj) {
        if ($Full -and $suite.BaseName -eq 'Configuration') { continue } # Check.ps1 also validates generated files.
        dotnet run --project $suite.FullName --artifacts-path "$OutputRoot/tests/$($suite.BaseName)"
        if ($LASTEXITCODE) { $failedSuites += $suite.Name }
    }
    if ($Full) {
        foreach ($script in 'Configuration/Check','Addons/Check','Protection/CheckCallers','Contracts/CheckArchitecture','Contracts/CheckMaps','Contracts/CheckDelivery','Contracts/CheckCommerce','Contracts/CheckInspection','Contracts/CheckCivic') {
            Write-Output "Running $script"
            pwsh -NoProfile -File "ServerTests/$script.ps1"
            if ($LASTEXITCODE) { $failedSuites += $script }
        }
        $gapFile = Join-Path $OutputRoot 'acceptance-gaps.json'
        $gapArgs = @($before, $gapFile)
        if ($AcceptanceReport) { $gapArgs += $AcceptanceReport }
        node "$PSScriptRoot/Acceptance.mjs" @gapArgs
        if ($LASTEXITCODE) { $failedSuites += 'Acceptance evidence' }
        node ServerTests/Contracts/run.mjs
        if ($LASTEXITCODE) { $failedSuites += 'Contracts' }
        node --test Tools/Dispatch.test.mjs
        if ($LASTEXITCODE) { $failedSuites += 'Dispatch' }
    }
    if ($failedSuites.Count) { throw "Failed suites: $($failedSuites -join ', ')" }
    if ($Full) {
        if ($before -ne (Get-DrnCheckFingerprint)) { throw 'Inputs changed during verification. Recheck before accepting this build.' }
        Write-Output "Verified offline input digest $before"
    }
} finally {
    foreach ($key in $priorSettings.Keys) {
        [Environment]::SetEnvironmentVariable($key, $priorSettings[$key], 'Process')
    }
    if ($ownsGate) { $buildGate.ReleaseMutex() }
    $buildGate.Dispose()
    Pop-Location
}
