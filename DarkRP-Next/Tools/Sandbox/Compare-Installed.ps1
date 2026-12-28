<#
.SYNOPSIS
    What changed in the Sandbox that players have, among the files we use? Run it on every s&box release. Offline.
.DESCRIPTION
    Players and servers load Sandbox's files from their own s&box install, whatever version that is
    (Docs/Team/Sandbox-Move.md, section 6). Our code was compiled against the Sandbox of sandbox.lock, so a file that changed
    can stop fitting. This reads the installed copy, never writes to it, and names:
      FAIL    a file we use is gone, or an installed prefab we use has a component our code does not know;
      REVIEW  a file we use has other content than in the last accepted release (installed.lock; before the first one: than
              ours here), or Sandbox's code differs from the code we compile, which is where the assets' other half lives.
    What the asset compiler notes about itself (dependencies, source hashes, the file's own id) is left out, and a shader is
    compared by its source: both change with every compile and say nothing about the content.
    -Accept records the installed files as reviewed, so the next run names only what is new. It refuses while anything fails.
    Exit code: 0 nothing new, 2 something to review, 1 something fails or could not be checked.
.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Sandbox/Compare-Installed.ps1
#>
[CmdletBinding()]
param([string]$Sbox, [switch]$Accept)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'Common.ps1')
$root = Split-Path (Split-Path $PSScriptRoot)
if (!$Sbox) {
    $steam = (Get-ItemProperty 'HKCU:\Software\Valve\Steam' -ErrorAction SilentlyContinue).SteamPath
    if (!$steam) { $steam = Join-Path ${env:ProgramFiles(x86)} 'Steam' }
    $libraries = @($steam)
    $vdf = Join-Path $steam 'steamapps/libraryfolders.vdf'
    if (Test-Path -LiteralPath $vdf) { $libraries += [regex]::Matches([IO.File]::ReadAllText($vdf), '"path"\s+"([^"]+)"') | ForEach-Object { $_.Groups[1].Value.Replace('\\', '\') } }
    $Sbox = $libraries | ForEach-Object { Join-Path $_ 'steamapps/common/sbox' } | Where-Object { Test-Path -LiteralPath "$_/addons/sandbox" } | Select-Object -First 1
}
if (!$Sbox -or !(Test-Path -LiteralPath "$Sbox/addons/sandbox/Assets")) { Write-Output "[installed] FAIL no s&box with addons/sandbox found. Pass -Sbox <s&box folder>."; exit 1 }
$theirs = (Resolve-Path -LiteralPath "$Sbox/addons/sandbox").Path
$version = if (Test-Path -LiteralPath "$Sbox/.version") { ([IO.File]::ReadAllLines("$Sbox/.version") | Select-Object -First 1) } else { 'unknown' }
$accepted = Join-Path $PSScriptRoot 'installed.lock'
$before = Read-SandboxLock $accepted
$lock = Read-SandboxLock (Join-Path $PSScriptRoot 'sandbox.lock')
$used = @([IO.File]::ReadAllLines((Join-Path $PSScriptRoot 'used-assets.txt')) | Where-Object { $_ -and !$_.StartsWith('#') })
if ($used.Count -lt 500 -or !$lock.Files.Count) { Write-Output '[installed] FAIL used-assets.txt or sandbox.lock is not complete'; exit 1 }

# Class names in a Code folder: "class X" and one per .razor file.
function Get-ClassNames([string]$Code) {
    $set = New-Object 'System.Collections.Generic.HashSet[string]'
    foreach ($f in Get-ChildItem -LiteralPath $Code -Recurse -File | Where-Object { $_.Extension -in '.cs', '.razor' -and $_.FullName -notmatch '\\(obj|bin)\\' }) {
        if ($f.Extension -eq '.razor') { [void]$set.Add($f.BaseName) }
        foreach ($m in [regex]::Matches([IO.File]::ReadAllText($f.FullName), '\bclass\s+([A-Za-z_]\w*)')) { [void]$set.Add($m.Groups[1].Value) }
    }
    , $set
}
# Content of a compiled file: all its blocks but GUID, REDI and RED2, and what follows the blocks (picture and sound data).
function Get-ContentHash([string]$File) {
    if ($File -match '\.shader_c$' -and (Test-Path -LiteralPath $File.Substring(0, $File.Length - 2))) { return Get-SandboxHash $File.Substring(0, $File.Length - 2) }
    if ($File -notmatch '_c$' -or $File -match '\.shader_c$') { return Get-SandboxHash $File }
    $b = [IO.File]::ReadAllBytes($File)
    $end = [BitConverter]::ToUInt32($b, 0); $at = 8 + [BitConverter]::ToUInt32($b, 8); $count = [BitConverter]::ToUInt32($b, 12)
    if ($count -gt 64 -or $end -gt $b.Length) { return Get-SandboxHash $File }
    $parts = New-Object IO.MemoryStream
    for ($i = 0; $i -lt $count; $i++) {
        $kind = [Text.Encoding]::ASCII.GetString($b, $at, 4)
        if ($kind -in 'GUID', 'REDI', 'RED2') { $at += 12; continue }
        $parts.Write($b, $at, 4)
        $parts.Write($b, $at + 4 + [BitConverter]::ToUInt32($b, $at + 4), [BitConverter]::ToUInt32($b, $at + 8))
        $at += 12
    }
    $parts.Write($b, $end, $b.Length - $end)
    ([BitConverter]::ToString($SandboxSha.ComputeHash($parts.ToArray())) -replace '-', '').ToLowerInvariant()
}
$ourClasses = Get-ClassNames (Join-Path $root 'Code'); $theirClasses = Get-ClassNames "$theirs/Code"

$fail = @(); $review = @(); $unknown = @(); $now = [ordered]@{}
$latin = [Text.Encoding]::GetEncoding(28591)
foreach ($name in $used) {
    $rel = if ($name -match '\.(png|jpg|svg)$') { $name } else { "${name}_c" }
    $file = "$theirs/Assets/$rel"
    if (!(Test-Path -LiteralPath $file -PathType Leaf)) { $fail += "gone: $name"; continue }
    $now["Assets/$rel"] = Get-ContentHash $file
    $was = $before.Files["Assets/$rel"]
    if (!$was -and !$before.Files.Count) {
        $ours = Join-Path $root "Assets/$rel"
        if (Test-Path -LiteralPath $ours) { $was = Get-ContentHash $ours } else { $unknown += $name; continue }
    }
    if ($was -cne $now["Assets/$rel"]) { $review += $name }
    if ($name -match '\.prefab$') {
        $types = [regex]::Matches($latin.GetString([IO.File]::ReadAllBytes($file)), '"__type"\s*:\s*"([^"]+)"') | ForEach-Object { ($_.Groups[1].Value -split '[.+]')[-1] } | Sort-Object -Unique
        foreach ($t in $types) { if ($theirClasses.Contains($t) -and !$ourClasses.Contains($t)) { $fail += "$name uses $t, which our code does not have" } }
    }
}
# Their code against the code we compile. The two hooked files always differ from the official ones.
$hooked = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'hooks') -Filter '*.patch' | ForEach-Object { [regex]::Matches([IO.File]::ReadAllText($_.FullName), '(?m)^\+\+\+ b/(\S+)') } | ForEach-Object { $_.Groups[1].Value })
$code = @()
foreach ($f in Get-ChildItem -LiteralPath "$theirs/Code" -Recurse -File | Where-Object { $_.Extension -in '.cs', '.razor' -and $_.FullName -notmatch '\\(obj|bin)\\' }) {
    $rel = 'Code/' + $f.FullName.Substring("$theirs\Code\".Length).Replace('\', '/')
    $now[$rel] = Get-SandboxHash $f.FullName
    if ($before.Files.Count) { if ($before.Files[$rel] -cne $now[$rel]) { $code += $rel } }
    elseif ($lock.Files[$rel] -cne $now[$rel] -and $hooked -notcontains $rel) { $code += $rel }
}
$old = if ($before.Files.Count) { @($before.Files.Keys) } else { @($lock.Files.Keys) }
$code += @($old | Where-Object { $_ -match '^Code/.+\.(cs|razor)$' -and !$now.Contains($_) } | ForEach-Object { "$_ (not in the installed one)" })

$with = if ($before.Files.Count) { "the accepted release ($($before.Head.sbox))" } else { 'our own copy; no release accepted yet' }
Write-Output "[installed] s&box $version, $($used.Count) files we use, compared with $with"
foreach ($x in $fail) { Write-Output "[installed] FAIL $x" }
foreach ($g in $review | Group-Object { [IO.Path]::GetExtension($_) } | Sort-Object Name) { Write-Output "[installed] REVIEW $($g.Count) $($g.Name): $($g.Group -join ', ')" }
if ($code) { Write-Output "[installed] REVIEW $($code.Count) code: $($code -join ', ')" }
if ($unknown) { Write-Output "[installed] not compared, no compiled copy here: $($unknown.Count) ($(($unknown | Select-Object -First 3) -join ', '))" }
if ($fail) { exit 1 }
if ($Accept) {
    $lines = @('# Sandbox as installed with the last s&box release we reviewed. Written by Compare-Installed.ps1 -Accept.', "# sbox $version") + @($now.Keys | ForEach-Object { "$($now[$_])  $_" })
    [IO.File]::WriteAllLines($accepted, [string[]]$lines, (New-Object Text.UTF8Encoding $false))
    Write-Output "[installed] accepted: $($now.Count) files recorded in Tools/Sandbox/installed.lock"; exit 0
}
if ($review -or $code) { exit 2 }
Write-Output '[installed] nothing changed in what we use'
exit 0
