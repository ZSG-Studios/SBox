# Rows: H1-11. A courier run by one player: own reward, a second hand-in refused, the other player cannot take it.
# The old "rp start" / "rp deliver" route is refused (B-36).
. "$PSScriptRoot\..\Courier.ps1"
. "$PSScriptRoot\..\Input\Drive.ps1"
Start-Courier
Check 'H1-11' 'A is on courier duty' ((Ask Server "Businesses.IsOnDuty(conn(A), 'drn.courier')") -eq 'True') "job $(Get-PlayerJob A)"

# Aimed at clear ground, where the old command would have started a route.
$aimed = Invoke-Script A "$PSScriptRoot\courier.cs" @{ STEP = 'aim'; X = '0'; Y = '0'; Z = '0' }
$before = Get-Money A
$null = Ask A "GameManager.RoleplayCommand('start')"
Start-Sleep 2
$reply = Ask A 'find(PrivateReplies).first.entries.first.Text'
$null = Ask A "GameManager.RoleplayCommand('deliver')"
Start-Sleep 2
$route = Ask Server 'GameManager.sessions.at(conn(A).Id).Route.Active'
$after = Get-Money A
Check 'H1-11' 'rp start and rp deliver are refused: no route, no pay' ($aimed -match 'aimed' -and $reply -match 'dispatcher' -and $route -eq 'False' -and (Get-ParcelCount) -eq '0' -and $after.Bank + $after.Cash -le $before.Bank + $before.Cash) "$aimed; reply $reply; route active $route; $($before.Bank)+$($before.Cash) -> $($after.Bank)+$($after.Cash)"

$recipient = Start-Parcel
Check 'H1-11' 'A takes a parcel from the dispatcher' ($recipient -ne '') "recipient $recipient, parcels $(Get-ParcelCount)"
# An unfocused client opens no menu (screenchecks/shot-steps-23dec.md).
Enter-Focus A
if ($recipient -ne '') {
    # Saved picture for the verdict: the drop's pin on A's City map while carrying.
    $map = Invoke-Script A "$PSScriptRoot\citymap.cs"
    Check 'H1-11' 'A opens the City map while carrying the parcel' ($map -eq 'City map open') $map
    See 'H1-11' 'Shot A: the City map shows the Parcel drop pin.'
    if ($map -eq 'City map open') { $null = Ask A 'DrnMenuShell.Toggle()'; Start-Sleep 1 }
    $other = Send-Parcel $recipient B
    Check 'H1-11' 'B cannot hand over A''s parcel' ($other -notmatch 'CourierDeliver ~ None' -and (Get-ParcelCount) -eq '1') "B's reply: $other"
    $pay = Get-Money A
    $b = Get-Money B
    $first = Send-Parcel $recipient
    $paid = Get-Money A
    Check 'H1-11' 'A is paid for the delivery' ($first -match 'CourierDeliver ~ None' -and (Get-ParcelCount) -eq '0' -and $paid.Bank + $paid.Cash -gt $pay.Bank + $pay.Cash) "reply $first; $($pay.Bank)+$($pay.Cash) -> $($paid.Bank)+$($paid.Cash)"
    See 'H1-11' 'Shot A: cash and bank after the delivery; no delivery carried.'
    # A salary can arrive at any time, so the host's refusal, not the balance, shows the second hand-in paid nothing.
    $second = Send-Parcel $recipient
    Check 'H1-11' 'handing in again pays nothing' ($second -match 'CourierDeliver ~ NoSuchJob') "reply $second"
    $now = Get-Money B
    Check 'H1-11' 'B gets nothing for A''s parcel' ($now.Bank -eq $b.Bank -and $now.Cash -eq $b.Cash) "B $($b.Bank)+$($b.Cash) -> $($now.Bank)+$($now.Cash)"
}
$null = Drive A 'tap:m'
Start-Sleep 2
See 'R-67' 'The courier delivery counts once on the courier''s Home activity card.'
Exit-Focus A
$null = Send-Console A 'rp_business_duty drn.courier off'
