# MAIN: key, mouse and staff checks on a private server with two clients. No OS input and no window focus.
# The windows are shown without taking focus; do not touch them during a run, a real mouse would disturb these steps.
#   powershell -ExecutionPolicy Bypass -File Tools/Multiplayer/Run-Input.ps1            keys, staff, journeys, then staff-actions
#   powershell -ExecutionPolicy Bypass -File Tools/Multiplayer/Run-Input.ps1 -Only keys -Keep
# The STAGED copy (under .data_drn) accepts the two test accounts as staff SteamIDs. The repository is not changed.
param([string[]]$Only = @('keys', 'staff', 'journeys', 'staff-actions'), [switch]$Keep)

. "$PSScriptRoot\Lib.ps1"
. "$PSScriptRoot\State.ps1"
. "$PSScriptRoot\Input\Drive.ps1"
$Only = $Only -split ',' | ForEach-Object { $_.Trim() }

# Not $env:TEMP: a shell can be left pointing it into .data_drn, and a held lock would be missed.
$lock = Join-Path $env:LOCALAPPDATA 'Temp\drn-build.lock'
try { $null = New-Item -ItemType File -Path $lock -Value 'multiplayer-run' } catch { throw "Another build or test run holds $lock" }
try { Stop-Session; Initialize-Run } catch { Remove-Item -LiteralPath $lock -Force; throw }
try {
    New-TestCopy
    Use-RunTemp
    $roles = "$($Mp.Stage)\Code\Roleplay\Configuration\ModerationRoles.Server.cs"
    $old = 'if ( account <= IndividualBase || account > IndividualBase + uint.MaxValue )'
    $new = "if ( (account <= IndividualBase || account > IndividualBase + uint.MaxValue) && account != $($Mp.A)L && account != $($Mp.B)L )"
    $text = [IO.File]::ReadAllText($roles)
    if (!$text.Contains($old)) { throw 'The SteamID check changed. Update Run-Input.ps1.' }
    [IO.File]::WriteAllText($roles, $text.Replace($old, $new))
    Set-ServerData 'settings.json' '{"StartingBalance":20000}'
    Start-TestServer
    Start-TestClient A
    Start-TestClient B
    foreach ($name in $Only) {
        $Mp.Scenario = $name
        Write-Host "`n== $name"
        try { . "$PSScriptRoot\Input\$name.ps1" }
        catch { Add-Result 'FAIL' '-' 'scenario stopped' $_.Exception.Message }
        foreach ($who in 'Server', 'A', 'B') { if ($Mp.Procs[$who].HasExited) { throw "$who exited during $name." } }
    }
} finally {
    "Results: $(Save-Results)"
    if (!$Keep) { Stop-Run }
    elseif ($Mp.Procs.Count) {
        Copy-Shots
        # This stage differs from the repository, so Run.ps1 -Reuse must never match it: it only closes these.
        $Mp.Stamp = 'input'; $Mp.Baseline = @{}; Save-Session
    }
    Remove-Item -LiteralPath $lock -Force -ErrorAction SilentlyContinue
}
