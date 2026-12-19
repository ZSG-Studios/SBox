#Requires -Version 7.4
# Read explicit public JSON files only. Never enumerate a workspace or resolve dependencies.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateNotNullOrEmpty()][string[]] $Project,
    [Alias('Conflicts')][switch] $ConflictsOnly,
    [switch] $IncludeHash,
    [switch] $ForRehearsal,
    [switch] $IncludeVendorProducts
)
$ErrorActionPreference = 'Stop'
if (!$IsWindows -or $PWD.Provider.Name -ne 'FileSystem') { throw 'Use a local Windows filesystem location.' }
$formats = @{
    '.drnjob'   = @('Job', 'JobId')
    '.drnbrief' = @('JobAgenda', 'JobId')
    '.drnboard' = @('Noticeboard', 'BoardId')
    '.drngood'  = @('Product', 'ProductId')
    '.drnvend'  = @('Vendor', 'VendorId')
    '.drnveh'   = @('VehicleModel', 'VehicleId')
    '.drnprop'  = @('PropertyGroup', 'GroupId')
    '.drnlaw'   = @('LawTemplate', 'TemplateId')
    '.drnpoll'  = @('CivicProposal', 'ProposalId')
}

function Read-PackObject([string] $Path, [string] $Label, [ref] $Digest) {
    $current = [IO.Path]::GetPathRoot($Path)
    if ($current -notmatch '\A[a-z]:[\\/]\z' -or [IO.DriveInfo]::new($current).DriveType -ne 'Fixed') {
        throw 'Use a fixed local drive.'
    }
    foreach ($part in $Path.Substring(3).Split([char[]]'\/')) {
        $current = [IO.Path]::Combine($current, $part)
        try { $attributes = [IO.File]::GetAttributes($current) }
        catch { throw "Missing or unreadable $Label." }
        if ($attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Linked path in $Label." }
    }
    try {
        # Keep the ID and optional digest tied to the same file, even for same-named projects.
        $reader = [IO.StreamReader]::new($Path, [Text.UTF8Encoding]::new($false, $true))
        try {
            if ($Digest) {
                $Digest.Value = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($reader.BaseStream))
                $reader.BaseStream.Position = 0
            }
            $text = $reader.ReadToEnd()
        } finally { $reader.Dispose() }
        $doc = [Text.Json.JsonDocument]::Parse($text)
    } catch { throw "Expected readable JSON in $Label." }
    try {
        if ($doc.RootElement.ValueKind -ne 'Object') { throw "Expected an object in $Label." }
        $fields = [Collections.Generic.Dictionary[string,Text.Json.JsonElement]]::new([StringComparer]::Ordinal)
        foreach ($field in $doc.RootElement.EnumerateObject()) {
            if (!$fields.TryAdd($field.Name, $field.Value.Clone())) { throw "Duplicate field in $Label." }
        }
        return $fields
    } finally { $doc.Dispose() }
}

# Buffer the complete request so a missing later resource never leaves a partial report.
$projects = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
$packIds = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
if ($ForRehearsal -and $ConflictsOnly) { throw 'Choose rehearsal or conflict reporting.' }
$rows = foreach ($inputPath in $Project) {
    if ($inputPath -match '^[\\/]' -or
        ($inputPath -replace '^[a-z]:[\\/]', '') -match ':' -or
        [IO.Path]::GetExtension($inputPath) -cne '.sbproj') {
        throw 'Supply explicit local .sbproj files.'
    }
    $path = [IO.Path]::GetFullPath($inputPath, $PWD.ProviderPath)
    if (($ConflictsOnly -or $ForRehearsal) -and !$projects.Add($path)) { throw 'Supply each project only once for conflict checks.' }
    $name = [IO.Path]::GetFileName($path)
    $manifest = Read-PackObject $path $name
    if ($manifest['Type'].ValueKind -ne 'String' -or $manifest['Type'].GetString() -cne 'addon' -or
        $manifest['Resources'].ValueKind -ne 'String') { throw "Expected an addon resource list in $name." }
    if ($ForRehearsal) {
        foreach ($field in 'Org','Ident') {
            if ($manifest[$field].ValueKind -ne 'String' -or
                $manifest[$field].GetString() -cnotmatch '\A[a-z][a-z0-9_]{0,31}\z') {
                throw "Invalid $field for dependency ordering in $name."
            }
        }
        $packId = $manifest['Org'].GetString() + '.' + $manifest['Ident'].GetString()
        if (!$packIds.Add($packId)) { throw "Duplicate project identity $packId." }
    }
    $assets = [IO.Path]::Combine([IO.Path]::GetDirectoryName($path), 'Assets')
    $seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($relative in ($manifest['Resources'].GetString() -split '\r?\n')) {
        if ($relative -cnotmatch '\A(?:[a-z0-9_-]+/)*[a-z0-9_-]+\.[a-z0-9]+\z' -or
            $relative -match '(^|/)(con|prn|aux|nul|com[1-9]|lpt[1-9])(/|\.)') {
            throw "Expected a plain relative asset path in $name."
        }
        $format = $formats[[IO.Path]::GetExtension($relative)]
        if (!$format) { throw "Unsupported resource $relative in $name." }
        if (!$seen.Add($relative)) { throw "Repeated resource $relative in $name." }
        $hash = $null
        $digest = if ($IncludeHash) { [ref]$hash }
        $resource = Read-PackObject ([IO.Path]::Combine($assets, $relative)) "$relative in $name" $digest
        $key = $format[1]
        if ($resource[$key].ValueKind -ne 'String' -or
            $resource[$key].GetString() -cnotmatch '\A[a-z][a-z0-9_]{0,31}\.[a-z][a-z0-9_]{0,31}\z') {
            throw "Invalid $key in $relative."
        }
        $row = [ordered]@{
            Project = $name
            ResourceType = $format[0]
            Path = $relative
            ContentId = $resource[$key].GetString()
        }
        if ($ForRehearsal) { $row.PackId = $packId }
        if ($IncludeVendorProducts -and $row.ResourceType -ceq 'Vendor') {
            # Keep references tied to the exact resource read for this vendor ID.
            $ids = $resource['ProductIds']
            if ($ids.ValueKind -ne 'Array' -or $ids.GetArrayLength() -notin 1..16) {
                throw "Expected 1 to 16 product IDs in $relative."
            }
            $references = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
            $row.ProductIds = [string[]]@(foreach ($entry in $ids.EnumerateArray()) {
                if ($entry.ValueKind -ne 'String' -or
                    $entry.GetString() -cnotmatch '\A[a-z][a-z0-9_]{0,31}\.[a-z][a-z0-9_]{0,31}\z') {
                    throw "Invalid product ID in $relative."
                }
                if (!$references.Add($entry.GetString())) { throw "Duplicate product ID in $relative." }
                $entry.GetString()
            })
        }
        if ($IncludeHash) { $row.SHA256 = $hash }
        # Identify same-named projects without printing private workspace paths.
        if ($ConflictsOnly) { $row.ProjectNumber = $projects.Count }
        [pscustomobject]$row
    }
}
if (!$ConflictsOnly -and !$ForRehearsal) { $rows; return }

# IDs are scoped by type. Asset paths share one namespace across projects.
$report = foreach ($kind in 'ContentId','Path') {
    $groups = [Collections.Generic.SortedDictionary[string,object]]::new([StringComparer]::Ordinal)
    foreach ($row in $rows) {
        $key = if ($kind -eq 'Path') { $row.Path } else { "$($row.ResourceType):$($row.ContentId)" }
        if (!$groups.ContainsKey($key)) { $groups.Add($key, [Collections.Generic.List[object]]::new()) }
        $groups[$key].Add($row)
    }
    foreach ($group in $groups.GetEnumerator()) {
        if ($group.Value.Count -lt 2) { continue }
        [pscustomobject]@{
            Kind = $kind
            Key = $group.Key
            Count = $group.Value.Count
            Entries = $group.Value.ToArray()
        }
    }
}
if ($ForRehearsal) {
    if ($report) { throw "Resource conflicts: $($report.Key -join ', ')." }
    $rows
} else { $report }
