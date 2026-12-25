# Rows: RENT. Buy a building, let a room to another player, door rights, rent charged, eviction (Docs/Property-Buildings.md).
# Rules: DrnTenancy (rent is hourly at the shortest, so due rent is forced by editing the saved lease). Never run.
$manager = 'GameManager.Current'
if ((Ask Server "$manager.tenancy") -match '^ERR') { See 'RENT' 'Not run: this build has no room rentals yet.'; return }
. "$PSScriptRoot\..\Input\Drive.ps1"
# The saved rooms are opened on the first tick; ask for them now so the owner lookup below has its map.
$null = Ask Server "$manager.OpenTenancy()"
function Send-Tenancy([string]$who, [int]$action, [string]$rest) {
    $null = Ask $who "GameManager.RequestTenancy(new, $action, $rest)"
    Start-Sleep 2
}
function Get-Rights([string]$who) { Ask Server "$manager.tenancy.Rights('$($Mp[$who])', '$room')" }

# Buy the building. Its price is the sum of its units, so credit well over one flat.
$null = Ask Server 'GameManager.profiles.CreditOnce(A, 200000, new, null)'
Use-Flat
$door = "find(DowntownDoor,'downtown.single187')"
$building = Ask Server "$door.first.component('DrnPropertyDoorStatus').GroupId"
Expect 'RENT' 'A owns the building' (Ask Server "$manager.TenancyOwner('$building')") "^$($Mp.A)$"
# A flat has several doors, so the room is made from the one the lock steps use (its key is the opening id with a dash).
$key = 'downtown-single187'

Send-Tenancy A 1 "'$building', 0, 0, 0, 'Room 1|$key'"
$room = Ask Server "$manager.tenancy.State.Rooms.last.Id"
if (!$room -or $room -match '^(ERR|null)') { Check 'RENT' 'A makes a room from a door' $false "$building $key : $room"; return }
Check 'RENT' 'A makes a room from a door' $true "$room in $building, door $key"

# Invite a tenant: B is told, accepts the exact terms and pays the first period.
$a0 = Get-Money A; $b0 = Get-Money B
Enter-Focus B
Send-Tenancy A 3 "'$room', '$($Mp.B)', 100, 3600"
Expect-Soon 'RENT' 'B sees the room offer' { @(Drive B 'find:type=Label text=offers you a room')[0] } '^[1-9]' 8
Exit-Focus B
Expect 'RENT' 'nobody is charged before accepting' "$((Get-Money B).Bank)" "^$($b0.Bank)$"
Send-Tenancy B 4 "'$room', 0, 100, 3600"
Expect-Soon 'RENT' 'B is the tenant' { Ask Server "$manager.tenancy.State.Leases.last.TenantId" } "^$($Mp.B)$" 8
$a1 = Get-Money A; $b1 = Get-Money B
Check 'RENT' 'the first rent moves bank to bank once' ($b0.Bank - $b1.Bank -eq 100 -and $a1.Bank - $a0.Bank -ge 100) "A $($a0.Bank) -> $($a1.Bank), B $($b0.Bank) -> $($b1.Bank)"

# Permissions: a let room is the tenant's.
Check 'RENT' 'the tenant holds every right and the owner none' ((Get-Rights B) -match 'All|^7$' -and (Get-Rights A) -match 'None|^0$') "B $(Get-Rights B), A $(Get-Rights A)"
$null = Ask B "stand($door)"
$null = Ask B "$door.first.UseKeys(true)"
Expect-Soon 'RENT' 'the tenant locks the room door' { Ask Server "$door.first.IsLocked" } 'True' 17
$null = Ask A "stand($door)"
$null = Ask A "$door.first.UseKeys(false)"
Start-Sleep 3
Expect 'RENT' 'the owner cannot unlock a let room' (Ask Server "$door.first.IsLocked") 'True'
Send-Tenancy B 6 "'$room', '$($Mp.A)', 1"
Check 'RENT' 'the tenant gives the owner the open right only' ((Get-Rights A) -match 'Open|^1$' -and (Get-Rights A) -notmatch 'Lock|All') (Get-Rights A)
Expect 'RENT' 'a let building cannot be released' (Ask Server "$manager.BuildingLet('$building')") 'True'

# Rent recurs no more often than hourly, so move the saved lease into the past with the server stopped.
function Edit-Lease([hashtable]$values) {
    Stop-Instance 'Server'
    Copy-Item "$($Mp.Stage)\server.out" "$($Mp.Stage)\server-before-restart.out" -Force
    $newest = Get-ChildItem "$(Split-Path $Mp.Data)\drn_tenancy\*.json" |
        Sort-Object { (Get-Content -LiteralPath $_.FullName -Raw | ConvertFrom-Json).Sequence } | Select-Object -Last 1
    if (!$newest) { Start-TestServer; throw 'no saved tenancy file' }
    $text = [IO.File]::ReadAllText($newest.FullName)
    foreach ($name in $values.Keys) { $text = $text -replace "(`"$name`"\s*:\s*)\d+", "`${1}$($values[$name])" }
    [IO.File]::WriteAllText($newest.FullName, $text)
    Start-TestServer
    foreach ($who in 'A', 'B') { $null = Restart-Client $who }
}

$a2 = Get-Money A; $b2 = Get-Money B
Edit-Lease @{ PaidUntil = 1 }
Expect-Soon 'RENT' 'the due rent is charged after a restart' { "$($b2.Bank - (Get-Money B).Bank)" } '^100$' 60
$a3 = Get-Money A
Check 'RENT' 'the owner receives the due rent' ($a3.Bank - $a2.Bank -ge 100) "A $($a2.Bank) -> $($a3.Bank)"

# Eviction: rent B cannot pay with the 24 h of grace all but used up. (Rent is edited in the lease, offers are gone.)
Edit-Lease @{ Rent = 99999999; PaidUntil = 2; OverdueSince = 2; OverdueSeconds = 86399; LastTried = 2 }   # 2: with 1 the charge key repeats
Expect-Soon 'RENT' 'the unpaid tenant is evicted' { Ask Server "$manager.tenancy.State.Leases.count" } '^0$' 60
Check 'RENT' 'the evicted tenant has no rights on the room' ((Get-Rights B) -match 'None|^0$') (Get-Rights B)
See 'RENT' 'In the screenshots and by hand: the Property page and door card show building, room, tenant and rent due; B reads the eviction notice.'

Send-Tenancy A 2 "'$room'"
$null = Ask A "stand($door)"
$null = Ask A "$door.first.UseKeys(false)"
