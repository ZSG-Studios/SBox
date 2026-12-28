# Scenario isolation for Run.ps1: state reset between scenarios, shared setups that skip (not fail) their dependants,
# election helpers, session reuse between runs and per-scenario status for -Failed. Dot-source after Lib.ps1.

# A scenario names what it needs in a header line: "# Setup: police, flat". Known: mayor (A), police (B on duty, needs
# mayor), flat (A owns downtown.single187), party (A and B), store (A owns downtown.general_2), mail (A has B's
# 'private-1'), nooffice (nobody holds office and no ballot is open).
function Get-Header([string]$file, [string]$name) {
    $line = Get-Content -LiteralPath $file -Encoding UTF8 -TotalCount 12 | Where-Object { $_ -match "^# $($name):" } | Select-Object -First 1
    if ($line) { ($line -replace "^# $($name):", '') }
}
function Get-Setups([string]$file) { @((Get-Header $file 'Setup') -split ',' | ForEach-Object { $_.Trim() } | Where-Object { $_ }) }
function Get-Rows([string]$file) {
    $ids = @([regex]::Matches("$(Get-Header $file 'Rows')", '\b[A-Z][A-Z0-9]?-\d+\b') | ForEach-Object Value)
    if ($ids) { $ids -join ',' } else { '-' }
}

# Ends the current scenario without failing anything more: what follows depends on something that did not happen.
function Skip-Rest([string]$why) { throw "SKIP: $why" }
# Check, then stop the scenario if it failed.
function Require([string]$rows, [string]$name, $condition, [string]$detail = '') {
    Check $rows $name $condition $detail
    if (!$condition) { Skip-Rest "the step '$name' failed" }
}
# Like Expect, but asks again until the answer matches. Only for a pattern that cannot match before the action.
function Expect-Soon([string]$rows, [string]$name, [scriptblock]$answer, [string]$pattern, [int]$seconds = 15) {
    $script:soon = ''
    $null = Wait-Until { $script:soon = & $answer; $script:soon -match $pattern -and $script:soon -notmatch '^ERR:' } $seconds
    Expect $rows $name $script:soon $pattern
}

# ---------------------------------------------------------------- elections

$script:Guid36 = '^(?!0{8}-)[0-9a-f]{8}-[0-9a-f-]{27}$'

# Opens nominations, has A and B stand (confirmed on the server, asked again if a request was lost) and returns the
# ballot id, or '' with the reason in $Mp.ElectionNote.
function Open-Ballot {
    $Mp.ElectionNote = ''
    $null = Wait-Ask Server 'GameManager.Current.electionReserved' '^False$' 45   # an earlier ballot still closing
    $null = Send-Console Server 'rp_election_open'
    if ((Wait-Ask Server 'GameManager.Current.electionReserved' '^True$' 6) -ne 'True') {
        $Mp.ElectionNote = 'nominations did not open (see the server log)'; return ''
    }
    $window = Ask Server 'GameManager.Current.nominationId'
    $count = 0
    foreach ($who in 'A', 'B') {
        $null = Wait-Ask $who 'GameManager.Current.nominationId' "^$window`$" 4
        $count++
        foreach ($try in 1..3) {
            $had = Ask $who 'GameManager.Current.nominationId'
            $null = Ask $who 'GameManager.StandForElection()'
            if ((Wait-Ask Server 'GameManager.Current.candidates.count' "^$count`$" 3) -eq "$count") { break }
            if ($try -gt 1) { continue }
            # Asking again gets round a client that never got the nomination window, which would be a game fault. The
            # first answer is kept and fails once per run, so the retry cannot hide it.
            $said = "window on the server $window, on $who $had; reply: $(Ask $who "GameManager.Current.privateReplies.entries.pick('Text')")"
            if (!$Mp.NominationFault) { $Mp.NominationFault = $true; Add-Result 'FAIL' 'P-19' "$who's first nomination is not accepted" $said }
        }
        if ((Ask Server 'GameManager.Current.candidates.count') -ne "$count") {
            $Mp.ElectionNote = "$who was not nominated after 3 requests; $said"
            return ''
        }
    }
    $ballot = Wait-Ask Server 'GameManager.poll.Id' $script:Guid36 35
    if ($ballot -notmatch $script:Guid36) { $Mp.ElectionNote = 'no ballot opened after two nominations'; return '' }
    $ballot
}
function Send-Votes([string]$ballot) {
    $code = $ballot -replace '-', ''
    foreach ($who in 'A', 'B') { $null = Ask $who "GameManager.Vote('$code', 1)"; Start-Sleep 1 }
}

# ---------------------------------------------------------------- shared setups

function Use-Mayor {
    if ((Ask Server 'GameManager.officeHolder') -eq $Mp.A) { return }
    Clear-Office
    $ballot = Open-Ballot
    if (!$ballot) { throw $Mp.ElectionNote }
    Send-Votes $ballot
    if ((Wait-Ask Server 'GameManager.officeHolder' "^$($Mp.A)`$" 35) -ne $Mp.A) { throw 'A did not win the election' }
}
function Use-Police {
    Use-Mayor
    if ((Ask Server 'GameManager.Current.IsPoliceOnDuty(conn(B))') -eq 'True') { return }
    $null = Ask A "GameManager.RequestCityAppoint('drn.police', B, new)"
    Start-Sleep 2
    $null = Ask Server "Businesses.SetSite('drn.police', player(B).WorldPosition)"
    $null = Send-Console B 'rp_business_duty drn.police on'
    if ((Wait-Ask Server 'GameManager.Current.IsPoliceOnDuty(conn(B))' '^True$' 12) -ne 'True') { throw 'B did not go on police duty' }
}
function Use-Flat {
    $owner = "find(DowntownDoor,'downtown.single187').first.component('DrnPropertyDoorStatus').OwnerSteamId"
    if ((Ask Server $owner) -eq $Mp.A) { return }
    $null = Ask Server 'GameManager.profiles.CreditOnce(A, 60000, new, null)'
    $quote = Buy-Door A "find(DowntownDoor,'downtown.single187').first"
    if ((Wait-Ask Server $owner "^$($Mp.A)`$" 6) -ne $Mp.A) { throw "A does not own the flat: $quote" }
}
function Use-Party {
    $members = 'GameManager.partyBook.PartyOf(A).Members.pick(''Account'')'
    $have = Ask Server $members
    if ($have -match $Mp.A -and $have -match $Mp.B) { return }
    if ($have -notmatch $Mp.A) { $null = Ask A "GameManager.RequestPartyCreate('Crew', new)"; Start-Sleep 2 }
    $null = Ask A 'GameManager.RequestPartyInvite(B, new)'
    Start-Sleep 2
    $null = Ask B 'GameManager.PartyAcceptCommand()'
    if ((Wait-Ask Server $members $Mp.B 6) -notmatch $Mp.B) { throw 'A and B are not in one party' }
}
function Use-Store {
    $owner = "GameManager.businessBook.Get('downtown.general_2').Owner"
    if ((Ask Server $owner) -eq $Mp.A) { return }
    $null = Ask Server 'GameManager.profiles.CreditOnce(A, 20000, new, null)'
    $quote = Buy-Store
    if ((Wait-Ask Server $owner "^$($Mp.A)`$" 8) -ne $Mp.A) { throw "A does not own the store: $quote" }
}
function Use-Mail {
    $mail = "DrnComms.State.Mail.pick('Body')"
    if ((Ask A $mail) -match 'private-1') { return }
    $null = Ask B "DrnComms.SendMessage(A, 'private-1', new)"
    if ((Wait-Ask A $mail 'private-1' 8) -notmatch 'private-1') { throw 'A did not receive a message from B' }
}

# Runs a scenario's setups. A broken setup is one FAIL; the scenarios that need it are skipped. It gets one more try
# for the next scenario, then is not tried again (a failing election costs most of a minute).
function Invoke-Setups([string[]]$setups) {
    foreach ($s in $setups) {
        if ($s -eq 'nooffice') { continue }
        if ($Mp.SetupFails[$s] -ge 2) { Skip-Rest "setup '$s' failed earlier in this run" }
        try {
            & "Use-$((Get-Culture).TextInfo.ToTitleCase($s))"
            $Mp.SetupFails[$s] = 0
        } catch {
            $Mp.SetupFails[$s] = 1 + $Mp.SetupFails[$s]
            Add-Result 'FAIL' '-' "setup: $s" $_.Exception.Message
            Skip-Rest "setup '$s' failed"
        }
    }
}

# ---------------------------------------------------------------- reset between scenarios

# The server data files the run started with. A scenario that stopped half way may have left its own.
$script:Reloads = @{ 'settings.json' = 'rp_settings_reload'; 'business.json' = 'rp_business_reload'
    'government.json' = 'rp_government_reload'; 'medical.json' = 'rp_medical_reload'
    'activities.json' = 'rp_activities_reload'; 'job-doors.json' = 'rp_job_doors_reload'; 'custody-policy.json' = ''; 'vehicle-prices.json' = '' }
function Save-Baseline {
    $Mp.Baseline = @{}
    foreach ($name in $script:Reloads.Keys) {
        $path = "$($Mp.Data)\$name"
        if (Test-Path -LiteralPath $path) { $Mp.Baseline[$name] = [IO.File]::ReadAllText($path) }
    }
}
function Restore-ServerData {
    foreach ($name in $script:Reloads.Keys) {
        $path = "$($Mp.Data)\$name"
        if (!(Test-Path -LiteralPath $path)) { continue }
        $want = if ($Mp.Baseline.ContainsKey($name)) { $Mp.Baseline[$name] } else { '{}' }
        if ([IO.File]::ReadAllText($path).Trim() -eq $want.Trim()) { continue }
        Set-ServerData $name $want
        if ($script:Reloads[$name]) { $null = Send-Console Server $script:Reloads[$name] }
    }
}

# Office ends when its holder leaves.
function Clear-Office {
    $holder = Ask Server 'GameManager.officeHolder'
    $who = if ($holder -eq $Mp.A) { 'A' } elseif ($holder -eq $Mp.B) { 'B' }
    if (!$who -or !$Mp.Procs[$who]) { return }
    $null = Restart-Client $who
    $null = Wait-Ask Server 'GameManager.officeHolder' '^0$' 10
}

# Puts the game into a known state before a scenario: both players in the city, alive, free, Citizen, with money, no
# emergency, and the run's own settings. $dirty (the scenario before stopped on an error) reconnects the players and
# takes back the services a scenario may have handed to A.
function Reset-State([string[]]$setups, [bool]$dirty) {
    Restore-ServerData
    $players = @('A', 'B' | Where-Object { $Mp.Procs[$_] })
    if ($dirty) {
        foreach ($id in 'drn.ems', 'drn.hospital') { $null = Send-Console Server "rp_business_setowner $id 0" }
        foreach ($who in $players) {
            # A scenario that stopped half way may have left a client believing it has focus, or a screen open.
            if (Get-Command Exit-Focus -ErrorAction SilentlyContinue) { try { Exit-Focus $who } catch { } }
            $null = Restart-Client $who
        }
    }
    $lines = @('GameManager.officeHolder', 'GameManager.emergency')
    foreach ($who in $players) {
        $lines += "player($who).Health", "GameManager.profiles.Get(conn($who).Id).Job",
            "GameManager.Current.CustodySecondsLeft($who)", "GameManager.profiles.Get(conn($who).Id).Balance"
    }
    $state = Invoke-Probe Server $lines
    $i = 2
    foreach ($who in $players) {
        $health, $job, $held, $bank = $state[$i..($i + 3)]; $i += 4
        if ($health -match '^ERR') { if ((Wait-Ask Server "player($who).Health" '^\d' 10) -match '^ERR') { $null = Restart-Client $who }; continue }
        if ($health -eq '0') { $null = Wait-Ask Server "player($who).Health" '^[1-9]' 30 }
        if ($held -match '^[1-9]') { $null = Wait-Ask Server "GameManager.Current.CustodySecondsLeft($who)" '^0$' 60 }
        if ($job -notmatch '(?i)citizen') {
            $null = Ask $who "GameManager.RoleplayCommand('citizen')"
            $null = Wait-Ask Server "GameManager.profiles.Get(conn($who).Id).Job" '(?i)citizen' 12
        }
        if ($bank -match '^\d+$' -and [long]$bank -lt 10000) { $null = Ask Server "GameManager.profiles.CreditOnce($who, 10000, new, null)" }
    }
    if ($players -contains 'B' -and $setups -notcontains 'police' -and (Ask Server 'GameManager.Current.IsPoliceOnDuty(conn(B))') -eq 'True') {
        $null = Send-Console B 'rp_business_duty drn.police off'
    }
    if ($state[1] -notmatch '^(None|ERR)' -and $state[0] -eq $Mp.A) {
        $null = Ask A 'watch(GameManager.GovernmentStatusReply)'
        $null = Ask A 'GameManager.RequestGovernmentStatus(new)'
        $said = Wait-Ask A 'seen(GameManager.GovernmentStatusReply)' 'EmergencyId=' 6
        $id = [regex]::Match($said, 'EmergencyId=([0-9a-f-]{36})').Groups[1].Value
        if ($id) { $null = Send-Console A "rp_emergency_end $($id -replace '-', '')" }
    }
    if ($setups -contains 'nooffice') { Clear-Office }
}

# A server or client that died costs the scenario it died in, not the rest of the run.
function Repair-Processes {
    $dead = @('Server', 'A', 'B' | Where-Object { $Mp.Procs[$_] -and $Mp.Procs[$_].HasExited })
    # A restart that a scenario gave up on can leave a server running that never finished loading.
    if ($Mp.Procs['Server'] -and $dead -notcontains 'Server' -and !(Get-ServerLog 0 'stores placed on')) {
        Stop-Process -Id $Mp.Procs['Server'].Id -Force
        $dead += 'Server'
    }
    if (!$dead) { return }
    Add-Result 'FAIL' '-' 'a process exited' ($dead -join ', ')
    if (++$Mp.Deaths -gt 2) { throw "Processes keep exiting ($($dead -join ', '))." }
    if ($dead -contains 'B') { $Mp.Procs.Remove('B') }
    if ($dead -contains 'A') { $Mp.Procs.Remove('A') }
    if ($dead -contains 'Server') {
        Restart-Server
        foreach ($who in 'A', 'B') { if ($Mp.Procs[$who]) { $null = Restart-Client $who } }
    }
    if ($dead -contains 'A') { Start-TestClient A }
}

# ---------------------------------------------------------------- per-scenario status (-Failed)

function Get-StatusFile { "$($Mp.Out)\status.json" }
function Read-Status {
    $map = [ordered]@{}
    if (Test-Path -LiteralPath (Get-StatusFile)) {
        (Get-Content -LiteralPath (Get-StatusFile) -Raw | ConvertFrom-Json).PSObject.Properties | ForEach-Object { $map[$_.Name] = $_.Value }
    }
    $map
}
function Write-Status($map) {
    $null = New-Item -ItemType Directory -Force $Mp.Out
    [IO.File]::WriteAllText((Get-StatusFile), ($map | ConvertTo-Json))
}
# FAIL, SKIP or PASS for the results added since $from.
function Get-Outcome([int]$from) {
    $new = @($Mp.Results | Select-Object -Skip $from | ForEach-Object Status)
    if ($new -contains 'FAIL') { 'FAIL' } elseif ($new -contains 'SKIP') { 'SKIP' } else { 'PASS' }
}

# ---------------------------------------------------------------- reuse of a staged copy, server and clients

function Get-SessionFile { "$($Mp.Repo)\.data_drn\runs\multiplayer\session.json" }
# A hash of the path and change time of every file copied into the stage.
function Get-SourceStamp {
    $lines = New-Object System.Collections.Generic.List[string]
    $lines.Add("sbproj|$((Get-Item -LiteralPath "$($Mp.Repo)\darkrp_next.sbproj").LastWriteTimeUtc.Ticks)")
    foreach ($d in 'Assets', 'Code', 'Localization', 'ProjectSettings', 'presentation', 'Libraries') {
        foreach ($f in Get-ChildItem -LiteralPath "$($Mp.Repo)\$d" -Recurse -File -ErrorAction SilentlyContinue) {
            if ($f.Extension -ne '.shader_c' -and $f.Extension -ne '.meta' -and $f.FullName -notmatch '\\(obj|bin|\.bin|\.data_drn)\\') {
                $lines.Add("$($f.FullName)|$($f.LastWriteTimeUtc.Ticks)")
            }
        }
    }
    $lines.Sort([StringComparer]::Ordinal)
    $md5 = [Security.Cryptography.MD5]::Create()
    [BitConverter]::ToString($md5.ComputeHash([Text.Encoding]::UTF8.GetBytes($lines -join "`n")))
}
function Save-Session {
    $procs = @($Mp.Procs.Keys | Where-Object { !$Mp.Procs[$_].HasExited } | ForEach-Object {
        @{ Who = $_; Id = $Mp.Procs[$_].Id; Started = $Mp.Procs[$_].StartTime.ToUniversalTime().Ticks } })
    $session = @{ Run = $Mp.Run; Key = $Mp.Key; Low = $Mp.Low; CapGB = $Mp.CapGB; Lag = $Mp.Lag; Loss = $Mp.Loss; Stamp = $Mp.Stamp
        Baseline = $Mp.Baseline; Procs = $procs }
    [IO.File]::WriteAllText((Get-SessionFile), ($session | ConvertTo-Json -Depth 5))
}
# The processes a kept run recorded that are still the same processes (same id and start time).
function Get-SessionProcesses($session) {
    foreach ($e in @($session.Procs)) {
        $p = Get-Process -Id $e.Id -ErrorAction SilentlyContinue
        if ($p -and $p.StartTime.ToUniversalTime().Ticks -eq $e.Started) { [pscustomobject]@{ Who = $e.Who; Process = $p } }
    }
}
function Read-Session {
    if (Test-Path -LiteralPath (Get-SessionFile)) { Get-Content -LiteralPath (Get-SessionFile) -Raw | ConvertFrom-Json }
}
# Takes over the server and clients a -Keep run left up, if nothing they were built from has changed. Answers $false
# when a fresh start is needed.
function Resume-Session {
    $session = Read-Session
    if (!$session) { return $false }
    $alive = @(Get-SessionProcesses $session)
    if (!($alive.Who -contains 'Server' -and $alive.Who -contains 'A')) { Write-Host 'Not reusing: the kept server or client A is gone.'; return $false }
    if ($session.Low -ne $Mp.Low -or $session.Lag -ne $Mp.Lag -or $session.Loss -ne $Mp.Loss) { Write-Host 'Not reusing: -Full, -Lag or -Loss differ.'; return $false }
    # Kept processes keep their limit: a run that asks for another starts afresh, one that asks for none takes theirs.
    if ($Mp.CapAsked -and $session.CapGB -ne $Mp.CapGB) { Write-Host 'Not reusing: -CapGB differs.'; return $false }
    if ((Get-SourceStamp) -ne $session.Stamp) { Write-Host 'Not reusing: the project changed since it was copied.'; return $false }
    Initialize-Run $session.Run
    $Mp.Key = $session.Key; $Mp.Stamp = $session.Stamp; $Mp.CapGB = $session.CapGB
    $Mp.Baseline = @{}
    $session.Baseline.PSObject.Properties | ForEach-Object { $Mp.Baseline[$_.Name] = $_.Value }
    foreach ($a in $alive) { $Mp.Procs[$a.Who] = $a.Process; Set-Cap $a.Who }
    Write-Host "Reusing run $($session.Run): $(($alive | ForEach-Object Who) -join ', ') already up."
    $true
}
# Closes what a kept run left up (only the processes it recorded as its own) before a fresh start.
function Stop-Session {
    $session = Read-Session
    if (!$session) { return }
    foreach ($a in @(Get-SessionProcesses $session)) {
        Stop-Process -Id $a.Process.Id -Force
        $null = $a.Process.WaitForExit(20000)
        Write-Host "Closed $($a.Who) left up by run $($session.Run)."
    }
    Remove-Item -LiteralPath (Get-SessionFile) -Force
}

# Gives player A the Sandbox permission "admin" by changing the check in the STAGED copy, before anything starts.
function Set-TestAdmin {
    $old = 'if ( connection.IsHost ) return true;', 'connection.HasPermission( x.Name ) ).Select'
    $file = Find-StagedFile $Mp.Stage 'Permissions.cs' $old
    $text = [IO.File]::ReadAllText($file).Replace($old[0], "if ( connection.IsHost || connection.SteamId.Value == $($Mp.A)L ) return true;").Replace($old[1], 'Has( connection, x.Name ) ).Select')
    [IO.File]::WriteAllText($file, $text)
}
