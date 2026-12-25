# MAIN: runs the two-player scenarios against a private server and two clients on this PC. The client windows are
# shown side by side without taking focus (do not click into them during a run).
#   powershell -ExecutionPolicy Bypass -File Tools/Multiplayer/Run.ps1                     every scenario
#   powershell -ExecutionPolicy Bypass -File Tools/Multiplayer/Run.ps1 -Only join,money    some of them
#   powershell -ExecutionPolicy Bypass -File Tools/Multiplayer/Run.ps1 -Failed             those that did not pass last time
#   powershell -ExecutionPolicy Bypass -File Tools/Multiplayer/Run.ps1 -Keep               leave the server and clients up afterwards
#   powershell -ExecutionPolicy Bypass -File Tools/Multiplayer/Run.ps1 -Failed -Reuse      again, on the server and clients left up
#   powershell -ExecutionPolicy Bypass -File Tools/Multiplayer/Run.ps1 -Lag 150 -Loss 2    over a bad connection
#   powershell -ExecutionPolicy Bypass -File Tools/Multiplayer/Run.ps1 -Full               without the memory savings
#   powershell -ExecutionPolicy Bypass -File Tools/Multiplayer/Run.ps1 -CapGB 7.5          limit the physical memory held
#   powershell -ExecutionPolicy Bypass -File Tools/Multiplayer/Run.ps1 -Failed -Plan       list what would run, start nothing
# With under 11 GB free the limit is 7.5 GB by itself; -CapGB 0 turns it off.
# -Reuse implies -Keep. It starts afresh if the kept processes are gone or the project changed since it was copied.
# Client B runs only while a scenario still to come uses it, so -Only loadouts,release needs one client.
# Close the editor first: two clients and a server need the memory. Results go to .data_drn\runs\multiplayer\results\
# (results.md), with each run's results.md also kept in ..\history. The copy of the game is deleted when the run ends.
param([string[]]$Only, [switch]$Failed, [switch]$Keep, [switch]$Reuse, [switch]$Full, [double]$CapGB = -1, [int]$Lag = 0,
    [int]$Loss = 0, [switch]$Plan, [switch]$Open, [string]$Files, [switch]$JoinPictures, [switch]$Turret)

. "$PSScriptRoot\Lib.ps1"
. "$PSScriptRoot\State.ps1"
$Mp.Out = "$($Mp.Repo)\.data_drn\runs\multiplayer"
# -Open: only the steps that have not passed yet (Open\*.ps1), in one server session.
$OpenSteps = [bool]$Open
$runList = Get-ChildItem "$PSScriptRoot\$(if ($Open) { 'Open' } else { 'Scenarios' })\*.ps1" | Sort-Object Name
if ($Only) {
    # -File passes "a,b" as one string.
    $want = $Only -split ',' | ForEach-Object { $_.Trim() }
    $runList = $runList | Where-Object { $want -contains ($_.BaseName -replace '^\d+-', '') }
    if (!$runList) { throw "No scenario called: $($want -join ', ')" }
}
# -Files "Scenarios\20-money,Open\75-return": exactly these steps, in this order.
if ($Files) { $runList = $Files -split "," | ForEach-Object { Get-Item -LiteralPath "$PSScriptRoot\$($_.Trim()).ps1" -ErrorAction Stop } }
$runStatus = Read-Status
if ($Failed) {
    if (!$runStatus.Count) { throw "No earlier run is recorded in $(Get-StatusFile)." }
    $runList = $runList | Where-Object { $runStatus.Contains($_.BaseName) -and $runStatus[$_.BaseName] -ne 'PASS' }
    if (!$runList) { 'Nothing failed in the recorded runs.'; return }
}
$runList = @($runList)
if ($Plan) { $runList | ForEach-Object { "$($_.BaseName)  $((Get-Setups $_.FullName) -join ', ')" }; "$($runList.Count) scenarios"; return }
if ($Reuse) { $Keep = $true }
if (Get-Process sbox-dev -ErrorAction SilentlyContinue) { Write-Warning 'An editor is open. Close it if memory is short.' }

$Mp.Low = !$Full
$Mp.CapAsked = $CapGB -ge 0
if ($CapGB -lt 0) { $CapGB = if ($Mp.Low -and (Get-FreeGB) -lt 11) { 7.5 } else { 0 } }
$Mp.CapGB = $CapGB
if ($CapGB) { "Server and clients are limited to $CapGB GB of physical memory between them. Expect a slower run." }
$Mp.Lag = $Lag; $Mp.Loss = $Loss
$Mp.JoinPictures = [bool]$JoinPictures   # a picture of B's first join every second
$Mp.SetupFails = @{}; $Mp.Deaths = 0; $Mp.NominationFault = $false
# Not $env:TEMP: a shell can be left pointing it into .data_drn, and a held lock would be missed.
$pause = Join-Path $PSScriptRoot '..\..\.data_drn\runs\multiplayer\pause'
if (Test-Path -LiteralPath $pause) { "Paused: $pause is there. Delete it to run."; exit 3 }
$lock = Join-Path $env:LOCALAPPDATA 'Temp\drn-build.lock'
try { $null = New-Item -ItemType File -Path $lock -Value 'multiplayer-run' } catch { throw "Another build or test run holds $lock" }
$runClock = [Diagnostics.Stopwatch]::StartNew()
$runTimes = New-Object System.Collections.Generic.List[string]
try {
    if ($Reuse -and (Resume-Session)) { Use-RunTemp }
    else {
        Stop-Session
        Initialize-Run
        $Mp.Stamp = Get-SourceStamp
        New-TestCopy
        # -Turret: player A holds the admin permission, in the copy only (never the engine's users.json).
        if ($Turret) { Set-TestAdmin }
        Use-RunTemp
        # One courier seat, so two players can race for it (scenario jobs).
        Set-ServerData 'builtin-jobs.json' '{"CourierLimit":1}'
        # Short timers and the settings the government, election and mail scenarios need. Loadouts for the courier job.
        Set-ServerData 'settings.json' '{"VoteDurationSeconds":20,"StartingBalance":20000}'
        Set-ServerData 'election-policy.json' '{"NominationSeconds":20,"TermSeconds":900,"MinimumCandidates":2,"MinimumElectorate":2}'
        Set-ServerData 'government.json' '{"LockdownLocksCityDoors":true,"LockdownBlocksSpawning":true}'
        Set-ServerData 'communication.json' '{"LetterMinutes":0}'
        Set-ServerData 'roleplay-chat.json' '{"ProximityRange":600,"WhisperRange":120}'
        Set-ServerData 'job-loadouts.json' '{"drn.courier":["weapons/colt1911/colt1911.prefab"]}'
        # Pay is off until the owner's file turns it on. A payday a day away: the HUD's timer has something to show and no wage lands in a money check.
        Set-ServerData 'salaries.json' '{"IntervalSeconds":86400,"PayAutomatically":true,"Amounts":{"drn.citizen":45}}'
        Save-Baseline
        Start-TestServer
        Start-TestClient A
    }
    # A reused stage still holds the last run's pictures.
    Remove-Item -LiteralPath "$($Mp.Stage)\shots" -Recurse -Force -ErrorAction SilentlyContinue
    foreach ($runFile in $runList) { $runStatus[$runFile.BaseName] = 'NOTRUN' }
    Write-Status $runStatus
    $runNeedsB = @($runList | ForEach-Object { (Test-NeedsB $_.FullName) -or [bool](@(Get-Setups $_.FullName) -match '^(mayor|police|party|mail)$') })
    $runNoB = ''
    $runDirty = $false
    # Scenarios are dot-sourced into this scope, so the counter needs a name none of them reuses.
    for ($runIndex = 0; $runIndex -lt $runList.Count; $runIndex++) {
        $runFile = $runList[$runIndex]
        Assert-Commit
        $Mp.Scenario = $runFile.BaseName -replace '^\d+-', ''
        $runName = $runFile.BaseName   # a scenario may reuse $runFile's own names, never a run* one
        Write-Host "`n== $($Mp.Scenario)  ($($runIndex + 1)/$($runList.Count), $([int]$runClock.Elapsed.TotalMinutes) min)"
        $runFrom = $Mp.Results.Count
        $runStarted = $runClock.Elapsed.TotalSeconds
        if ($runNeedsB[$runIndex] -and $runNoB) { Add-Result 'SKIP' (Get-Rows $runFile.FullName) 'not run: client B did not start' $runNoB }
        else {
            if ($runNeedsB[$runIndex] -and !$Mp.Procs['B']) {
                # A failure here costs only the scenarios that need B.
                try {
                    if ($Mp.Low) { Compress-Run }
                    Start-TestClient B
                } catch {
                    $runNoB = $_.Exception.Message
                    Add-Result 'FAIL' '-' 'client B did not start' $runNoB
                    if ($Mp.Procs['B']) { Stop-Instance B; $Mp.Procs.Remove('B') }
                }
            }
            elseif ($Mp.Procs['B'] -and !$Keep -and $runNeedsB[$runIndex..($runList.Count - 1)] -notcontains $true) {
                Stop-Instance B
                $Mp.Procs.Remove('B')
            }
            if (!($runNeedsB[$runIndex] -and $runNoB)) {
                try {
                    $runSetups = Get-Setups $runFile.FullName
                    Reset-State $runSetups $runDirty
                    $runDirty = $false
                    Invoke-Setups $runSetups
                    . $runFile.FullName
                }
                catch {
                    if ($_.Exception.Message -like 'SKIP:*') { Add-Result 'SKIP' (Get-Rows $runFile.FullName) 'rest of the scenario not run' $_.Exception.Message.Substring(6) }
                    else { $runDirty = $true; Add-Result 'FAIL' '-' "scenario stopped" $_.Exception.Message }
                }
            } else { Add-Result 'SKIP' (Get-Rows $runFile.FullName) 'not run: client B did not start' $runNoB }
        }
        $runStatus[$runName] = Get-Outcome $runFrom
        Write-Status $runStatus
        $runTimes.Add("$runName,$([int]($runClock.Elapsed.TotalSeconds - $runStarted))")
        # Nothing after a scenario may end the run unless the game cannot be brought back.
        try { Add-Memory $Mp.Scenario } catch { Write-Warning "No memory sample: $($_.Exception.Message)" }
        try { Repair-Processes }
        catch {
            Add-Result 'FAIL' '-' 'restarting a process failed; trying once more' $_.Exception.Message
            Repair-Processes
        }
    }
} finally {
    if ($Lag -or $Loss) { Add-Result SEE - "network" "simulated $Lag ms each way and $Loss% loss" }
    if ($Mp.Stage -and (Test-Path -LiteralPath $Mp.Stage)) {
        [IO.File]::WriteAllLines("$($Mp.Stage)\times.csv", [string[]](@('scenario,seconds') + $runTimes))
        "Results: $(Save-Results)"
    }
    "Run time: $([int]$runClock.Elapsed.TotalMinutes) min."
    if (!$Keep) { Stop-Run; Remove-Item -LiteralPath (Get-SessionFile) -Force -ErrorAction SilentlyContinue }
    elseif ($Mp.Procs.Count) { Copy-Shots; Save-Session; 'Left up. Run again with -Reuse (and -Failed) to skip the start.' }
    Remove-Item -LiteralPath $lock -Force -ErrorAction SilentlyContinue
}
# The caller learns of a failed check, a bad picture or a client that did not join.
if (@($Mp.Results | Where-Object Status -eq 'FAIL').Count) { exit 1 }
