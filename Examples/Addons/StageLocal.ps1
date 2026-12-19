#Requires -Version 7.4
# Private Windows preflight. Run from a trusted checkout with an exclusive scratch parent.
[CmdletBinding(DefaultParameterSetName='Stage')]
param(
    [Parameter(Mandatory,ParameterSetName='Stage')][string] $Destination,
    [switch] $IncludePaperMill,
    [Parameter(ParameterSetName='Stage')][ValidateNotNullOrEmpty()][string] $OverlayFrom,
    [Parameter(Mandatory,ParameterSetName='Verify')][ValidateNotNullOrEmpty()][string] $VerifyStage,
    [Parameter(ParameterSetName='Verify')][ValidateNotNullOrEmpty()][string] $VerifyOverlay
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
if (!$IsWindows) { throw 'Use PowerShell 7 on Windows for file link and stream checks.' }

# Reviewed UTF-8 inputs, SHA-256 with CRLF normalized to LF only for comparison.
$approved = [ordered]@{
    'Harbor/harbor_jobs.sbproj' = '19940A3026641F966E1F8C432E446CEDF9409137CE52EC26C820426D9E6F9055'
    'Harbor/Assets/harbor/jobs/dock_clerk.drnjob' = 'E4DBB6C3F6BA1CCF2C1BF324889C28A906BB30F90E20C5D087D2AA03EE96051B'
    'AshPier/ashpier_board.sbproj' = '65CC5426A7C9AAEFE67550E805A52803F234632AAECBEB7ACF42A573F857337F'
    'AshPier/Assets/ashpier/AshPierReader.csx' = '9F9B9487F840510F056ECA73494167B0D0A08F645EC60DAD6436E3456AFC637A'
    'AshPier/Assets/ashpier/tides.drnboard' = 'C5B9C76EF7811923FE71529E06628ACD896B2187AB39D79A7A490733CBA49E44'
    'PineSteps/pinesteps_board.sbproj' = '1D9C71DC44EFB261D2E8DE29FBEC1CC0EC389974B17C664010A71C0B5D6DB020'
    'PineSteps/Assets/pinesteps/garden.drnboard' = '1DFEBEEF81C38983F5EE7B4813A75C55C8ECF1FC2FAC513754F9C174026FA93A'
    'PineSteps/Assets/pinesteps/PineStepsReader.csx' = 'F9E53A961DBB2BE0D9BAF0E33E03D84939AC0B646591FAFC02ADD39893635E5D'
    'ClockLane/clocklane_groups.sbproj' = '2709146D3AFEE9E9DBD75F2B8FB2EFE3660DD9217B3A93F09A0A05C20A526234'
    'ClockLane/Assets/clocklane/groups/loft.drnprop' = '9B138833A333A89C9E6050D788BCB0D84FD4C2828ECF3A9AE2E35520B5206239'
    'ClockLane/Assets/clocklane/groups/studio.drnprop' = 'EE3DC89A33055160D17888E00B11897DFB1EE77E90B9B33DAAAD952DC47D6C5A'
}

if ($IncludePaperMill) {
    $approved['PaperMill/papermill_goods.sbproj'] = '3048A4E2360E7F599C5E33725F2F3DDC7227595B3FFA612567D2ADE67A65BF6C'
    $approved['PaperMill/Assets/papermill/products/notebook.drngood'] = '4D5A3E8D1C6566D84DE86EA2B29ED43A01D390B7B8953D39A78F29138EB4EB80'
    $approved['PaperMill/Assets/papermill/products/postcard.drngood'] = '0A5C75E177F301CAF69CD2FDF4CFDA33CCADEF15A6A52C45BF9682D2C665A440'
    $approved['PaperMillVendor/papermill_vendor.sbproj'] = '7B0D52A90E9BC57E90AB77D734020884D28238F2E26A772026AB1AF8A0077AD4'
    $approved['PaperMillVendor/Assets/papermillvendor/stalls/canal.drnvend'] = '84D42FBA7DAE4309655EF726E734BA93FC1A6FC3B7C3F7AA8EAC2F2B8E1E2F98'
}

function Assert-PlainPath([string] $Path) {
    if ($Path -notmatch '^[a-z]:[\\/]' -or $Path.Substring(3) -match '[:~]|[. ]([\\/]|$)|[\\/]{2}') {
        throw 'Expected a full local path without aliases or relative segments.'
    }
    $current = [IO.Path]::GetPathRoot($Path)
    if ([IO.DriveInfo]::new($current).DriveType -ne 'Fixed') { throw 'Use a local fixed drive.' }
    foreach ($part in $Path.Substring(3).Split([char[]]'\/')) {
        $current = [IO.Path]::Combine($current, $part)
        if ([IO.File]::GetAttributes($current) -band [IO.FileAttributes]::ReparsePoint) {
            throw 'Linked paths are not allowed.'
        }
    }
}

# Get-Item -Stream can report a missing file at MAX_PATH even when ordinary reads work.
function Assert-StreamPathLength([string] $Path, [string] $Location) {
    $length = [IO.Path]::GetFullPath($Path).Length
    if ($length -ge 260) {
        throw "The $Location file path is too long for stream validation ($length characters, maximum 259). Use a shorter private scratch parent and folder name, or shorten the checkout path for source files."
    }
}

function Read-PlainInput([string] $Path) {
    Assert-StreamPathLength $Path 'input'
    Assert-PlainPath $Path
    $item = Get-Item -LiteralPath $Path -Force
    if ($item.PSIsContainer -or $item.LinkType -or $item.Length -gt 65536) { throw 'Expected a small unlinked file.' }
    $streams = @(Get-Item -LiteralPath $Path -Stream '*' -Force)
    if ($streams.Count -ne 1 -or $streams[0].Stream -ne ':$DATA') { throw 'Unexpected file stream.' }
    return ,([IO.File]::ReadAllBytes($Path))
}

function Get-Digest([byte[]] $Bytes) {
    [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($Bytes))
}

# Only descend into directories present in the reviewed list. Include hidden files.
function Assert-PackTree([string] $Root, [string] $Folder, $Files) {
    $path = [IO.Path]::Combine($Root, $Folder)
    Assert-PlainPath $path
    if (![IO.Directory]::Exists($path)) { throw "Missing directory $Folder." }
    $prefix = if ($Folder) { "$Folder/" } else { '' }
    $expected = @($Files.Keys | Where-Object { $_.StartsWith($prefix, [StringComparison]::Ordinal) } |
        ForEach-Object { $_.Substring($prefix.Length).Split('/')[0] } | Sort-Object -Unique)
    $entries = @(Get-ChildItem -LiteralPath $path -Force)
    if ($entries.Count -ne $expected.Count) { throw "Unexpected or missing entries in $Folder." }
    foreach ($entry in $entries) {
        if ($entry.Name -cnotin $expected -or ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Unexpected or linked entry in $Folder."
        }
        $relative = "$prefix$($entry.Name)"
        if ($entry.PSIsContainer) {
            if ($Files.Contains($relative)) { throw "Expected a file at $relative." }
            Assert-PackTree $Root $relative $Files
        } elseif (!$Files.Contains($relative)) { throw "Unexpected file in $Folder." }
    }
}

function Assert-Payload([string] $Root, $Files) {
    Assert-PackTree $Root '' $Files
    foreach ($name in $Files.Keys) {
        if ((Get-Digest (Read-PlainInput "$Root/$name")) -cne (Get-Digest $Files[$name])) {
            throw "Payload hash mismatch at $name."
        }
    }
}

$project = [IO.Path]::GetFullPath("$PSScriptRoot/../..")
Assert-PlainPath $PSScriptRoot
$verify = $PSCmdlet.ParameterSetName -eq 'Verify'
$requested = if ($VerifyOverlay) { $VerifyOverlay } elseif ($verify) { $VerifyStage } else { $Destination }
if (![IO.Path]::IsPathFullyQualified($requested) -or $requested -match '(^|[\\/])\.\.?([\\/]|$)') {
    throw 'Provide an absolute scratch directory.'
}
$parent = [IO.Path]::GetDirectoryName($requested)
Assert-PlainPath $parent
$leaf = [IO.Path]::GetFileName($requested)
if ($leaf -notmatch '^[a-z0-9_-][a-z0-9_.-]*$' -or $leaf.EndsWith('.')) { throw 'Invalid scratch folder name.' }
$target = [IO.Path]::GetFullPath($requested)
if ($target.Equals($project, [StringComparison]::OrdinalIgnoreCase) -or $target.StartsWith("$project\", [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Choose scratch outside the project.'
}
if (!$verify -and (Test-Path -LiteralPath $target)) { throw 'Destination must be new and outside the project.' }
foreach ($install in @($env:FACEPUNCH_ENGINE, [Environment]::GetEnvironmentVariable('FACEPUNCH_ENGINE','User'),
        "${env:ProgramFiles(x86)}\Steam\steamapps\common\sbox")) {
    if ($install -and $target.StartsWith([IO.Path]::GetFullPath($install).TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Choose scratch outside the engine installation.'
    }
}

$utf8 = [Text.UTF8Encoding]::new($false, $true)
$gameBytes = Read-PlainInput "$project/darkrp_next.sbproj"
$document = [Text.Json.JsonDocument]::Parse($utf8.GetString($gameBytes))
try {
    $game = $document.RootElement
    $fields = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($property in $game.EnumerateObject()) {
        if (!$fields.Add($property.Name)) { throw 'Duplicate game manifest field.' }
    }
    # Package identities must match even where linguistic comparison ignores characters.
    if (![string]::Equals($game.GetProperty('Type').GetString(), 'game', [StringComparison]::Ordinal) -or
        ![string]::Equals($game.GetProperty('Org').GetString(), 'local', [StringComparison]::Ordinal) -or
        ![string]::Equals($game.GetProperty('Ident').GetString(), 'darkrp_next', [StringComparison]::Ordinal) -or
        $game.GetProperty('Schema').GetInt32() -ne 1) {
        throw 'Expected local.darkrp_next game schema 1.'
    }
} finally {
    $document.Dispose()
}
$payload = [ordered]@{}
$revisions = [ordered]@{}
$folders = [IO.Directory]::GetDirectories($PSScriptRoot) | ForEach-Object { [IO.Path]::GetFileName($_) }
$packs = $approved.Keys | ForEach-Object { $_.Split('/')[0] } | Select-Object -Unique
foreach ($pack in $packs) {
    if ($pack -cnotin $folders) { throw "Missing pack $pack." }
    Assert-PackTree $PSScriptRoot $pack $approved
}
foreach ($name in $approved.Keys) {
    $bytes = Read-PlainInput "$PSScriptRoot/$name"
    $text = $utf8.GetString($bytes)
    if ((Get-Digest $utf8.GetBytes($text.Replace("`r`n", "`n"))) -cne $approved[$name]) {
        throw "Unreviewed input revision at $name."
    }
    if ($name.EndsWith('.sbproj')) {
        $manifest = $text | ConvertFrom-Json
        if (![string]::Equals($manifest.Metadata.ParentPackage, 'local.darkrp_next', [StringComparison]::Ordinal)) {
            throw "Wrong parent at $name."
        }
        $revisions[$name] = [ordered]@{
            package = "$($manifest.Org).$($manifest.Ident)"
            schema = $manifest.Schema
            parent = $manifest.Metadata.ParentPackage
            sha256 = Get-Digest $bytes
        }
    }
    $payload[$name] = $bytes
}

if ($IncludePaperMill) {
    # Resolve the stall against the exact bytes selected for staging, in authored display order.
    $stall = $utf8.GetString($payload['PaperMillVendor/Assets/papermillvendor/stalls/canal.drnvend']) | ConvertFrom-Json
    if ($stall.VendorId -cne 'papermillvendor.canal' -or $stall.ProductIds.Count -ne 2) {
        throw 'Expected the Canal stall and two products.'
    }
    $products = 'postcard','notebook'
    for ($i = 0; $i -lt $products.Length; $i++) {
        $item = $products[$i]
        $product = $utf8.GetString($payload["PaperMill/Assets/papermill/products/$item.drngood"]) | ConvertFrom-Json
        if ($product.SchemaVersion -ne 1 -or $product.ProductId -cne "papermill.$item" -or
            $stall.ProductIds[$i] -cne $product.ProductId) { throw 'PaperMill vendor and product IDs disagree.' }
    }
}

$report = [ordered]@{
    status = 'local-only'
    cleanClientVerified = $false
    game = [ordered]@{ package = 'local.darkrp_next'; schema = 1; sha256 = Get-Digest $gameBytes }
    manifests = $revisions
    inputs = @(foreach ($name in $payload.Keys) {
        [ordered]@{ path = $name; bytes = $payload[$name].Length; sha256 = Get-Digest $payload[$name] }
    })
}
$payload['preflight.json'] = $utf8.GetBytes(($report | ConvertTo-Json -Depth 5))

if ($OverlayFrom -or $VerifyOverlay) {
    $source = if ($verify) { $VerifyStage } else { $OverlayFrom }
    Assert-PlainPath $source
    $stage = [IO.Path]::GetFullPath($source)
    if ([IO.Path]::GetDirectoryName($stage) -ine [IO.Path]::GetDirectoryName($target)) {
        throw 'Choose a sibling of the private stage.'
    }
    # Reconstruct the exact report from trusted inputs before accepting any stage bytes.
    Assert-PackTree $stage '' $payload
    if ((Get-Digest (Read-PlainInput "$stage/preflight.json")) -cne (Get-Digest $payload['preflight.json'])) {
        throw 'Stage report differs from this checkout and pack selection.'
    }
    $overlay = [ordered]@{}
    Assert-PlainPath "$project/Assets"
    foreach ($row in $report.inputs) {
        $bytes = Read-PlainInput "$stage/$($row.path)"
        if ((Get-Digest $bytes) -cne $row.sha256) { throw "Stage hash mismatch at $($row.path)." }
        if ($row.path.EndsWith('.sbproj')) { continue }
        if ($row.path -cnotmatch '^[^/]+/(Assets/.+)$') { throw 'Expected a public asset.' }
        $asset = $Matches[1]
        if ($overlay.Contains($asset)) { throw "Duplicate overlay path $asset." }
        $current = $project
        foreach ($part in $asset.Split('/')) {
            $entry = Get-ChildItem -LiteralPath $current -Force | Where-Object Name -IEQ $part
            if (!$entry) { break }
            if ($entry -is [array] -or !$entry.PSIsContainer -or $entry.LinkType) {
                throw "Parent asset collision at $asset."
            }
            $current = $entry.FullName
            Assert-PlainPath $current
        }
        if (Test-Path -LiteralPath "$project/$asset") { throw "Parent asset collision at $asset." }
        $overlay[$asset] = $bytes
    }
    $payload = $overlay
}

if ($verify) {
    # Never use paths or digests supplied by the staged report to select files.
    Assert-Payload $target $payload
    [ordered]@{
        status = 'local-only'
        cleanClientVerified = $false
        workshopRevisions = $null
        game = $report.game
        manifests = $report.manifests
        inputs = $report.inputs
        overlay = if ($VerifyOverlay) {
            @(foreach ($name in $payload.Keys) {
                [ordered]@{ path = $name; bytes = $payload[$name].Length; sha256 = Get-Digest $payload[$name] }
            })
        }
    } | ConvertTo-Json -Depth 5
    return
}

# Write only the bytes reviewed above. Promote a completed sibling without replacing an existing directory.
$temp = [IO.Path]::Combine($parent, '.drn-' + [guid]::NewGuid().ToString('N'))
foreach ($name in $payload.Keys) {
    Assert-StreamPathLength "$temp/$name" 'temporary'
    Assert-StreamPathLength "$target/$name" 'destination'
}
$created = [Collections.Generic.Stack[string]]::new()
try {
    New-Item -ItemType Directory -Path $temp | Out-Null
    $created.Push($temp)
    foreach ($name in $payload.Keys) {
        $path = $temp
        $parts = $name.Split('/')
        for ($i = 0; $i -lt $parts.Length - 1; $i++) {
            $path = [IO.Path]::Combine($path, $parts[$i])
            if (![IO.Directory]::Exists($path)) {
                [IO.Directory]::CreateDirectory($path) | Out-Null
                $created.Push($path)
            }
            Assert-PlainPath $path
        }
        $file = [IO.Path]::Combine($temp, $name)
        $stream = [IO.File]::Open($file, 'CreateNew', 'Write', 'None')
        try { $created.Push($file); $stream.Write($payload[$name]) } finally { $stream.Dispose() }
    }
    # Validate the entire staged set together before making it visible at the destination.
    Assert-Payload $temp $payload
    [IO.Directory]::Move($temp, $target)
    $created.Clear()
    if ($OverlayFrom) { "Local-only overlay complete at $target" }
    else { "Local-only staging complete at $target" }
} finally {
    foreach ($path in $created) {
        Assert-PlainPath $path
        if ([IO.Directory]::Exists($path)) { [IO.Directory]::Delete($path, $false) }
        else { [IO.File]::Delete($path) }
    }
}
