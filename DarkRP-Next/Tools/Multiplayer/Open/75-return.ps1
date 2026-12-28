# Rows: P-34, U5-25, H1-11, D-50, D-53, D-12, P-11, U5-46, L-01. B leaves and comes back, then the server restarts: money, items, job,
# party, hotbars, the building and its room, an item left on the ground, and the activity log.
# Setup: flat, party
$manager = 'GameManager.Current'
$members = 'GameManager.partyBook.PartyOf(B).Members.pick(''Account'')'
$dataRoot = Split-Path $Mp.Data
$site = "find(DrnStoreSite).where('GameObject', 'general_2').first"

function Get-ReturnApples {
    $null = Ask B "DrnLoadout.Read(0, '', false, false)"
    Start-Sleep 3
    $n = 0; foreach ($m in [regex]::Matches((Ask B "DrnLoadout.Items.where('Id', 'apple').pick('Count')"), '\d+')) { $n += [int]$m.Value }
    $n
}
# The client keeps a copy of the layout, so it is dropped first and only the host's answer counts.
function Get-ReturnLayout {
    $null = Ask B 'DrnLoadout.Detach(DrnLoadout.Inventory)'
    $null = Wait-Until { $null = Ask B "DrnLoadout.Read(0, '', false, false)"; Start-Sleep 3; (Ask B 'DrnLoadout.Layout') -match 'w:' } 24
    Ask B 'DrnLoadout.Layout'
}
# What the activity log's files hold.
function Get-ReturnLog {
    @(Get-ChildItem -LiteralPath "$dataRoot\drn_logs" -Filter *.jsonl -ErrorAction SilentlyContinue | Get-Content -Encoding UTF8 |
        ForEach-Object { try { $_ | ConvertFrom-Json } catch { } })
}

# ---- B gets something to lose
$null = Ask Server "$manager.OpenTenancy()"
$null = Ask Server 'GameManager.profiles.CreditOnce(A, 200000, new, null)'
$door = "find(DowntownDoor,'downtown.single187')"
$building = Ask Server "$door.first.component('DrnPropertyDoorStatus').GroupId"
$null = Ask A "GameManager.RequestTenancy(new, 1, '$building', 0, 0, 0, 'Room 1|downtown-single187')"
Start-Sleep 2
$room = Ask Server "$manager.tenancy.State.Rooms.last.Id"
$null = Ask A "GameManager.RequestTenancy(new, 3, '$room', '$($Mp.B)', 100, 3600)"
Start-Sleep 2
$null = Ask B "GameManager.RequestTenancy(new, 4, '$room', 0, 100, 3600)"
$tenant = Wait-Ask Server "$manager.tenancy.State.Leases.last.TenantId" "^$($Mp.B)$" 8
Check 'D-53' 'setup: B rents a room in A''s building' ($tenant -eq "$($Mp.B)") "building $building, room $room, tenant $tenant"

$null = Ask B "stand($site)"
$null = Ask B 'watch(GameManager.StoreReviewReply)'
$null = Ask B "GameManager.Current.RequestStoreSession($site.GameObject.Id)"
Start-Sleep 2
$null = Ask B "GameManager.Current.RequestStoreQuote($site.GameObject.Id, 'drn.apple', new)"
Start-Sleep 3
$quote = @((Ask B 'seen(GameManager.StoreReviewReply)') -split ' ~ ')
if ($quote.Count -eq 4) { $null = Ask B "GameManager.Current.RequestStoreConfirm('$($quote[3])')"; Start-Sleep 3 }
# Some of the money as cash, so both amounts are followed.
$null = Ask B 'stand(find(DrnAtm))'
$null = Ask B 'GameManager.Current.RequestAtmSession(find(DrnAtm).first.GameObject.Id)'
Start-Sleep 2
$null = Ask B 'GameManager.Current.RequestAtmMove(find(DrnAtm).first.GameObject.Id, 50, new, false)'
Start-Sleep 3
# An untouched layout is never saved, so one shortcut is moved to the third bar.
$null = Get-ReturnLayout
$null = Ask B "DrnLoadout.Send('swap', 0, 25, '', null)"
Start-Sleep 3
# The layout is read before the job: the courier's own pistol leaves with the job.
$layout = Get-ReturnLayout
function Start-Courier { $null = Ask B "GameManager.RoleplayCommand('courier')"; Wait-Ask Server 'GameManager.profiles.Get(conn(B).Id).Job' '(?i)courier' 10 }
$job = Start-Courier
$apples = Get-ReturnApples
$money = Get-Money B
$party = Ask Server $members
Check 'U5-25' 'setup: B has an apple, cash, a job, a party and a changed hotbar' `
    ($apples -ge 1 -and $money.Cash -ge 50 -and $job -match '(?i)courier' -and $party -match $Mp.A -and $layout -match 'w:') `
    "apples $apples, cash $($money.Cash), bank $($money.Bank), job $job, party $party, layout $layout"

# ---- B leaves and comes back to the running server
Check 'U5-25' 'B leaves and joins again' (Restart-Client B) ''
$now = Get-Money B
Check 'U5-25' 'B''s bank and cash come back' ($now.Bank -eq $money.Bank -and $now.Cash -eq $money.Cash) "$($money.Bank)/$($money.Cash) -> $($now.Bank)/$($now.Cash)"
$again = Get-ReturnApples
Check 'U5-25' 'B''s items come back' ($apples -ge 1 -and $again -eq $apples) "apples $apples -> $again"
# Jobs are temporary by design (Docs/Plan.md): leaving gives the job up, and its seat is free at once.
$jobNow = Get-PlayerJob B
Check 'P-34' 'B comes back as Citizen' ($job -match '(?i)courier' -and $jobNow -match '(?i)citizen') "$job -> $jobNow"
Check 'D-50' 'B is still in the party, and B''s own client shows it' `
    ($party -match $Mp.B -and (Ask Server $members) -eq $party -and (Wait-Ask B 'GameManager.LocalPartyState' 'Members|Crew' 10) -match 'Members|Crew') "$party; $(Ask B 'GameManager.LocalPartyState')"
$layoutNow = Get-ReturnLayout
Check 'U5-46' 'B''s hotbars come back' ($layout -match 'w:' -and $layoutNow -eq $layout) "$layout -> $layoutNow"
See 'U5-25' 'screenshot verdict, B''s picture: the HUD after coming back, with the changed hotbar.'

# ---- the server restarts with one of B's apples on the ground
$job = Start-Courier
Check 'P-34' 'B can take the only courier seat again' ($job -match '(?i)courier') $job
$null = Ask B "GameManager.RequestItemDrop(new, 'drn.apple', 1)"
Start-Sleep 3
$ground = Ask Server 'find(DrnItemDrop).count'
$held = Get-ReturnApples
Check 'D-12' 'setup: one apple lies on the ground' ($ground -eq '1' -and $held -eq $apples - 1) "on the ground $ground, B $apples -> $held"
$null = Ask B "chat.Say('return-marker')"
$a = Get-Money A; $b = Get-Money B
Start-Sleep 5   # the log is written every 2 s
$marked = @(Get-ReturnLog | Where-Object { "$($_.d)" -match 'return-marker' }).Count
$entries = @(Get-ReturnLog).Count
$from = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
foreach ($who in 'A', 'B') { $null = Send-Console $who 'disconnect' }
$null = Restart-Server
foreach ($who in 'A', 'B') { Check 'H1-11' "$who joins after the restart" (Restart-Client $who) '' }

$jobNow = Get-PlayerJob B
Check 'P-34' 'B is Citizen after the restart' ($job -match '(?i)courier' -and $jobNow -match '(?i)citizen') "$job -> $jobNow"
$a2 = Get-Money A; $b2 = Get-Money B
Check 'H1-11' 'both banks and cash are kept over the restart' ($a2.Bank -eq $a.Bank -and $a2.Cash -eq $a.Cash -and $b2.Bank -eq $b.Bank -and $b2.Cash -eq $b.Cash) `
    "A $($a.Bank)/$($a.Cash) -> $($a2.Bank)/$($a2.Cash); B $($b.Bank)/$($b.Cash) -> $($b2.Bank)/$($b2.Cash)"
$null = Ask Server "$manager.OpenTenancy()"
Expect 'D-53' 'A still owns the building' (Ask Server "$manager.TenancyOwner('$building')") "^$($Mp.A)$"
Check 'D-53' 'the room and B''s lease are kept' ((Ask Server "$manager.tenancy.State.Rooms.where('Id', '$room').count") -eq '1' -and
    (Ask Server "$manager.tenancy.State.Leases.where('RoomId', '$room').first.TenantId") -eq "$($Mp.B)") "room $room, tenant $(Ask Server "$manager.tenancy.State.Leases.where('RoomId', '$room').first.TenantId")"
Expect 'D-53' 'B still has rights on the room' (Ask Server "$manager.tenancy.Rights('$($Mp.B)', '$room')") 'All|^7$'
$after = Get-ReturnApples
$lying = Ask Server 'find(DrnItemDrop).count'
Check 'D-12,P-11' 'the apple left on the ground is back with B, once' ($held -eq $apples - 1 -and $after -eq $apples -and $lying -eq '0') "B $held at the restart, $after after it, on the ground $lying"
Check 'D-50' 'the party is kept over the restart' ((Ask Server $members) -eq $party) $party
Check 'U5-46' 'B''s hotbars are kept over the restart' ($layout -match 'w:' -and (Get-ReturnLayout) -eq $layout) $layout
$log = @(Get-ReturnLog)
Check 'L-01' 'the activity log keeps its entries over the restart and goes on' `
    ($marked -ge 1 -and @($log | Where-Object { "$($_.d)" -match 'return-marker' }).Count -eq $marked -and $log.Count -ge $entries -and
     @($log | Where-Object { $_.t -ge $from -and $_.a -eq 'joined' -and $_.u -eq $Mp.B }).Count -ge 1) "marker entries $marked, entries $entries -> $($log.Count)"
See 'L-01' 'The log is read from its files here; the staff log screen is not opened.'
$null = Ask B "DrnLoadout.Send('swap', 0, 25, '', null)"
