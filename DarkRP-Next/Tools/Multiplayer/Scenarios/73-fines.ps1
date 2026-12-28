# Rows: B-26, B-24, R-67 (Businesses M5). A police fine reaches the treasury once; A pays B's taxi fare once, split once.
# Setup: police
$nameB = Ask Server 'conn(B).DisplayName'
$nameA = Ask Server 'conn(A).DisplayName'
if ((Ask Server 'GameManager.Current.IsPoliceOnDuty(conn(B))') -ne 'True') {
    See 'B-26' 'Not run: B could not go on police duty (A has to be the Mayor, as after the election scenario).'
} else {
    $city = [long](Ask Server 'Businesses.Treasury')
    $money = Get-Money A
    $null = Ask B 'stand(player(A))'
    Start-Sleep 2
    $null = Send-Console B "rp_fine $nameA 10 test"
    Start-Sleep 6
    $first = [long](Ask Server 'Businesses.Treasury')
    Start-Sleep 6
    $later = [long](Ask Server 'Businesses.Treasury')
    $now = Get-Money A
    Check 'B-26' 'the fine reaches the treasury once' ($first -eq $city + 10 -and $later -eq $first) "treasury $city -> $first -> $later; A $($money.Bank)+$($money.Cash) -> $($now.Bank)+$($now.Cash)"
    $null = Send-Console B 'rp_business_duty drn.police off'
}

# A player holds only so many jobs: B leaves the police (from here or 68-police) before joining the taxi company.
$null = Ask A "GameManager.RequestCityDismiss('drn.police', new)"
Start-Sleep 2
# Taxi: A runs a company, B drives for it in B's own car.
$mine = "GameManager.businessBook.All.where('Type', 'service.taxi').where('Owner', As).pick('Id').first"
# A company is registered at a free building its founder owns and is looking at (not the store's).
$flat = "find(DowntownDoor,'downtown.single187')"
$null = Ask Server 'GameManager.profiles.CreditOnce(A, 10000, new, null)'
if ((Ask Server "$flat.first.component('DrnPropertyDoorStatus').OwnerSteamId") -ne $Mp.A) { $null = Buy-Door A "$flat.first" }
$null = Ask A "stand($flat)"
Start-Sleep 2
$null = Ask A "GameManager.RequestBusinessRegister('service.taxi', 'Test Cabs', new)"
Start-Sleep 4
$id = Ask Server $mine
if (!$id -or $id -match '^(ERR|null)') { Check 'B-24' 'A registers a taxi company' $false $id; return }
$null = Ask A "GameManager.RequestBusinessInvite('$id', B, 'driver', new)"
Start-Sleep 3
$null = Send-Console B "rp_business_accept $id"
$null = Ask Server "Businesses.SetSite('$id', player(B).WorldPosition)"
Start-Sleep 3
$null = Send-Console B "rp_business_duty $id on"
$null = Send-Console Server "rp_vehicle_grant $($Mp.B) drn.buggy"
Start-Sleep 3
$car = (Ask Server 'GameManager.Current.OwnedBook(B).Cars.Keys.first') -replace '-', ''
$null = Ask B "GameManager.RequestGarage('retrieve', '$car', new)"
Start-Sleep 5
$seat = "find(DrnOwnedCarGuard).where('Account', B).first.component('FourWheelVehicle').Seat"
$null = Ask B "stand($seat)"
$null = Ask B "press($seat)"
Start-Sleep 3
$null = Ask A 'stand(player(B))'
$null = Send-Console A "rp_taxi_call $id"
Start-Sleep 3
$null = Send-Console B 'rp_taxi_accept 1'
Start-Sleep 3
$null = Ask A 'stand(player(B))'
$null = Send-Console B 'rp_fare_start'
Start-Sleep 5
$a0 = Get-Money A
$b0 = Get-Money B
$till = [long](Ask Server "Businesses.Balance('$id')")
$null = Send-Console B 'rp_fare_end'
Start-Sleep 4
$null = Send-Console A 'rp_fare_end'
Start-Sleep 4
$a1 = Get-Money A
$b1 = Get-Money B
$paid = $a0.Bank + $a0.Cash - $a1.Bank - $a1.Cash
$driver = $b1.Bank + $b1.Cash - $b0.Bank - $b0.Cash
$kept = [long](Ask Server "Businesses.Balance('$id')") - $till
Check 'B-24' 'A pays the fare once, split between B and the company' ($paid -gt 0 -and $driver + $kept -le $paid -and $driver -gt 0 -and $kept -gt 0) "A paid $paid, B got $driver, company $kept (a job salary in the same seconds would add to B)"
$null = Send-Console B "rp_business_duty $id off"
See 'R-67' 'B''s Home activity card counts the fare once. The repair variant needs a damaged car.'
