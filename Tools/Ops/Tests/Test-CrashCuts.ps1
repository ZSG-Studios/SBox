<#
.SYNOPSIS
    Crash-point cuts: does a DarkRP Next data folder cold-open at any instant of its write history?

.DESCRIPTION
    Orders the files of a harness data folder (from Tools/Ops/Load/Run-DrnLoad.ps1) by last write time and, for -Cuts
    positions spread over the last -Span files, copies only the files written before that instant into a scratch folder
    and cold-opens it with the harness's --verify (every account, full replay).

    File times have a resolution of about 1 ms here, and the journal often writes an intent and its profile rows within
    the same millisecond. A cut inside such a group of equal times is not a real instant (it could hold a later file
    without an earlier one), so cuts are placed only between groups of equal write time.

    Writes a Markdown table to -Out. Never touches the source folder.

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Ops/Tests/Test-CrashCuts.ps1 -Data .data_drn\runs\ops\load\data-economy -Commit <sha>
#>
param(
    [Parameter(Mandatory)] [string]$Data,
    [Parameter(Mandatory)] [string]$Commit,
    [int]$Cuts = 40,
    [int]$Span = 640,
    [int]$SkipLast = 0,
    [string]$Out
)
$ErrorActionPreference = 'Stop'
$dotnet = Join-Path $env:USERPROFILE '.dotnet\dotnet.exe'
$env:DOTNET_ROOT = Split-Path $dotnet
$sha = (& git rev-parse --short "$Commit^{commit}").Trim()
$repo = Split-Path (Split-Path (Split-Path $PSScriptRoot))
$dll = Get-ChildItem (Join-Path $repo '.data_drn\build\ops\load-economy') -Recurse -Filter Load.Economy.dll -ErrorAction SilentlyContinue |
    Where-Object FullName -match '\\bin\\' | Select-Object -First 1
if (-not $dll) { throw "No harness build for $sha; run Tools/Ops/Load/Run-DrnLoad.ps1 -Commit $sha -KeepData first." }

$src = (Resolve-Path $Data).Path
$files = @(Get-ChildItem $src -Recurse -File | Sort-Object LastWriteTimeUtc, FullName)
$n = $files.Count - $SkipLast
# Valid cut positions: k such that file k-1 and file k have different write times (a boundary between groups).
$bounds = @(for ($k = [Math]::Max(1, $n - $Span); $k -lt $n; $k++) {
    if ($files[$k - 1].LastWriteTimeUtc -ne $files[$k].LastWriteTimeUtc) { $k }
})
if ($bounds.Count -eq 0) { throw 'No group boundaries in the chosen span.' }
$step = [Math]::Max(1, [int][Math]::Floor($bounds.Count / $Cuts))
$picked = @(for ($i = 0; $i -lt $bounds.Count -and ($i / $step) -lt $Cuts; $i += $step) { $bounds[$i] })

$scratch = Join-Path $repo '.data_drn\tmp\ops\crashcuts'
$rows = New-Object System.Collections.Generic.List[string]
$ok = 0
foreach ($k in $picked) {
    if (Test-Path $scratch) { Remove-Item $scratch -Recurse -Force }
    for ($i = 0; $i -lt $k; $i++) {
        $rel = $files[$i].FullName.Substring($src.Length + 1)
        $to = Join-Path $scratch $rel
        $null = New-Item -ItemType Directory -Force (Split-Path $to)
        Copy-Item -LiteralPath $files[$i].FullName -Destination $to
    }
    $text = & $dotnet $dll.FullName --verify --data $scratch 2>&1 | Out-String
    $m = [regex]::Match($text, '(\d+)/(\d+) accounts opened.*?(\d+) failures')
    if ($LASTEXITCODE -eq 0 -and $m.Success -and $m.Groups[3].Value -eq '0') { $ok++; $res = "opens $($m.Groups[1].Value)/$($m.Groups[2].Value)" }
    else { $res = 'FAIL: ' + (($text.Trim() -split "`n") | Select-Object -Skip 1 -First 1).Trim() }
    $next = $files[$k].FullName.Substring($src.Length + 1).Replace('\', '/')
    $rows.Add("| $k | $next | $res |")
    Write-Host "cut $k (next $next): $res"
}
if (Test-Path $scratch) { Remove-Item $scratch -Recurse -Force }

$summary = "$ok of $($picked.Count) cuts open"
Write-Host $summary
if ($Out) {
    $stamp = (Get-Date).ToUniversalTime().ToString('yyyy-MM-dd')
    $md = @(
        "# Crash-point cuts on $sha",
        '',
        "$stamp, harness data from ``Run-DrnLoad.ps1`` on $sha ($($files.Count) files; last $SkipLast skipped). Files ordered by last write time; cuts only between groups of equal write time (file times resolve to about 1 ms, and a cut inside a group is not a real instant). Each cut is a copy holding only the files written before it, cold-opened with the harness's ``--verify``. Made by ``Tools/Ops/Tests/Test-CrashCuts.ps1``.",
        '',
        "Result: **$summary.**",
        '',
        '| k | next file not included | result |',
        '|---:|---|---|'
    ) + $rows
    [IO.File]::WriteAllLines($Out, [string[]]$md, (New-Object Text.UTF8Encoding $false))
    Write-Host "wrote $Out"
}
if ($ok -ne $picked.Count) { exit 1 }
