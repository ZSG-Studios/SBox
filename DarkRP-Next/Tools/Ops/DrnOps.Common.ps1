# Shared helpers for the DarkRP Next operations scripts (Tools/Ops). Dot-source it; it defines functions only.
# Works in Windows PowerShell 5.1 and PowerShell 7. Reads files; the only writers are the functions whose
# names say so (Copy-DrnTree, Write-DrnManifest), and they only create new files under a folder the caller names.
# Owner: Ops & Performance. Docs: Docs/Operations/README.md.

$script:DrnUtf8 = New-Object Text.UTF8Encoding $false
# Install inputs: the same folders and exclusions as Tools/StageDedicated.ps1.
$script:DrnInstallFolders = @('Code', 'Assets', 'Localization', 'ProjectSettings')
$script:DrnInstallExclude = '(^|/)(obj|bin|\.git|\.vs|\.drn-data|\.reference|\.claude)/|\.(csproj|user|slnx|pdb)$'
# Data backups skip the server's own pre-upgrade backups (H1-09, DataFormatGuard): they are kept in place and never doubled.
$script:DrnServerBackups = 'drn_backups/'
# The running server's claim on the data folder (H1-08, DrnWriterLock): rewritten every 5 s, not data. Backups skip it, so a
# live backup never waits on its heartbeat, and a restored folder has no claim (the next server takes the folder over).
$script:DrnWriterLock = 'drn_writer.lock'

# ---------------------------------------------------------------------------------------------------------------
# Paths and files
# ---------------------------------------------------------------------------------------------------------------

# Where a bundle's Sandbox files (SANDBOX-FILES.txt) go. Cloud (default): .sbox/cloud, which the engine reads and never
# sends; only what the engine opens itself lies there, the rest comes with the mounted Sandbox. Assets (fallback): all of
# them, and the server sends them to joining players.
$script:DrnSandboxTargets = @{ Cloud = '.sbox\cloud'; Assets = 'Assets' }
$script:DrnSandboxEngineFiles = '\.(vmdl|vmat|vtex|vsnd|vphys|vanmgrph|ag|anim|skel|shader)_c$'
function Get-DrnSandboxNames([string]$InstallRoot, [string]$Into) {
    foreach ($line in [IO.File]::ReadAllLines((Join-Path $InstallRoot 'SANDBOX-FILES.txt'))) {
        $name = $line.Trim()
        if (!$name -or $name.StartsWith('#')) { continue }
        if ($Into -eq 'Cloud' -and $name -notmatch $DrnSandboxEngineFiles) { continue }
        $name
    }
}

# Save format (H1-09). The data's stamp: its Format, 0 when there is data but no stamp, -1 for an empty folder,
# $null when the stamp cannot be read.
function Get-DrnDataFormat([string]$DataRoot) {
    $stamp = Join-Path $DataRoot 'drn_format.json'
    if (Test-Path -LiteralPath $stamp) {
        try { $f = [int](([IO.File]::ReadAllText($stamp) | ConvertFrom-Json).Format); if ($f -ge 1) { return $f } } catch { }
        return $null
    }
    if (@(Get-ChildItem -LiteralPath $DataRoot -Force -ErrorAction SilentlyContinue).Count) { return 0 }
    return -1
}
# The format a code tree writes: DataFormatGuard.CurrentFormat, or 1 for builds from before the guard (format 1 is what
# they wrote). $Root is an install or a backup's files/ folder.
function Get-DrnCodeFormat([string]$Root) {
    $guard = @(Get-ChildItem -LiteralPath (Join-Path $Root 'Code') -Recurse -Filter 'DataFormatGuard*.cs' -ErrorAction SilentlyContinue | Select-Object -First 1)
    if (-not $guard.Count) { return 1 }
    $m = [regex]::Match([IO.File]::ReadAllText($guard[0].FullName), 'const\s+int\s+CurrentFormat\s*=\s*(\d+)')
    if ($m.Success) { return [int]$m.Groups[1].Value }
    return $null
}

function Get-DrnFullPath([string]$Path) {
    return [IO.Path]::GetFullPath($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Path)).TrimEnd('\', '/')
}

function Get-DrnRelative([string]$Root, [string]$Full) {
    $r = (Get-DrnFullPath $Root) + [IO.Path]::DirectorySeparatorChar
    if (-not $Full.StartsWith($r, [StringComparison]::OrdinalIgnoreCase)) { throw "Path $Full is outside $Root" }
    return $Full.Substring($r.Length).Replace('\', '/')
}

function Test-DrnInside([string]$Child, [string]$Parent) {
    $c = (Get-DrnFullPath $Child) + '\'
    $p = (Get-DrnFullPath $Parent) + '\'
    return $c.StartsWith($p, [StringComparison]::OrdinalIgnoreCase)
}

# Everything an Ops run writes goes under .data_drn in the repo (Work Brief, one data folder). Kind is build, runs or tmp;
# the folder is reused from run to run. -Clean empties it first.
function Get-DrnOutput([string]$Kind, [string]$Name, [switch]$Clean) {
    $dir = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot "..\..\.data_drn\$Kind\ops\$Name"))
    if ($Clean -and (Test-Path -LiteralPath $dir)) { Remove-Item -LiteralPath $dir -Recurse -Force }
    $null = New-Item -ItemType Directory -Force -Path $dir
    return $dir
}

function Get-DrnTreeFiles([string]$Root, [string]$Kind = 'Data') {
    # Relative paths (forward slashes, ordinal order) of every file a backup of this kind covers.
    $root = Get-DrnFullPath $Root
    $list = New-Object Collections.Generic.List[string]
    if ($Kind -eq 'Install') {
        $project = @(Get-ChildItem -LiteralPath $root -Filter '*.sbproj' -File)
        foreach ($p in $project) { $list.Add($p.Name) }
        foreach ($folder in $script:DrnInstallFolders) {
            $path = Join-Path $root $folder
            if (-not (Test-Path -LiteralPath $path)) { continue }
            foreach ($f in Get-ChildItem -LiteralPath $path -Recurse -Force -File) {
                if ($f.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Linked file $($f.FullName)" }
                $rel = Get-DrnRelative $root $f.FullName
                if ($rel -match $script:DrnInstallExclude) { continue }
                $list.Add($rel)
            }
        }
    } else {
        foreach ($f in Get-ChildItem -LiteralPath $root -Recurse -Force -File) {
            if ($f.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Linked file $($f.FullName)" }
            $rel = Get-DrnRelative $root $f.FullName
            # The server's own pre-upgrade backups (H1-09) are backups already; copying them again only doubles the size.
            if ($rel.StartsWith($script:DrnServerBackups, [StringComparison]::Ordinal) -or $rel -ceq $script:DrnWriterLock) { continue }
            $list.Add($rel)
        }
    }
    $arr = $list.ToArray()
    [Array]::Sort($arr, [StringComparer]::Ordinal)
    return $arr   # callers wrap in @(); an empty list is then empty, not one empty array
}

function Get-DrnFileStates([string]$Root) {
    # Live backups: relative path -> "length:last write ticks" for every file under Root, read without hashing.
    $root = Get-DrnFullPath $Root
    $states = New-Object 'Collections.Generic.Dictionary[string,string]' ([StringComparer]::Ordinal)
    $prefix = $root.Length + 1
    foreach ($f in ([IO.DirectoryInfo]$root).EnumerateFiles('*', [IO.SearchOption]::AllDirectories)) {
        if ($f.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Linked file $($f.FullName)" }
        $rel = $f.FullName.Substring($prefix).Replace('\', '/')
        if ($rel.StartsWith($script:DrnServerBackups, [StringComparison]::Ordinal) -or $rel -ceq $script:DrnWriterLock) { continue }
        $states[$rel] = "$($f.Length):$($f.LastWriteTimeUtc.Ticks)"
    }
    return , $states
}

function Test-DrnSameStates($A, $B) {
    if ($A.Count -ne $B.Count) { return $false }
    foreach ($kv in $A.GetEnumerator()) {
        $other = $null
        if (-not $B.TryGetValue($kv.Key, [ref]$other) -or $other -cne $kv.Value) { return $false }
    }
    return $true
}

function Copy-DrnFileShared([string]$From, [string]$To) {
    # Copies one file that a running server may hold open; overwrites only inside our own new backup folder.
    $dir = Split-Path -Parent $To
    if (-not (Test-Path -LiteralPath $dir)) { $null = New-Item -ItemType Directory -Force -Path $dir }
    $in = [IO.File]::Open($From, 'Open', 'Read', ([IO.FileShare]::ReadWrite -bor [IO.FileShare]::Delete))
    try {
        $outStream = [IO.File]::Open($To, 'Create', 'Write', 'None')
        try { $in.CopyTo($outStream) } finally { $outStream.Dispose() }
    } finally { $in.Dispose() }
}

function Get-DrnSha256([string]$Path) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try {
        $s = [IO.File]::Open($Path, 'Open', 'Read', 'ReadWrite')
        try { return ([BitConverter]::ToString($sha.ComputeHash($s))).Replace('-', '') } finally { $s.Dispose() }
    } finally { $sha.Dispose() }
}

function New-DrnManifest([string]$Root, [string]$Kind, [string]$Label) {
    $root = Get-DrnFullPath $Root
    $files = Get-DrnTreeFiles $root $Kind
    $rows = foreach ($rel in $files) {
        $full = Join-Path $root $rel
        [ordered]@{ Path = $rel; Size = (Get-Item -LiteralPath $full).Length; Sha256 = (Get-DrnSha256 $full) }
    }
    return [ordered]@{
        Format    = 'drn-ops-manifest/1'
        Kind      = $Kind
        Label     = $Label
        CreatedUtc = [DateTime]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ssZ')
        Machine   = 'redacted'
        Source    = $root
        FileCount = @($rows).Count
        Bytes     = [long](($rows | ForEach-Object { $_.Size } | Measure-Object -Sum).Sum)
        Files     = @($rows)
    }
}

function Write-DrnManifest($Manifest, [string]$Path) {
    $json = $Manifest | ConvertTo-Json -Depth 6
    [IO.File]::WriteAllText($Path, $json, $script:DrnUtf8)
}

function Read-DrnManifest([string]$Path) {
    $m = [IO.File]::ReadAllText($Path) | ConvertFrom-Json
    if ($m.Format -ne 'drn-ops-manifest/1') { throw "Not a DarkRP Next ops manifest: $Path" }
    return $m
}

function Compare-DrnManifest($Manifest, [string]$Root, [switch]$AllowExtra) {
    # Returns a list of problems: missing, changed or (unless AllowExtra) unexpected files under Root.
    $root = Get-DrnFullPath $Root
    $problems = New-Object Collections.Generic.List[string]
    $expected = @{}
    foreach ($row in @($Manifest.Files)) { $expected[$row.Path] = $row }
    $present = @{}
    if (Test-Path -LiteralPath $root) { foreach ($rel in (Get-DrnTreeFiles $root $Manifest.Kind)) { $present[$rel] = $true } }
    foreach ($rel in $expected.Keys) {
        $full = Join-Path $root $rel
        if (-not $present.ContainsKey($rel)) { $problems.Add("missing: $rel"); continue }
        $row = $expected[$rel]
        if ((Get-Item -LiteralPath $full).Length -ne [long]$row.Size) { $problems.Add("changed size: $rel"); continue }
        if ((Get-DrnSha256 $full) -ne $row.Sha256) { $problems.Add("changed content: $rel") }
    }
    if (-not $AllowExtra) { foreach ($rel in $present.Keys) { if (-not $expected.ContainsKey($rel)) { $problems.Add("unexpected: $rel") } } }
    $arr = $problems.ToArray(); [Array]::Sort($arr, [StringComparer]::Ordinal)
    return $arr   # callers wrap in @()
}

function Copy-DrnTree([string]$From, [string]$To, [string[]]$Files) {
    # Copies the listed relative files into a folder that must not exist yet. Never overwrites.
    if (Test-Path -LiteralPath $To) { throw "Destination already exists: $To" }
    $null = New-Item -ItemType Directory -Path $To
    foreach ($rel in $Files) {
        $dest = Join-Path $To $rel
        $dir = Split-Path $dest
        if (-not (Test-Path -LiteralPath $dir)) { $null = New-Item -ItemType Directory -Force -Path $dir }
        [IO.File]::Copy((Join-Path $From $rel), $dest, $false)
    }
}

function Get-DrnRunningServers {
    # Dedicated servers and editors that could be writing a data root. Read-only process listing.
    return @(Get-Process -ErrorAction SilentlyContinue | Where-Object { $_.ProcessName -in @('sbox-server', 'sbox-dev', 'sbox') } |
        ForEach-Object { "$($_.ProcessName) (pid $($_.Id))" })
}

# ---------------------------------------------------------------------------------------------------------------
# JSON schema (the subset Docs/Configuration/*.schema.json uses)
# ---------------------------------------------------------------------------------------------------------------

function ConvertFrom-DrnJson([string]$Text) {
    # One value, arrays kept as arrays in both PowerShell editions.
    if ($PSVersionTable.PSVersion.Major -ge 7) { return , ($Text | ConvertFrom-Json -NoEnumerate) }
    $v = $Text | ConvertFrom-Json
    $t = $Text.TrimStart([char]0xFEFF, ' ', "`t", "`r", "`n")
    if ($t.StartsWith('[')) { return , @($v) }
    return , $v
}

function Get-DrnJsonType($v) {
    if ($null -eq $v) { return 'null' }
    if ($v -is [bool]) { return 'boolean' }
    if ($v -is [string]) { return 'string' }
    if ($v -is [Array] -or $v -is [Collections.IList]) { return 'array' }
    if ($v -is [Management.Automation.PSCustomObject]) { return 'object' }
    if ($v -is [int] -or $v -is [long] -or $v -is [int16] -or $v -is [byte] -or $v -is [Numerics.BigInteger]) { return 'integer' }
    if ($v -is [double] -or $v -is [decimal] -or $v -is [single]) {
        if ([Math]::Floor([double]$v) -eq [double]$v -and -not [double]::IsInfinity([double]$v)) { return 'integer' }
        return 'number'
    }
    return 'unknown'
}

function Get-DrnJsonText($v) { return (ConvertTo-Json -InputObject $v -Compress -Depth 50) }

function Get-DrnProps($obj) { return @($obj.PSObject.Properties | Where-Object { $_.MemberType -eq 'NoteProperty' }) }

function Test-DrnSchema($Value, $Schema, $Root, [string]$Path, $Errors) {
    if ($Schema -is [bool]) { if (-not $Schema) { $Errors.Add("${Path}: not allowed") }; return }
    if ($null -eq $Schema) { return }
    $names = @{}
    foreach ($p in (Get-DrnProps $Schema)) { $names[$p.Name] = $p.Value }

    if ($names.ContainsKey('$ref')) {
        $ref = [string]$names['$ref']
        if (-not $ref.StartsWith('#/')) { $Errors.Add("${Path}: unsupported `$ref $ref"); return }
        $target = $Root
        foreach ($part in $ref.Substring(2).Split('/')) {
            $part = $part.Replace('~1', '/').Replace('~0', '~')
            $prop = $target.PSObject.Properties[$part]
            if ($null -eq $prop) { $Errors.Add("${Path}: unresolved `$ref $ref"); return }
            $target = $prop.Value
        }
        Test-DrnSchema $Value $target $Root $Path $Errors
    }

    $type = Get-DrnJsonType $Value
    if ($names.ContainsKey('type')) {
        $allowed = @($names['type'])
        $ok = $false
        foreach ($t in $allowed) { if ($t -eq $type -or ($t -eq 'number' -and $type -eq 'integer')) { $ok = $true } }
        if (-not $ok) { $Errors.Add("${Path}: expected $($allowed -join ' or '), found $type"); return }
    }
    if ($names.ContainsKey('const')) {
        if ((Get-DrnJsonText $Value) -cne (Get-DrnJsonText $names['const'])) { $Errors.Add("${Path}: must be $(Get-DrnJsonText $names['const'])") }
    }
    if ($names.ContainsKey('enum')) {
        $text = Get-DrnJsonText $Value
        $hit = $false
        foreach ($e in @($names['enum'])) { if ($text -ceq (Get-DrnJsonText $e)) { $hit = $true } }
        if (-not $hit) { $Errors.Add("${Path}: must be one of $(Get-DrnJsonText $names['enum'])") }
    }
    if ($type -eq 'integer' -or $type -eq 'number') {
        $d = [double]$Value
        if ($names.ContainsKey('minimum') -and $d -lt [double]$names['minimum']) { $Errors.Add("${Path}: below minimum $($names['minimum'])") }
        if ($names.ContainsKey('maximum') -and $d -gt [double]$names['maximum']) { $Errors.Add("${Path}: above maximum $($names['maximum'])") }
        if ($names.ContainsKey('exclusiveMinimum') -and $d -le [double]$names['exclusiveMinimum']) { $Errors.Add("${Path}: must be above $($names['exclusiveMinimum'])") }
        if ($names.ContainsKey('exclusiveMaximum') -and $d -ge [double]$names['exclusiveMaximum']) { $Errors.Add("${Path}: must be below $($names['exclusiveMaximum'])") }
        if ($names.ContainsKey('multipleOf')) { $m = [double]$names['multipleOf']; if ([Math]::Abs($d / $m - [Math]::Round($d / $m)) -gt 1e-9) { $Errors.Add("${Path}: not a multiple of $m") } }
    }
    if ($type -eq 'string') {
        $s = [string]$Value
        if ($names.ContainsKey('minLength') -and $s.Length -lt [int]$names['minLength']) { $Errors.Add("${Path}: shorter than $($names['minLength'])") }
        if ($names.ContainsKey('maxLength') -and $s.Length -gt [int]$names['maxLength']) { $Errors.Add("${Path}: longer than $($names['maxLength'])") }
        if ($names.ContainsKey('pattern') -and -not [Text.RegularExpressions.Regex]::IsMatch($s, [string]$names['pattern'])) { $Errors.Add("${Path}: does not match $($names['pattern'])") }
    }
    if ($type -eq 'array') {
        $items = @($Value)
        if ($names.ContainsKey('minItems') -and $items.Count -lt [int]$names['minItems']) { $Errors.Add("${Path}: fewer than $($names['minItems']) items") }
        if ($names.ContainsKey('maxItems') -and $items.Count -gt [int]$names['maxItems']) { $Errors.Add("${Path}: more than $($names['maxItems']) items") }
        if ($names.ContainsKey('uniqueItems') -and $names['uniqueItems']) {
            $seen = New-Object 'Collections.Generic.HashSet[string]' ([StringComparer]::Ordinal)
            foreach ($i in $items) { if (-not $seen.Add((Get-DrnJsonText $i))) { $Errors.Add("${Path}: repeated item $(Get-DrnJsonText $i)") } }
        }
        $start = 0
        if ($names.ContainsKey('prefixItems')) {
            $prefix = @($names['prefixItems'])
            for ($i = 0; $i -lt [Math]::Min($prefix.Count, $items.Count); $i++) { Test-DrnSchema $items[$i] $prefix[$i] $Root "$Path[$i]" $Errors }
            $start = $prefix.Count
        }
        if ($names.ContainsKey('items')) {
            for ($i = $start; $i -lt $items.Count; $i++) { Test-DrnSchema $items[$i] $names['items'] $Root "$Path[$i]" $Errors }
        }
        if ($names.ContainsKey('contains')) {
            $any = $false
            foreach ($i in $items) { $e = New-Object Collections.Generic.List[string]; Test-DrnSchema $i $names['contains'] $Root $Path $e; if ($e.Count -eq 0) { $any = $true } }
            if (-not $any) { $Errors.Add("${Path}: no item matches 'contains'") }
        }
    }
    if ($type -eq 'object') {
        $props = Get-DrnProps $Value
        $keys = @($props | ForEach-Object { $_.Name })
        if ($names.ContainsKey('required')) { foreach ($r in @($names['required'])) { if ($keys -cnotcontains $r) { $Errors.Add("${Path}: missing $r") } } }
        if ($names.ContainsKey('minProperties') -and $keys.Count -lt [int]$names['minProperties']) { $Errors.Add("${Path}: fewer than $($names['minProperties']) properties") }
        if ($names.ContainsKey('maxProperties') -and $keys.Count -gt [int]$names['maxProperties']) { $Errors.Add("${Path}: more than $($names['maxProperties']) properties") }
        if ($names.ContainsKey('dependentRequired')) {
            foreach ($dep in (Get-DrnProps $names['dependentRequired'])) {
                if ($keys -ccontains $dep.Name) { foreach ($r in @($dep.Value)) { if ($keys -cnotcontains $r) { $Errors.Add("${Path}: $($dep.Name) needs $r") } } }
            }
        }
        $declared = New-Object 'Collections.Generic.Dictionary[string,object]' ([StringComparer]::Ordinal)
        if ($names.ContainsKey('properties')) { foreach ($p in (Get-DrnProps $names['properties'])) { $declared[$p.Name] = $p.Value } }
        $patterns = @()
        if ($names.ContainsKey('patternProperties')) { $patterns = Get-DrnProps $names['patternProperties'] }
        foreach ($p in $props) {
            $child = "$Path.$($p.Name)"
            if ($names.ContainsKey('propertyNames')) { Test-DrnSchema $p.Name $names['propertyNames'] $Root "$child (name)" $Errors }
            $matched = $false
            # Declared names match exactly; JSON is case-sensitive even though PowerShell objects are not.
            if ($declared.ContainsKey($p.Name)) { $matched = $true; Test-DrnSchema $p.Value $declared[$p.Name] $Root $child $Errors }
            foreach ($pp in $patterns) { if ([Text.RegularExpressions.Regex]::IsMatch($p.Name, $pp.Name)) { $matched = $true; Test-DrnSchema $p.Value $pp.Value $Root $child $Errors } }
            if (-not $matched -and $names.ContainsKey('additionalProperties')) {
                $ap = $names['additionalProperties']
                if ($ap -is [bool]) { if (-not $ap) { $Errors.Add("${child}: unknown property") } }
                else { Test-DrnSchema $p.Value $ap $Root $child $Errors }
            }
        }
    }
    if ($names.ContainsKey('allOf')) { foreach ($s in @($names['allOf'])) { Test-DrnSchema $Value $s $Root $Path $Errors } }
    if ($names.ContainsKey('anyOf')) {
        $ok = $false
        foreach ($s in @($names['anyOf'])) { $e = New-Object Collections.Generic.List[string]; Test-DrnSchema $Value $s $Root $Path $e; if ($e.Count -eq 0) { $ok = $true; break } }
        if (-not $ok) { $Errors.Add("${Path}: matches none of anyOf") }
    }
    if ($names.ContainsKey('oneOf')) {
        $n = 0
        foreach ($s in @($names['oneOf'])) { $e = New-Object Collections.Generic.List[string]; Test-DrnSchema $Value $s $Root $Path $e; if ($e.Count -eq 0) { $n++ } }
        if ($n -ne 1) { $Errors.Add("${Path}: matches $n of oneOf (needs exactly 1)") }
    }
    if ($names.ContainsKey('not')) {
        $e = New-Object Collections.Generic.List[string]; Test-DrnSchema $Value $names['not'] $Root $Path $e
        if ($e.Count -eq 0) { $Errors.Add("${Path}: matches a forbidden shape") }
    }
    if ($names.ContainsKey('if')) {
        $e = New-Object Collections.Generic.List[string]; Test-DrnSchema $Value $names['if'] $Root $Path $e
        if ($e.Count -eq 0) { if ($names.ContainsKey('then')) { Test-DrnSchema $Value $names['then'] $Root $Path $Errors } }
        elseif ($names.ContainsKey('else')) { Test-DrnSchema $Value $names['else'] $Root $Path $Errors }
    }
}

function Test-DrnJsonAgainstSchema([string]$JsonPath, [string]$SchemaPath) {
    $errors = New-Object Collections.Generic.List[string]
    try { $value = ConvertFrom-DrnJson ([IO.File]::ReadAllText($JsonPath)) } catch { $errors.Add("not valid JSON: $($_.Exception.Message.Split("`n")[0])"); return , $errors.ToArray() }
    $schema = [IO.File]::ReadAllText($SchemaPath) | ConvertFrom-Json
    Test-DrnSchema $value $schema $schema '$' $errors
    return , $errors.ToArray()
}

# ---------------------------------------------------------------------------------------------------------------
# Data integrity (offline mirrors of the server readers; the server's own load is still the final word)
# ---------------------------------------------------------------------------------------------------------------

function New-DrnReport { return [pscustomobject]@{ Errors = (New-Object Collections.Generic.List[string]); Warnings = (New-Object Collections.Generic.List[string]); Notes = (New-Object Collections.Generic.List[string]) } }

function Read-DrnJsonFile([string]$Path, $Report, [string]$Rel) {
    try { return , (ConvertFrom-DrnJson ([IO.File]::ReadAllText($Path))) }
    catch { $Report.Errors.Add("${Rel}: not valid JSON"); return $null }
}

# Highest transfer intent Version the server wrote when this tool was last updated (TransferJournal.Server.cs).
$script:DrnKnownTransferVersion = 4

# Revision stores: DrnRevisionStore.Server.cs. Root, magic, extension.
$script:DrnRevisionStores = @(
    @{ Root = 'drn_layouts'; Magic = 'DRN1'; Ext = '.layout' },
    @{ Root = 'drn_equipment'; Magic = 'DRE1'; Ext = '.equipment' },
    @{ Root = 'drn_item_favorites'; Magic = 'DRF1'; Ext = '.favorites' },
    @{ Root = 'drn_item_returns'; Magic = 'DRNR1'; Ext = '.returns' },
    @{ Root = 'drn_addon_limits'; Magic = 'DRAL1'; Ext = '.limits' }
)

function Test-DrnRevisionSlot([string]$Path, [string]$Magic, [string]$Account, [int]$Slot) {
    # Returns the revision (>0) or an error string. Mirrors Decode: digest over "magic\naccount\nrevision\npayload".
    $bytes = [IO.File]::ReadAllBytes($Path)
    if ($bytes.Length -eq 0 -or $bytes.Length -gt (4096 * 3 + 128)) { return 'bad size' }
    $text = $script:DrnUtf8.GetString($bytes)
    $fields = $text.Split([char]"`n", 5)
    if ($fields.Length -ne 5 -or $fields[1] -cne $Magic -or $fields[2] -cne $Account) { return 'bad header' }
    $rev = 0L
    if (-not [long]::TryParse($fields[3], [ref]$rev) -or $rev -le 0) { return 'bad revision' }
    if ($fields[4].Length -eq 0 -or $fields[4].Length -gt 4096) { return 'bad payload length' }
    $body = "$Magic`n$Account`n$rev`n$($fields[4])"
    $sha = [Security.Cryptography.SHA256]::Create()
    try { $digest = [Convert]::ToBase64String($sha.ComputeHash($script:DrnUtf8.GetBytes($body))) } finally { $sha.Dispose() }
    $canonical = $script:DrnUtf8.GetBytes("$digest`n$body")
    if ($canonical.Length -ne $bytes.Length) { return 'digest mismatch' }
    for ($i = 0; $i -lt $bytes.Length; $i++) { if ($canonical[$i] -ne $bytes[$i]) { return 'digest mismatch' } }
    if (($rev -band 1) -ne $Slot) { return 'revision in wrong slot' }
    return $rev
}

function Test-DrnNumberedRows([string]$Dir, [string]$Rel, $Report, [int]$Width, [int]$Start, [switch]$Contiguous, [string]$SeqField) {
    # Rows named by number (zero-padded to Width, or plain when Width is 0). Checks names, parse, order, Seq field.
    $files = @(Get-ChildItem -LiteralPath $Dir -File | ForEach-Object { $_.Name })
    $numbers = New-Object Collections.Generic.List[long]
    foreach ($name in $files) {
        $m = [Text.RegularExpressions.Regex]::Match($name, '^(\d+)\.json$')
        if (-not $m.Success) { $Report.Warnings.Add("${Rel}/${name}: unexpected file name"); continue }
        $n = [long]$m.Groups[1].Value
        $expectedName = if ($Width -gt 0) { $n.ToString("D$Width") + '.json' } else { "$n.json" }
        if ($name -cne $expectedName) { $Report.Errors.Add("${Rel}/${name}: noncanonical row name"); continue }
        $row = Read-DrnJsonFile (Join-Path $Dir $name) $Report "$Rel/$name"
        if ($null -eq $row) { continue }
        if ($SeqField) {
            $p = $row.PSObject.Properties[$SeqField]
            if ($null -eq $p -or [long]$p.Value -ne $n) { $Report.Errors.Add("${Rel}/${name}: $SeqField does not match the file name") }
        }
        $numbers.Add($n)
    }
    $arr = $numbers.ToArray(); [Array]::Sort($arr)
    if ($Contiguous) {
        for ($i = 0; $i -lt $arr.Length; $i++) {
            if ($arr[$i] -ne $Start + $i) { $Report.Errors.Add("${Rel}: row $($Start + $i) is missing (history has a gap)"); break }
        }
    }
    return , $arr
}

function Test-DrnData([string]$DataRoot, [string]$SchemaDir) {
    # Offline integrity check of a FileSystem.Data folder (or a backup copy of one). Read-only.
    $report = New-DrnReport
    $root = Get-DrnFullPath $DataRoot
    if (-not (Test-Path -LiteralPath $root -PathType Container)) { $report.Errors.Add("data folder not found: $root"); return $report }

    # Operator configuration: darkrp/*.json against Docs/Configuration/<name>.schema.json where one exists.
    $config = Join-Path $root 'darkrp'
    if (Test-Path -LiteralPath $config) {
        foreach ($f in Get-ChildItem -LiteralPath $config -Recurse -File) {
            $rel = Get-DrnRelative $root $f.FullName
            if ($f.Extension -ne '.json') { $report.Notes.Add("${rel}: not a JSON file; the server ignores it"); continue }
            $value = Read-DrnJsonFile $f.FullName $report $rel
            if ($null -eq $value) { continue }
            $schema = $null
            if ($SchemaDir -and $f.DirectoryName -eq (Get-DrnFullPath $config)) {
                $candidate = Join-Path $SchemaDir ($f.BaseName + '.schema.json')
                if (Test-Path -LiteralPath $candidate) { $schema = $candidate }
            } elseif ($SchemaDir -and (Split-Path $f.DirectoryName -Leaf) -eq 'maps') {
                $candidate = Join-Path $SchemaDir 'settings.schema.json'
                if (Test-Path -LiteralPath $candidate) { $schema = $candidate }
            }
            if ($schema) {
                foreach ($e in (Test-DrnJsonAgainstSchema $f.FullName $schema)) { $report.Errors.Add("${rel}: $e") }
                $report.Notes.Add("${rel}: checked against $(Split-Path $schema -Leaf)")
            } else { $report.Notes.Add("${rel}: valid JSON (no offline schema; the server checks it on load)") }
        }
    } else { $report.Notes.Add('darkrp/: no operator configuration (shipped defaults apply)') }

    # Revision stores.
    foreach ($store in $script:DrnRevisionStores) {
        $dir = Join-Path $root $store.Root
        if (-not (Test-Path -LiteralPath $dir)) { continue }
        $accounts = 0
        foreach ($acct in Get-ChildItem -LiteralPath $dir -Directory) {
            $rel = "$($store.Root)/$($acct.Name)"
            if ($acct.Name -cnotmatch '^[0-9A-F]{16}$') { $report.Warnings.Add("${rel}: not an account folder"); continue }
            $accounts++
            $revs = @(0, 0)
            foreach ($f in Get-ChildItem -LiteralPath $acct.FullName -File) {
                $slot = -1
                if ($f.Name -ceq "0$($store.Ext)") { $slot = 0 } elseif ($f.Name -ceq "1$($store.Ext)") { $slot = 1 }
                if ($slot -lt 0) { $report.Warnings.Add("$rel/$($f.Name): unexpected file"); continue }
                $r = Test-DrnRevisionSlot $f.FullName $store.Magic $acct.Name $slot
                if ($r -is [string]) { $report.Errors.Add("$rel/$($f.Name): $r") } else { $revs[$slot] = $r }
            }
            if ($revs[0] -gt 0 -and $revs[1] -gt 0 -and [Math]::Abs($revs[0] - $revs[1]) -ne 1) { $report.Errors.Add("${rel}: slots are not consecutive revisions ($($revs[0]), $($revs[1]))") }
            if (($revs[0] -gt 0) -xor ($revs[1] -gt 0)) { $single = [Math]::Max($revs[0], $revs[1]); if ($single -ne 1) { $report.Errors.Add("${rel}: lone slot at revision $single (only revision 1 may stand alone)") } }
        }
        $report.Notes.Add("$($store.Root): $accounts accounts")
    }

    # Transfer journal: drn_transfers/<index>.json from 0 with no gaps; a positive Version and Index matching the name.
    $legs = @{}
    $transfers = Join-Path $root 'drn_transfers'
    if (Test-Path -LiteralPath $transfers) {
        $nums = Test-DrnNumberedRows $transfers 'drn_transfers' $report 0 0 -Contiguous -SeqField 'Index'
        foreach ($n in $nums) {
            $row = ConvertFrom-DrnJson ([IO.File]::ReadAllText((Join-Path $transfers "$n.json")))
            $v = $row.PSObject.Properties['Version']
            # TransferJournal.Decode: 1 bank pair, 2 cash pair, 3 business entry, 4 bank pair with fee/time. A newer
            # version is a warning, not an error: this tool may be older than the server (and an older server refuses it).
            if ($null -eq $v -or (Get-DrnJsonType $v.Value) -ne 'integer' -or [long]$v.Value -lt 1) { $report.Errors.Add("drn_transfers/${n}.json: missing or invalid Version") }
            elseif ([long]$v.Value -gt $script:DrnKnownTransferVersion) { $report.Warnings.Add("drn_transfers/${n}.json: Version $($v.Value) is newer than this tool knows (up to $script:DrnKnownTransferVersion); a server older than the one that wrote it refuses it") }
            $pair = $row.PSObject.Properties['Pair']
            if ($null -ne $pair -and $null -ne $pair.Value) {
                foreach ($side in 'Debit', 'Credit') {
                    $leg = $pair.Value.PSObject.Properties[$side]
                    if ($null -eq $leg -or $null -eq $leg.Value) { continue }
                    $after = $leg.Value.PSObject.Properties['After']
                    if ($null -eq $after) { continue }
                    $a = $after.Value
                    $legs["$($a.Account)/$($a.Sequence)"] = $true
                }
            }
        }
        $report.Notes.Add("drn_transfers: $($nums.Length) intents")
    }

    # Profiles: drn_profiles/<account>/<sequence>.json. Sequences missing on disk must be transfer legs.
    $profiles = Join-Path $root 'drn_profiles'
    if (Test-Path -LiteralPath $profiles) {
        $count = 0
        foreach ($acct in Get-ChildItem -LiteralPath $profiles -Directory) {
            $count++
            $rel = "drn_profiles/$($acct.Name)"
            $nums = Test-DrnNumberedRows $acct.FullName $rel $report 0 0
            $have = @{}; foreach ($n in $nums) { $have[[long]$n] = $true }
            $max = -1L; if ($nums.Length -gt 0) { $max = $nums[$nums.Length - 1] }
            for ($s = 0L; $s -le $max; $s++) {
                if (-not $have.ContainsKey($s) -and -not $legs.ContainsKey("$($acct.Name)/$s")) { $report.Warnings.Add("${rel}: sequence $s is neither a row nor a transfer leg this check recognises (the server decides on load)"); break }
            }
        }
        $report.Notes.Add("drn_profiles: $count accounts")
    }

    # Property journals.
    foreach ($j in @(@{ Dir = 'drn_property/titles'; Width = 19 }, @{ Dir = 'drn_property/intents'; Width = 10 }, @{ Dir = 'drn_property/funds'; Width = 10 })) {
        $dir = Join-Path $root $j.Dir
        if (-not (Test-Path -LiteralPath $dir)) { continue }
        $nums = Test-DrnNumberedRows $dir $j.Dir $report $j.Width 1 -Contiguous
        $report.Notes.Add("$($j.Dir): $($nums.Length) rows")
    }
    $cp = Join-Path $root 'drn_property/checkpoint'
    if (Test-Path -LiteralPath $cp) { $null = Test-DrnNumberedRows $cp 'drn_property/checkpoint' $report 19 1 }

    # Row books keyed by folder: stores, owned vehicles (Seq field), businesses (revision per file).
    foreach ($book in @(@{ Root = 'drn_stores'; Width = 10; Seq = 'Seq' }, @{ Root = 'drn_vehicles'; Width = 10; Seq = 'Seq' }, @{ Root = 'drn_business'; Width = 0; Seq = $null })) {
        $dir = Join-Path $root $book.Root
        if (-not (Test-Path -LiteralPath $dir)) { continue }
        $folders = @(Get-ChildItem -LiteralPath $dir -Directory)
        foreach ($sub in $folders) { $null = Test-DrnNumberedRows $sub.FullName "$($book.Root)/$($sub.Name)" $report $book.Width 1 -SeqField $book.Seq }
        $report.Notes.Add("$($book.Root): $($folders.Count) folders")
    }
    $budget = Join-Path $root 'drn_city_budget'
    if (Test-Path -LiteralPath $budget) { $n = Test-DrnNumberedRows $budget 'drn_city_budget' $report 0 1; $report.Notes.Add("drn_city_budget: $($n.Length) revisions") }

    # Anything else at the top level is reported so nothing is silently missed.
    $known = @('darkrp', 'drn_profiles', 'drn_transfers', 'drn_property', 'drn_layouts', 'drn_equipment', 'drn_item_favorites', 'drn_item_returns', 'drn_business', 'drn_city_budget', 'drn_stores', 'drn_vehicles')
    foreach ($e in Get-ChildItem -LiteralPath $root -Force) {
        if ($known -contains $e.Name) { continue }
        switch -CaseSensitive ($e.Name) {
            'drn_writer.lock' { $report.Notes.Add("drn_writer.lock: the running server's claim on this folder (H1-08), not data; skipped by backups"); break }
            'drn_backups'     { $report.Notes.Add("drn_backups: $(@(Get-ChildItem -LiteralPath $e.FullName -Directory).Count) backups the server took before save-format upgrades (H1-09); skipped by backups, never deleted automatically"); break }
            'drn_format.json' { $report.Notes.Add("drn_format.json: save-format stamp (H1-09)"); break }
            default           { $report.Notes.Add("$($e.Name): not checked by this tool (kept in backups)") }
        }
    }
    return $report
}

function Write-DrnReport($Report, [string]$Title) {
    Write-Output "== $Title"
    foreach ($e in $Report.Errors) { Write-Output "ERROR   $e" }
    foreach ($w in $Report.Warnings) { Write-Output "WARNING $w" }
    foreach ($n in $Report.Notes) { Write-Output "        $n" }
    Write-Output ("-- {0} errors, {1} warnings" -f $Report.Errors.Count, $Report.Warnings.Count)
}
