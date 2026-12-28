# Rows: R-43, U3-52. Spectating: third person with no first-person arms, and voice heard as the watched player hears it.
# A is made staff on the STAGED copy only, as 96-staffdata does, and everything is put back at the end. No script can
# speak into a microphone: what is checked is who the voice rule would let through. HEARING IS NOT SEEN by this run.
$roles = "$($Mp.Stage)\Code\Roleplay\Configuration\ModerationRoles.Server.cs"
$old = 'if ( account <= IndividualBase || account > IndividualBase + uint.MaxValue )'
$new = "if ( (account <= IndividualBase || account > IndividualBase + uint.MaxValue) && account != $($Mp.A)L )"
$original = [IO.File]::ReadAllText($roles)
if (!$original.Contains($old)) { Check 'R-43' 'the SteamID check is where this scenario expects it' $false $roles; return }

function Restart-Spectate {
    foreach ($who in 'A', 'B') { $null = Send-Console $who 'disconnect' }
    $null = Restart-Server
    foreach ($who in 'A', 'B') { Check 'R-43' "$who joins for the spectate check" (Restart-Client $who) '' }
    Start-Sleep 6
}

try {
    [IO.File]::WriteAllText($roles, $original.Replace($old, $new))
    Restart-Spectate
    $null = Send-Console Server "rp_staff_assign $($Mp.A) owner"
    Start-Sleep 4
    function Start-Spectating { $null = Ask A "DrnStaffAdmin.Send(new, 'spectate', conn(B).Id, '', 0)"; Start-Sleep 4 }
    function Get-Cameras([string]$who) { Ask $who 'find(DrnStaffCamera).count' }
    # Who the voice rule lets through. It is not sound: nobody speaks in this run.
    function Get-Rule { "$(Ask A 'DrnCommsVoice.Hears(conn(B))') $(Ask B 'DrnCommsVoice.Hears(conn(A))')" }
    . "$PSScriptRoot\..\Input\Drive.ps1"

    # Step numbers are those of Admin Logging's check list (spectate-two-player-check.md).
    $range = [int]"0$(Ask A 'DrnCommsVoice.Range')"
    $null = Ask A 'stand(find(DrnAtm))'
    $null = Ask B 'stand(player(A))'
    Start-Sleep 3
    Expect 'R-43' 'step 0, rule only: standing together each client would play the other' (Get-Rule) '^True True$'
    $null = Ask B 'stand(find(DowntownDoor,''downtown.single187''))'
    Start-Sleep 3
    $apart = [double]"0$(Ask Server 'player(A).WorldPosition.Distance(player(B).WorldPosition)')"
    $far = $range -gt 0 -and $apart -gt $range + 64
    if (!$far) { Check 'R-43' 'A and B can be put out of voice range' $false "range $range, apart $apart; steps 1, 4, 7 and 8 are not checked" }
    Expect 'R-43' 'B is told A may spectate, and not the other way round' `
        "$(Ask B 'DrnStaffAdmin.IsVoiceListener(conn(A).Id)') $(Ask A 'DrnStaffAdmin.IsVoiceListener(conn(B).Id)')" '^True False$'
    if ($far) {
        Expect 'R-43' "step 1, rule only: from $apart units A's client would not play B" (Ask A 'DrnCommsVoice.Hears(conn(B))') 'False'
        Expect 'R-43' 'B''s voice is still sent to A, a possible spectator' (Ask B 'DrnCommsVoice.OutOfRange().count') '^0$'
    }

    # Step 2
    $mine = Ask Server 'player(A).WorldPosition'
    Start-Spectating
    Expect 'U3-52' 'step 2: the staff camera runs' (Get-Cameras A) '^1$'
    Expect 'U3-52' 'step 2: first-person arms and weapon are not drawn' (Ask A "scene.Camera.RenderExcludeTags.Has('firstperson')") 'True'
    # Third person: the camera sits well back from the watched player (first person is at the eye, 64 up).
    $behind = Ask A 'scene.Camera.WorldPosition.Distance(player(B).WorldPosition)'
    Check 'U3-52' 'step 2: the view starts in third person' ($behind -match '^\d' -and [double]$behind -gt 90) "camera $behind units from B"
    Enter-Focus A
    $label = @(Drive A 'find:text=Spectating')[0]
    Check 'U3-52' 'step 2: A''s screen says whom A is spectating' ($label -match '^[1-9]') $label
    See 'U3-52' 'screenshot verdict, A''s picture: B seen from behind in third person, B''s body and held item, no arms or viewmodel, the Spectating label with B''s name.'

    # Step 3 (mouse orbit needs real input)
    $null = Ask B 'stand(find(DowntownDoor,''downtown.single198''))'
    Start-Sleep 3
    $behind = Ask A 'scene.Camera.WorldPosition.Distance(player(B).WorldPosition)'
    Check 'U3-52' 'step 3: the camera follows B when B moves' ($behind -match '^\d' -and [double]$behind -lt 400) "camera $behind units from B"
    Expect 'U3-52' 'step 3: A''s own body stays where it was' (Ask Server 'player(A).WorldPosition') "^$([regex]::Escape($mine))$"
    See 'U3-52' 'NOT SEEN, needs real input: mouse orbits B, and A''s body does not turn or fire.'

    # Steps 4 and 7
    Expect 'R-43' 'step 4: A listens from one place, the watched player' (Ask A 'find(AudioListener).count') '^1$'
    if ($far) {
        Expect 'R-43' 'step 4, rule only: spectating, A''s client would play B' (Ask A 'DrnCommsVoice.Hears(conn(B))') 'True'
        Expect 'R-43' 'step 7, rule only: A''s voice is not sent to the far-away B' (Ask A 'DrnCommsVoice.OutOfRange().count') '^1$'
    }
    See 'R-43' 'NOT SEEN, hearing the watched player: needs microphones and two people (steps 4 to 7: B is heard from afar, moves left and right with the view, people near B are heard, A is not heard by B). Step 6 also needs a third client.'

    # Step 8
    $null = Ask A "DrnStaffAdmin.Send(new, 'view.stop', '', '', 0)"
    Start-Sleep 4
    Expect 'U3-52' 'step 8: Stop returns first person' "$(Get-Cameras A) $(Ask A "scene.Camera.RenderExcludeTags.Has('firstperson')")" '^0 False$'
    if ($far) { Expect 'R-43' 'step 8, rule only: A''s client no longer plays B from afar' (Ask A 'DrnCommsVoice.Hears(conn(B))') 'False' }
    See 'U3-52' 'screenshot verdict, A''s picture: first person again at A''s own body.'
    Exit-Focus A

    # Step 9
    Start-Spectating
    $null = Send-Console B 'disconnect'
    Start-Sleep 5
    Expect 'U3-52' 'step 9: B leaves and A''s view returns by itself' "$(Get-Cameras A) $(Ask A "scene.Camera.RenderExcludeTags.Has('firstperson')")" '^0 False$'
    Check 'U3-52' 'step 9: B is back' (Restart-Client B) ''
    Start-Sleep 6

    # The staff rank is still there: anything else that needs one.
    if ($AsStaff) { . $AsStaff }

    # Step 10
    $null = Ask B 'stand(find(DowntownDoor,''downtown.single187''))'
    Start-Sleep 3
    Start-Spectating
    Expect 'R-43' 'step 10: A is spectating again' (Get-Cameras A) '^1$'
    $null = Send-Console Server "rp_staff_revoke $($Mp.A)"
    Start-Sleep 5
    Expect 'R-43' 'step 10: taking the rank away ends the view' (Get-Cameras A) '^0$'
    Expect 'R-43' 'step 10: and B''s voice is no longer sent to A at any range' (Ask B 'DrnStaffAdmin.IsVoiceListener(conn(A).Id)') '^False$'

    # Step 11
    $null = Ask B 'watch(DrnStaffAdmin.Replied)'
    $null = Ask B "DrnStaffAdmin.Send(new, 'spectate', conn(A).Id, '', 0)"
    Start-Sleep 4
    $said = Ask B 'seen(DrnStaffAdmin.Replied)'
    Check 'R-43' 'step 11: a player without the permission is refused' ($said -match '~ False ~' -and (Get-Cameras B) -eq '0') "$said; cameras $(Get-Cameras B)"
    See 'R-43' 'NOT SEEN, step 11: that B has no Spectate button on any screen.'

    # Step 12
    $null = Send-Console Server "rp_staff_assign $($Mp.A) owner"
    Start-Sleep 4
    $null = Ask A 'watch(DrnStaffAdmin.Replied)'
    $null = Ask A "DrnStaffAdmin.Send(new, 'audit', '', '', 0)"
    Start-Sleep 4
    $audit = Ask A 'seen(DrnStaffAdmin.Replied)'
    Check 'R-43' 'step 12: the audit records the spectate and its end' ($audit -match '~ True ~' -and $audit -match '"spectate"' -and $audit -match '"view\.stop"') $audit
    $null = Send-Console Server "rp_staff_revoke $($Mp.A)"
}
finally {
    [IO.File]::WriteAllText($roles, $original)
    Restart-Spectate
}
