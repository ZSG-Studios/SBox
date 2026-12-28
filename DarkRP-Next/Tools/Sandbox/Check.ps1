<#
.SYNOPSIS
    Refuses hand edits to Sandbox and to the copies of Buildkit's tools, and anything left of the Extender. Needs only the repository.
#>
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = Split-Path (Split-Path $PSScriptRoot)
. (Join-Path $PSScriptRoot 'Common.ps1')
$lock = Read-SandboxLock (Join-Path $PSScriptRoot 'sandbox.lock')
if (!$lock.Files.Count) { Write-Output '[sandbox] FAILED: no sandbox.lock (run Tools/Sandbox/Pull.ps1)'; exit 1 }

$bad = New-Object Collections.Generic.List[string]
& (Join-Path $PSScriptRoot 'Warn-Lock.ps1')
foreach ($dest in $lock.Files.Keys) {
    $at = Join-Path $root $dest
    if (!(Test-Path -LiteralPath $at)) { $bad.Add("missing: $dest") }
    elseif ((Get-SandboxHash $at) -ne $lock.Files[$dest]) { $bad.Add("edited: $dest") }
}
# The hooks are the locked ones: a changed patch needs a pull.
$hooks = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'hooks') -Filter '*.patch')
foreach ($patch in $hooks) { if ((Get-SandboxHash $patch.FullName) -ne $lock.Hooks[$patch.Name]) { $bad.Add("hook not pulled: $($patch.Name) (run Tools/Sandbox/Pull.ps1)") } }
foreach ($name in $lock.Hooks.Keys) { if ($hooks.Name -notcontains $name) { $bad.Add("hook absent: $name") } }
# Under Code and Editor there is Sandbox and Code/Roleplay, nothing else.
foreach ($folder in 'Code', 'Editor') {
    $base = Join-Path $root $folder
    if (!(Test-Path -LiteralPath $base)) { continue }
    foreach ($f in Get-ChildItem -LiteralPath $base -Recurse -File -Force) {
        $rel = "$folder/" + $f.FullName.Substring($base.Length + 1).Replace('\', '/')
        if ((Test-SandboxProjectFile $rel) -or $rel -match '^Code/Roleplay/' -or $lock.Files.Contains($rel)) { continue }
        $bad.Add("added: $rel")
    }
}
foreach ($dest in $lock.Gone) {
    if ($dest -match '^(Assets|Localization)/' -and (Test-Path -LiteralPath (Join-Path $root $dest))) { $bad.Add("old Sandbox file: $dest") }
}
foreach ($old in 'Code/Extender', 'Editor/Extender', 'Tools/Extender', 'Tools/SandboxCore', 'Tools/Update-Sandbox.ps1') {
    if (Test-Path -LiteralPath (Join-Path $root $old)) { $bad.Add("left over: $old") }
}

# Buildkit's tools: real copies of one commit, unedited. What an editor makes there (_c, .meta) is its own.
$addons = Read-SandboxLock (Join-Path $PSScriptRoot 'addons.lock')
if (!$addons.Files.Count) { $bad.Add('no addons.lock (run Tools/Sandbox/Get-Addons.ps1 -Commit <Buildkit commit>)') }
foreach ($name in $SandboxAddonNames) {
    $at = Join-Path (Join-Path $root 'Assets') $name
    $item = Get-Item -LiteralPath $at -Force -ErrorAction SilentlyContinue
    if (!$item) { $bad.Add("missing: Assets/$name (run Tools/Sandbox/Get-Addons.ps1)"); continue }
    if ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) { $bad.Add("link, not a copy: Assets/$name (run Tools/Sandbox/Get-Addons.ps1 -ReplaceLinks)"); continue }
    foreach ($f in [IO.Directory]::EnumerateFiles($item.FullName, '*', 'AllDirectories')) {
        $rel = "Assets/$name/" + $f.Substring($item.FullName.Length + 1).Replace('\', '/')
        if ($rel -notmatch '(_c|\.meta)$' -and !$addons.Files.Contains($rel)) { $bad.Add("added: $rel") }
    }
    foreach ($dest in $addons.Files.Keys) {
        if (!$dest.StartsWith("Assets/$name/") -or $dest -match '\.meta$') { continue }
        $file = Join-Path $root $dest
        if (!(Test-Path -LiteralPath $file)) { $bad.Add("missing: $dest") }
        elseif ((Get-SandboxHash $file) -ne $addons.Files[$dest]) { $bad.Add("edited: $dest") }
    }
}

# Buildkit's documents and tests must not be anywhere in the tree (what git tracks, or would add).
foreach ($path in (git -C $root -c core.quotepath=off ls-files --cached --others --exclude-standard)) {
    if ((Test-SandboxForbidden $path) -and (Test-Path -LiteralPath (Join-Path $root $path))) { $bad.Add("not allowed: $path") }
}
if (Test-Path -LiteralPath (Join-Path $root 'Assets/buildkit_tests')) { $bad.Add('not allowed: Assets/buildkit_tests') }

$bad | Select-Object -First 60 | ForEach-Object { Write-Output "[sandbox] $_" }
if ($bad.Count) { Write-Output "[sandbox] FAILED: $($bad.Count) problem(s) against Sandbox $($lock.Head.commit) and Buildkit $($addons.Head.commit)"; exit 1 }
Write-Output "[sandbox] $($lock.Files.Count) files match Sandbox $($lock.Head.commit) with $($lock.Hooks.Count) hooks; $($addons.Files.Count) tool files match Buildkit $($addons.Head.commit)"
exit 0
