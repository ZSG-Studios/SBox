. (Join-Path $PSScriptRoot '..\DataFolder.ps1')
. (Join-Path $PSScriptRoot 'OutsideScratch.ps1')
try {
$ErrorActionPreference = 'Stop'
$root = Resolve-Path "$PSScriptRoot/../.."
& "$PSScriptRoot/../CheckCommandIndex.ps1" Addons
$source = @('AddonJobCatalog.cs','AddonMetadata.cs','NoticeboardToggles.cs','NoticeboardResource.cs','NoticeboardCatalog.cs','DenyRuleRegistry.cs','PostCommitEvents.cs','ProductResource.cs','ProductCatalog.cs','PropertyGroupResource.cs','PropertyGroupCatalog.cs') |
    ForEach-Object { "$root/Code/Roleplay/Extensions/$_" }
$replacements = "$root/Code/Roleplay/Extensions/AddonReplacements.cs"
$source += "$root/Examples/Addons/Compiled/LibraryNotices.cs"
$source += "$root/Examples/Addons/Compiled/MarketNoticeRule.cs"
$source += "$root/Examples/Addons/Compiled/MarketActivity.cs"
$source += "$root/Examples/Addons/Compiled/BinderyProducts.cs"
$source += "$root/Code/Roleplay/Extensions/NoticeboardPresentation.cs"
$source += "$root/Code/Roleplay/Extensions/NoticeboardPreviewSystem.cs"
$pine = "$root/Examples/Addons/PineSteps/Assets/pinesteps"
$ash = "$root/Examples/Addons/AshPier/Assets/ashpier"
$pineReader = Get-Content "$pine/PineStepsReader.csx" -Raw
$ashReader = Get-Content "$ash/AshPierReader.csx" -Raw
$bell = "$root/Examples/Addons/BellSquare"
$bellProject = Get-Content "$bell/bellsquare_board.sbproj" -Raw | ConvertFrom-Json
$game = Get-Content "$root/darkrp_next.sbproj" -Raw | ConvertFrom-Json
$expected = @('bellsquare/BellSquareReader.csx','bellsquare/club.drnboard')
$files = Get-ChildItem "$bell/Assets" -Recurse -File | ForEach-Object {
    [IO.Path]::GetRelativePath("$bell/Assets", $_.FullName).Replace('\','/')
}
if ($bellProject.Type -cne 'addon' -or $bellProject.Schema -ne 1 -or
    $bellProject.Metadata.ParentPackage -cne "$($game.Org).$($game.Ident)" -or
    $bellProject.Ident -cne 'bellsquare_board' -or $bellProject.Org -cne 'local' -or
    $bellProject.IncludeSourceFiles -ne $false -or $bellProject.PublishUsedAssetsOnly -ne $false -or
    (Test-Path "$bell/Code") -or (Compare-Object $expected $files -CaseSensitive) -or
    (Compare-Object $expected ($bellProject.Resources -split '\r?\n') -CaseSensitive)) {
    throw 'Invalid Bell Square addon structure or resource list'
}
$alder = "$root/Examples/Addons/AlderYard/Assets/alderyard"
$adapter = "$root/Examples/Addons/Compiled/AlderYardPresentation.cs"
$alderReader = Get-Content "$alder/AlderYardReader.csx" -Raw
$reader = Get-Content "$bell/Assets/bellsquare/BellSquareReader.csx" -Raw
$club = Get-Content "$bell/Assets/bellsquare/club.drnboard" -Raw
$engine = $env:FACEPUNCH_ENGINE
if (!$engine) { $engine = [Environment]::GetEnvironmentVariable('FACEPUNCH_ENGINE','User') }
if ($engine) {
    $controls = 'DrnControls.cs','DrnControls.Model.cs' |
        ForEach-Object { "$root/Code/Roleplay/Configuration/Preferences/$_" }
    $engineSource = $source + $replacements + $controls + "$root/Code/Roleplay/Client/Interface/Settings/DrnKeyCapture.cs" + "$root/Code/Roleplay/Core/Shared/DrnDevSession.cs"
    $imports = Join-Path ([IO.Path]::GetTempPath()) ("drn-imports-"+[guid]::NewGuid()+".cs")
    $engineSource += $imports
    $refs = (Get-ChildItem "$PSHOME/ref/*.dll","$engine/bin/managed/Sandbox.*.dll").FullName
    $output = Join-Path ([IO.Path]::GetTempPath()) ("drn-addon-"+[guid]::NewGuid()+".dll")
    $stockOutput = Join-Path ([IO.Path]::GetTempPath()) ("drn-stock-"+[guid]::NewGuid()+".dll")

    try {
        [IO.File]::WriteAllText($imports, @'
global using Sandbox;
// Only the addon SDK is compiled here. No player profile or account is loaded.
namespace DarkRPNext.Client
{
    internal static class DrnPlayerSettings
    {
        public static int Revision => throw new System.NotSupportedException();
        public static object Saved => throw new System.NotSupportedException();
        public static DrnChord Chord( DrnControl control ) => throw new System.NotSupportedException();
    }
}
'@)
        Add-Type -Path ($engineSource + $adapter + "$root/Code/Roleplay/Extensions/PropertyDoorMarker.cs") -ReferencedAssemblies $refs -OutputAssembly $output
        'PASS engine API compile'
        Add-Type -Path ($engineSource + "$root/Code/Roleplay/Extensions/PropertyDoorMarker.cs") -ReferencedAssemblies $refs -OutputAssembly $stockOutput
        $stockDigest = (Get-FileHash -LiteralPath $stockOutput).Hash
        & "$PSScriptRoot/CheckReaderParent.ps1" -ParentAssembly $stockOutput -ExpectedHash $stockDigest -EngineRoot $engine -WithAdapter $output
        foreach ($scriptText in $reader,$pineReader,$ashReader,$alderReader) {
            $scriptOutput = Join-Path ([IO.Path]::GetTempPath()) ("drn-reader-"+[guid]::NewGuid()+".dll")
            try {
                Add-Type -TypeDefinition $scriptText -ReferencedAssemblies ($refs + $output) -OutputAssembly $scriptOutput
            } finally {
                if (Test-Path $scriptOutput) { Remove-Item -LiteralPath $scriptOutput }
            }
        }
        'PASS Bell Square, Pine Steps, Ash Pier and Alder Yard readers separately compiled against engine and SDK assemblies'
    } finally {
        if (Test-Path $imports) { Remove-Item -LiteralPath $imports }
        if (Test-Path $stockOutput) { Remove-Item -LiteralPath $stockOutput }
        if (Test-Path $output) { Remove-Item -LiteralPath $output }
    }
} else { Write-Warning 'Skipped API compile without FACEPUNCH_ENGINE' }

$pack = "$root/Examples/Addons/Harbor"
$project = Get-Content "$pack/harbor_jobs.sbproj" -Raw | ConvertFrom-Json
if ($project.Type -cne 'addon' -or $project.Metadata.ParentPackage -cne "$($game.Org).$($game.Ident)") {
    throw 'Wrong sample parent or project type'
}
$json = Get-Content "$pack/Assets/$($project.Resources)" -Raw
$checks = @'
namespace Sandbox
{
    public class GameResource {}
    public enum AssetTypeFlags { NoEmbedding }
    public class AssetTypeAttribute : Attribute { public string Name, Extension; public AssetTypeFlags Flags; }
    public static class ResourceLibrary
    {
        public static object Mounted, AlderBoard, BellBoard, AlderLanguage;
        public static bool TryGet<T>(string path, out T item)
        {
            item = path == "alderyard/prints.drnboard" && AlderBoard is T alder ? alder :
                path == "alderyard/prints.lang" && AlderLanguage is T language ? language :
                path == "bellsquare/club.drnboard" && (BellBoard ?? Mounted) is T asset ? asset : default;
            return item != null;
        }
        public static int Scans;
        public static IEnumerable<T> GetAll<T>()
        {
            Scans++;
            if (Mounted is Exception failure) throw failure;
            return (IEnumerable<T>)Mounted;
        }
        public static IEnumerable<T> Interrupted<T>(params T[] prefix)
        {
            foreach (var item in prefix) yield return item;
            throw new InvalidOperationException("SDK228_SENTINEL");
        }
    }
}
namespace DarkRPNext
{
    public static class Checks
    {
        public static void GeneratedJob(string json, string id, string name)
        {
            var sample = System.Text.Json.JsonSerializer.Deserialize<JobResource>(json,
                new System.Text.Json.JsonSerializerOptions {
                    UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
                });
            ResourceLibrary.Mounted = new[] { sample };
            if (!AddonJobCatalog.TryDiscover(["drn.citizen","drn.courier"], out var jobs, out var error)
                || error != null || jobs.Single() != new AddonJob(id, name))
                throw new Exception("Generated job discovery");
            if (AddonJobCatalog.TryDiscover([id], out var reserved, out _) || reserved.Count != 0)
                throw new Exception("Generated job collided with a reserved ID");
            ResourceLibrary.Mounted = new[] { sample, sample };
            if (AddonJobCatalog.TryDiscover([], out var duplicate, out _) || duplicate.Count != 0)
                throw new Exception("Duplicate generated jobs accepted");
        }

        public static void Run(string json)
        {
            var sample = System.Text.Json.JsonSerializer.Deserialize<JobResource>(json,
                new System.Text.Json.JsonSerializerOptions {
                    UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
                });
            var other = new JobResource { SchemaVersion = 1, JobId = "city.artist", DisplayName = "Artist" };
            var ids = new[] { "CITY.RESERVED" };
            ResourceLibrary.Mounted = new[] { sample, other };
            if (!AddonJobCatalog.TryDiscover(ids, out var first, out var error) || error != null ||
                first.Count != 2 || first[0].Id != "city.artist" ||
                first[1] != new AddonJob("harbor.dock_clerk", "Dock Clerk")) throw new Exception("Sample or order");
            var jobs = new[] { sample, other };
            void Fault(IEnumerable<JobResource> resources, IEnumerable<string> reserved)
            {
                if (AddonJobCatalog.TryBuild(resources, reserved, out var partial, out var reason)
                    || partial.Count != 0 || reason != "Job discovery failed.")
                    throw new Exception("Job enumeration published partial metadata or leaked a diagnostic");
            }
            Fault(ResourceLibrary.Interrupted<JobResource>(), ids);
            Fault(ResourceLibrary.Interrupted(sample, other), ids);
            Fault(jobs, ResourceLibrary.Interrupted<string>());
            Fault(jobs, ResourceLibrary.Interrupted("drn.citizen", "drn.courier"));
            if (!AddonJobCatalog.TryBuild(jobs, ids, out var sorted, out var cleanError)
                || cleanError != null || !sorted.SequenceEqual(first)) throw new Exception("Clean job build after faults");
            void Reject(params JobResource[] assets)
            {
                if (AddonJobCatalog.TryBuild(assets, ids, out var result, out var reason) ||
                    result.Count != 0 || string.IsNullOrWhiteSpace(reason)) throw new Exception("Invalid candidate accepted");
            }
            Reject(sample, sample);
            Reject(sample, null);
            var bad = new JobResource { SchemaVersion = 1, DisplayName = "Test" };
            foreach (var id in new[] { null, "x", "x.", ".x", "X.a", "a.b.c", "x.0", "x.a-b", "city.reserved", "a."+new string('a',33) })
            {
                bad.JobId = id;
                Reject(sample, bad);
            }
            bad.JobId = "x.a";
            bad.SchemaVersion = 2;
            Reject(sample, bad);
            bad.SchemaVersion = 1;
            foreach (var name in new[] { null, " ", " a", "a\nb", "<b>", new string('a',49) })
            {
                bad.DisplayName = name;
                Reject(sample, bad);
            }
            ResourceLibrary.Mounted = new[] { other, sample };
            if (!AddonJobCatalog.TryDiscover(ids, out var retry, out _) || !first.SequenceEqual(retry))
                throw new Exception("Retry or reverse order");
            if (AddonJobCatalog.Current.Count != 0) throw new Exception("Implicit publication");
            void RejectRefresh(object mounted)
            {
                var before = AddonJobCatalog.Current;
                ResourceLibrary.Mounted = mounted;
                if (AddonJobCatalog.TryRefresh(out var reason) || string.IsNullOrWhiteSpace(reason) ||
                    !ReferenceEquals(before, AddonJobCatalog.Current)) throw new Exception("Failed refresh changed catalog");
            }
            RejectRefresh(new[] { sample, sample });
            ResourceLibrary.Mounted = new[] { sample, other };
            if (!AddonJobCatalog.TryRefresh(out error) || error != null || !first.SequenceEqual(AddonJobCatalog.Current))
                throw new Exception("Initial refresh");
            var saved = AddonJobCatalog.Current;
            try
            {
                ((IList<AddonJob>)saved)[0] = default;
                throw new Exception("Writable catalog");
            }
            catch (NotSupportedException) {}
            foreach (var id in new[] { "drn.citizen", "drn.courier", "broken" })
                RejectRefresh(new[] { other, new JobResource { SchemaVersion = 1, JobId = id, DisplayName = "Test" } });
            RejectRefresh(new[] { other, other });
            RejectRefresh(null);
            RejectRefresh(ResourceLibrary.Interrupted(other));
            sample.DisplayName = "Changed";
            ResourceLibrary.Mounted = new[] { sample };
            if (!ReferenceEquals(saved, AddonJobCatalog.Current) || !saved.SequenceEqual(first) ||
                first[1].DisplayName != "Dock Clerk") throw new Exception("Mutable snapshot");
            if (!AddonJobCatalog.TryRefresh(out error) || error != null || AddonJobCatalog.Current.Single().DisplayName != "Changed" ||
                saved[1].DisplayName != "Dock Clerk") throw new Exception("Refresh recovery");
            ResourceLibrary.Mounted = Array.Empty<JobResource>();
            if (!AddonJobCatalog.TryRefresh(out error) || AddonJobCatalog.Current.Count != 0)
                throw new Exception("Unmount all");
        }


    }
}
'@
$code = (Get-Content $source -Raw) -join [Environment]::NewLine
$boards = Get-Content "$PSScriptRoot/NoticeboardChecks.cs" -Raw
$rules = Get-Content "$PSScriptRoot/RuleChecks.cs" -Raw
$eventTests = Get-Content "$PSScriptRoot/EventChecks.cs" -Raw
$propertyTests = Get-Content "$PSScriptRoot/PropertyGroupChecks.cs" -Raw
$productTests = Get-Content "$PSScriptRoot/ProductChecks.cs" -Raw
$bellTests = Get-Content "$PSScriptRoot/BellSquareChecks.cs" -Raw
$scriptFixture = "namespace BellFixture {`n" + $reader + "`n}"
$previewTests = Get-Content "$PSScriptRoot/PreviewChecks.cs" -Raw
$scriptFixture += "namespace PreviewFixture {`n" + $pineReader + "`n} namespace PreviewFixture {`n" + $ashReader + "`n}"
# Keep the game-only session partial separate from the standalone SDK compile.
$scriptFixture += "namespace AlderFixture {`n" + $alderReader + "`n}"
$fixtureSource = Join-Path ([IO.Path]::GetTempPath()) ("drn-preview-"+[guid]::NewGuid()+".cs")
try {
    [IO.File]::WriteAllText($fixtureSource, (@($code, $checks, $boards, $rules, $eventTests, $productTests, $propertyTests, $bellTests, $previewTests, $scriptFixture) -join [Environment]::NewLine))
    Add-Type -Path @($fixtureSource, $replacements, $adapter, "$PSScriptRoot/AlderChecks.cs", "$root/Code/Roleplay/Extensions/NoticeboardPreviewSystem.Session.cs")
} finally {
    if (Test-Path -LiteralPath $fixtureSource) { Remove-Item -LiteralPath $fixtureSource }
}
[BellFixture.Checks]::Run($club)
'PASS Bell Square pack, local input, presentation allowlist, focus, scene and unload simulation'
[PreviewFixture.Checks]::Run((Get-Content "$pine/garden.drnboard" -Raw), (Get-Content "$ash/tides.drnboard" -Raw))
'PASS simulated Pine Steps and Ash Pier selection, audience replacement, focus, removal and disposal'
[AlderFixture.Checks]::Run((Get-Content "$alder/prints.drnboard" -Raw))
'PASS Alder fresh toggle, interruption, arbitration and disposed reader'
[AlderFixture.Checks]::RunPair($club, (Get-Content "$alder/prints.drnboard" -Raw), (Get-Content "$alder/prints.lang" -Raw))
'PASS independent Bell and Alder reader removal, remount, French restoration and whole-card fallback'
[DarkRPNext.Checks]::Run($json)
'PASS sample, order, collisions, invalid data, retry and snapshot isolation'
'PASS explicit refresh, reserved IDs, last good snapshot, discovery failure, recovery and unmount'
$pack = "$root/Examples/Addons/Quayside"
$project = Get-Content "$pack/quayside_notices.sbproj" -Raw | ConvertFrom-Json
if ($project.Type -cne 'addon' -or $project.Metadata.ParentPackage -cne "$($game.Org).$($game.Ident)" -or
    $project.IncludeSourceFiles -ne $false -or $project.Resources -cne 'quayside/boards/market.drnboard') {
    throw 'Invalid Quayside addon manifest'
}
$boardJson = Get-Content "$pack/Assets/$($project.Resources)" -Raw
if ($IsWindows) {
    $scratch = [IO.Directory]::CreateTempSubdirectory('qa-notice-').FullName
    try {
        $generate = "$root/Docs/Addons/New-NoticePack.ps1"
        $fields = @{
            Workspace = $scratch
            BoardId = 'quai_7.board_2'
            Prompt = 'Lire "été"'
            Heading = 'L''annonce du marché'
            Message = 'Café "A" — chemin A\B & prix $5'
        }
        $output = & $generate @fields
        $manifest = Get-Content -LiteralPath "$output/quai_7_notices.sbproj" -Raw | ConvertFrom-Json
        if ($output -cne [IO.Path]::Combine($scratch,'quai_7_notices') -or $manifest.Ident -cne 'quai_7_notices' -or $manifest.Org -cne 'local' -or $manifest.Type -cne 'addon' -or
            $manifest.Metadata.ParentPackage -cne "$($game.Org).$($game.Ident)" -or $manifest.IncludeSourceFiles -isnot [bool] -or
            $manifest.IncludeSourceFiles -or $manifest.Resources -cne 'quai_7_notices/boards/notice_board_2.drnboard') {
            throw 'Generated notice manifest mismatch'
        }
        $asset = Get-Content -LiteralPath "$output/Assets/$($manifest.Resources)" -Raw
        $revision = $fields.Clone()
        $revision.Workspace = (New-Item -ItemType Directory -Path "$scratch/revision").FullName
        $revision.Heading = 'Marché du samedi'
        $next = & $generate @revision
        if ((Get-FileHash "$output/quai_7_notices.sbproj").Hash -cne (Get-FileHash "$next/quai_7_notices.sbproj").Hash) {
            throw 'Heading-only edit changed notice manifest'
        }
        $updated = Get-Content -LiteralPath "$next/Assets/$($manifest.Resources)" -Raw
        [DarkRPNext.NoticeboardChecks]::Generated($asset,$updated,$fields.BoardId,$fields.Prompt,$fields.Heading,$fields.Message,$revision.Heading)
        'PASS same-ID notice revision, collision refusal, removal, rollback and snapshot isolation'
        $before = @(Get-ChildItem -LiteralPath $scratch -File -Recurse -Force | Get-FileHash)
        $fields.BoardId = 'quai_7.other'
        $fields.Message = 'Replacement'
        $refused = $false
        try { & $generate @fields | Out-Null } catch { $refused = $_.Exception.Message -like 'Destination already exists*' }
        $after = @(Get-ChildItem -LiteralPath $scratch -File -Recurse -Force | Get-FileHash)
        if (!$refused -or $before.Count -ne 4 -or (Compare-Object $before $after -Property Path,Hash)) {
            throw 'Existing notice destination was not preserved'
        }
        'PASS generated notice manifest, exact discovery, text escaping and existing destination refusal'

        $jobRoot = (New-Item -ItemType Directory -Path "$scratch/jobs").FullName
        $jobScript = "$root/Docs/Addons/New-JobPack.ps1"
        $jobId = 'elmbridge.archivist'
        $name = 'Archiviste "A" — été'
        $folder = & $jobScript -Workspace $jobRoot -JobId $jobId -DisplayName $name
        $project = Get-Content -LiteralPath "$folder/elmbridge_jobs.sbproj" -Raw | ConvertFrom-Json
        if ($folder -cne [IO.Path]::Combine($jobRoot,'elmbridge_jobs') -or
            $project.Type -cne 'addon' -or $project.Org -cne 'local' -or $project.Ident -cne 'elmbridge_jobs' -or
            $project.Metadata.ParentPackage -cne "$($game.Org).$($game.Ident)" -or $project.IncludeSourceFiles -isnot [bool] -or
            $project.IncludeSourceFiles -or $project.Resources -cne 'elmbridge_jobs/jobs/job_archivist.drnjob' -or
            ($project.Metadata.PSObject.Properties.Name -join ',') -cne 'ParentPackage') {
            throw 'Generated job manifest mismatch'
        }
        $job = Get-Content -LiteralPath "$folder/Assets/$($project.Resources)" -Raw
        if (((($job | ConvertFrom-Json).PSObject.Properties.Name | Sort-Object) -join ',') -cne 'DisplayName,JobId,SchemaVersion') {
            throw 'Unexpected public job fields'
        }
        [DarkRPNext.Checks]::GeneratedJob($job,$jobId,$name)
        $before = @(Get-ChildItem -LiteralPath $jobRoot -File -Recurse -Force | Get-FileHash)
        foreach ($id in 'drn.citizen','drn.courier','elmbridge.other') {
            $refused = $false
            try { & $jobScript -Workspace $jobRoot -JobId $id -DisplayName 'Rejected' | Out-Null }
            catch { $refused = $true }
            if (!$refused) { throw "Unexpected generated job $id" }
        }
        $after = @(Get-ChildItem -LiteralPath $jobRoot -File -Recurse -Force | Get-FileHash)
        if ($before.Count -ne 2 -or (Compare-Object $before $after -Property Path,Hash)) {
            throw 'Job generation altered existing files'
        }
        'PASS generated public job, strict discovery, reserved IDs, duplicate and destination refusal'

        $productRoot = (New-Item -ItemType Directory -Path "$scratch/products").FullName
        $product = @{
            Workspace = $productRoot
            ProductId = 'riverbasket.plum'
            DisplayName = 'Prune "été"'
            Description = 'A plum in a grower''s paper bag.'
        }
        $folder = & "$root/Docs/Addons/New-ProductPack.ps1" @product
        $project = Get-Content -LiteralPath "$folder/riverbasket_goods.sbproj" -Raw | ConvertFrom-Json
        & "$root/ServerTests/AssertPackDestination.ps1" "$root/Docs/Addons/New-ProductPack.ps1" $product
        if ($folder -cne [IO.Path]::Combine($productRoot,'riverbasket_goods') -or $project.Ident -cne 'riverbasket_goods' -or $project.Type -cne 'addon' -or
            $project.Metadata.ParentPackage -cne "$($game.Org).$($game.Ident)" -or $project.IncludeSourceFiles -isnot [bool] -or
            $project.IncludeSourceFiles -or $project.Resources -cne 'riverbasket/products/plum.drngood' -or
            @(Get-ChildItem -LiteralPath $productRoot -Recurse -File -Force).Count -ne 2) {
            throw 'Expected a single generated product and parent manifest'
        }
        $item = Get-Content -LiteralPath "$folder/Assets/$($project.Resources)" -Raw
        [DarkRPNext.ProductChecks]::Generated($item,$product.ProductId,$product.DisplayName,$product.Description)
        'PASS generated product round trip and independent approval'

        foreach ($stall in 'solo','market') {
            $orderedIds = @('riverbasket.plum')
            if ($stall -eq 'market') { $orderedIds += 'riverbasket.pear' }
            $vendorId = "$stall.counter"
            $vendorDir = & "$root/Docs/Addons/New-VendorPack.ps1" -Workspace $productRoot -VendorId $vendorId -DisplayName 'Fruit' -ProductIds $orderedIds
            $vendorRows = @(& "$root/Docs/Addons/Get-PackInventory.ps1" -Project "$vendorDir/${stall}_vendor.sbproj" -IncludeVendorProducts)
            if ($vendorRows.Count -ne 1 -or $vendorRows[0].ResourceType -cne 'Vendor' -or
                $vendorRows[0].ContentId -cne $vendorId -or ($vendorRows[0].ProductIds -join ',') -cne ($orderedIds -join ',')) {
                throw 'Vendor must retain the ordered product array including a single product'
            }
        }
        'PASS generated vendor single and ordered product arrays'

        $compare = "$root/Docs/Addons/Compare-PackInventory.ps1"
        $notice = "$output/quai_7_notices.sbproj"
        $edited = "$next/quai_7_notices.sbproj"
        $jobPack = "$jobRoot/elmbridge_jobs/elmbridge_jobs.sbproj"
        $prior = @($notice,$jobPack,"$folder/riverbasket_goods.sbproj")
        $candidate = @($edited,$jobPack)
        foreach ($kind in 'Changed','MovedAndChanged','Moved') {
            if ($kind -eq 'MovedAndChanged') {
                $relocated = 'quai_7_notices/boards/market.drnboard'
                Copy-Item -LiteralPath "$next/Assets/$($manifest.Resources)" -Destination "$next/Assets/$relocated"
                $manifest.Resources = $relocated
                $manifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $edited
            }
            if ($kind -eq 'Moved') {
                Copy-Item -LiteralPath "$output/Assets/quai_7_notices/boards/notice_board_2.drnboard" -Destination "$next/Assets/$relocated" -Force
            }
            $diff = @(& $compare -Before $prior -After $candidate)
            if (($diff.ContentId -join ',') -cne 'elmbridge.archivist,quai_7.board_2,riverbasket.plum' -or
                ($diff.Change -join ',') -cne "Unchanged,$kind,Removed" -or
                $diff[1].PathChanged -ne ($kind -ne 'Changed') -or $diff[1].ContentChanged -ne ($kind -ne 'Moved')) {
                throw "Incorrect mixed comparison for $kind"
            }
        }
        foreach ($side in 'Before','After') {
            $sets = @{ Before=$prior; After=$candidate }
            $sets[$side] += $notice
            $partial = @()
            $refused = $false
            try { & $compare @sets | ForEach-Object { $partial += $_ } }
            catch { $refused = $_.Exception.Message -like "Duplicate identity in $side set *" }
            if (!$refused -or $partial.Count) { throw "Expected buffered duplicate rejection in $side" }
        }
        'PASS mixed inventory change, move, move with edit, removal and duplicate inputs'
    } finally {
        $resolved = (Resolve-Path -LiteralPath $scratch).Path
        if ($resolved -ne $scratch -or (Split-Path $resolved -Parent) -ne [IO.Path]::GetTempPath().TrimEnd('\') -or
            (Get-Item -LiteralPath $resolved).LinkType) { throw 'Unexpected notice cleanup path' }
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
}
[DarkRPNext.NoticeboardChecks]::Run($boardJson)
'PASS noticeboard ordering, empty and missing definitions'
'PASS Quayside pack, invalid notices, duplicates and asset isolation'
'PASS compiled library registration, order-independent conflicts and fresh retry'
[DarkRPNext.RuleChecks]::Run()
'PASS rule IDs, duplicates, ordering, vetoes, faults, revocation, snapshots and 32 reload cycles'
[DarkRPNext.RuleChecks]::Example(($boardJson | ConvertFrom-Json).BoardId)
'PASS market update restriction, unrelated notice, existing denial and unload'
[DarkRPNext.EventChecks]::Run()
'PASS event order, isolated failures, mid-delivery disposal and replacement, 32 simulated hotloads'
[DarkRPNext.EventChecks]::Business()
'PASS bakery activity, unrelated shop, closing, unload and fresh subscriber'
$pack = "$root/Examples/Addons/PaperMill"
$project = Get-Content "$pack/papermill_goods.sbproj" -Raw | ConvertFrom-Json
$paths = $project.Resources -split '\r?\n'
if ($project.Type -cne 'addon' -or $project.Metadata.ParentPackage -cne "$($game.Org).$($game.Ident)" -or
    $project.Ident -cne 'papermill_goods' -or $project.IncludeSourceFiles -ne $false -or
    ($paths -join ',') -cne 'papermill/products/notebook.drngood,papermill/products/postcard.drngood') {
    throw 'Invalid Paper Mill manifest'
}
$goods = foreach ($path in $paths) { Get-Content -LiteralPath "$pack/Assets/$path" -Raw }
[DarkRPNext.ProductChecks]::Run($goods)
'PASS Paper Mill manifest, strict metadata and simulated product discovery'
'PASS product and notice discovery faults, bounded errors and complete retries'
'PASS compiled registration, validation, collision order, approval filtering, immutable snapshots and orphan recovery'

$pack = "$root/Examples/Addons/PaperMillVendor"
$project = Get-Content "$pack/papermill_vendor.sbproj" -Raw | ConvertFrom-Json
if ($project.Type -cne 'addon' -or $project.Metadata.ParentPackage -cne "$($game.Org).$($game.Ident)" -or
    $project.Ident -cne 'papermill_vendor' -or $project.IncludeSourceFiles -ne $false -or
    $project.Resources -cne 'papermillvendor/stalls/canal.drnvend') { throw 'Invalid Paper Mill vendor manifest' }
# Compile the vendor-only server view separately from the shared job and preview fixtures.
$vendorSources = 'AddonReplacements.cs','AddonReplacements.Server.cs','AddonMetadata.cs','ProductResource.cs','ProductCatalog.cs','VendorResource.cs','VendorCatalog.Server.cs' |
    ForEach-Object { "$root/Code/Roleplay/Extensions/$_" }
# Separate namespace blocks keep each source file's using directives in scope.
$vendorCode = ($vendorSources | ForEach-Object {
    "namespace VendorFixture {`n" + (Get-Content $_ -Raw) + "`n}"
}) -join [Environment]::NewLine
$vendorCode += "`nnamespace VendorFixture {`n" + (Get-Content "$PSScriptRoot/VendorChecks.cs" -Raw) + "`n}"
Add-Type -CompilerOptions /define:SERVER -TypeDefinition $vendorCode
[VendorFixture.DarkRPNext.VendorChecks]::Run($goods, (Get-Content "$pack/Assets/$($project.Resources)" -Raw))
'PASS Paper Mill vendor exact lookup, duplicate, approval withdrawal, unload and replacement'

$pack = "$root/Examples/Addons/ClockLane"
$project = Get-Content "$pack/clocklane_groups.sbproj" -Raw | ConvertFrom-Json
$paths = $project.Resources -split '\r?\n'
if ($project.Type -cne 'addon' -or $project.Metadata.ParentPackage -cne "$($game.Org).$($game.Ident)" -or
    $project.Ident -cne 'clocklane_groups' -or $project.IncludeSourceFiles -ne $false -or
    ($paths -join ',') -cne 'clocklane/groups/loft.drnprop,clocklane/groups/studio.drnprop') {
    throw 'Invalid Clock Lane addon manifest'
}
$groups = foreach ($path in $paths) { Get-Content -LiteralPath "$pack/Assets/$path" -Raw }
[DarkRPNext.PropertyGroupChecks]::Run($groups)
'PASS Clock Lane manifest, map-local door conflicts, immutable keys and unresolved saved references'

# Keep SERVER types separate from the shared addon examples and their engine doubles.
pwsh -NoProfile -File "$PSScriptRoot/CheckPacks.ps1"
if ($LASTEXITCODE) { throw 'Pack validation checks failed' }
if ($IsWindows) { & "$PSScriptRoot/CheckStage.ps1" }
} finally { Remove-DrnOutsideScratch; Restore-DrnTemp $drnTempOld }
