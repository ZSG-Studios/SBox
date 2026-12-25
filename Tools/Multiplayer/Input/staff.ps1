# A is made Owner on the private server (Run-Input.ps1 widens the SteamID range in the staged copy only); B stays a player.
$null = Send-Console Server "rp_staff_assign $($Mp.A) owner"
Start-Sleep 3
Expect 'U1-42' 'the server accepted the assignment' (Ask Server 'StaffAccess.Get(scene).Groups.RankOf(A)') '^100'
foreach ($who in 'A', 'B') { Enter-Focus $who; $null = Drive $who 'tap:m', 'click:text=Reports' }
Start-Sleep 3
$a = @(Drive A 'find:text=Staff admin')[0]
$b = @(Drive B 'find:text=Staff admin')[0]
$page = @(Drive B 'find:type=DrnReportsPage')[0]
Check 'U1-42,U5-19,U3-17,H1-19' 'staff sees Staff admin and a player does not' ($a -match '^[1-9]' -and $page -match '^[1-9]' -and $b -match '^0:') "A $a / B page $page; tab $b"
foreach ($section in 'Reports queue', 'Player actions', 'Private updates') {
    $a = @(Drive A "find:text=$section")[0]
    $b = @(Drive B "find:text=$section")[0]
    Check 'U1-42' "staff sees the $section section and a player does not" ($page -match '^[1-9]' -and $a -match '^[1-9]' -and $b -match '^0:') "A $a / B $b"
}
See 'U1-42' 'screenshot verdict: A''s Reports page has the staff section tabs; B''s has none.'
$null = Drive A 'click:text=Staff admin'
Start-Sleep 3
$rows = @(Drive A 'find:class=drn-row')[0]
Check 'U4-32,U6-41,H1-19' 'the staff page lists rows for staff' ($rows -match '^[1-9]') $rows
See 'H1-19' 'screenshot verdict: A''s picture is the Staff admin overview with tabs; B''s Reports page has no Staff admin button.'
# Every tab an Owner holds: it opens, shows its own content, and is pictured.
$tabs = @(
    @('Overview', 'Staff online', 'player and staff counts, A''s rank and permissions'),
    @('Players', 'Camera', 'both players, camera, props and sanction cards'),
    @('Lookup', 'Look up', 'the lookup search'),
    @('Audit', '', 'audit records, the rank assignment among them'),
    @('Logs', 'Search', 'the server log with entries'),
    @('Groups', 'New group', 'the staff groups'),
    @('Settings', 'Settings files', 'settings files and live settings'),
    @('Map', 'Clean up the map', 'map, map list and cleanup'),
    @('Diagnostics', 'Show overlay', 'the diagnostics switch'),
    @('Addons', '', 'the addon list or its empty state'))
foreach ($tab in $tabs) {
    $tabName, $mark, $shows = $tab
    $null = Drive A "click:in=staff-toolbar text=$tabName"
    Start-Sleep 3
    if ($tabName -eq 'Audit') {
        $records = @(Drive A 'find:class=drn-row')[0]
        Check 'H1-19' 'the Audit tab lists records' ($records -match '^[1-9]') $records
    }
    if ($mark) {
        $found = @(Drive A "find:text=$mark")[0]
        Check 'H1-19' "the $tabName tab shows its content" ($found -match '^[1-9]') $found
    }
    See 'H1-19' "screenshot verdict, A's picture: Staff admin, $tabName tab: $shows. No error or endless loading."
    if ($tabName -eq 'Lookup') {
        $null = Drive A 'click:type=DrnSearch', "text:$($Mp.B)", 'click:text=Look up'
        Start-Sleep 3
        See 'U4-32' 'screenshot verdict, A''s picture: the lookup result for B.'
    }
}
# A sanction dialog opens on the other player and closes without acting.
$null = Drive A 'click:in=staff-toolbar text=Players'
Start-Sleep 3
$null = Drive A 'click:type=DrnSearch', "text:$($Mp.B)"
Start-Sleep 1
$null = Drive A 'click:class=drn-row nth=1'
Start-Sleep 1
$null = Drive A 'click:text=Kick'
Start-Sleep 2
$dialog = @(Drive A 'find:text=Cancel')[0]
Check 'H1-19' 'Kick asks for a reason before acting' ($dialog -match '^[1-9]') $dialog
See 'H1-19' 'screenshot verdict, A''s picture: the Kick dialog naming B, with a reason field.'
$null = Drive A 'click:text=Cancel'
Start-Sleep 1
$left = @(Drive A 'find:in=drn-scrim text=Cancel')[0]
Check 'H1-19' 'Cancel kicks nobody' ($dialog -match '^[1-9]' -and $left -match '^0:' -and !$Mp.Procs['B'].HasExited -and (Ask Server 'conn(B).IsActive') -eq 'True') ''
# One action through the screen itself: the diagnostics overlay, filled by the dedicated server.
$null = Drive A 'click:in=staff-toolbar text=Diagnostics'
Start-Sleep 3
$null = Drive A 'click:type=DrnToggle'
Start-Sleep 4
$sample = @(Drive A 'find:text=Server frame rate')[0]
Check 'H1-19' 'the dedicated server answers the diagnostics switch' ($sample -match '^[1-9]') $sample
See 'H1-19' 'screenshot verdict, A''s picture: server frame rate, players, network and memory figures.'
$null = Drive A 'click:type=DrnToggle'
Start-Sleep 2
$null = Drive A 'tap:escape'
$null = Drive B 'tap:escape'
# The scoreboard: each client selects the other player and the staff tools show for staff only.
function Open-Other([string]$who) {
    $null = Drive $who 'down:tab'
    foreach ($n in 1, 2) {
        $null = Drive $who "click:class=entry nth=$n"
        Start-Sleep 1
        if (@(Drive $who 'find:text=Report player')[0] -match '^[1-9]') { return $true }
    }
    $false
}
function Close-Board([string]$who) {
    $null = Drive $who 'up:tab'
    if (@(Drive $who 'find:class=entry')[0] -match '^[1-9]') { $null = Drive $who 'tap:escape' }
}
# A report reply nothing takes opens the M menu on Reports; close it so 'tap:m' opens the menu instead of closing it.
function Close-ReportReply {
    if (@(Drive A 'find:type=DrnMenuShell')[0] -match '^[1-9]') { $null = Drive A 'tap:escape'; Start-Sleep 1 }
}
function Get-StaffTools([string]$who) { "$(@(Drive $who 'find:class=staff-block')[0]) ; $(@(Drive $who 'find:class=police-block')[0])" }
$picked = @{}
foreach ($who in 'A', 'B') {
    $picked[$who] = Open-Other $who
    Check 'U1-42' "$who selects the other player on the scoreboard" $picked[$who] ''
}
$a = Get-StaffTools A; $b = Get-StaffTools B
Check 'U1-42' 'the scoreboard offers staff tools to staff only' ($picked['A'] -and $picked['B'] -and $a -match '^[1-9]' -and $b -match '^0:[^;]*; 0:') "A $a / B $b"
See 'U1-42' 'screenshot verdict: A''s scoreboard card for B has Police and Staff buttons; B''s card for A has neither.'
$null = Drive A 'click:class=col text=Player'
Start-Sleep 1
See 'U3-38,U3-40' "screenshot verdict, A's picture: the scoreboard sorted by name with B still selected: $(@(Drive A 'find:type=DrnButton')[0])"
foreach ($who in 'A', 'B') { Close-Board $who }
# The report form, pictured and cancelled, so the scripted report below stays the only one.
$null = Drive B 'tap:m', 'click:text=Reports', 'click:text=Report'
Start-Sleep 2
$null = Drive B 'click:in=targets class=drn-row nth=1', 'click:in=pick-reason class=drn-row nth=1'
See 'U4-31' 'screenshot verdict, B''s picture: the report form with a player and reason chosen. Submit, receipt and clarify are not shown.'
$null = Drive B 'click:text=Cancel', 'tap:escape'
# The staff member's journey, sent as the game's own requests: B reports A (the only other account), A claims, replies,
# closes and reads it back from history.
$case = 'GameManager.Current.reports.AtPage(1)'
$count = 'GameManager.Current.reports.Count'
$null = Ask B 'watch(GameManager.ReportDraftResult)'
$null = Ask B "GameManager.SendReportDraft('$($Mp.A)', 'scripted staff journey', false, new)"
Expect 'U5-31' 'B''s report is accepted' (Wait-Ask B 'seen(GameManager.ReportDraftResult)' '~ True') '~ True'
$id = (Ask Server "$case.Id") -replace '-', ''
Start-Sleep 2
$null = Ask A "GameManager.ClaimReport('$id')"
$mine = Ask Server 'conn(A).Id'
Expect 'U5-31' 'A claims the case' (Wait-Ask Server "$case.Claim.SessionId" "^$mine$") "^$mine$"
Close-ReportReply
$null = Drive A 'tap:m', 'click:text=Reports', 'click:text=Reports queue'
Start-Sleep 3
$null = Drive A 'click:in=queue-list class=drn-row nth=1'
Start-Sleep 3
See 'U4-32,U6-41,U5-31' 'screenshot verdict, A''s picture: the Reports queue with the case claimed by A.'
Start-Sleep 2
$null = Ask A "GameManager.SendReportGuidance('$id', 'garage', false)"
Expect 'U5-31' 'A''s reply to the reporter is recorded on the case' (Wait-Ask Server "$case.GuidanceTopic" '^garage$') '^garage$'
$null = Drive A 'click:type=DrnButton text=history'
Start-Sleep 2
See 'U4-32,U5-31' 'screenshot verdict, A''s picture: the case with its reply and history.'
# Back from the history: the same case is still chosen and still A's.
$trail = @(Drive A 'find:in=queue-case class=history')[0]
$null = Drive A 'click:type=DrnButton text=history'
Start-Sleep 2
$gone = @(Drive A 'find:in=queue-case class=history')[0]
$mineStill = @(Drive A 'find:in=queue-case text=Release')[0]
Check 'U6-41' 'closing the history returns to the selected case' ($trail -match '^[1-9]' -and $gone -match '^0:' -and $mineStill -match '^[1-9]') "history $trail / then $gone, Release $mineStill"
if (@(Drive A 'find:type=DrnMenuShell')[0] -match '^[1-9]') { $null = Drive A 'tap:escape' }
Start-Sleep 2
$open = Ask Server $count
$null = Ask A "GameManager.ResolveReportWithOutcome('$id', 'handled', false)"
$after = Wait-Ask Server $count '^0$'
Check 'U5-31' 'A closes the case' ($id -match '^[0-9a-f]{32}$' -and $open -match '^1$' -and $after -match '^0$') "$open then $after"
Start-Sleep 2
$history = 'GameManager.HistoryChoicesReply'
$null = Ask A "watch($history)"
$null = Ask A "GameManager.RequestHistoryChoices(1, 'handled', false, new)"
$listed = Wait-Ask A "seen($history)" $(if ($id -match '^[0-9a-f]{32}$') { $id } else { 'no case id' })
Check 'U5-31' 'the closed case is in A''s history' ($id -match '^[0-9a-f]{32}$' -and $listed -match $id) "$id : $listed"
# Access taken away while the client stays connected.
$null = Send-Console Server "rp_staff_revoke $($Mp.A)"
Start-Sleep 3
Expect 'U5-31' 'the server accepted the revocation' (Ask Server 'StaffAccess.Get(scene).Groups.RankOf(A)') '^0$'
# The same request that listed the case a moment ago now gets no reply.
$watched = Ask A "watch($history)"
$sent = Ask A "GameManager.RequestHistoryChoices(1, 'handled', false, new)"
Start-Sleep 4
$seen = Ask A "seen($history)"
Check 'U5-31' 'revoked staff get no history' ($watched -notmatch '^ERR' -and $sent -notmatch '^ERR' -and $seen -match '^nothing$') "watch $watched; sent $sent; $seen"
Close-ReportReply
$null = Drive A 'tap:m', 'click:text=Reports'
Start-Sleep 3
$page = @(Drive A 'find:type=DrnReportsPage')[0]
$a = @(Drive A 'find:text=Staff admin')[0]
Check 'U5-31' 'revoked staff no longer see Staff admin' ($page -match '^[1-9]' -and $a -match '^0:') "page $page; tab $a"
foreach ($section in 'Reports queue', 'Player actions', 'Private updates') {
    $line = @(Drive A "find:text=$section")[0]
    Check 'U1-42' "revoked staff no longer see the $section section" ($page -match '^[1-9]' -and $line -match '^0:') $line
}
See 'U1-42' 'screenshot verdict, A''s picture: Reports with no staff tabs after the revocation.'
$null = Drive A 'tap:escape'
$selected = Open-Other A
$line = Get-StaffTools A
Check 'U1-42' 'revoked staff get no scoreboard tools' ($selected -and $line -match '^0:[^;]*; 0:') $line
See 'U1-42' 'screenshot verdict, A''s picture: the scoreboard card for B with no Police or Staff buttons.'
Close-Board A
Exit-Focus A
Exit-Focus B
