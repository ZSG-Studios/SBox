# Rows: P-13, U6-37. Passenger seats of an owned car: owner, stranger without and with a driver, and a player given
# Vehicles through the party. Seats are refused as the rider sits down, so each case sits afresh.
# Setup: party
$car = "find(DrnOwnedCarGuard).where('Account', A)"
$wheel = "$car.first.component('FourWheelVehicle').Seat"
$back = "find(BaseChair,'passenger_seat')"
$null = Send-Console Server "rp_vehicle_grant $($Mp.A) drn.taxi"
Start-Sleep 3
$id = (Ask Server 'GameManager.Current.OwnedBook(A).Cars.Keys.last') -replace '-', ''
$null = Ask A 'stand(find(SpawnPoint).first)'
$null = Ask A "GameManager.RequestGarage('retrieve', '$id', new)"
Start-Sleep 6
if ((Ask Server "$car.count") -ne '1') { Check 'P-13' 'A takes the taxi out' $false "id $id"; return }
function Sit([string]$who, [string]$seat) { $null = Ask $who "stand($seat)"; $null = Ask $who "press($seat)"; Start-Sleep 3 }
function Get-Taken([string]$seat) { Ask Server "$seat.first.IsOccupied" }
function Stand-Up([string]$who, [string]$seat) { $null = Ask $who "$seat.first.AskToLeave(me.Controller)"; Start-Sleep 3 }
function Get-WheelTaken { Ask Server "$wheel.IsOccupied" }
Sit A $back
Check 'P-13' 'the owner sits in the passenger seat' ((Get-Taken $back) -eq 'True') (Get-Taken $back)
Stand-Up A $back
Sit B $back
Check 'P-13,U6-37' 'a stranger is put out of the passenger seat with nobody at the wheel' ((Get-Taken $back) -eq 'False') (Get-Taken $back)
$null = Ask A "stand($wheel)"; $null = Ask A "press($wheel)"; Start-Sleep 3
Sit B $back
Check 'P-13,U6-37' 'a stranger rides while the owner drives' ((Get-WheelTaken) -eq 'True' -and (Get-Taken $back) -eq 'True') "wheel $(Get-WheelTaken), back $(Get-Taken $back)"
See 'P-13' 'screenshot verdict, passenger: B sits in the taxi''s passenger seat, A at the wheel.'
Stand-Up B $back
$null = Ask A "$wheel.AskToLeave(me.Controller)"; Start-Sleep 3
if ((Ask Server 'GameManager.partyBook.PartyOf(A).Members.pick(''Account'')') -notmatch $Mp.B) { See 'P-13' 'Shared passenger not run: B is not in A''s party.'; return }
$null = Ask A 'GameManager.RequestPartyPermissions(16, new)'
Start-Sleep 3
Sit B $back
Check 'P-13,U6-37' 'with Vehicles from the party B rides with nobody at the wheel' ((Get-Taken $back) -eq 'True') (Get-Taken $back)
Stand-Up B $back
$null = Ask A 'GameManager.RequestPartyPermissions(0, new)'
See 'P-13' 'Locked map car not scripted: the test map has no car and the guest-pass stand-in has no passenger chair.'
