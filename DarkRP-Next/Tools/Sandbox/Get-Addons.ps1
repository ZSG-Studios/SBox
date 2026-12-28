<#
.SYNOPSIS
    Puts Buildkit's addon folders into Assets as real files, from the commit addons.lock names.
.DESCRIPTION
    Real copies, never links: two editors on one folder rebuild each other's compiled files without end. Only what
    Buildkit's git holds is copied, so each editor compiles its own. addons.lock lists every file with its checksum;
    Check.ps1 refuses edits against it. A copy edited by hand stops this script before it writes anything.
    The source is -Buildkit, else ../buildkit, else a temporary clone of -Url. The commit must exist there.
    The turret has its own repository and its own commit in addons.lock ("# turret-commit"). It moves only with
    -TurretCommit. ../circuit_turret is used when it is there and has that commit, else a temporary clone of -TurretUrl.
    Files are read through git there too, never from its folder.
    -Commit moves addons.lock to another Buildkit commit; without it the locked one is used. Sandbox has its own lock.
.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Sandbox/Get-Addons.ps1
.EXAMPLE
    ... Get-Addons.ps1 -ReplaceLinks     an older development checkout: takes the links away first, never what they point to
#>
[CmdletBinding()]
param(
    # The project folder to fill. Default: this repository.
    [string]$Target,
    [string]$Buildkit,
    [string]$Url = 'https://github.com/ZSG-Studios/buildkit.git',
    [string]$Commit,
    [string]$TurretCommit,
    [string]$TurretUrl = 'https://github.com/ZSG-Studios/kestrel-turret.git',
    [switch]$ReplaceLinks,
    # Only look for edits and links; write nothing.
    [switch]$DryRun
)
$ErrorActionPreference = 'Stop'
$root = Split-Path (Split-Path $PSScriptRoot)
. (Join-Path $PSScriptRoot 'Common.ps1')
. (Join-Path $PSScriptRoot 'Compiled.ps1')
if (!$Target) { $Target = $root }
$Target = (Resolve-Path -LiteralPath $Target).Path.TrimEnd('\')
$listPath = Join-Path $PSScriptRoot 'addons.lock'
$list = Read-SandboxLock $listPath
if (!$Commit) { $Commit = $list.Head.commit }
if (!$Commit) { throw "No commit: addons.lock names none. Pass -Commit." }

$stage = Join-Path ([IO.Path]::GetTempPath()) "drn-addons-$([guid]::NewGuid().ToString('N'))"
$null = New-Item -ItemType Directory -Force $stage
try {
    if (!$Buildkit) { $Buildkit = Join-Path (Split-Path $root) 'buildkit' }
    if (!(Test-Path -LiteralPath (Join-Path $Buildkit '.git'))) {
        $Buildkit = Join-Path $stage 'buildkit'
        git clone --quiet --no-checkout $Url $Buildkit
        if ($LASTEXITCODE) { throw "git clone of $Url failed" }
    }
    $full = git -C $Buildkit rev-parse --verify --quiet "$Commit^{commit}"
    if (!$full) { throw "Buildkit commit $Commit is not in $Buildkit. Has it been pushed to $Url?" }

    $zip = Join-Path $stage 'addons.zip'
    git -C $Buildkit -c core.autocrlf=false archive --format=zip -o $zip $full -- @($SandboxAddons.Values)
    if ($LASTEXITCODE) { throw "git archive of $full failed" }
    Expand-Archive -LiteralPath $zip -DestinationPath (Join-Path $stage 'files')

    # What goes where, with checksums.
    $new = [ordered]@{}; $from = @{}; $counts = [ordered]@{}
    foreach ($name in $SandboxAddons.Keys) {
        $base = (Get-Item -LiteralPath (Join-Path (Join-Path $stage 'files') $SandboxAddons[$name])).FullName
        $counts[$name] = 0
        foreach ($f in Get-ChildItem -LiteralPath $base -Recurse -File -Force | Sort-Object FullName) {
            $dest = "Assets/$name/" + $f.FullName.Substring($base.Length + 1).Replace('\', '/')
            if ($dest -match '_c$') { continue }
            $new[$dest] = Get-SandboxHash $f.FullName; $from[$dest] = $f.FullName; $counts[$name]++
        }
    }
    # Addons with their own repository.
    $own = [ordered]@{}; $asked = @{ turret = $TurretCommit }; $urls = @{ turret = $TurretUrl }
    foreach ($name in $SandboxOwnRepo.Keys) {
        $repo = Join-Path (Split-Path $root) $SandboxOwnRepo[$name].Folder
        $want = if ($asked[$name]) { $asked[$name] } else { $list.Head["$name-commit"] }
        if (!$want) { throw "addons.lock names no commit for $name. Pass -TurretCommit. Nothing was written." }
        if (Test-Path -LiteralPath (Join-Path $repo '.git')) { $own[$name] = git -C $repo rev-parse --verify --quiet "$want^{commit}" }
        if (!$own[$name]) {
            $repo = Join-Path $stage "repo-$name"
            git clone --quiet --no-checkout $urls[$name] $repo
            if ($LASTEXITCODE) { throw "git clone of $($urls[$name]) failed. Nothing was written." }
            $own[$name] = git -C $repo rev-parse --verify --quiet "$want^{commit}"
        }
        if (!$own[$name]) { throw "$name commit $want is not in $($urls[$name]). Nothing was written." }
        $zip = Join-Path $stage "$name.zip"
        git -C $repo -c core.autocrlf=false archive --format=zip -o $zip $own[$name] -- $SandboxOwnRepo[$name].Path
        if ($LASTEXITCODE) { throw "git archive of $name $($own[$name]) failed" }
        Expand-Archive -LiteralPath $zip -DestinationPath (Join-Path $stage "own-$name")
        $base = (Get-Item -LiteralPath (Join-Path (Join-Path $stage "own-$name") $SandboxOwnRepo[$name].Path)).FullName
        $counts[$name] = 0
        foreach ($f in Get-ChildItem -LiteralPath $base -Recurse -File -Force | Sort-Object FullName) {
            $dest = "Assets/$name/" + $f.FullName.Substring($base.Length + 1).Replace('\', '/')
            if ($dest -match '_c$') { continue }
            $new[$dest] = Get-SandboxHash $f.FullName; $from[$dest] = $f.FullName; $counts[$name]++
        }
    }
    $moved = $list.Head.commit -ne $full -or @($own.Keys | Where-Object { $list.Head["$_-commit"] -ne $own[$_] }).Count
    if (!$moved) {
        $odd = @(@($new.Keys | Where-Object { $list.Files[$_] -ne $new[$_] }) + @($list.Files.Keys | Where-Object { !$new.Contains($_) }))
        if ($odd.Count) { throw "Buildkit $full does not match addons.lock: $($odd.Count) files, such as $($odd[0]). Nothing was written." }
    }

    # Links, edits and added files are found before anything is written.
    $links = @(foreach ($name in $SandboxAddonNames) {
            $at = Join-Path $Target 'Assets'
            foreach ($part in $name -split '/') {
                $at = Join-Path $at $part
                $item = Get-Item -LiteralPath $at -Force -ErrorAction SilentlyContinue
                if ($item -and ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) { $item; break }
            }
        })
    if ($links.Count) {
        if (!$ReplaceLinks) { throw "$($links[0].FullName) is a link. Run Tools/Sandbox/Get-Addons.ps1 -ReplaceLinks with every editor of this project closed. Nothing was written." }
        foreach ($item in $links) { if ($item.LinkType -ne 'Junction' -or !$item.PSIsContainer) { throw "$($item.FullName) is not a folder junction. Nothing was written." } }
    }
    $linked = @($links | ForEach-Object { $_.FullName + '\' })
    $edited = @(foreach ($dest in @(@($new.Keys) + @($list.Files.Keys) | Select-Object -Unique)) {
            $at = Join-Path $Target $dest.Replace('/', '\')
            if ($dest -match '\.meta$' -or @($linked | Where-Object { $at.StartsWith($_, 'OrdinalIgnoreCase') }).Count -or !(Test-Path -LiteralPath $at)) { continue }
            $now = Get-SandboxHash $at
            if ($now -ne $new[$dest] -and $now -ne $list.Files[$dest]) { $dest }
        })
    if ($edited.Count) {
        $edited | Select-Object -First 20 | ForEach-Object { Write-Output "[addons] edited: $_" }
        throw "$($edited.Count) addon file(s) were edited here. Move the change to Buildkit. Nothing was written."
    }
    if ($DryRun) { Write-Output "[addons] $full : $($new.Count) files, nothing edited here (dry run)"; Get-OutdatedCompiled $Target | ForEach-Object { Write-Output "[addons] outdated: $($_.Path) (source changed: $($_.Source))" }; return }

    foreach ($item in $links) {
        # Takes the junction itself away. Without recursion it cannot reach the files behind it.
        [IO.Directory]::Delete($item.FullName, $false)
        Write-Output "[addons] link removed: $($item.FullName.Substring($Target.Length + 1))"
    }
    $write = @(foreach ($dest in $new.Keys) {
            $at = Join-Path $Target $dest
            if ((Test-Path -LiteralPath $at) -and ($dest -match '\.meta$' -or (Get-SandboxHash $at) -eq $new[$dest])) { continue }
            $dest
        })
    # First, so a fetch that stops halfway still leaves the note.
    $going = @($list.Files.Keys | Where-Object { !$new.Contains($_) -and (Test-Path -LiteralPath (Join-Path $Target $_)) })
    Add-OutdatedCompiled $Target (@($write) + $going | Where-Object { $_ -notmatch '\.meta$' }) $SandboxAddonNames
    $written = 0; $removed = 0
    foreach ($dest in $write) {
        $at = Join-Path $Target $dest
        $null = [IO.Directory]::CreateDirectory((Split-Path $at))
        [IO.File]::Copy($from[$dest], $at, $true); $written++
    }
    # What an older commit had and this one has not, with its compiled file and sidecar.
    foreach ($dest in $list.Files.Keys) {
        if ($new.Contains($dest)) { continue }
        foreach ($old in $dest, "${dest}_c", "$dest.meta") {
            $at = Join-Path $Target $old
            if (!$new.Contains($old) -and (Test-Path -LiteralPath $at)) { [IO.File]::Delete($at); $removed++ }
        }
    }
    foreach ($name in $counts.Keys) { Write-Output "[addons] $name : $($counts[$name]) files" }
    Write-Output "[addons] from Buildkit $full : $written written, $removed removed"
    $outdated = @(Get-OutdatedCompiled $Target)
    foreach ($old in $outdated) { Write-Output "[addons] outdated: $($old.Path) (source changed: $($old.Source))" }
    if ($outdated.Count) { Write-Output "[addons] $($outdated.Count) compiled file(s) are older than their source. Open the project once in the editor; no bundle is made before that." }
    if ($Target -eq $root -and $moved) {
        $lines = @('# Written by Tools/Sandbox/Get-Addons.ps1. Never edit by hand.', "# commit $full") + @($own.Keys | ForEach-Object { "# $_-commit $($own[$_])" }) + @($new.Keys | ForEach-Object { "$($new[$_])  $_" })
        [IO.File]::WriteAllText($listPath, ($lines -join "`n") + "`n", (New-Object Text.UTF8Encoding $false))
        Write-Output "[addons] addons.lock lists $($new.Count) files"
    }
} finally {
    Remove-Item -LiteralPath $stage -Recurse -Force -ErrorAction SilentlyContinue
}
