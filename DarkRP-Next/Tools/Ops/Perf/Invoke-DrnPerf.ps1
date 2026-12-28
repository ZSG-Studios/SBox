<#
.SYNOPSIS
    Run the DarkRP Next performance probe in an editor turn and save the results as evidence.

.DESCRIPTION
    For whoever holds the editor (MAIN). Open this checkout's project in the master editor, then run this with that
    editor's pid. It drives the editor through sbox-cli --connect <pid> only (no window focus, no input):
    rp_dev_session 1, play_start, optional -Viewport, then DrnPerfProbe.cs via run_csharp. The probe runs in the
    background in the editor and writes .data_drn/runs/ops/perf/perf-result.json; this script waits for it, copies it to
    -Out as perf-<commit>-<UTC time>.json, prints a summary against the budgets, and stops play.
    The commit in the name is HEAD: uncommitted work in the checkout is measured too, so note it with the result.

.EXAMPLE
    powershell -NoProfile -ExecutionPolicy Bypass -File Tools/Ops/Perf/Invoke-DrnPerf.ps1 -EditorPid <editor pid>
#>
param(
    [string]$Out,
    [int]$Idle = 600,
    [int]$Menu = 600,
    [int]$Cycles = 10,
    [string]$Viewport,
    # The folder of the project the editor has open. Default: this checkout.
    [string]$Project,
    # Default: the local master build. A Steam engine is refused.
    [string]$SboxDir,
    [int]$TimeoutMinutes = 15,
    # The editor to drive. Required: the user's own editors may run alongside, and sbox-cli must never reach them
    # (a bare --call picks any editor).
    [int]$EditorPid
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path (Split-Path (Split-Path $PSScriptRoot))
. (Join-Path $repo 'Tools\Release\ReleaseRules.ps1')
$SboxDir = Resolve-ReleaseEngine $SboxDir
$Cli = "$SboxDir/bin/managed/sbox-cli.exe"
if (-not $Out) { $Out = Join-Path $repo 'Docs/Team/evidence/ops' }
if (-not $Project) { $Project = $repo }
$Project = (Resolve-Path -LiteralPath $Project).Path.TrimEnd('\')
if (-not $EditorPid) { Write-Output 'PERF FAILED: pass -EditorPid <pid of the editor that has this project open>.'; exit 1 }
$editor = Get-CimInstance Win32_Process -Filter "ProcessId=$EditorPid" -ErrorAction SilentlyContinue
$commandLine = "$($editor.CommandLine)".Replace('/', '\')
if (-not $editor -or $editor.Name -ne 'sbox-dev.exe' -or $commandLine.IndexOf("$Project\", [StringComparison]::OrdinalIgnoreCase) -lt 0) {
    Write-Output "PERF FAILED: pid $EditorPid is not a sbox-dev started on $Project (start it with -project <its .sbproj>). Never drive another editor."; exit 1
}
$perfDir = [IO.Path]::GetFullPath("$PSScriptRoot\..\..\..\.data_drn\runs\ops\perf")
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
# The editor's own game view at a real size; "0" puts back the size the user chose in the view's size menu.
function Set-View([string]$Size) {
    $w, $h = $Size -split ' '
    $code = if ([int]$w -gt 0) { "Editor.SceneViewWidget.Current.SetForceResolution( new Vector2( $w, $h ) ); return `"view $w x $h`";" }
    else { 'var v = Editor.SceneViewWidget.Current; switch ( Sandbox.Internal.GlobalToolsNamespace.ProjectCookie.Get( "EditorDisplayMode", "Free Size" ) ) { case "16:9 Aspect": v.SetForceAspect( 16f / 9f ); break; case "21:9 Aspect": v.SetForceAspect( 21f / 9f ); break; case "32:9 Aspect": v.SetForceAspect( 32f / 9f ); break; case "4:3 Aspect": v.SetForceAspect( 4f / 3f ); break; case "9:16 Aspect": v.SetForceAspect( 9f / 16f ); break; case "Steam Deck": v.SetForceResolution( new Vector2( 1280, 800 ) ); break; case "720p": v.SetForceResolution( new Vector2( 1280, 720 ) ); break; case "1080p": v.SetForceResolution( new Vector2( 1920, 1080 ) ); break; default: v.SetFreeSize(); break; } return "view restored";' }
    $r = Invoke-Csharp $code
    Write-Output "  view: $Size -> $($r.Text)"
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
if ($Viewport) { Set-View $Viewport }

$probeCopy = Join-Path $perfDir 'DrnPerfProbe.cs'
[IO.File]::WriteAllText($probeCopy, [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'DrnPerfProbe.cs')).Replace('__PERF_DIR__', $perfDir))
$probe = Invoke-Cli 'run_csharp' ('{"path":"' + $probeCopy.Replace('\', '/') + '"}')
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
if ($Viewport) { Set-View '0' }
$stop = Invoke-Cli 'play_stop' '{}'
Write-Output "play_stop: $($stop.Text)"
if (Test-Path $err) { Write-Output "PERF FAILED in the probe:"; Get-Content $err | Select-Object -First 20; exit 1 }
if (-not (Test-Path $result)) { Write-Output 'PERF FAILED: no result before the timeout.'; exit 1 }

$null = New-Item -ItemType Directory -Force -Path $Out
$name = "perf-$commit-$([DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss')).json"
Copy-Item $result (Join-Path $Out $name)
Write-Output "Saved $name"
& (Join-Path $PSScriptRoot 'Show-DrnPerf.ps1') -Result (Join-Path $Out $name)
exit $LASTEXITCODE
