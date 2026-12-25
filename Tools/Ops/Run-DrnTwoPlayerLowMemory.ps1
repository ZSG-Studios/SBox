<#
.SYNOPSIS
  Plans, and with -Start runs, the two-player test on a PC with less than 12.5 GB free.

.DESCRIPTION
  Without -Start it only reads free memory and running processes and prints what it would do: it starts nothing.
  With -Start it runs Tools/Multiplayer/Run.ps1 with the physical memory limit that fits the free memory now.
  For MAIN only, like Run.ps1.

  The limit is the whole saving here. Run.ps1 already uses a small window, small textures, an earlier heap
  collection, and starts client B only when a scenario needs it (its README, "Memory").

.EXAMPLE
  powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Ops/Run-DrnTwoPlayerLowMemory.ps1
  powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Ops/Run-DrnTwoPlayerLowMemory.ps1 -Start -Only join,money
#>
param(
    [string[]]$Only,
    [switch]$Start,
    # Plan for this much free memory instead of the measured figure. Not with -Start.
    [double]$FreeGB = -1
)
$ErrorActionPreference = 'Stop'
$run = Join-Path $PSScriptRoot '..\Multiplayer\Run.ps1'
if (-not (Test-Path -LiteralPath $run)) { throw "Missing $run" }
if ($Start -and $FreeGB -ge 0) { throw '-FreeGB is for planning only.' }

$free = if ($FreeGB -ge 0) { $FreeGB } else { (Get-CimInstance Win32_OperatingSystem).FreePhysicalMemory / 1MB }
$editors = @(Get-Process sbox-dev -ErrorAction SilentlyContinue)
$others = @(Get-Process sbox, sbox-server -ErrorAction SilentlyContinue)
$editorGB = 0; foreach ($p in $editors) { $editorGB += $p.WorkingSet64 / 1GB }

# 12.5 GB: what the run needed without the savings. Under it, hold the server and clients to a limit that leaves the
# 3 GB Run.ps1 wants free before it starts client B (the server and A hold 63% of the limit by then). 7.5 GB is the
# most the limit needs to be; under 5 GB a client is unlikely to load in its share.
$cap = 0.0
if ($free -lt 12.5) { $cap = [math]::Floor([math]::Min(7.5, ($free - 3) / 0.63) * 10) / 10 }
$enough = $free -ge 12.5 -or $cap -ge 5

"Free memory: {0:n1} GB" -f $free
if ($editors.Count) { "An editor is open and holds {0:n1} GB. Closing it is the largest saving (never close one you did not open)." -f $editorGB }
if ($others.Count) { "A server or game client is already running (pid $($others.Id -join ', ')). Wait for that run to end." }
if (-not $enough) { "Not enough: {0:n1} GB free is needed for the smallest limit (5 GB)." -f (3 + 5 * 0.63) }
elseif ($cap) { "Plan: limit the server and clients to $cap GB of physical memory between them. Slower; the rest is paged out." }
else { 'Plan: no limit needed.' }

$argsFor = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', $run, '-CapGB', $cap.ToString([Globalization.CultureInfo]::InvariantCulture))
if ($Only) { $argsFor += '-Only', (($Only -split ',' | ForEach-Object { $_.Trim() }) -join ',') }
if ($enough) { "Command: Tools/Multiplayer/Run.ps1 -CapGB $($argsFor[6])$(if ($Only) { " -Only $($argsFor[8])" })" }
if (-not $Only -and $cap) { 'Start with -Only join,money and read the memory table in results.md before the full run.' }
'With no second client at all: -Only loadouts,not-scripted,release.'

if (-not $Start) { if ($enough -and -not $others.Count) { exit 0 } else { exit 1 } }
if (-not $enough -or $others.Count) { exit 1 }
& powershell.exe @argsFor
exit $LASTEXITCODE
