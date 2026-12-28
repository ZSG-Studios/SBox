# MAIN's first run: only player B joins, with a picture of B's window every second from start to a complete HUD, and the
# times at which health, money, job, wage, needs, hotbar and party appear, held to General 1's limits. Two joins: the first on a fresh server (no party yet), then a
# rejoin after B made a party. Pictures and times go to .data_drn\runs\multiplayer\join\<time>\.
#   powershell -ExecutionPolicy Bypass -File Tools/Multiplayer/Join-B.ps1
. "$PSScriptRoot\Lib.ps1"
. "$PSScriptRoot\State.ps1"
$Mp.Out = "$($Mp.Repo)\.data_drn\runs\multiplayer"
$pause = "$($Mp.Out)\pause"
if (Test-Path -LiteralPath $pause) { "Paused: $pause is there. Delete it to run."; exit 3 }
$lock = Join-Path $env:LOCALAPPDATA 'Temp\drn-build.lock'
try { $null = New-Item -ItemType File -Path $lock -Value 'multiplayer-run' } catch { throw "Another build or test run holds $lock" }
$folder = "$($Mp.Out)\join\$(Get-Date -Format 'MMdd-HHmm')"
try {
    Stop-Session
    Initialize-Run
    $Mp.Stamp = Get-SourceStamp
    New-TestCopy
    # The loading screen's art and the Buildkit folders must be in the copy.
    $want = 'presentation\screenshots\01.png', 'presentation\thumb-square.png', 'presentation\thumb-wide.png', 'presentation\thumb-tall.png',
        'Assets\access', 'Assets\align', 'Assets\blueprint', 'Assets\circuit', 'Assets\safeguard', 'Assets\sign', 'Assets\stack', 'Assets\surface_tool', 'Assets\entity\circuit', 'Assets\turret'
    $gone = @($want | Where-Object { !(Test-Path -LiteralPath "$($Mp.Stage)\$_") })
    if ($gone) { throw "The test copy is missing: $($gone -join ', ')" }
    Use-RunTemp
    # Pay is off until the owner's file turns it on. A payday a day away: the HUD's timer has something to show and no wage lands in a money check.
    Set-ServerData 'salaries.json' '{"IntervalSeconds":86400,"PayAutomatically":true,"Amounts":{"drn.citizen":45}}'
    $Mp.Scenario = 'join-load'
    $Mp.Low = $true
    Start-TestServer
    Start-TestClient B
    $null = Ask B "GameManager.RequestPartyCreate('Crew', new)"
    if (!(Wait-Until { (Ask Server 'GameManager.partyBook.PartyOf(B).Members.pick(''Account'')') -match $Mp.B } 15)) { throw 'B could not make a party.' }
    $Mp.ExpectParty = $true
    $null = Restart-Client B
}
catch { Add-Result 'FAIL' '-' 'join-b stopped' $_.Exception.Message }
finally {
    if ($Mp.Stage -and (Test-Path -LiteralPath $Mp.Stage)) {
        $null = New-Item -ItemType Directory -Force $folder
        Copy-Item "$($Mp.Stage)\shots\series_*", "$($Mp.Stage)\join-times.csv" -Destination $folder -ErrorAction SilentlyContinue
        "Results: $(Save-Results)"
        "Join pictures and times: $folder"
    }
    Stop-Run
    Remove-Item -LiteralPath (Get-SessionFile), $lock -Force -ErrorAction SilentlyContinue
}
if (@($Mp.Results | Where-Object Status -eq 'FAIL').Count) { exit 1 }
