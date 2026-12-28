# MAIN: starts a private dedicated server and two clients on this PC for the user to try by hand, and leaves them up.
# No scenarios run. Both windows are shown without taking focus; the user clicks into the one to play.
#   powershell -ExecutionPolicy Bypass -File Tools/Multiplayer/Start-Tester.ps1          start and leave up
#   powershell -ExecutionPolicy Bypass -File Tools/Multiplayer/Start-Tester.ps1 -Low     smaller textures, if memory is short
#   powershell -ExecutionPolicy Bypass -File Tools/Multiplayer/Start-Tester.ps1 -Stop    close all three and delete the copy
# A is staff (Owner) on this server only; B is an ordinary player. Only the staged copy under .data_drn is changed for
# that. Run.ps1 and Run-Input.ps1 close a tester that is still up, so finish with it before starting a test run.
param([switch]$Stop, [switch]$Low, [int]$Width = 1280, [int]$Height = 720)

. "$PSScriptRoot\Lib.ps1"
. "$PSScriptRoot\State.ps1"
$Mp.Out = "$($Mp.Repo)\.data_drn\runs\multiplayer"

if ($Stop) {
    $session = Read-Session
    if (!$session -or $session.Stamp -ne 'tester') { 'No tester is recorded as running.'; return }
    Initialize-Run $session.Run
    foreach ($a in @(Get-SessionProcesses $session)) { $Mp.Procs[$a.Who] = $a.Process }
    Stop-Run
    Remove-Item -LiteralPath (Get-SessionFile) -Force
    return
}

$Mp.Low = [bool]$Low; $Mp.Width = $Width; $Mp.Height = $Height
$lock = Join-Path $env:LOCALAPPDATA 'Temp\drn-build.lock'
try { $null = New-Item -ItemType File -Path $lock -Value 'multiplayer-tester' } catch { throw "Another build or test run holds $lock" }
$up = $false
try {
    Stop-Session
    Initialize-Run
    New-TestCopy
    Use-RunTemp
    $roles = "$($Mp.Stage)\Code\Roleplay\Configuration\ModerationRoles.Server.cs"
    $old = 'if ( account <= IndividualBase || account > IndividualBase + uint.MaxValue )'
    $new = "if ( (account <= IndividualBase || account > IndividualBase + uint.MaxValue) && account != $($Mp.A)L && account != $($Mp.B)L )"
    $text = [IO.File]::ReadAllText($roles)
    if (!$text.Contains($old)) { throw 'The SteamID check changed. Update Start-Tester.ps1 and Run-Input.ps1.' }
    [IO.File]::WriteAllText($roles, $text.Replace($old, $new))
    Set-ServerData 'settings.json' '{"StartingBalance":20000}'
    Start-TestServer
    Start-TestClient A
    Start-TestClient B
    $null = Send-Console Server "rp_staff_assign $($Mp.A) owner"
    $Mp.Stamp = 'tester'; $Mp.Baseline = @{}
    Save-Session
    $up = $true
    'Tester is up: A on the left (staff), B beside it. Close it with -Stop.'
} finally {
    if (!$up -and $Mp.Stage) { Stop-Run }
    Remove-Item -LiteralPath $lock -Force -ErrorAction SilentlyContinue
}
