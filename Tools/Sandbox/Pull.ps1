<#
.SYNOPSIS
    Puts Facepunch's official Sandbox game mode under our code, and writes Tools/Sandbox/sandbox.lock.
.DESCRIPTION
    Every file is Sandbox's own at -Commit, at Sandbox's own path (Code, Editor, Assets, Localization), except:
      - files named with -Older, byte for byte from an older official commit, for what the released engine lacks;
      - the two small hooks in Tools/Sandbox/hooks, each one question to our DrnSandboxHooks.
    Nothing else is changed, and Sandbox files are never edited here. LICENSE and THIRD_PARTY_NOTICES go to Code/.
    Stops before writing anything when a hook no longer fits or a file it would replace was edited by hand.
    -Restore puts back what is absent, at the lock's commits; the lock is not rewritten. Setup.ps1 runs it.
    Run it with the editor closed or play stopped.
.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Sandbox/Pull.ps1 -Commit <Facepunch commit> -DryRun
.EXAMPLE
    ... Pull.ps1 -Commit <commit> -Older "<older commit>:Code/UI/Scoreboard.razor"
#>
[CmdletBinding()]
param(
    [string]$Commit,
    # "<commit>:<path>" for each older file. Left out: the ones in the lock. '' for none.
    [string[]]$Older,
    [switch]$DryRun,
    [switch]$Restore,
    # A Sandbox folder made by Get-Base.ps1. Default: ../SandboxBase/<commit>.
    [string]$SandboxFolder
)
$ErrorActionPreference = 'Stop'
$root = Split-Path (Split-Path $PSScriptRoot)
. (Join-Path $PSScriptRoot 'Common.ps1')
$lockPath = Join-Path $PSScriptRoot 'sandbox.lock'
$lock = Read-SandboxLock $lockPath
if ($Restore) {
    if (!$lock.Files.Count) { throw 'No sandbox.lock' }
    if ($Commit -and $Commit -ne $lock.Head.commit) { throw '-Restore always uses the commit in sandbox.lock' }
    $Commit = $lock.Head.commit
} elseif (!$Commit) { throw 'Pass -Commit, or -Restore.' }
$from = [ordered]@{}
if ($PSBoundParameters.ContainsKey('Older') -and !$Restore) {
    foreach ($o in $Older) { if ($o) { if ($o -notmatch '^([0-9a-f]{40}):(.+)$') { throw "-Older takes <full commit>:<path>, not $o" }; $from[$Matches[2]] = $Matches[1] } }
} else { $from = $lock.From }

$sandbox = & (Join-Path $PSScriptRoot 'Get-Base.ps1') -Commit $Commit -Folder $SandboxFolder | Select-Object -Last 1
$about = @{}; foreach ($line in Get-Content -LiteralPath (Join-Path (Split-Path (Split-Path $sandbox)) 'SNAPSHOT.txt')) { $k, $v = $line -split ' ', 2; $about[$k] = $v }

$stage = Join-Path ([IO.Path]::GetTempPath()) "drn-sandbox-$([guid]::NewGuid().ToString('N'))"
$null = New-Item -ItemType Directory -Force $stage
$ceiling = $env:GIT_CEILING_DIRECTORIES
$utf8 = New-Object Text.UTF8Encoding $false
try {
    # --- what goes where
    $wanted = [ordered]@{}   # destination -> file
    foreach ($folder in 'Code', 'Editor', 'Assets', 'Localization') {
        $base = Join-Path $sandbox $folder
        if (!(Test-Path -LiteralPath $base)) { continue }
        foreach ($f in Get-ChildItem -LiteralPath $base -Recurse -File -Force | Sort-Object FullName) {
            $rel = $f.FullName.Substring($base.Length + 1).Replace('\', '/')
            if ((Test-SandboxProjectFile $rel) -or $rel -notmatch $SandboxAllow[$folder] -or $rel -match '\.shader_c$' -or $rel -match '(^|/)(Docs|Examples|Tests?|UnitTests?)/') { continue }
            $wanted["$folder/$rel"] = $f.FullName
        }
    }
    foreach ($notice in $SandboxNotices) {
        $at = Join-Path $sandbox $notice
        if (!(Test-Path -LiteralPath $at)) { throw "Sandbox has no $notice. Nothing was changed." }
        $wanted["Code/$notice"] = $at
    }
    # .gitignore decides which compiled files are source (weapon animations, the buggy model).
    if (!$Restore) { foreach ($p in @(Get-SandboxIgnored $root @($wanted.Keys) $stage)) { if ($p) { $wanted.Remove($p) } } }

    # --- older official files
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    foreach ($path in $from.Keys) {
        if (!$wanted.Contains($path)) { throw "Sandbox $Commit has no $path. Nothing was changed." }
        # Already here and unedited: no need for the internet.
        $here = Join-Path $root $path
        if ($lock.From[$path] -eq $from[$path] -and (Test-Path -LiteralPath $here) -and (Get-SandboxHash $here) -eq $lock.Files[$path]) { $wanted[$path] = $here; continue }
        $to = Join-Path $stage "older/$path"
        $null = [IO.Directory]::CreateDirectory((Split-Path $to))
        (New-Object Net.WebClient).DownloadFile("$SandboxRaw/$($from[$path])/$SandboxPath/$path", $to)
        $wanted[$path] = $to
    }

    # --- the hooks
    $hooks = [ordered]@{}
    $work = Join-Path $stage 'hooked'
    $null = [IO.Directory]::CreateDirectory($work)
    $env:GIT_CEILING_DIRECTORIES = $stage   # "git apply" inside a repository would skip every file
    foreach ($patch in Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'hooks') -Filter '*.patch' | Sort-Object Name) {
        $hooks[$patch.Name] = Get-SandboxHash $patch.FullName
        foreach ($line in [IO.File]::ReadAllLines($patch.FullName)) {
            if ($line -notmatch '^\+\+\+ b/(.+?)\s*$') { continue }
            $path = $Matches[1]
            if (!$wanted.Contains($path)) { throw "$($patch.Name): Sandbox $Commit has no $path. Nothing was changed." }
            if ($from.Contains($path)) { throw "$($patch.Name) changes $path, which is an older official file. Nothing was changed." }
            $to = Join-Path $work $path
            if (!(Test-Path -LiteralPath $to)) {
                $null = [IO.Directory]::CreateDirectory((Split-Path $to))
                $latin = [Text.Encoding]::GetEncoding(28591)
                [IO.File]::WriteAllText($to, [IO.File]::ReadAllText($wanted[$path], $latin).Replace("`r`n", "`n"), $latin)
                $wanted[$path] = $to
            }
        }
        $lf = Join-Path $stage $patch.Name
        [IO.File]::WriteAllText($lf, [IO.File]::ReadAllText($patch.FullName).Replace("`r`n", "`n"), $utf8)
        git -C $work apply --whitespace=nowarn $lf
        if ($LASTEXITCODE) { throw "$($patch.Name) does not fit Sandbox $Commit. Nothing was changed." }
    }
    $env:GIT_CEILING_DIRECTORIES = $ceiling

    if ($Restore) {
        $there = 0; $copied = 0; $edited = @(); $lack = @()
        foreach ($dest in $lock.Files.Keys) {
            $want = $lock.Files[$dest]
            $at = Join-Path $root $dest
            if (Test-Path -LiteralPath $at) { if ((Get-SandboxHash $at) -eq $want) { $there++ } else { $edited += $dest }; continue }
            $source = if ($wanted.Contains($dest)) { $wanted[$dest] } else { Join-Path $sandbox $dest }
            if (!(Test-Path -LiteralPath $source) -or (Get-SandboxHash $source) -ne $want) { $lack += $dest; continue }
            if (!$DryRun) {
                $null = [IO.Directory]::CreateDirectory((Split-Path $at))
                [IO.File]::Copy($source, $at)
                $meta = Join-Path $sandbox "$dest.meta"
                if ($dest -match '^Assets/' -and (Test-Path -LiteralPath $meta) -and !(Test-Path -LiteralPath "$at.meta")) { [IO.File]::Copy($meta, "$at.meta") }
            }
            $copied++
        }
        Write-Output "[sandbox] restore $Commit : $there already there, $copied copied$(if ($DryRun) { ' (dry run)' })"
        $edited | Select-Object -First 10 | ForEach-Object { Write-Output "[sandbox] differs from the lock: $_" }
        $lack | Select-Object -First 10 | ForEach-Object { Write-Output "[sandbox] missing: $_" }
        if ($edited.Count -or $lack.Count) { Write-Output "[sandbox] FAILED: $($lack.Count) file(s) not found, $($edited.Count) differ from the lock."; exit 1 }
        exit 0
    }

    # --- refuse to overwrite or delete anything edited by hand
    $hashes = [ordered]@{}; $write = @(); $conflicts = @(); $delete = @()
    foreach ($dest in $wanted.Keys) {
        $new = Get-SandboxHash $wanted[$dest]
        $hashes[$dest] = $new
        $at = Join-Path $root $dest
        if (!(Test-Path -LiteralPath $at)) { $write += $dest; continue }
        $now = Get-SandboxHash $at
        if ($now -eq $new) { continue }
        if ($now -eq $lock.Files[$dest]) { $write += $dest } else { $conflicts += $dest }
    }
    foreach ($dest in $lock.Files.Keys) {
        if ($hashes.Contains($dest)) { continue }
        $at = Join-Path $root $dest
        if (!(Test-Path -LiteralPath $at)) { continue }
        if ((Get-SandboxHash $at) -eq $lock.Files[$dest]) { $delete += $dest } else { $conflicts += $dest }
    }
    $gone = @(@($lock.Gone) + @($lock.Files.Keys) | Where-Object { !$hashes.Contains($_) } | Sort-Object -Unique)

    Write-Output "[sandbox] commit $Commit : $($hashes.Count) files, $($from.Count) from an older commit, $($hooks.Count) hooks"
    Write-Output "[sandbox] $($write.Count) to write, $($delete.Count) to remove, $($conflicts.Count) edited by hand"
    $delete | ForEach-Object { Write-Output "[sandbox] no longer in Sandbox: $_" }
    if ($conflicts.Count) {
        $conflicts | Select-Object -First 40 | ForEach-Object { Write-Output "[sandbox] edited: $_" }
        Write-Output '[sandbox] FAILED: nothing was changed. Sandbox is not to be touched: take the edit out.'
        exit 1
    }
    if ($DryRun) { Write-Output '[sandbox] dry run: nothing was changed'; exit 0 }

    foreach ($dest in $write) {
        $at = Join-Path $root $dest
        $null = [IO.Directory]::CreateDirectory((Split-Path $at))
        [IO.File]::Copy($wanted[$dest], $at, $true)
        # An asset's .meta travels with it when the asset is new here; ours keep theirs, so references do not change.
        $meta = Join-Path $sandbox "$dest.meta"
        if ($dest -match '^Assets/' -and (Test-Path -LiteralPath $meta) -and !(Test-Path -LiteralPath "$at.meta")) { [IO.File]::Copy($meta, "$at.meta") }
    }
    foreach ($dest in $delete) { [IO.File]::Delete((Join-Path $root $dest)) }

    $lines = @('# Written by Tools/Sandbox/Pull.ps1. Never edit by hand.', "# commit $Commit", "# tree $($about['sandbox-tree'])", "# repository $SandboxRepository", "# pulled $((Get-Date).ToString('yyyy-MM-dd'))")
    $lines += $hooks.Keys | ForEach-Object { "hook  $($hooks[$_])  $_" }
    $lines += $from.Keys | ForEach-Object { "from  $($from[$_])  $_" }
    $lines += $hashes.Keys | ForEach-Object { "$($hashes[$_])  $_" }
    $lines += $gone | ForEach-Object { "gone  $_" }
    [IO.File]::WriteAllText($lockPath, ($lines -join "`n") + "`n", $utf8)
    Write-SandboxIgnore $root
    Write-Output '[sandbox] pulled'
    exit 0
} finally {
    $env:GIT_CEILING_DIRECTORIES = $ceiling
    Remove-Item -LiteralPath $stage -Recurse -Force -ErrorAction SilentlyContinue
}
