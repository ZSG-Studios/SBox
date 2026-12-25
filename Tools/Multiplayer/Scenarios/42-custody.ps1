# Rows: U4-20, R-72, R-78. Arrest refusals, the custody time on the prisoner's screen, the leash and timed release.
# (68-police covers arrest, respawn, reconnect and release by an officer.)
# Setup: police
Set-ServerData 'custody-policy.json' '{"DurationSeconds":45}'
$nameA = Ask Server 'conn(A).DisplayName'
$nameB = Ask Server 'conn(B).DisplayName'
Expect 'U4-20' 'B is on duty as police' (Ask Server 'GameManager.Current.IsPoliceOnDuty(conn(B))') 'True'
$reply = 'GameManager.GovernmentResultReply'
foreach ($who in 'A', 'B') { $null = Ask $who "watch($reply)" }

$null = Send-Console A "rp_arrest $nameB nope"
Start-Sleep 3
Expect 'U4-20' 'a civilian cannot arrest' (Ask A "seen($reply)") 'NotAuthorized'
# A goes well away from B, then B tries from there.
$null = Ask A "stand(find(DowntownGlass,'downtown.window185').first)"
Start-Sleep 2
$apart = Ask Server 'player(A).WorldPosition.Distance(player(B).WorldPosition)'
$null = Send-Console B "rp_arrest $nameA too far"
Start-Sleep 3
Check 'U4-20' 'an officer out of reach cannot arrest' ([double]$apart -gt 200 -and (Ask B "seen($reply)") -match 'TooFar') "$apart units apart; $(Ask B "seen($reply)")"
$null = Ask B 'stand(player(A))'
Start-Sleep 2
$null = Send-Console B "rp_arrest $nameA scripted"
Start-Sleep 4
$left = Ask Server 'GameManager.Current.CustodySecondsLeft(A)'
Check 'U4-20' 'A is held for no longer than the policy says' ($left -match '^\d+$' -and [int]$left -gt 0 -and [int]$left -le 45) "$left s; $(Ask B "seen($reply)")"
$null = Ask A 'watch(GameManager.GovernmentStatusReply)'
$null = Ask A 'GameManager.RequestGovernmentStatus(new)'
Start-Sleep 2
Expect 'U4-20' 'A''s client is told the time and reason' (Ask A 'seen(GameManager.GovernmentStatusReply)') 'CustodySecondsLeft=[1-9].*scripted|scripted.*CustodySecondsLeft=[1-9]'
# What the prisoner sees; the screenshots saved with these checks show it.
. "$PSScriptRoot\..\Input\Drive.ps1"
Enter-Focus A
function Get-Card { @(Drive A 'find:type=DrnCustodyCard text=In custody')[0] }
Expect-Soon 'U4-20' 'A''s HUD shows the custody card with the time left' { Get-Card } '^[1-9].*In custody' 10
Check 'U4-20' 'the card gives the reason' ((Get-Card) -match 'scripted') (Get-Card)
# Seconds on the card, or -1 when it shows no time.
function Get-CardSeconds { if ((Get-Card) -match '(\d+):(\d\d)\b.*') { [int]$Matches[1] * 60 + [int]$Matches[2] } else { -1 } }
$early = Get-CardSeconds
Start-Sleep 4
$later = Get-CardSeconds
Check 'U4-20' 'the card counts down' ($later -ge 0 -and $later -lt $early) "$early s, then $later s"
See 'U4-20' 'A, still in custody: the card reads clearly, with the time left and the reason.'

# Walking out of the cell: A jumps beside B, who has stayed outside.
$held = 'GameManager.Current.custodyHeld.at(A).Item3.Position'
$null = Ask B "stand(find(DowntownGlass,'downtown.window185').first)"
Start-Sleep 2
$outside = Ask Server "player(B).WorldPosition.Distance($held)"
$jump = Ask A 'stand(player(B))'
Start-Sleep 4
$off = Ask Server "player(A).WorldPosition.Distance($held)"
# Without a jump that really left the cell, staying put would pass.
Check 'R-72,R-78' 'a prisoner who leaves the cell is put back' ($jump -match '^standing' -and $outside -match '^[\d.]+' -and [double]$outside -gt 260 -and
    $off -match '^[\d.]+' -and [double]$off -lt 260) "$jump; beside B is $outside from the cell, A ended $off from it"
$cell = Ask Server 'player(A).WorldPosition'
$ended = Wait-Ask Server 'GameManager.Current.CustodySecondsLeft(A)' '^0$' 70
Check 'R-78' 'custody ends by itself' ($left -match '^[1-9]' -and $ended -eq '0') "held with $left s, now $ended"
Expect-Soon 'U4-20' 'the custody card goes on release' { Get-Card } '^0' 10
Exit-Focus A
Start-Sleep 6
$after = Ask Server 'player(A).WorldPosition'
function Get-Point([string]$text) { @([regex]::Matches($text, '-?\d+(\.\d+)?') | Select-Object -Last 3 | ForEach-Object { [double]$_.Value }) }
$from = Get-Point $cell; $to = Get-Point $after
$moved = if ($from.Count -eq 3 -and $to.Count -eq 3) { [Math]::Sqrt([Math]::Pow($to[0] - $from[0], 2) + [Math]::Pow($to[1] - $from[1], 2) + [Math]::Pow($to[2] - $from[2], 2)) } else { -1 }
# A small settle or a jitter is not a release.
Check 'R-78' 'the released player is moved out by their own client' ($moved -gt 100) "cell $cell, now $after, $moved units"
$drift = Ask A 'me.WorldPosition.Distance(player(A).WorldPosition)'
Check 'R-78' 'A''s own client agrees where they are' ($drift -match '^\d' -and [double]$drift -lt 50) "$drift units apart"
# Arrival: once the host has seen A at the release point it stops moving them. B must be well away from there, or
# staying beside B would prove nothing.
$gap = Ask Server 'player(A).WorldPosition.Distance(player(B).WorldPosition)'
$null = Ask A 'stand(player(B))'
Start-Sleep 4
$near = Ask Server 'player(A).WorldPosition.Distance(player(B).WorldPosition)'
Check 'R-78' 'after arriving, the released player is not pulled back to the release point' ([double]$gap -gt 200 -and $near -match '^[\d.]+' -and [double]$near -lt 120) "from B before $gap, after $near units"

# An empty object restores the defaults; a missing file is refused on reload.
Set-ServerData 'custody-policy.json' '{}'
