# Staff powers carried out, not only pictured: spectate, free camera, the scoreboard's speaking mark, then mute, kick,
# ban, a live setting and a map restart. A is Owner for this script only; B is the player it is done to. Everything runs
# on the private server and its staged data. It ends with a map restart, so it is the last script of a run.
function Run-Code([string]$who, [string]$code) {
    $path = "$($Mp.Stage)\probes\$who-code-$([guid]::NewGuid().ToString('N').Substring(0, 8)).cs"
    [IO.File]::WriteAllText($path, $code)
    Invoke-Cli $who 'run_csharp' @{ path = $path.Replace('\', '/') }
}
function Open-Staff([string]$tab) {
    if (@(Drive A 'find:type=DrnMenuShell')[0] -notmatch '^[1-9]') { $null = Drive A 'tap:m', 'click:text=Reports'; Start-Sleep 2 }
    if (@(Drive A 'find:type=DrnStaffAdminPage')[0] -notmatch '^[1-9]') { $null = Drive A 'click:text=Staff admin'; Start-Sleep 3 }
    $null = Drive A "click:in=staff-toolbar text=$tab"
    Start-Sleep 3
}
function Select-B {
    Open-Staff 'Players'
    $null = Drive A 'click:type=DrnSearch', 'chord:ctrl+a', "text:$($Mp.B)"
    Start-Sleep 1
    $null = Drive A 'click:class=drn-row nth=1'
    Start-Sleep 1
}
# Sent exactly as the staff page sends it, for the actions that need no typing.
function Send-Staff([string]$op, [string]$first = '', [int]$value = 0) {
    $sent = Ask A "DrnStaffAdmin.Send(new, '$op', '$first', '', $value)"
    Expect 'U5-50' "the $op request left the client" $sent '^True'
}
# Through the screen: the sanction button, a reason in the dialog, the dialog's own button.
function Use-Sanction([string]$kind) {
    Select-B
    $null = Drive A "click:text=$kind"
    Start-Sleep 2
    $null = Drive A 'click:in=drn-scrim type=TextEntry', "text:run step $kind", "click:in=drn-scrim type=DrnButton text=$kind"
    Start-Sleep 3
}
function Join-B {
    $before = Get-JoinCount
    $null = Send-Console B 'connect local'
    Wait-Until { (Get-JoinCount) -gt $before } 120
}
# Is B connected, asked so that only a real answer counts: PRESENT or ABSENT, never a failed query.
$presence = "return Connection.All.Any( c => c.IsActive && c.SteamId.Value == $($Mp.B)L ) ? `"PRESENT`" : `"ABSENT`";"
function B-Is([string]$state, [int]$seconds = 30) { Wait-Until { (Run-Code Server $presence) -match "^$state`$" } $seconds }

# Nothing below runs unless the server answering is this run's own, writing to this run's scratch folder.
$folder = Run-Code Server 'return FileSystem.Data.GetFullPath( "" );'
if ($Mp.Run -notmatch '^drnmp[0-9a-f]{8}$' -or $folder -notmatch [regex]::Escape($Mp.Run)) {
    Check 'U5-50' 'the server writes only to this run''s scratch data' $false "$folder"
    return
}
Check 'U5-50' 'the server writes only to this run''s scratch data' $true $folder

# And A, whose screen sends every action, must be connected to that server.
if ((Ask Server 'conn(A).IsActive') -notmatch '^True') { Check 'U5-50' 'client A is on this run''s server' $false ''; return }
$null = Send-Console Server "rp_staff_assign $($Mp.A) owner"
Start-Sleep 3
$rank = Ask Server 'StaffAccess.Get(scene).Groups.RankOf(A)'
Expect 'U5-50' 'A is Owner for this script' $rank '^100'
if ($rank -notmatch '^100') { return }
foreach ($who in 'A', 'B') { Enter-Focus $who }

# ---- spectate and free camera
Select-B
$null = Drive A 'click:text=Spectate'
$watching = Wait-Ask A 'DrnStaffCamera.Mode' '^Spectate'
Expect 'U5-50' 'Spectate is granted on the screen''s button' $watching '^Spectate'
$null = Drive A 'tap:escape'
Start-Sleep 2
See 'U5-50' 'screenshot verdict, A''s picture: the view orbits B and the camera label names B; no menu in the way.'
Open-Staff 'Players'
$null = Drive A 'click:text=Stop'
$stopped = Wait-Ask A 'DrnStaffCamera.Mode' '^None'
Check 'U5-50' 'Stop ends spectating' ($watching -match '^Spectate' -and $stopped -match '^None') "$watching then $stopped"
$null = Drive A 'click:text=Free camera'
$flying = Wait-Ask A 'DrnStaffCamera.Mode' '^FreeCam'
Expect 'U5-50' 'Free camera is granted' $flying '^FreeCam'
$null = Drive A 'tap:escape'
Start-Sleep 2
$from = Ask A 'DrnStaffCamera.position'
$null = Drive A 'down:w'
Start-Sleep 2
$null = Drive A 'up:w'
$to = Ask A 'DrnStaffCamera.position'
Check 'U5-50' 'holding W flies the free camera' ($flying -match '^FreeCam' -and $from -match '\d' -and $to -match '\d' -and $from -notmatch '^ERR' -and $to -notmatch '^ERR' -and $from -ne $to) "$from -> $to"
See 'U5-50' 'screenshot verdict, A''s picture: a free view with the camera label, no own-body controls on screen.'
Open-Staff 'Players'
$null = Drive A 'click:text=Stop'
$stopped = Wait-Ask A 'DrnStaffCamera.Mode' '^None'
Check 'U5-50' 'Stop ends the free camera' ($flying -match '^FreeCam' -and $stopped -match '^None') "$flying then $stopped"
$null = Drive A 'tap:escape'

# ---- speaking mark. No microphone is opened: A's copy of B's voice is told it played (LastPlayed), which is what the
# scoreboard reads. So this proves the mark, not that sound arrives.
$voice = @'
var pawn = Game.ActiveScene.GetAllComponents<Player>().FirstOrDefault( p => !p.IsLocalPlayer );
var voice = pawn?.GameObject.Components.GetInDescendantsOrSelf<Sandbox.Voice>();
if ( voice is null ) return "ERR no voice component on the other player";
typeof( Sandbox.Voice ).GetProperty( "LastPlayed" ).SetValue( voice, (RealTimeSince)(__AGO__f) );
return "OK";
'@
$null = Drive A 'tap:o'
Start-Sleep 2
$rows = @(Drive A 'find:class=entry')[0]
$silent = @(Drive A 'find:in=entry text=graphic_eq')[0]
Check 'U5-50' 'nobody is marked speaking while silent' ($rows -match '^2:' -and $silent -match '^0:') "rows $rows; marks $silent"
$set = Run-Code A ($voice.Replace('__AGO__', '-30'))
Start-Sleep 1
$lit = @(Drive A 'find:in=entry text=graphic_eq')[0]
Check 'U5-50' 'a player whose voice is playing is marked on the scoreboard' ($set -match '^OK' -and $lit -match '^1:') "$set; marks $lit"
See 'U5-50' 'screenshot verdict, A''s picture: the speaking mark beside B''s name only.'
$unset = Run-Code A ($voice.Replace('__AGO__', '600'))
Start-Sleep 1
$rows = @(Drive A 'find:class=entry')[0]
$dark = @(Drive A 'find:in=entry text=graphic_eq')[0]
Check 'U5-50' 'the mark goes when the voice stops' ($lit -match '^1:' -and $unset -match '^OK' -and $rows -match '^2:' -and $dark -match '^0:') "rows $rows; marks $dark"
$null = Drive A 'tap:o'

# ---- mute
$muted = 'StaffSanctions.IsMuted(conn(B))'
$clear = Ask Server $muted
Use-Sanction 'Mute'
$now = Wait-Ask Server $muted '^True'
Check 'U5-50' 'Mute from the screen mutes B on the server' ($clear -match '^False' -and $now -match '^True') "$clear then $now"
See 'U5-50' 'screenshot verdict, B''s picture: the muted notice with the reason "run step Mute".'
$mute = Ask Server 'StaffSanctions.ActiveMute(B).Id'
Send-Staff 'sanction.revoke' $mute
$lifted = Wait-Ask Server $muted '^False'
Check 'U5-50' 'lifting the mute unmutes B' ($now -match '^True' -and $lifted -match '^False') "$now then $lifted"

# ---- kick
$there = B-Is 'PRESENT' 5
Use-Sanction 'Kick'
$gone = B-Is 'ABSENT'
Check 'U5-50' 'Kick from the screen removes B' ($there -and $gone) "present before $there; absent after $gone"
See 'U5-50' 'screenshot verdict, B''s picture: out of the server, with the kick reason shown.'
$back = (Join-B) -and (B-Is 'PRESENT')
Check 'U5-50' 'a kicked player may join again' ($gone -and $back) "gone $gone; back $back"
Start-Sleep 5
Enter-Focus B

# ---- ban
$there = B-Is 'PRESENT' 5
Use-Sanction 'Ban'
$gone = B-Is 'ABSENT'
Check 'U5-50' 'Ban from the screen removes B' ($there -and $gone) "present before $there; absent after $gone"
$ban = Ask Server 'StaffSanctions.ActiveBan(B).Id'
$held = $ban -notmatch '^(ERR|null|$)'
Check 'U5-50' 'the server holds the ban' $held $ban
# The engine logs each refused join with its reason: without that line the attempt is not proven to have reached the server.
$mark = Get-LogMark
$null = Send-Console B 'connect local'
$refused = Wait-Until { @(Get-ServerLog $mark 'banned from this server').Count -gt 0 } 90
Check 'U5-50' 'a banned player cannot join again' ($held -and $refused -and (B-Is 'ABSENT' 5)) "refusal in the server log: $refused"
See 'U5-50' 'screenshot verdict, B''s picture: refused at joining, with the ban shown.'
Send-Staff 'sanction.revoke' $ban
Start-Sleep 3
$back = (Join-B) -and (B-Is 'PRESENT')
Check 'U5-50' 'after the ban is lifted B joins' ($refused -and $back) "refused before $refused; joined $back"

# ---- live setting
$read = 'RpConfig.Current.ValueOf(''MaxProps'')'
$was = Ask Server $read
if ($was -notmatch '^\d+$') { Check 'U5-50' 'the live setting can be read' $false $was; return }
$new = [int]$was + 1
Send-Staff 'setting.set' 'MaxProps' $new
$changed = Wait-Ask Server $read "^$new`$"
Expect 'U5-50' 'a live setting changed by staff is in force on the server' $changed "^$new`$"
Open-Staff 'Settings'
See 'U5-50' "screenshot verdict, A's picture: Live settings shows Props per player $new."
Send-Staff 'setting.set' 'MaxProps' ([int]$was)
$restored = Wait-Ask Server $read "^$was`$"
Check 'U5-50' 'and it is put back' ($changed -match "^$new`$" -and $restored -match "^$was`$") "$changed then $restored"

# ---- map restart (the same request path as a map change, without downloading a second map)
$mark = 'var s = Game.ActiveScene; return s.Directory.FindByName( "drn_run_marker" ).Any() ? "MARKED" : "CLEAN";'
$null = Run-Code Server 'Game.ActiveScene.CreateObject().Name = "drn_run_marker"; return "OK";'
$marked = Run-Code Server $mark
Expect 'U5-50' 'the marker is in the running map' $marked '^MARKED$'
Send-Staff 'map.restart'
$reloaded = Wait-Until { (Run-Code Server $mark) -match '^CLEAN$' } 90
Check 'U5-50' 'a map restart from staff reloads the map' ($marked -match '^MARKED$' -and $reloaded) (Run-Code Server $mark)
$both = Wait-Until { (Run-Code Server $presence) -match '^PRESENT$' -and (Ask Server 'conn(A).IsActive') -match '^True' } 90
Check 'U5-50' 'both players are in the restarted map' ($marked -match '^MARKED$' -and $reloaded -and $both) "both $both"
See 'U5-50' 'screenshot verdict, both pictures: in the world again with the HUD, no error screen.'
foreach ($who in 'A', 'B') { Exit-Focus $who }
