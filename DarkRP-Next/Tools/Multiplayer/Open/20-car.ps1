# Rows: H2-04. The car after its owner leaves (absent steps 2, 3 and 6 of 96-absent-owner).
function Get-Held([string]$id) { Invoke-Script Server "$PSScriptRoot\..\Scenarios\absent.cs" @{ ID = $id; A = "$($Mp.A)"; B = "$($Mp.B)" } }
function Get-CarOut {
    $null = Ask A "GameManager.RequestGarage('retrieve', '$car', new)"
    Start-Sleep 5
    Ask Server "find(DrnOwnedCarGuard).where('Account', A).first.GameObject.Id"
}
$out = "find(DrnOwnedCarGuard).where('Account', A).count"
$null = Ask A 'GameManager.RequestPartyGrant(B, 0, new)'
$null = Send-Console Server "rp_vehicle_grant $($Mp.A) drn.buggy"
Start-Sleep 3
$car = (Ask Server 'GameManager.Current.OwnedBook(A).Cars.Keys.first') -replace '-', ''
$c = Get-CarOut
if ($c -notmatch '^[0-9a-f-]{36}$') { Check 'H2-04' 'absent: A has a car out' $false "car $c"; return }
$null = Send-Console A 'disconnect'
$left = Wait-Ask Server $out '^0$' 15
Check 'H2-04' 'absent 2: A away, the empty car is stored' ($left -eq '0') "cars out: $left"
$joined = Restart-Client A
Start-Sleep 8
$c = Get-CarOut
$said = Get-Held $c
Check 'H2-04' 'absent 3: back, A owns the car again and B is refused' ($joined -and $said -match 'owner=A' -and $said -match 'aHas=True aMay=True' -and $said -match 'bHas=False bMay=False bRemove=False bCopy=False') $said
$null = Ask A 'GameManager.RequestPartyGrant(B, 16, new)'
Start-Sleep 2
$seat = "find(DrnOwnedCarGuard).where('Account', A).first.component('FourWheelVehicle').Seat"
$null = Ask B "stand($seat)"
$null = Ask B "press($seat)"
Start-Sleep 3
$sat = Ask Server "$seat.IsOccupied"
$null = Send-Console A 'disconnect'
Start-Sleep 5
$said = Get-Held $c
$still = Ask Server "$seat.IsOccupied"
Check 'H2-04' 'absent 6: A away with B in the car, the car is the host''s and B is refused tools and remover' `
    ($sat -eq 'True' -and $still -eq 'True' -and $said -match 'owner=host' -and $said -match 'bHas=False' -and $said -match 'bRemove=False') "sat $sat, still $still; $said"
$null = Ask B "$seat.AskToLeave(me.Controller)"
Start-Sleep 3
$joined = Restart-Client A
Start-Sleep 8
$said = Get-Held $c
Check 'H2-04' 'absent 6: A owns the car again' ($joined -and $said -match 'owner=A' -and (Ask Server $out) -eq '1') $said
$null = Ask A 'GameManager.RequestPartyGrant(B, 0, new)'
