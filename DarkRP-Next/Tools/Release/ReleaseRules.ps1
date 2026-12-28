# Shared release rules (dot-source it): which engine the release scripts may use, what a public package may never hold,
# and which compiled assets it must hold. Offline and read-only except Copy-PublicGameAssets, which writes only to the
# folder it is given. Windows PowerShell 5.1 and PowerShell 7. Fixtures: Test-ReleaseChecks.ps1.

# The local Facepunch master build (since 2026-12-21). Steam is never used for release checks, so a Steam path in the
# user-level FACEPUNCH_ENGINE is ignored and an explicit Steam -SboxDir is refused.
function Resolve-ReleaseEngine([string]$Requested) {
    $master = Join-Path $env:USERPROFILE 'Documents/Codex/2026-12-21/gr/outputs/sbox/game'
    $dir = if ($Requested) { $Requested }
        elseif ($env:FACEPUNCH_ENGINE -and $env:FACEPUNCH_ENGINE -notmatch '[\\/]steamapps[\\/]') { $env:FACEPUNCH_ENGINE }
        else { $master }
    if ($dir -match '[\\/]steamapps[\\/]') { throw "Refusing the Steam engine at $dir. Use the local master build ($master)." }
    if (!(Test-Path -LiteralPath (Join-Path $dir 'bin/managed/Sandbox.Compiling.dll') -PathType Leaf)) { throw "s&box engine not found at $dir" }
    return (Resolve-Path -LiteralPath $dir).Path.Replace('\', '/')
}

# Paths (package-relative, either slash, any case) that must never be public: server code, C# sources, shader sources
# and their sidecars, repository folders and live data. Compiled shaders (.shader_c) are fine.
function Get-PackageLeaks([string[]]$Paths) {
    foreach ($path in $Paths) {
        $p = "$path".Trim().Replace('\', '/').TrimStart('/')
        if ($p -match '\.server\.(?:cs|csx|cll|dll)(?:_c|\.meta)?$' -or $p -match '\.(?:cs|razor)$' -or
            $p -match '\.(?:shader|slang|slangh|hlsl|fxc|vfx)(?:\.meta)?$' -or
            $p -match '^(?:Code|Docs|Tools|ServerTests|Examples|Editor|\.git)/' -or $p -match '(?:^|/)\.(?:drn-data|data_drn)/') { $p }
    }
}

# Players load Sandbox's files from their own install through this reference (Docs/Team/Sandbox-Move.md, section 6). Only
# the project we publish from has it: in the editor or on a server from our bundle it would load Sandbox's code beside ours.
$ReleaseSandboxReference = 'facepunch.sandbox'
function Test-SandboxReference($Project) { @($Project.PackageReferences) -contains $ReleaseSandboxReference }
function Add-SandboxReference($Project) {
    $refs = @($Project.PackageReferences | Where-Object { $_ -and $_ -ne $ReleaseSandboxReference }) + $ReleaseSandboxReference
    $Project | Add-Member -Force NoteProperty PackageReferences $refs
}

# Copies game assets into a public layout without the one reviewed host script and without any shader source.
# The master publisher ships every .shader it finds in the project's Assets, whatever Resources or IncludeSourceFiles
# say (GameSlangShaders.PublishFiles), so sources must be absent from the published folder, not merely excluded.
function Copy-PublicGameAssets([string]$SourceAssets, [string]$PublicAssets, $Sandbox) {
    $hostScript = 'drn/Server/DrnBuildkit.server.csx'
    $assets = @(Get-Files $SourceAssets)
    $scripts = @($assets | Where-Object { $_.Rel -match '\.server\.csx$' })
    if ($scripts.Count -ne 1 -or $scripts[0].Rel -cne $hostScript -or !$scripts[0].Size) {
        throw "Expected only $hostScript in dedicated inputs. Found: $($scripts.Rel -join ', ')"
    }
    $null = New-Item -ItemType Directory -Path $PublicAssets -ErrorAction Stop
    foreach ($asset in $assets) {
        # Only these two reviewed kinds are left out quietly. Anything else private still fails the package check.
        if ($asset.Rel -match '\.server\.csx(?:_c|\.meta)?$|\.(?:shader|slang|slangh|hlsl|fxc|vfx)(?:\.meta)?$') { continue }
        # An exclude line in Resources does not stop a file another asset refers to, so Sandbox's files must be absent too.
        if ($Sandbox -and (Test-SandboxPath $Sandbox $asset.Rel)) { continue }
        $to = Join-Path $PublicAssets $asset.Rel
        $null = [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($to))
        [IO.File]::Copy((Join-Path $SourceAssets $asset.Rel), $to, $false)
    }
    return (Get-FileHash -Algorithm SHA256 -LiteralPath (Join-Path $SourceAssets $hostScript)).Hash
}
function Get-Files([string]$Dir) {
    if (!(Test-Path -LiteralPath $Dir)) { return @() }
    $full = (Resolve-Path -LiteralPath $Dir).Path.TrimEnd('\') + '\'
    @(Get-ChildItem -LiteralPath $Dir -Recurse -File -Force | ForEach-Object { [pscustomobject]@{ Rel = $_.FullName.Substring($full.Length).Replace('\', '/'); Size = $_.Length } })
}

# Paths named by a compiled Source 2 resource's external reference block, as one NUL-separated string.
function Get-ExternalReferences([string]$CompiledFile) {
    $bytes = [IO.File]::ReadAllBytes((Resolve-Path -LiteralPath $CompiledFile).Path)
    $offset = 8 + [BitConverter]::ToInt32($bytes,8)
    $refs = ''
    for ($i=0; $i -lt [BitConverter]::ToInt32($bytes,12); $i++) {
        if ([Text.Encoding]::ASCII.GetString($bytes,$offset,4) -eq 'RERL') {
            $start = $offset + 4 + [BitConverter]::ToInt32($bytes,($offset+4))
            $refs = [Text.Encoding]::ASCII.GetString($bytes,$start,[BitConverter]::ToInt32($bytes,($offset+8)))
            break
        }
        $offset += 12
    }
    return $refs
}

# Assets the game loads by name, so neither a scene reference nor a source listing would show that one is absent:
# the spawn lists and the steel models they name, project (drn) assets named in game code, scenes and Resource entries.
$ReleaseSpawnLists = @('spawnlists/drn/decor.spawn', 'spawnlists/drn/kitchen_bath.spawn', 'spawnlists/drn/lights_tech.spawn', 'spawnlists/drn/doors_fences.spawn', 'spawnlists/drn/ornaments.spawn', 'spawnlists/drn/signs_street.spawn', 'spawnlists/drn/structure.spawn', 'spawnlists/drn/shop.spawn', 'spawnlists/drn/industrial.spawn', 'spawnlists/drn/pipes.spawn', 'spawnlists/drn/toys.spawn', 'spawnlists/sandbox/steel_structures.spawn')
$ReleaseDoorMaterials = @('roller_steel', 'jamb_steel', 'jamb_wood', 'hinge_dark', 'hinge_satin', 'manhole_asphalt' | ForEach-Object { "materials/drn/door/$_.vmat" })
# With $Sandbox (Get-SandboxAssets) nothing of Sandbox is required: those files come with s&box.
function Get-RequiredAssets([string]$Assets, [string]$Code, $Project, $Sandbox) {
    $need = New-Object 'System.Collections.Generic.SortedSet[string]' ([StringComparer]::OrdinalIgnoreCase)
    foreach ($a in $ReleaseSpawnLists + $ReleaseDoorMaterials) { [void]$need.Add($a) }
    foreach ($list in $ReleaseSpawnLists) {
        $file = Join-Path $Assets $list
        if (!(Test-Path -LiteralPath $file)) { continue }
        foreach ($m in [regex]::Matches([IO.File]::ReadAllText($file), '"prop:(models/construction/steel-structures/[^"]+\.vmdl)"')) { [void]$need.Add($m.Groups[1].Value) }
    }
    foreach ($f in Get-ChildItem -LiteralPath $Code -Recurse -File | Where-Object { $_.Extension -in '.cs', '.razor' }) {
        foreach ($m in [regex]::Matches([IO.File]::ReadAllText($f.FullName), '"((?:[A-Za-z0-9_-]+/)*drn/[A-Za-z0-9_./-]+\.(?:vmat|vmdl|sound|spawn|prefab|scene|shader))"')) { [void]$need.Add($m.Groups[1].Value) }
    }
    foreach ($key in 'MenuScene', 'StartupScene', 'SystemScene') { if ($Project.Metadata.$key) { [void]$need.Add($Project.Metadata.$key) } }
    $lines = @("$($Project.Resources)" -split '\r?\n' | ForEach-Object { $_.Trim() })
    $sources = @(Get-Files $Assets | Where-Object { $_.Rel -match '\.(?:vmat|vmdl|sound|spawn|prefab|scene|shader)$' } | ForEach-Object { $_.Rel })
    for ($at = 0; $at -lt $lines.Count; $at++) {
        $rule = $lines[$at].TrimStart('/')
        if ($rule -cnotmatch '^[^!].*\.(?:vmat|vmdl|sound|spawn|prefab|scene|shader)$') { continue }
        if ($rule -notmatch '\*') { [void]$need.Add($rule); continue }
        # As in the engine: "*" also crosses folders, and a later "!" line takes a file out again.
        $after = @($lines | Select-Object -Skip ($at + 1) | Where-Object { $_.StartsWith('!') } | ForEach-Object { $_.TrimStart('!').Trim().TrimStart('/') -replace '/$', '/*' })
        $found = @($sources | Where-Object { $_ -like $rule })
        # A rule that matches nothing is itself a gap, unless it only names files that ship with s&box.
        if (!$found.Count -and !($Sandbox -and ($Sandbox.Names | Where-Object { $_ -like $rule.TrimStart('/') } | Select-Object -First 1))) { [void]$need.Add($rule) }
        foreach ($f in $found) {
            $out = $false
            foreach ($x in $after) { if ($f -like $x) { $out = $true; break } }
            if (!$out) { [void]$need.Add($f) }
        }
    }
    return @($need | Where-Object { !$Sandbox -or !(Test-SandboxPath $Sandbox $_) })
}

# With PublishUsedAssetsOnly the publisher packs only what the startup scenes and ProjectSettings reference, what the
# Resources rules match, resources/ folders, and their dependencies. A path that only code names is left out. This is a
# text walk of the source assets, so paths built at run time or written without an extension are not seen.
# Returns "asset <- first code file naming it" for every project asset that would be left out.
function Get-PublishGaps([string]$Root, $Project) {
    if ($Project.PublishUsedAssetsOnly -eq $false) { return }
    $rx = '(?<=["''>]|prop:)([A-Za-z0-9_\-./ ]+\.(?:vmat|vmdl|sound|sndef|spawn|prefab|scene|shader|vpcf|vmap|decal|surface|vsnd|png|jpg|vtex|item|weapon))(?=["''<])'
    $assets = (Resolve-Path -LiteralPath (Join-Path $Root 'Assets')).Path.TrimEnd('\')
    $have = @{}
    foreach ($f in Get-ChildItem -LiteralPath $assets -Recurse -File | Where-Object { $_.Name -notmatch '_c$|\.meta$' }) { $have[$f.FullName.Substring($assets.Length + 1).Replace('\', '/')] = $f.FullName }
    # The engine's rules: in order, "!" excludes, the last match wins, "*" also crosses folders.
    $rules = @("$($Project.Resources)" -split '\r?\n' | ForEach-Object { $_.Trim() } | Where-Object { $_ })
    function Test-Listed([string]$Name) {
        $listed = $false
        foreach ($rule in $rules) {
            $exclude = $rule.StartsWith('!'); $pattern = $rule.TrimStart('!').TrimStart('/')
            if ($pattern.EndsWith('/')) { $pattern += '*' }
            if ($Name -like $pattern) { $listed = !$exclude }
        }
        return $listed
    }
    $seen = New-Object 'System.Collections.Generic.HashSet[string]' ([StringComparer]::OrdinalIgnoreCase)
    $queue = New-Object System.Collections.Generic.Queue[string]
    function Add-Root([string]$Name) { $n = $Name.TrimStart('/'); if ($have.ContainsKey($n) -and $seen.Add($n)) { $queue.Enqueue($n) } }
    foreach ($key in 'StartupScene', 'MapStartupScene', 'DedicatedServerStartupScene', 'SystemScene', 'MenuScene', 'LoadingScene') { if ($Project.Metadata.$key) { Add-Root $Project.Metadata.$key } }
    foreach ($name in $have.Keys) { if ($name -match '(^|/)resources/' -or (Test-Listed $name)) { Add-Root $name } }
    $settings = Join-Path $Root 'ProjectSettings'
    if (Test-Path -LiteralPath $settings) { foreach ($f in Get-ChildItem -LiteralPath $settings -Recurse -File) { foreach ($m in [regex]::Matches([IO.File]::ReadAllText($f.FullName), $rx)) { Add-Root $m.Value } } }
    while ($queue.Count) {
        $name = $queue.Dequeue()
        if ($name -notmatch '\.(?:scene|prefab|sound|sndef|spawn|vmat|vmdl|decal|surface|vpcf|item|weapon)$') { continue }
        foreach ($m in [regex]::Matches([IO.File]::ReadAllText($have[$name]), $rx)) { Add-Root $m.Value }
    }
    $code = (Resolve-Path -LiteralPath (Join-Path $Root 'Code')).Path.TrimEnd('\')
    $gaps = New-Object 'System.Collections.Generic.SortedDictionary[string,string]' ([StringComparer]::OrdinalIgnoreCase)
    foreach ($f in Get-ChildItem -LiteralPath $code -Recurse -File | Where-Object { $_.Extension -in '.cs', '.razor' }) {
        foreach ($m in [regex]::Matches([IO.File]::ReadAllText($f.FullName), $rx)) {
            $n = $m.Value.TrimStart('/')
            if ($have.ContainsKey($n) -and !$seen.Contains($n) -and !$gaps.ContainsKey($n)) { $gaps[$n] = 'Code/' + $f.FullName.Substring($code.Length + 1).Replace('\', '/') }
        }
    }
    foreach ($g in $gaps.GetEnumerator()) { "$($g.Key) <- $($g.Value)" }
}

# Required assets whose compiled copy, or a texture or sound that copy needs, is absent or empty in a staged Assets folder.
function Get-CompiledGaps([string]$Assets, [string[]]$Required, $Sandbox) {
    function Test-Filled([string]$Rel) { $f = Join-Path $Assets $Rel; (Test-Path -LiteralPath $f -PathType Leaf) -and (Get-Item -LiteralPath $f).Length -gt 0 }
    foreach ($name in $Required) {
        if ($name -match '\*') { "$name (Resources rule matches nothing)"; continue }
        if (!(Test-Filled "${name}_c")) { "${name}_c"; continue }
        if ($name -like '*.vmat') {
            try { $refs = Get-ExternalReferences (Join-Path $Assets "${name}_c") } catch { "${name}_c (unreadable)"; continue }
            foreach ($t in $refs -split "`0" | Where-Object { $_ -like '*.generated.vtex' }) { if (!(Test-Filled "${t}_c") -and !($Sandbox -and (Test-SandboxPath $Sandbox "${t}_c"))) { "${t}_c (used by $name)" } }
        }
        elseif ($name -like '*.shader') {
            $b = [IO.File]::ReadAllBytes((Join-Path $Assets "${name}_c"))
            if ($b.Length -le 4 -or [Text.Encoding]::ASCII.GetString($b, 0, 4) -cne 'SLGC') { "${name}_c (not a master shader compile)" }
        }
        elseif ($name -like '*.sound' -and (Test-Filled $name)) {
            foreach ($s in ([IO.File]::ReadAllText((Join-Path $Assets $name)) | ConvertFrom-Json).Sounds) {
                if ($s -match '(?:^|/)drn/' -and !(Test-Filled "${s}_c")) { "${s}_c (used by $name)" }
            }
        }
    }
}
