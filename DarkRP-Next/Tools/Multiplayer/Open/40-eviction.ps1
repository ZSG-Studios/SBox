# Rows: RENT. Only the eviction. PaidUntil is 2: a second forced rent with PaidUntil 1 reuses the charge key.
$manager = 'GameManager.Current'
$null = Ask Server "$manager.OpenTenancy()"
function Send-Tenancy([string]$who, [int]$action, [string]$rest) { $null = Ask $who "GameManager.RequestTenancy(new, $action, $rest)"; Start-Sleep 2 }
$null = Ask Server 'GameManager.profiles.CreditOnce(A, 200000, new, null)'
Use-Flat
$door = "find(DowntownDoor,'downtown.single187')"
$building = Ask Server "$door.first.component('DrnPropertyDoorStatus').GroupId"
Send-Tenancy A 1 "'$building', 0, 0, 0, 'Room 1|downtown-single187'"
$room = Ask Server "$manager.tenancy.State.Rooms.last.Id"
Send-Tenancy A 3 "'$room', '$($Mp.B)', 100, 3600"
Send-Tenancy B 4 "'$room', 0, 100, 3600"
$tenant = Wait-Ask Server "$manager.tenancy.State.Leases.last.TenantId" "^$($Mp.B)$" 8
if ($tenant -ne "$($Mp.B)") { Check 'RENT' 'setup: B rents a room' $false "building $building, room $room, tenant $tenant"; return }
Stop-Instance 'Server'
Copy-Item "$($Mp.Stage)\server.out" "$($Mp.Stage)\server-before-restart.out" -Force
$newest = Get-ChildItem "$(Split-Path $Mp.Data)\drn_tenancy\*.json" |
    Sort-Object { (Get-Content -LiteralPath $_.FullName -Raw | ConvertFrom-Json).Sequence } | Select-Object -Last 1
if (!$newest) { Start-TestServer; throw 'no saved tenancy file' }
$text = [IO.File]::ReadAllText($newest.FullName)
$values = @{ Rent = 99999999; PaidUntil = 2; OverdueSince = 2; OverdueSeconds = 86399; LastTried = 2 }
foreach ($name in $values.Keys) { $text = $text -replace "(`"$name`"\s*:\s*)\d+", "`${1}$($values[$name])" }
[IO.File]::WriteAllText($newest.FullName, $text)
Start-TestServer
foreach ($who in 'A', 'B') { $null = Restart-Client $who }
Expect-Soon 'RENT' 'the unpaid tenant is evicted' { Ask Server "$manager.tenancy.State.Leases.count" } '^0$' 60
$rights = Ask Server "$manager.tenancy.Rights('$($Mp.B)', '$room')"
Check 'RENT' 'the evicted tenant has no rights on the room' ($rights -match 'None|^0$') $rights
