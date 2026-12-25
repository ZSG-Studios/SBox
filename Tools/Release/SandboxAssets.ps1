# Which asset files belong to Sandbox (dot-source it). They ship with s&box, so no package, server bundle or public copy
# of ours may hold one (user, 2026-12-24). Offline and read-only except Remove-SandboxAssets, which only deletes in the
# stage it is given. The names and hashes come from Tools/Sandbox/sandbox.lock. Fixtures: Test-ReleaseChecks.ps1.
. (Join-Path (Split-Path $PSScriptRoot) 'Sandbox/Common.ps1')

# Two sounds an older Sandbox had, still in the released one. The lock no longer names them.
$SandboxOldAssets = 'sounds/damage_taken_fall.vsnd', 'sounds/damage_taken_fall_low.vsnd'

function Get-AssetPath([string]$Path) { $Path.Trim().Replace('\', '/').TrimStart('/').ToLowerInvariant() -replace '^assets/', '' }

# One name for a source, its compiled copy and its sidecars: "Assets/a/B.wav.meta" and "a/b.vsnd_c" are both a/b.vsnd.
function Get-AssetKey([string]$Path) {
    $p = $Path.Trim().Replace('\', '/').TrimStart('/').ToLowerInvariant() -replace '^assets/', '' -replace '\.meta$', '' -replace '(\.[a-z0-9]+)_[cd]$', '$1'
    $p -replace '\.(?:wav|mp3|ogg|flac)$', '.vsnd'
}

# -Engine adds the names of what the engine's own copy of Sandbox holds: compiled files the lock leaves out.
# Tools/Release/SandboxAllowed.txt, when it exists, is the one reviewed list of Sandbox files we do ship: a path per line
# as shipped (models/x/y.vmdl_c), no wildcards, "#" for remarks. Without it every Sandbox file is refused.
function Get-SandboxAssets([string]$Engine, [string]$LockFile = (Join-Path (Split-Path $PSScriptRoot) 'Sandbox/sandbox.lock'), [string]$AllowFile = (Join-Path $PSScriptRoot 'SandboxAllowed.txt')) {
    $lock = Read-SandboxLock $LockFile
    $set = @{ Allowed = New-Object 'System.Collections.Generic.HashSet[string]'; Names = New-Object 'System.Collections.Generic.HashSet[string]'; Hashes = @{} }
    foreach ($path in $lock.Files.Keys) {
        if (!$path.StartsWith('Assets/')) { continue }
        [void]$set.Names.Add((Get-AssetKey $path))
        if ($path -notmatch '\.meta$') { $set.Hashes[$lock.Files[$path]] = $path.Substring(7) }
    }
    if (!$set.Names.Count) { throw "No Sandbox assets in $LockFile. The check cannot run without them." }
    foreach ($old in $SandboxOldAssets) { [void]$set.Names.Add($old) }
    if ($Engine) {
        $shipped = Join-Path $Engine 'addons\sandbox\Assets'
        if (!(Test-Path -LiteralPath $shipped)) { throw "No Sandbox in the engine at $Engine" }
        $shipped = (Resolve-Path -LiteralPath $shipped).Path + '\'
        foreach ($f in [IO.Directory]::EnumerateFiles($shipped, '*', 'AllDirectories')) { [void]$set.Names.Add((Get-AssetKey $f.Substring($shipped.Length))) }
    }
    if (Test-Path -LiteralPath $AllowFile) {
        $allow = @([IO.File]::ReadAllLines($AllowFile) | ForEach-Object { $_.Trim() } | Where-Object { $_ -and !$_.StartsWith('#') })
        foreach ($line in $allow) {
            if ($line -match '[*?]' -or !(Test-SandboxPath $set $line)) { throw "$AllowFile may only name single Sandbox files: $line" }
        }
        foreach ($line in $allow) { [void]$set.Allowed.Add((Get-AssetPath $line)) }
    }
    $set
}

# By name: the file itself, its compiled copy or sidecar, or a texture the compiler made from it.
function Test-SandboxPath($Sandbox, [string]$Path) {
    if ($Sandbox.Allowed.Contains((Get-AssetPath $Path))) { return $false }
    $key = Get-AssetKey $Path
    if ($Sandbox.Names.Contains($key)) { return $true }
    if ($key -match '^(.+)_[0-9a-f]{8}\.generated\.vtex$') {
        $stem = $Matches[1]
        if ($stem -match '^(.+)_vmat_g_[a-z0-9_]+$') { return $Sandbox.Names.Contains("$($Matches[1]).vmat") }
        if ($stem -match '^(.+)_(png|tga|jpg|jpeg|psd|tif|exr|hdr)$') { return $Sandbox.Names.Contains("$($Matches[1]).$($Matches[2])") }
    }
    return $false
}

# Every Sandbox file in $Folder (a package, a bundle or an Assets folder), as "path (why)". Files the engine has in its
# base folders with the same content are fine: every game gets those. -Engine also gives the compiled copies' hashes.
function Get-SandboxLeaks([string]$Folder, $Sandbox, [string]$Engine) {
    $root = (Resolve-Path -LiteralPath $Folder).Path.TrimEnd('\') + '\'
    $hashes = @{}; foreach ($h in $Sandbox.Hashes.Keys) { $hashes[$h] = $Sandbox.Hashes[$h] }
    $base = @()
    if ($Engine) {
        $shipped = Join-Path $Engine 'addons\sandbox\Assets'
        $shipped = (Resolve-Path -LiteralPath $shipped).Path + '\'
        foreach ($f in [IO.Directory]::EnumerateFiles($shipped, '*_c', 'AllDirectories')) { $hashes[(Get-SandboxHash $f)] = $f.Substring($shipped.Length).Replace('\', '/') }
        $base = @('core', 'addons\citizen\Assets', 'addons\content\Assets' | ForEach-Object { Join-Path $Engine $_ } | Where-Object { Test-Path -LiteralPath $_ })
    }
    $baseBySize = $null
    foreach ($file in [IO.Directory]::EnumerateFiles($root, '*', 'AllDirectories')) {
        $rel = $file.Substring($root.Length).Replace('\', '/')
        $hash = $null; $why = $null
        if ($Sandbox.Allowed.Contains((Get-AssetPath $rel))) { continue }
        if (Test-SandboxPath $Sandbox $rel) { $why = 'name' }
        elseif ($rel -notmatch '\.meta$' -and (New-Object IO.FileInfo $file).Length -ge 64) {   # smaller ones are empty sidecars
            $hash = Get-SandboxHash $file
            if ($hashes.ContainsKey($hash)) { $why = "same content as $($hashes[$hash])" }
        }
        # The plain texture the compiler makes for an empty material slot is the same in every project.
        if ($why -ne 'name' -and $rel -match '_75fa4148\.generated\.vtex_c$') { continue }
        if (!$why) { continue }
        if ($base.Count -and $rel -notmatch '\.meta$') {
            if (!$baseBySize) {
                $baseBySize = @{}
                foreach ($b in $base) { foreach ($i in (New-Object IO.DirectoryInfo $b).EnumerateFiles('*', 'AllDirectories')) {
                    if (!$baseBySize.ContainsKey($i.Length)) { $baseBySize[$i.Length] = New-Object System.Collections.Generic.List[string] }
                    $baseBySize[$i.Length].Add($i.FullName) } }
            }
            if (!$hash) { $hash = Get-SandboxHash $file }
            $twin = $false
            foreach ($b in @($baseBySize[(New-Object IO.FileInfo $file).Length])) { if ($b -and (Get-SandboxHash $b) -eq $hash) { $twin = $true; break } }
            if ($twin) { continue }
        }
        "$rel ($why)"
    }
}

# What a running server loads: compiled files, and the kinds that never get compiled. Not raw art.
function Test-SandboxNeeded([string]$Path) { $Path -match '_c$|^(ui|fonts)/|\.(csx|json|svg|ttf|scss|scene_d|navdata)$' }

# Takes Sandbox's files out of a stage we made. Returns how many. -List writes what a server must fetch again from its
# own s&box (Tools/Ops/Get-SandboxAssets.ps1): what a running server loads, not raw art.
function Remove-SandboxAssets([string]$StageAssets, $Sandbox, [string]$List) {
    $root = (Resolve-Path -LiteralPath $StageAssets).Path.TrimEnd('\') + '\'
    if ($root -notmatch '\\\.data_drn\\') { throw "Refusing to remove files outside .data_drn: $root" }
    $n = 0; $fetch = New-Object System.Collections.Generic.List[string]; $gone = New-Object System.Collections.Generic.List[string]
    foreach ($file in @([IO.Directory]::GetFiles($root, '*', 'AllDirectories'))) {
        if (Test-SandboxPath $Sandbox $file.Substring($root.Length)) {
            $name = $file.Substring($root.Length).Replace('\', '/')
            if (Test-SandboxNeeded $name) { $fetch.Add($name) }
            # A shader is only ever used compiled: name that copy even when the compile folder had none to stage.
            elseif ($name -match '\.shader$' -and !(Test-Path -LiteralPath "${file}_c")) { $fetch.Add("${name}_c") }
            $gone.Add($file)
        }
    }
    foreach ($file in $gone) { [IO.File]::Delete($file); $n++ }
    if ($List) { $fetch.Sort([StringComparer]::Ordinal); [IO.File]::WriteAllLines($List, [string[]](@('# Sandbox files this server needs from your own s&box install. Fetch them with Tools/Ops/Get-SandboxAssets.ps1.') + $fetch), (New-Object Text.UTF8Encoding $false)) }
    $n
}

# What the listed files are in the build a release was made with ($Built, a compiled Assets folder), so a server owner can
# be told which of their own differ (Tools/Ops/Get-SandboxAssets.ps1). sandbox.lock only knows the sources.
function Write-SandboxHashes([string]$List, [string]$Built, [string]$Out) {
    $lines = @('# <sha256>  <path>: the Sandbox files as this release was built with them.')
    foreach ($name in [IO.File]::ReadAllLines($List)) {
        if (!$name -or $name.StartsWith('#')) { continue }
        $file = Join-Path $Built $name
        if (Test-Path -LiteralPath $file -PathType Leaf) { $lines += "$(Get-SandboxHash (Resolve-Path -LiteralPath $file).Path)  $name" }
    }
    [IO.File]::WriteAllLines($Out, [string[]]$lines, (New-Object Text.UTF8Encoding $false))
}

# Files on the reviewed list that $Assets does not hold: players would miss them.
function Get-SandboxMissing([string]$Assets, $Sandbox) {
    foreach ($path in $Sandbox.Allowed) { if (!(Test-Path -LiteralPath (Join-Path $Assets $path) -PathType Leaf)) { "$path (on the reviewed list, absent)" } }
}
