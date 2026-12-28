# Rows: P-13, U6-37, U5-22, U4-16, U1-06. A owns a car: takes it out, only A may drive it until a party grant, stores it, and
# it leaves with its owner. The party part needs scenario party (run earlier in a full run).
# Setup: party
$car = "find(DrnOwnedCarGuard).where('Account', A)"
$seat = "$car.first.component('FourWheelVehicle').Seat"
$null = Send-Console Server "rp_vehicle_grant $($Mp.A) drn.buggy"
Start-Sleep 3
$id = (Ask Server 'GameManager.Current.OwnedBook(A).Cars.Keys.first') -replace '-', ''
Check 'P-13' 'A is given a car' ($id -match '^[0-9a-f]{32}$') $id
if ($id -notmatch '^[0-9a-f]{32}$') { return }
function Use-Garage([string]$who, [string]$action) {
    $null = Ask $who 'watch(GameManager.GarageReply)'
    $null = Ask $who "GameManager.RequestGarage('$action', '$id', new)"
    Start-Sleep 4
    Ask $who 'seen(GameManager.GarageReply)'
}
$null = Ask B 'stand(find(SpawnPoint).first)'
$taken = Use-Garage B 'retrieve'
Check 'P-13,U6-37' 'B cannot take out A''s car' ((Ask Server "$car.count") -eq '0' -and $taken -match ' ~ ' -and $taken -notmatch '~ retrieved ~') $taken
$null = Ask A 'stand(find(SpawnPoint).first)'
$out = Use-Garage A 'retrieve'
Check 'P-13,U6-37,U5-22' 'A takes the car out beside them' ((Ask Server "$car.count") -eq '1') $out
if ((Ask Server "$car.count") -ne '1') { return }
Check 'P-13' 'both players see the car' ((Ask A "$car.count") -eq '1' -and (Ask B "$car.count") -eq '1') ''
foreach ($who in 'A', 'B') { $null = Ask $who "stand($seat)" }
Start-Sleep 2
See 'P-13' 'screenshot verdict, vehicle: both pictures show A''s buggy in the street.'

function Sit([string]$who) {
    $null = Ask $who "stand($seat)"
    $said = Ask $who "press($seat)"
    Start-Sleep 3
    $said
}
function Stand-Up([string]$who) { $null = Ask $who "$seat.AskToLeave(me.Controller)"; Start-Sleep 3 }
$said = Sit B
Check 'P-13,U5-22' 'B is put out of A''s driver seat' ($said -match 'pressed=True' -and (Ask Server "$seat.IsOccupied") -eq 'False') $said
$said = Sit A
Check 'P-13,U5-22,U1-06' 'A can sit and drive' ((Ask Server "$seat.IsOccupied") -eq 'True') $said
See 'P-13' 'screenshot verdict, driving: A''s picture is from the driver seat with the driving panel.'
$band = Invoke-Script A "$PSScriptRoot\rideband.cs"
Check 'U4-16' 'the driving HUD is on while A is in the driver seat' ($band -and $band -notmatch 'none|ERR|rror') $band
$driving = $band -and $band -notmatch 'none|ERR|rror'
See 'U4-16' 'The driving panel''s look, and driving with real keys.'
Stand-Up A
$band = Invoke-Script A "$PSScriptRoot\rideband.cs"
Check 'U4-16' 'the driving HUD goes off when A gets out' ($driving -and $band -match 'none') "driving before $driving; $band"
if ((Ask Server 'GameManager.partyBook.PartyOf(A).Members.pick(''Account'')') -match $Mp.B) {
    $null = Ask A 'GameManager.RequestPartyPermissions(16, new)'
    Start-Sleep 3
    $free = (Ask Server "$seat.IsOccupied") -eq 'False'   # A still in the seat would read as B driving
    $said = Sit B
    $lent = $free -and (Ask Server "$seat.IsOccupied") -eq 'True'
    Check 'P-13,U6-37' 'with the party''s Vehicles permission B may drive' $lent "seat free before $free; $said"
    Stand-Up B
    $left = (Ask Server "$seat.IsOccupied") -eq 'False'
    $null = Ask A 'GameManager.RequestPartyPermissions(0, new)'
    Start-Sleep 3
    $said = Sit B
    Check 'P-13' 'without it B is put out again' ($lent -and $left -and $said -match 'pressed=True' -and (Ask Server "$seat.IsOccupied") -eq 'False') "lent $lent, B out first $left; $said"
} else { See 'P-13' 'Party Vehicles permission not run: B is not in A''s party (run the party scenario first).' }

$null = Ask A "stand($seat)"
$kept = Use-Garage A 'park'
Check 'P-13,U6-37' 'A stores the car' ((Ask Server "$car.count") -eq '0') $kept
$out = Use-Garage A 'retrieve'
$wasOut = (Ask Server "$car.count") -eq '1'
$back = Restart-Client A
$null = Wait-Ask Server "$car.count" '^0$' 25
Check 'P-13' 'a car left out goes when its owner leaves' ($wasOut -and $back -and (Ask Server "$car.count") -eq '0') "out before leaving: $wasOut; $out"
Expect 'P-13,U6-37' 'A still owns it after rejoining' ((Ask Server 'GameManager.Current.OwnedBook(A).Cars.Keys.first') -replace '-', '') "^$id$"
See 'P-13,U4-16' 'Passengers not scripted: the buggy, ambulance and service van prefabs each have only the driver chair, and a spawned chair never counts as a car''s passenger seat.'
