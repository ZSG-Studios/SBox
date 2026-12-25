# Rows: R-02, P-40, P-13. Nobody can buy a City Hall door; two buyers racing for one property give exactly one owner.
$gov = "find(DowntownDoor,'downtown.door010').first.component('DrnPropertyDoorStatus')"
foreach ($who in 'A', 'B') {
    $quote = Buy-Door $who "find(DowntownDoor,'downtown.door010').first"
    Check 'R-02' "$who cannot buy a City Hall door" ($quote -match ' ~ ' -and $quote -notmatch '~ None$' -and (Ask Server "$gov.OwnerSteamId") -notmatch "$($Mp.A)|$($Mp.B)") $quote
}

$door = "find(DrnPropertyDoorStatus).where('GroupId', 'downtown.trade_door086').first"
if ((Ask Server "$door.OwnerSteamId") -ne '0') { Check 'P-40' 'the Street Front is vacant for the race' $false (Ask Server "$door.OwnerSteamId"); return }
$codes = @{}
# Both must be able to pay, or the second quote answers Funds and there is no race.
foreach ($who in 'A', 'B') { $null = Ask Server "GameManager.profiles.CreditOnce($who, 10000, new, null)" }
foreach ($who in 'A', 'B') {
    $null = Ask $who "stand($door)"
    $null = Ask $who 'watch(GameManager.PropertyQuoteReply)'
    $null = Ask $who 'watch(GameManager.PropertyPurchaseResult)'
    $null = Ask $who 'GameManager.RequestPropertyQuote(new)'
    Start-Sleep 3
    $codes[$who] = @((Ask $who 'seen(GameManager.PropertyQuoteReply)') -split ' ~ ')
}
Check 'P-40' 'both players get a quote for the vacant front' ($codes.A.Count -eq 5 -and $codes.B.Count -eq 5 -and $codes.A[4] -eq 'None' -and $codes.B[4] -eq 'None') "A $($codes.A -join ' / '); B $($codes.B -join ' / ')"
if ($codes.A.Count -ne 5 -or $codes.B.Count -ne 5) { return }
$a0 = Get-Money A; $b0 = Get-Money B
$null = Invoke-Race "GameManager.ConfirmPropertyPurchase('$($codes.A[1])')" "GameManager.ConfirmPropertyPurchase('$($codes.B[1])')"
Start-Sleep 6
$winner = Ask Server "$door.OwnerSteamId"
$a1 = Get-Money A; $b1 = Get-Money B
$paidA = $a0.Bank + $a0.Cash - $a1.Bank - $a1.Cash
$paidB = $b0.Bank + $b0.Cash - $b1.Bank - $b1.Cash
Check 'P-40,P-13' 'exactly one of them owns it' ($winner -eq $Mp.A -or $winner -eq $Mp.B) "owner $winner"
$saidA = Ask A 'seen(GameManager.PropertyPurchaseResult)'
$saidB = Ask B 'seen(GameManager.PropertyPurchaseResult)'
# The loser must have been answered with a refusal, or there was no race.
Check 'P-40,P-13' 'only the winner pays' (($winner -eq $Mp.A -and $paidA -gt 0 -and $paidB -eq 0 -and $saidB -match '~ False ~') -or ($winner -eq $Mp.B -and $paidB -gt 0 -and $paidA -eq 0 -and $saidA -match '~ False ~')) "A paid $paidA, B paid $paidB; A: $saidA; B: $saidB"
# Leave the front vacant again.
$who = if ($winner -eq $Mp.A) { 'A' } elseif ($winner -eq $Mp.B) { 'B' } else { return }
$null = Ask $who "stand($door)"
$null = Ask $who 'watch(GameManager.PropertyReleaseReply)'
$null = Ask $who 'GameManager.RequestPropertyRelease(new)'
Start-Sleep 3
$offer = @((Ask $who 'seen(GameManager.PropertyReleaseReply)') -split ' ~ ')
if ($offer.Count -eq 5 -and $offer[4] -eq 'None') { $null = Ask $who "GameManager.ConfirmPropertyRelease('$($offer[1])')"; Start-Sleep 4 }
