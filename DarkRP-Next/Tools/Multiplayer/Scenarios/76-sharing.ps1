# Rows: H2-04, H2-06, D-39, D-55, U3-15, U6-29, U6-31, R-70. A saves and withdraws grants with the Party page's own requests;
# B tries A's prop. Grants: Physgun 1, Tool 2, Use 4, Delete 32, Duplicate 64.
$rows = 'H2-04,D-39,D-55,U3-15,U6-29'
$null = Ask B 'GameManager.RequestPartyLeave(new)'          # 40-party leaves B in the party, which would grant by itself
Start-Sleep 2
# The prop is followed by its id: a rejoined owner has a new connection, and a failed query must not read as "deleted".
function New-Chair {
    $mine = "find(Ownable).where('Owner.SteamId', As)"
    $had = Ask Server "$mine.last.GameObject.Id"
    $null = Send-Console A 'spawn prop:models/sbox/home/bentwood_chair/bentwood_chair.vmdl'
    Start-Sleep 4
    $new = Ask Server "$mine.last.GameObject.Id"
    if ($new -ne $had -and $new -match '^[0-9a-f-]{36}$') { $new } else { "no new chair: $new" }
}
function Find-Chair { "find(Ownable).where('GameObject.Id', '$id')" }
$id = New-Chair
$prop = "$(Find-Chair).first.GameObject"
Expect $rows 'A has a prop to share' $id '^[0-9a-f-]{36}$'
$null = Ask B 'stand(player(A))'

function May([int]$right) { Ask Server "DrnPropGrants.HasAccess($prop, conn(B), $right)" }
function Grant([int]$rights) { $null = Ask A "GameManager.RequestPartyGrant(B, $rights, new)"; Start-Sleep 2 }
# A refusal only counts when B's request was really sent.
function Use-Menu([string]$call) { Invoke-Script B "$PSScriptRoot\share.cs" @{ CALL = $call; ID = $id } }
function Get-Solid { Ask Server "$prop.Tags.Has('nocollide_props')" }
function Get-Left { Ask Server "$(Find-Chair).count" }
function Get-Tint { Ask Server "$prop.component('Prop').Tint" }
function Paint([string]$colour) { Invoke-Script B "$PSScriptRoot\paint.cs" @{ ID = $id; COLOUR = $colour }; Start-Sleep 1 }

Grant 0
Check $rows 'with no grant B may not physgun, tool, delete or copy A''s prop' `
    ((May 1) -eq 'False' -and (May 2) -eq 'False' -and (May 32) -eq 'False' -and (May 64) -eq 'False') "$(May 1) $(May 2) $(May 32) $(May 64)"
$sent = Use-Menu 'SetCollisions'
Check "$rows,H2-06,U3-22,U5-12" 'with no grant B''s collision change is refused' ($sent -match 'sent' -and (Get-Solid) -eq 'False') "$(Get-Solid); $sent"
$plain = Get-Tint
$sent = Paint 'Red'
Check 'R-70' 'with no grant B''s tool gun does not paint A''s prop' ($sent -match 'paint sent' -and (Get-Tint) -eq $plain -and $plain -notmatch '^ERR') "$plain -> $(Get-Tint); $sent"
$null = Ask B "stand($(Find-Chair))"
See 'R-70' 'B with the Colour tool: A''s prop keeps its colour, no grant.'

Grant 1
Check $rows 'a Physgun grant gives the physgun and nothing else' ((May 1) -eq 'True' -and (May 2) -eq 'False' -and (May 32) -eq 'False') "$(May 1) $(May 2) $(May 32)"

Grant 2
$sent = Use-Menu 'SetCollisions'
Check "$rows,R-70" 'a Tool grant lets B change collisions' ((Get-Solid) -eq 'True') (Get-Solid)
$sent = Paint 'Red'
$painted = Get-Tint
Check 'R-70' 'a Tool grant lets B''s tool gun paint it' ($painted -ne $plain -and $painted -notmatch '^ERR') "$plain -> $painted"
$null = Ask B "stand($(Find-Chair))"
See 'R-70' 'B with the Colour tool: A''s prop is red under the Tool grant.'
$sent = Use-Menu 'DeleteInspectedObject'
Check "$rows,H2-06" 'a Tool grant does not delete' ($sent -match 'sent' -and (Get-Left) -eq '1') "left $(Get-Left); $sent"

Grant 4
Expect $rows 'a Use grant opens the build''s keypad' (Ask Server "DrnSafeguardBridge.UseAllows(conn(B), $prop)") '^True$'
Grant 64
Check $rows 'a Duplicate grant allows the copy and not the physgun' ((May 64) -eq 'True' -and (May 1) -eq 'False') "$(May 64) $(May 1)"

Grant 1
$held = May 1
$null = Send-Console A 'disconnect'
Start-Sleep 3
$away = Ask Server "DrnPropGrants.Shared(conn(B), $prop, 1)"
Check "$rows,H2-06" 'the saved grant holds while the owner is away' ($held -eq 'True' -and $away -eq 'True') "before $held, away $away"
$joined = Restart-Client A
Start-Sleep 5
Check $rows 'the saved grant is there when the owner rejoins' ($joined -and (May 1) -eq 'True') (May 1)

$held = May 1
Grant 0
Check "$rows,U6-31" 'withdrawing the grant stops B at once' ($held -eq 'True' -and (May 1) -eq 'False') "$held -> $(May 1)"
$sent = Paint 'Green'
Check 'R-70' 'after the grant is withdrawn the tool gun is refused again' ($sent -match 'paint sent' -and $painted -ne $plain -and (Get-Tint) -eq $painted) "$painted -> $(Get-Tint); $sent"

$null = Ask A 'GameManager.RequestPartyFriend(B, true, new)'
$null = Ask A 'GameManager.RequestPartyGrantFriends(1, new)'
Start-Sleep 2
$friend = May 1
Check $rows 'a friends grant reaches a friend' ($friend -eq 'True') $friend
$null = Ask A 'GameManager.RequestPartyFriend(B, false, new)'
Start-Sleep 2
Check $rows 'and stops when the friend is removed' ($friend -eq 'True' -and (May 1) -eq 'False') "$friend -> $(May 1)"
$null = Ask A 'GameManager.RequestPartyGrantFriends(0, new)'
Start-Sleep 2

$null = Ask A 'GameManager.RequestPartyInvite(B, new)'
Start-Sleep 2
$null = Ask B 'GameManager.PartyAcceptCommand()'
Start-Sleep 2
$null = Ask A 'GameManager.RequestPartyPermissions(31, new)'
Start-Sleep 2
Check $rows 'the party set gives B physgun and tools with no row, and no delete or copy' `
    ((May 1) -eq 'True' -and (May 2) -eq 'True' -and (May 32) -eq 'False' -and (May 64) -eq 'False') "$(May 1) $(May 2) $(May 32) $(May 64)"

$null = Ask B 'GameManager.RequestPartyLeave(new)'
Start-Sleep 2
Grant 32
$sent = Use-Menu 'DeleteInspectedObject'
Check "$rows,H2-06" 'a Delete grant lets B delete it' ($sent -match 'sent' -and (Get-Left) -eq '0') "left $(Get-Left); $sent"
Grant 0
# The first chair is gone; the box checks below need one.
$id = New-Chair
$prop = "$(Find-Chair).first.GameObject"
Expect 'U3-15' 'A has a prop for the sharing boxes' $id '^[0-9a-f-]{36}$'

# The boxes themselves: A clicks B's Tool box on the Party page, on and off again; the host answers for B.
. "$PSScriptRoot\..\Input\Drive.ps1"
Grant 1
Enter-Focus A
$null = Ask A "DrnMenu.ShowPage('party')"
Start-Sleep 2
$null = Drive A 'click:text=Sharing'   # the permission boxes are on their own tab
Start-Sleep 2
# Seven columns a row, Tool second; B's is the only grant row and the last one.
$boxes = [int](@(Drive A 'find:class=drn-party-col')[0] -replace ':.*$')
$tool = "click:class=drn-party-col nth=$($boxes - 5)"
$null = Drive A $tool
Start-Sleep 3
$on = May 2
See 'U3-15' 'screenshot verdict, A''s picture: the Party page permissions with B''s Tool box ticked.'
$null = Drive A $tool
Start-Sleep 3
$off = May 2
Check 'U3-15,U6-31' 'A''s click on B''s Tool box grants, and a second click takes it back' ($boxes -ge 14 -and $on -eq 'True' -and $off -eq 'False') "boxes $boxes; $on -> $off"
Exit-Focus A
Grant 0

# Put B back in the party for the restart scenario.
$null = Ask A 'GameManager.RequestPartyInvite(B, new)'
Start-Sleep 2
$null = Ask B 'GameManager.PartyAcceptCommand()'
Start-Sleep 2
See 'R-70,D-55' 'Not in this picture, by real input: B holds A''s shared prop with the physgun and uses the tool gun on it; refused again once A unticks it.'
See 'U3-15,U6-31' 'Not in this picture, by hand: the sharing boxes in Utilities, My builds.'
