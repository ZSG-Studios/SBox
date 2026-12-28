# Rows: P-13, U6-37, U5-30, P-42, U4-12, R-02. B buys the Street Front, only the owner can sell it, each side sees only
# its own titles, and the sale pays back once. A's flat (scenario property) is left alone for the restart scenario.
$door = "find(DrnPropertyDoorStatus).where('GroupId', 'downtown.trade_door086').first"
$before = Get-Money B
$quote = Buy-Door B $door
$owner = Ask Server "$door.OwnerSteamId"
Check 'P-13,U6-37' 'B buys the Street Front' ($owner -eq $Mp.B) "owner $owner; quote $quote"
if ($owner -ne $Mp.B) { return }
$price = [long]@($quote -split ' ~ ')[2]
$after = Get-Money B
Check 'P-13' 'B is charged the quoted price once' (($before.Bank + $before.Cash) - ($after.Bank + $after.Cash) -eq $price) "price $price, $($before.Bank)+$($before.Cash) -> $($after.Bank)+$($after.Cash)"
Check 'U4-12' 'both players see the same owner on the door' ((Ask A "$door.OwnerSteamId") -eq $Mp.B -and (Ask B "$door.OwnerSteamId") -eq $Mp.B) "A $(Ask A "$door.OwnerSteamId"), B $(Ask B "$door.OwnerSteamId")"
$null = Ask A "stand($door)"
$null = Ask B "stand($door)"
Start-Sleep 2
See 'P-13' 'screenshot verdict, sale: both pictures show the Street Front label with B as owner.'

$again = Buy-Door A $door
Check 'P-13,U5-30' 'A cannot buy what B owns' ((Ask Server "$door.OwnerSteamId") -eq $Mp.B -and $again -match '~ Owned$') $again
$null = Ask A "stand($door)"
$null = Ask A 'watch(GameManager.PropertyReleaseReply)'
$null = Ask A 'GameManager.RequestPropertyRelease(new)'
Expect-Soon 'P-13,U5-30' 'A cannot sell what B owns' { Ask A 'seen(GameManager.PropertyReleaseReply)' } '~ NotOwner$' 18

function Read-Titles([string]$who) {
    $null = Ask $who 'watch(GameManager.MyPropertyAccessReply)'
    $null = Ask $who 'GameManager.RequestMyPropertyAccess(new)'
    Start-Sleep 3
    Ask $who 'seen(GameManager.MyPropertyAccessReply)'
}
$mine = Read-Titles B
Expect 'P-42' 'B''s list holds the one property B owns' $mine '~ Ok ~ \[DrnPropertyAccess\]$'
$theirs = Read-Titles A
$aOwns = [int](Ask Server "find(DrnPropertyDoorStatus).where('OwnerSteamId', As).pick('GroupId').count")
Check 'P-42' 'A''s list does not include B''s property' ($theirs -match '~ Ok ~ ' -and ([regex]::Matches($theirs, 'DrnPropertyAccess')).Count -le $aOwns) "A owns $aOwns door(s); $theirs"

$sellFrom = Get-Money B
$null = Ask B "stand($door)"
$null = Ask B 'watch(GameManager.PropertyReleaseReply)'
$null = Ask B 'watch(GameManager.PropertyReleaseResult)'
$null = Ask B 'GameManager.RequestPropertyRelease(new)'
Start-Sleep 3
$offer = @((Ask B 'seen(GameManager.PropertyReleaseReply)') -split ' ~ ')
Check 'P-13,U6-37' 'B is offered a refund for the sale' ($offer.Count -eq 5 -and $offer[4] -eq 'None') ($offer -join ' / ')
if ($offer.Count -ne 5 -or $offer[4] -ne 'None') { return }
$null = Ask B "GameManager.ConfirmPropertyRelease('$($offer[1])')"
Start-Sleep 4
$result = Ask B 'seen(GameManager.PropertyReleaseResult)'
Expect 'P-13,U6-37' 'the sale completes' $result '~ True ~'
Check 'P-13' 'the property is vacant for everyone' ((Ask Server "$door.OwnerSteamId") -eq '0' -and (Ask A "$door.OwnerSteamId") -eq '0') (Ask Server "$door.OwnerSteamId")
$null = Ask A "stand($door)"
$null = Ask B "stand($door)"
Start-Sleep 2
See 'P-13' 'screenshot verdict, after the release: both pictures show the Street Front for sale, with no owner.'
# The public call drops a repeated code on the client, so send the request itself to make the host refuse it.
$null = Ask B "GameManager.Current.SubmitPropertyRelease('$($offer[1])')"
Start-Sleep 3
$sold = Get-Money B
Check 'P-13,U6-37' 'the refund is paid once, also after confirming again' (($sold.Bank + $sold.Cash) - ($sellFrom.Bank + $sellFrom.Cash) -eq [long]$offer[2]) "refund $($offer[2]), $($sellFrom.Bank)+$($sellFrom.Cash) -> $($sold.Bank)+$($sold.Cash)"
. "$PSScriptRoot\..\Input\Drive.ps1"
foreach ($who in 'A', 'B') {
    $null = Ask $who "stand($door)"
    Start-Sleep 2
    Enter-Focus $who
    $label = @(Drive $who 'find:class=door-card')[0]
    Check 'U5-52,U6-44' "$who sees the door label beside the door" ($label -match '^[1-9]') $label
    Exit-Focus $who
}
See 'U4-12,U5-52,U6-44' 'Look at the Street Front door as owner and as the other player: title, owner, lock state and prompt.'
