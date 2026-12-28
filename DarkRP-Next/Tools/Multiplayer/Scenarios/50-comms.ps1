# Rows: P-21, P-22, R-62, C-01, C-10, U3-38
# New texts each time, so mail kept from an earlier run (-Reuse) cannot pass or fail these.
$tag = [guid]::NewGuid().ToString('N').Substring(0, 6)
$null = Ask A "DrnComms.SendMessage(B, 'private-1-$tag', new)"
Expect-Soon 'R-62,C-10,P-21' 'B receives the private message' { Ask B 'DrnComms.State.Mail.pick(''Body'')' } "private-1-$tag" 18
# On B's screen: the screenshots saved with this check show the Messages page.
. "$PSScriptRoot\..\Input\Drive.ps1"
Enter-Focus B
$null = Drive B 'tap:m', 'click:text=Messages'
Expect-Soon 'P-21' 'B reads the private message on the Messages page' { @(Drive B "find:type=Label text=private-1-$tag")[0] } '^[1-9]' 8
Exit-Focus B
$null = Ask B 'DrnComms.SetBlocked(A, true, new)'
Start-Sleep 3
$null = Ask A 'watch(DrnComms.Result)'
$null = Ask A "DrnComms.SendMessage(B, 'private-2-$tag', new)"
Start-Sleep 3
# A's own answer proves the message reached the host and was refused there, not lost on the way.
$answer = Ask A 'seen(DrnComms.Result)'
$mail = Ask B 'DrnComms.State.Mail.pick(''Body'')'
Check 'C-10,P-22' 'a blocked sender''s message is not delivered' ($answer -match '~ Send ~ Blocked' -and $mail -notmatch "private-2-$tag" -and $mail -notmatch '^ERR') "A told $answer; B has $mail"
$null = Ask B 'DrnComms.SetBlocked(A, false, new)'

# Proximity: whisper only reaches someone close.
function Send-Whisper([string]$text) {
    $null = Ask B 'listen'
    $null = Ask A "chat.Say('/whisper $text')"
    Start-Sleep 3
    Ask B 'heard'
}
$stood = Ask B 'stand(player(A))'
Start-Sleep 2
$near = Send-Whisper 'near-1'
Check 'P-21,C-10' 'a whisper reaches a player beside you' ($stood -match '^standing' -and $near -match 'near-1' -and $near -notmatch '^ERR:') "B stand: $stood; heard $near"
$moved = Ask B 'stand(find(DrnAtm).last)'
Start-Sleep 2
$far = Send-Whisper 'far-1'
# A silent listener proves distance only if B moved, was listening, and whispers were reaching B beforehand.
Check 'P-22' 'a whisper does not reach a player far away (check the distance in the detail)' ($moved -match '^standing' -and $near -match 'near-1' -and $far -match '^\[' -and $far -notmatch 'far-1') "B stand: $moved; heard $far; B is $(Ask Server 'player(B).WorldPosition'), A is $(Ask Server 'player(A).WorldPosition')"
# Team chat is by job, not distance: B is still far away. Both need the same job (the detail shows them).
$null = Ask B 'listen'
$null = Ask A "chat.Say('/team team-1-$tag')"
Start-Sleep 3
$team = Ask B 'heard'
Check 'P-21' 'team chat reaches a far player in the same job' ($team -match "team-1-$tag") "heard $team; A on police duty $(Ask Server 'GameManager.Current.IsPoliceOnDuty(conn(A))'), B $(Ask Server 'GameManager.Current.IsPoliceOnDuty(conn(B))')"
. "$PSScriptRoot\..\Input\Drive.ps1"
Enter-Focus A
$null = Ask A 'stand(player(B))'
Start-Sleep 3
$plate = @(Drive A 'find:class=plate')[0]
Check 'U3-50' 'A sees a nameplate on the player beside them' ($plate -match '^[1-9]') $plate
Exit-Focus A
See 'C-01,U3-50' 'Both talk by voice on real clients: speaking mark on the nameplate and the just-spoke indicator.'
See 'P-22,R-62' 'With a third player: a message between two players reaches nobody else. Two clients cannot show this.'
