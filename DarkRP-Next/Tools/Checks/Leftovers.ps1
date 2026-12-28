# Lists work that is not in the main code, one line each. Exit 1 if there is any.
# Read only: applies, deletes and commits nothing. Run it through Leftovers.sh.
# A patch is marked by a file next to it, <name>.patch.replaced or <name>.patch.waiting (first line: why),
# or by ".superseded" in its name. Marked patches are not listed, except a waiting one a round refused
# (REFUSED lines in .data_drn/tmp/rounds.log).
# Docs/Team/Integration.md verdict rows settle patches too.
param([string]$Root = (Split-Path (Split-Path $PSScriptRoot)))

$ErrorActionPreference = 'Stop'
$Root = (Resolve-Path -LiteralPath $Root).Path.TrimEnd('\', '/')
$lines = New-Object System.Collections.Generic.List[string]
function Add-Line([string]$text) { if ($text.Length -gt 200) { $text = $text.Substring(0, 197) + '...' }; $lines.Add($text) }
function Invoke-Git([string]$dir) {
    $ErrorActionPreference = 'Continue'
    $out = & git -C $dir --no-optional-locks -c core.quotepath=off @args 2>$null
    $script:GitExit = $LASTEXITCODE
    # A git command that fails must never read as "nothing left over". apply answers through its exit code.
    if ($GitExit -ne 0 -and $args -notcontains 'apply') { Add-Line "CHECK FAILED git $($args -join ' ') in $dir (exit $GitExit)" }
    @($out)
}

# 1) branches, worktrees, stashes
foreach ($branch in (Invoke-Git $Root for-each-ref '--format=%(refname:short)' refs/heads)) {
    if ($branch -eq 'main') { continue }
    $ahead = [int]((Invoke-Git $Root rev-list --count "refs/heads/main..refs/heads/$branch") -join '')
    if ($ahead -gt 0) { Add-Line "BRANCH $branch has $ahead commit(s) that main does not have" }
}
$trees = @(Invoke-Git $Root worktree list --porcelain | Where-Object { $_ -like 'worktree *' } | ForEach-Object { $_.Substring(9) })
foreach ($tree in ($trees | Select-Object -Skip 1)) {
    if (-not (Test-Path -LiteralPath $tree)) { Add-Line "WORKTREE $tree is registered but its folder is gone"; continue }
    $dirty = @(Invoke-Git $tree status --porcelain).Count
    Add-Line "WORKTREE $tree ($dirty uncommitted file(s))"
}
foreach ($stash in (Invoke-Git $Root stash list)) { Add-Line "STASH $stash" }

# 2) patches that are not in the tree
$fileLines = @{}
function Get-FileSet([string]$path) {
    if (-not $fileLines.ContainsKey($path)) {
        $set = New-Object System.Collections.Generic.HashSet[string]
        foreach ($l in [System.IO.File]::ReadAllLines($path)) { [void]$set.Add($l.Trim()) }
        $fileLines[$path] = $set
    }
    , $fileLines[$path]
}
function ConvertTo-RepoPath([string]$header) {
    $p = $header.Substring(4).Split("`t")[0].Trim().Trim('"')
    if ($p -eq '/dev/null' -or $p -eq 'NUL') { return $null }
    $p = $p -replace '\\', '/'
    if ($p -match '(^|/)((Code|Assets|ServerTests|Tools|Docs|Examples|Localization|Editor|ProjectSettings|UnitTests)/.*)$') { return $Matches[2] }
    $p -replace '^[ab]/', ''
}

# Rounds append "REFUSED <patch>: <why>" or "in <patch>" here; the last line about a patch counts.
$refused = @{}
$roundLog = Join-Path $Root '.data_drn\tmp\rounds.log'
if (Test-Path -LiteralPath $roundLog) {
    foreach ($line in [System.IO.File]::ReadAllLines($roundLog)) {
        if ($line -match '^(REFUSED|in)\s+(\S+?\.patch):?\s*(.*)$') {
            $key = ($Matches[2] -replace '\\', '/') -replace '^.*?(?=\.data_drn/)', ''
            if ($Matches[1] -ceq 'REFUSED') { $refused[$key] = $Matches[3] } else { $refused.Remove($key) }
        }
    }
}
# Verdict rows | `.data_drn/tmp/x/y.patch` | IN, SUPERSEDED, WAITING or MISSING | evidence | settle a patch not changed since.
$verdicts = @{}; $verdictTime = [datetime]::MinValue
$table = Join-Path $Root 'Docs\Team\Integration.md'
if (Test-Path -LiteralPath $table) {
    $verdictTime = [System.IO.File]::GetLastWriteTime($table)
    foreach ($line in [System.IO.File]::ReadAllLines($table)) {
        if ($line -cmatch '^\|\s*`?(\.data_drn/[^`|]+?\.patch)`?\s*\|\s*(IN|SUPERSEDED|WAITING|MISSING)\s*\|') { $verdicts[$Matches[1]] = $Matches[2] }
    }
}
$tmp = Join-Path $Root '.data_drn\tmp'
$patches = @()
if (Test-Path -LiteralPath $tmp) {
    $patches = @(Get-ChildItem -LiteralPath $tmp -Recurse -Depth 2 -File -Filter *.patch |
        Where-Object { $_.Extension -eq '.patch' })
}
foreach ($patch in ($patches | Sort-Object LastWriteTime)) {
    if ($patch.Name -like '*.superseded*') { continue }
    if (Test-Path -LiteralPath "$($patch.FullName).replaced") { continue }
    $name = $patch.FullName.Substring($Root.Length + 1) -replace '\\', '/'
    if ((Test-Path -LiteralPath "$($patch.FullName).waiting") -and -not $refused.ContainsKey($name)) { continue }
    $verdict = if ($patch.LastWriteTime -le $verdictTime) { $verdicts[$name] }
    if ($verdict -in 'IN', 'SUPERSEDED') { continue }
    if ($verdict -eq 'WAITING' -and -not $refused.ContainsKey($name)) { continue }

    $total = 0; $missing = 0; $files = 0; $gone = New-Object System.Collections.Generic.List[string]
    $old = $null; $new = $null; $set = $null; $inHunk = $false; $binary = $false
    foreach ($line in [System.IO.File]::ReadAllLines($patch.FullName)) {
        if ($line.StartsWith('diff --git ')) { $inHunk = $false; continue }
        if ($line.StartsWith('GIT binary patch') -or $line.StartsWith('Binary files ')) { $binary = $true; continue }
        if (-not $inHunk -and $line.StartsWith('--- ')) { $old = ConvertTo-RepoPath $line; continue }
        if (-not $inHunk -and $line.StartsWith('+++ ')) {
            $new = ConvertTo-RepoPath $line; $files++; $set = $null
            if (-not $new) {
                if ($old -and (Test-Path -LiteralPath (Join-Path $Root $old))) { $total++; $missing++; $gone.Add("$old not deleted") }
                continue
            }
            $full = Join-Path $Root $new
            if (Test-Path -LiteralPath $full -PathType Leaf) { $set = Get-FileSet $full }
            elseif (-not $old) { $gone.Add("$new not created") } else { $gone.Add("$new absent") }
            continue
        }
        if ($line.StartsWith('@@')) { $inHunk = $true; continue }
        if (-not $inHunk -or -not $new -or $line.Length -lt 2 -or $line[0] -ne '+') { continue }
        $text = $line.Substring(1).Trim()
        # Braces, blank lines and very short lines are everywhere and prove nothing.
        if ($text.Length -lt 12 -or $text -notmatch '[A-Za-z]{3}') { continue }
        $total++
        if (-not $set -or -not $set.Contains($text)) { $missing++ }
    }

    if ($verdict -ne 'MISSING' -and $gone.Count -eq 0 -and $missing -eq 0 -and $total -gt 0) { continue }
    if ($gone.Count -eq 0 -and $missing -eq 0) {
        # Only removals, short lines or binary content: ask git whether it is already applied.
        [void](Invoke-Git $Root apply --reverse --check -- $patch.FullName)
        if ($GitExit -eq 0) { continue }
        $why = 'no added lines to compare and it does not reverse'
    }
    elseif ($files -eq 0) { $why = 'no file headers read' }
    else {
        $why = "$missing of $total added lines not in the tree"
        if ($gone.Count) { $why += "; " + ($gone | Select-Object -First 2) -join ', ' }
    }
    $age = [int]((Get-Date) - $patch.LastWriteTime).TotalHours
    if ($refused.ContainsKey($name)) { $why = "REFUSED by a round ($($refused[$name])); $why" }
    if ($verdict -eq 'MISSING') { $why = "judged MISSING; $why" }
    Add-Line "PATCH $name (${age}h old): $why"
}

# 3) uncommitted files
$status = @(Invoke-Git $Root status --porcelain -uall | Where-Object { $_ -and $_ -notmatch '\.shader_c"?$' -and $_.Substring(3) -notmatch '^"?\.data_drn/' })
if ($status.Count) {
    $oldest = $null; $oldestName = ''
    foreach ($entry in $status) {
        $path = ($entry.Substring(3) -replace '^.* -> ', '').Trim('"')
        $full = Join-Path $Root $path
        if (Test-Path -LiteralPath $full -PathType Leaf) {
            $time = [System.IO.File]::GetLastWriteTime($full)
            if (-not $oldest -or $time -lt $oldest) { $oldest = $time; $oldestName = $path }
        }
    }
    $since = if ($oldest) { ", oldest $oldestName from $($oldest.ToString('yyyy-MM-dd HH:mm'))" } else { '' }
    Add-Line "UNCOMMITTED $($status.Count) file(s)$since"
}

# 4) open request rows. Closed means a cell starts with DONE and none says it is open again.
$requests = Join-Path $Root 'Docs\Team\User-Requests.md'
if (Test-Path -LiteralPath $requests) {
    foreach ($row in [System.IO.File]::ReadAllLines($requests, [System.Text.Encoding]::UTF8)) {
        if ($row -notmatch '^\|\s*\d+\s*\|') { continue }
        $cells = @($row.Trim().Trim('|').Split('|') | ForEach-Object { $_.Trim() })
        $state = @($cells | Select-Object -Skip 2)
        $reopened = @($state | Where-Object { $_ -cmatch '^(REOPENED|NOT DONE|NOT SEEN|FAULT|IN NOT SEEN|IN, NOT SEEN|TEST FIRST)' }).Count
        $done = @($state | Where-Object { $_ -cmatch '^DONE' }).Count
        if ($done -and -not $reopened) { continue }
        $title = $cells[1]; if ($title.Length -gt 90) { $title = $title.Substring(0, 87) + '...' }
        $last = @($cells | Where-Object { $_ }) | Select-Object -Last 1
        Add-Line "REQUEST $($cells[0]) open: $title | $last"
    }
}
else { Add-Line 'REQUEST Docs/Team/User-Requests.md is missing' }

$lines | ForEach-Object { [Console]::Out.WriteLine($_) }
if ($lines.Count) { exit 1 }
[Console]::Out.WriteLine('Nothing left over.')
exit 0
