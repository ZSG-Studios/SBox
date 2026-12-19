<#
.SYNOPSIS
    Run the DarkRP Next performance probe in an editor turn and save the results as evidence.

.DESCRIPTION
    For the editor-lock holder only (CLAUDE.md "Safety"): after PreReport, Tools/EditorSnapshot.ps1 and
    Tools/EditorSnapshot.ps1 -Role <role> -Launch, with the editor on the snapshot, run this. It drives the editor
    through sbox-cli --connect <our pid> only (no window focus, no input): rp_dev_session 1, play_start, optional rp_dev_viewport,
    then DrnPerfProbe.cs via run_csharp. The probe runs in the background in the editor and writes
    %TEMP%/drn-ops/perf/perf-result.json; this script waits for it, copies it to -Out as
    perf-<commit>-<UTC time>.json, prints a summary against the budgets, and stops play.
    Tool names and arguments are checked with describe/search output if a call fails; see Docs/Operations/Performance.md.

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Ops/Perf/Invoke-DrnPerf.ps1 -Role ops -EditorPid <pid from EditorSnapshot -Launch>
#>
param(
    [string]$Role = 'ops',
    [string]$Out,
    [int]$Idle = 600,
    [int]$Menu = 600,
    [int]$Cycles = 10,
    [string]$Viewport,
    [string]$Project = (Join-Path $env:TEMP 'drn-editor-snapshot\shared'),
    [string]$Cli = 'C:/Program Files (x86)/Steam/steamapps/common/sbox/bin/managed/sbox-cli.exe',
    [int]$TimeoutMinutes = 15,
    # The pid EditorSnapshot.ps1 -Launch printed. Required: the user's own editors may run alongside, and sbox-cli must
    # never reach them (a bare --call picks any editor).
    [int]$EditorPid
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path (Split-Path (Split-Path $PSScriptRoot))
if (-not $Out) { $Out = Join-Path $repo 'Docs/Team/evidence/ops' }
$lock = Join-Path (Split-Path $repo) '.drn-editor.lock'
if (-not (Test-Path -LiteralPath $lock) -or ((Get-Content -LiteralPath $lock -Raw) -replace '[^A-Za-z]', '').ToLowerInvariant() -notlike "*$Role*") {
    Write-Output "PERF FAILED: the editor lock is not held by '$Role'."; exit 1
}
if (-not $EditorPid) { Write-Output 'PERF FAILED: pass -EditorPid <the pid EditorSnapshot.ps1 -Launch printed>.'; exit 1 }
$editor = Get-CimInstance Win32_Process -Filter "ProcessId=$EditorPid" -ErrorAction SilentlyContinue
$snapshotRoot = (Split-Path $Project).TrimEnd('\')
if (-not $editor -or $editor.Name -ne 'sbox-dev.exe' -or "$($editor.CommandLine)" -notlike "*$snapshotRoot*") {
    Write-Output "PERF FAILED: pid $EditorPid is not a sbox-dev running the DarkRP Next snapshot ($snapshotRoot). Never drive another editor."; exit 1
}
$perfDir = Join-Path $env:TEMP 'drn-ops\perf'
$null = New-Item -ItemType Directory -Force -Path $perfDir
[IO.File]::WriteAllLines((Join-Path $perfDir 'perf-settings.txt'), [string[]]@("warm=120", "idle=$Idle", "menu=$Menu", "cycles=$Cycles"))

function Invoke-Cli([string]$Tool, [string]$Json) {
    # Windows PowerShell 5.1 strips bare double quotes from native arguments: escape them.
    Push-Location $Project
    try {
        $arg = $Json.Replace('"', '\"')
        $text = & $Cli --connect $EditorPid --call $Tool $arg 2>&1 | Out-String
        return [pscustomobject]@{ Code = $LASTEXITCODE; Text = $text.Trim() }
    } finally { Pop-Location }
}
function Invoke-Csharp([string]$Code) {
    $f = Join-Path $perfDir ("cmd-" + [guid]::NewGuid().ToString('N').Substring(0, 6) + '.cs')
    [IO.File]::WriteAllText($f, $Code, (New-Object Text.UTF8Encoding $false))
    return Invoke-Cli 'run_csharp' ('{"path":"' + $f.Replace('\', '/') + '"}')
}
function Invoke-Console([string]$Command) {
    $r = Invoke-Csharp "ConsoleSystem.Run( `"$Command`" ); return `"ran: $Command`";"
    Write-Output "  console: $Command -> $($r.Text)"
}

$status = Invoke-Cli 'editor_status' '{}'
if ($status.Code -ne 0) { Write-Output "PERF FAILED: no editor on $Project ($($status.Text))"; exit 1 }
Write-Output "Editor: $($status.Text.Split("`n")[0..6] -join ' ')"
$commit = (& git -C $repo rev-parse --short HEAD).Trim()

Invoke-Console 'rp_dev_session 1'
$play = Invoke-Cli 'play_start' '{}'
Write-Output "play_start: $($play.Text)"
$deadline = (Get-Date).AddMinutes(3)
do {
    Start-Sleep -Seconds 3
    $p = Invoke-Csharp 'return Game.IsPlaying && Connection.Local != null && Connection.Local.IsActive ? "ready" : "waiting";'
} while ($p.Text -notmatch 'ready' -and (Get-Date) -lt $deadline)
if ($p.Text -notmatch 'ready') { Write-Output "PERF FAILED: play did not become ready ($($p.Text))"; exit 1 }
Start-Sleep -Seconds 5   # let the HUD mount and the first requests settle
if ($Viewport) { Invoke-Console "rp_dev_viewport $Viewport" }

$probe = Invoke-Cli 'run_csharp' ('{"path":"' + (Join-Path $PSScriptRoot 'DrnPerfProbe.cs').Replace('\', '/') + '"}')
Write-Output "probe: $($probe.Text)"
if ($probe.Code -ne 0) { Write-Output 'PERF FAILED: probe did not start.'; exit 1 }

$result = Join-Path $perfDir 'perf-result.json'
$err = Join-Path $perfDir 'perf-error.txt'
$deadline = (Get-Date).AddMinutes($TimeoutMinutes)
$last = ''
while ((Get-Date) -lt $deadline -and -not (Test-Path $result) -and -not (Test-Path $err)) {
    Start-Sleep -Seconds 5
    $s = Join-Path $perfDir 'perf-status.txt'
    if (Test-Path $s) { $now = Get-Content $s -Raw; if ($now -ne $last) { Write-Output "  status: $now"; $last = $now } }
}
if ($Viewport) { Invoke-Console 'rp_dev_viewport 0' }
$stop = Invoke-Cli 'play_stop' '{}'
Write-Output "play_stop: $($stop.Text)"
if (Test-Path $err) { Write-Output "PERF FAILED in the probe:"; Get-Content $err | Select-Object -First 20; exit 1 }
if (-not (Test-Path $result)) { Write-Output 'PERF FAILED: no result before the timeout.'; exit 1 }

$null = New-Item -ItemType Directory -Force -Path $Out
$name = "perf-$commit-$([DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss')).json"
Copy-Item $result (Join-Path $Out $name)
Write-Output "Saved $name"
& (Join-Path $PSScriptRoot 'Show-DrnPerf.ps1') -Result (Join-Path $Out $name)
exit 0
