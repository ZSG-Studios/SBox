# Rows: D-50, D-51, D-52, D-53, D-54, D-62, R-58, R-59, C-03, P-22
function Get-Members { Ask Server 'GameManager.partyBook.PartyOf(A).Members.pick(''Account'')' }
# A kept server (-Reuse) still has the last run's party.
foreach ($who in 'B', 'A') { $null = Ask $who 'GameManager.RequestPartyLeave(new)'; Start-Sleep 2 }
$null = Ask A "GameManager.RequestPartyCreate('Crew', new)"
Expect-Soon 'D-51' 'A creates a party' { Get-Members } $Mp.A 17
# Party members are sent each other's carried cash (party-cash). Read from the client's own state, never the picture.
function Get-HeldCash { Ask B 'GameManager.PartyCash(As)' }
Expect 'REQ-2' 'a player not in the party holds no cash amount for A' (Get-HeldCash) '^null$'
$null = Ask A 'GameManager.RequestPartyInvite(B, new)'
# B must be told without opening the Party page; the screenshots saved with this check show B's screen.
. "$PSScriptRoot\..\Input\Drive.ps1"
Enter-Focus B   # notices are drawn only for a focused client
Expect-Soon 'D-51,D-52' 'B sees a notice for the party invite' { @(Drive B 'find:type=Label text=invited you to')[0] } '^[1-9]' 8
Start-Sleep 2
$null = Ask B 'GameManager.PartyAcceptCommand()'
Expect-Soon 'D-51,D-52' 'B accepts the invite' { Get-Members } $Mp.B 17
Expect-Soon 'D-51' 'B''s client shows the party' { Ask B 'GameManager.LocalPartyState' } 'Crew'

$cash = (Get-Money A).Cash
Expect-Soon 'REQ-2' 'B''s client holds A''s carried cash' { Get-HeldCash } "^$cash$" 15
# A withdraws at an ATM, so the carried cash changes.
$null = Ask A 'stand(find(DrnAtm))'
$null = Ask A 'GameManager.Current.RequestAtmSession(find(DrnAtm).first.GameObject.Id)'
Start-Sleep 2
$null = Ask A 'GameManager.Current.RequestAtmMove(find(DrnAtm).first.GameObject.Id, 50, new, false)'
$null = Wait-Until { (Get-Money A).Cash -ne $cash } 10
$now = (Get-Money A).Cash
Check 'REQ-2' 'A''s carried cash changes' ($now -eq $cash + 50) "$cash -> $now"
Expect-Soon 'REQ-2' 'B''s client follows the change' { Get-HeldCash } "^$now$" 15

$null = Ask A 'GameManager.RequestPartyPermissions(31, new)'
Expect-Soon 'D-54' 'the leader sets the automatic party permissions' { Ask Server 'GameManager.partyBook.PartyOf(A).Permissions' } '31' 17
# The Party page's member cards: what each member does, how they are and how far away (the user's request). A stands by
# B first, so the distance is known, and B is hurt, so the health shown cannot be a default.
$null = Ask A 'stand(player(B))'
$null = Invoke-Script Server "$PSScriptRoot\hurt.cs" @{ ACCOUNT = $Mp.B; DAMAGE = '23' }
$hp = Ask Server 'player(B).Health'
$job = Get-PlayerJob B
Enter-Focus A
$null = Drive A 'tap:m', 'click:text=Party'
# Distance comes with the party's map pins, which take a moment.
$null = Wait-Until { $script:cards = @(Drive A 'find:class=drn-party-member')[0]; $script:cards -match '\d+ m\b' } 15
Check 'REQ-2' 'the Party page has a card for each member' ($cards -match '^2:') $cards
$theirs = "$(@($cards -replace '^\d+: ', '' -split ' \| ' | Where-Object { $_ -match '\d+ m\b' })[0])"
Check 'REQ-2' 'B''s card shows B''s job' ($job -and $job -notmatch '^ERR' -and $theirs -match "(?i)$([regex]::Escape(($job -replace '^.*\.', '')))") "server job $job; card $theirs"
$bars = @(Drive A 'find:type=DrnHudMeter')[0]   # the HUD's own bars, with no figures: two for each member
Check 'REQ-2' 'B''s card shows B''s health and armour' ($bars -match '^([4-9]|\d\d)') "server health $hp; bars $bars"
Check 'REQ-2' 'B''s card shows how far away B is' ($theirs -match '\b([0-9]) m\b') $theirs
See 'D-51,REQ-2' 'screenshot verdict, A''s picture: the Party page, Members tab: two cards with job, health and armour bars, and B''s distance.'
$null = Drive A 'click:text=Sharing'
Start-Sleep 2
$null = Invoke-Script Server "$PSScriptRoot\heal.cs" @{ ACCOUNT = $Mp.B }
See 'D-54' 'screenshot verdict, A''s picture: the Sharing tab with the party''s permissions.'
Exit-Focus A

$tag = [guid]::NewGuid().ToString('N').Substring(0, 6)   # a kept channel history must not count as this run's send
foreach ($who in 'A', 'B') { $null = Ask $who 'listen' }
$null = Ask A "chat.Say('/p party-ping-1-$tag')"
Start-Sleep 3
$heard = (Ask B 'heard') + ' ' + (Ask B 'DrnComms.Lines.pick(''Text'')')
Check 'D-62,R-58,C-03' 'B receives /p party chat' ($heard -match "party-ping-1-$tag") $heard
$null = Drive B 'tap:m', 'click:text=Messages', 'click:text=Channels'
Start-Sleep 1
See 'D-62,R-58,P-22' 'screenshot verdict, B''s picture: the party channel shows ping-1.'
$null = Drive B 'tap:escape'

$null = Ask B 'GameManager.RequestPartyLeave(new)'
Start-Sleep 2
Check 'D-51' 'B leaves' ((Get-Members) -notmatch $Mp.B) (Get-Members)
Expect-Soon 'REQ-2' 'after B leaves, B''s client holds no amount' { Get-HeldCash } '^null$' 15
# The same after a kick.
$null = Ask A 'GameManager.RequestPartyInvite(B, new)'
Start-Sleep 2
$null = Ask B 'GameManager.PartyAcceptCommand()'
Expect-Soon 'REQ-2' 'back in the party B''s client holds A''s cash again' { Get-HeldCash } "^$now$" 15
$null = Ask A 'GameManager.RequestPartyKick(Bs, new)'
Expect-Soon 'D-51' 'A kicks B' { [string](Get-Members) -notmatch $Mp.B } '^True$' 15
Expect-Soon 'REQ-2' 'after the kick B''s client holds no amount' { Get-HeldCash } '^null$' 15
foreach ($who in 'A', 'B') { $null = Ask $who 'listen' }
$null = Ask A "chat.Say('/p party-ping-2-$tag')"
Start-Sleep 3
# The sender gets their own party line back, so A's copy proves the message was sent while B was out.
$sent = (Ask A 'heard') + ' ' + (Ask A 'DrnComms.Lines.pick(''Text'')')
$heard = (Ask B 'heard') + ' ' + (Ask B 'DrnComms.Lines.pick(''Text'')')
Check 'P-22,R-58' 'a player who left no longer receives party chat' ($sent -match "party-ping-2-$tag" -and $heard -match '^\[' -and $heard -notmatch "party-ping-2-$tag") "A has $sent; B has $heard"
$null = Drive B 'tap:m', 'click:text=Messages', 'click:text=Channels'
Start-Sleep 1
See 'D-62,R-58,P-22' 'screenshot verdict, B''s picture: the party channel shows ping-1 and no ping-2.'
$null = Drive B 'tap:escape'

# Leave B in the party for the restart scenario.
$null = Ask A 'GameManager.RequestPartyInvite(B, new)'
Start-Sleep 2
$null = Ask B 'GameManager.PartyAcceptCommand()'
Start-Sleep 2
. "$PSScriptRoot\..\Input\Drive.ps1"
$null = Ask A 'stand(player(B))'
Expect-Soon 'R-59' 'A counts B as a party member' { Ask A 'DrnRosterModel.InMyParty(B, false)' } '^True$' 18
Enter-Focus A   # the party card and the column it sits in are drawn only for a focused client
$null = Invoke-Script A "$PSScriptRoot\lookat.cs"
# The card and the plate take a frame or more to appear after the party reaches A, so both are waited for.
$null = Wait-Until { $script:card = @(Drive A 'find:type=DrnPartyCard')[0]; $script:card -match '^[1-9]' } 10
$null = Wait-Until { $script:mark = @(Drive A 'find:class=party in=plate')[0]; $script:mark -match '^[1-9]' } 10
# On a miss, say whether the panel is absent, hidden (and by what) or has no size, and whether the HUD column and any
# nameplate are there at all.
if ($card -notmatch '^[1-9]') { $card = "$card $(@(Drive A 'why:DrnPartyCard')[0]) ; $(@(Drive A 'why:DrnLeftStack')[0]) ; party $(Ask A 'GameManager.LocalParty.Name')" }
if ($mark -notmatch '^[1-9]') { $mark = "$mark plates $(@(Drive A 'find:class=plate')[0]) ; $(@(Drive A 'why:DrnNameplate')[0]) ; B is $(Ask A 'player(B).WorldPosition'), A is $(Ask A 'me.WorldPosition')" }
Check 'R-59' 'A''s HUD shows the party card' ($card -match '^[1-9]') $card
# The member rows: job, health, armour and distance beside each name (PARTY REVAMP). Fails while the card shows names only.
$words = $card -replace '^[^'']*''', ''
Check 'R-59' 'the party card shows the member''s job' ($card -match '^[1-9]' -and $words -match '(?i)citizen|police|courier|mayor') $card
$bars = @(Drive A 'find:type=DrnPartyRow')[0]   # the HUD's own two bars, with no figures
Check 'R-59' 'the party card shows health and armour' ($bars -match '^[1-9]') $bars
Check 'R-59' 'the party card shows how far away the member is' ($card -match '^[1-9]' -and $words -match '\b\d+\s?m\b') $card
See 'R-59' 'In the screenshots: each member card reads clearly, with job, health and armour bars, and distance.'
Check 'R-59' 'B''s nameplate carries the party mark' ($mark -match '^[1-9]') $mark
See 'R-59' 'screenshot verdict, A''s picture: the party card "Crew" with both names at top left, and a group mark on B''s nameplate.'
See 'U5-52,U6-44' 'screenshot verdict, A''s picture: B''s nameplate over the player, readable, with name and job and nothing covering it.'
$null = Drive A 'tap:o'
Start-Sleep 2
See 'R-59' 'screenshot verdict, A''s picture: the scoreboard marks B as a party member.'
$null = Drive A 'tap:o'
$map = Invoke-Script A "$PSScriptRoot\citymap.cs"
See 'R-59' "screenshot verdict, A's picture: the City map with a party pin for B ($map)."
Exit-Focus A
Exit-Focus B
See 'D-55,D-57,D-58,R-70' 'Party physgun, tool gun and garage car grants, and the friendly-fire switch: try each with real input.'
