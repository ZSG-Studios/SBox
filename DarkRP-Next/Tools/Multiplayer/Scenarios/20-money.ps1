# Rows: P-09, P-10, U4-06, D-13, D-14, D-19, D-20, B-04
$a0 = Get-Money A; $b0 = Get-Money B
$null = Ask A "GameManager.Current.RequestPaymentQuote(Bs, '10')"
$code = Wait-Ask Server 'GameManager.paymentQuotes.pending.Values.first.Code' '^[0-9a-f-]{36}$'
Expect 'U4-06' 'a payment quote is waiting' $code '^[0-9a-f-]{36}$'
$n = $code -replace '-', ''
Start-Sleep 2
$null = Ask A "GameManager.Current.RequestPaymentConfirmation('$n')"
Start-Sleep 2
$null = Ask A "GameManager.Current.RequestPaymentConfirmation('$n')"   # the same confirmation again
Start-Sleep 2
$a1 = Get-Money A; $b1 = Get-Money B
Check 'P-09,P-10,U4-06' 'B received 10 exactly once after a repeated confirmation' ($b1.Bank - $b0.Bank -eq 10 -and $a0.Bank - $a1.Bank -ge 10 -and $a0.Bank - $a1.Bank -lt 20) "A $($a0.Bank) -> $($a1.Bank), B $($b0.Bank) -> $($b1.Bank)"

# Withdraw at an ATM, hand cash over, then drop it on death.
$null = Ask A 'stand(find(DrnAtm))'
$null = Ask A 'GameManager.Current.RequestAtmSession(find(DrnAtm).first.GameObject.Id)'
Start-Sleep 2
$null = Ask A 'GameManager.Current.RequestAtmMove(find(DrnAtm).first.GameObject.Id, 50, new, false)'
Start-Sleep 2
$a2 = Get-Money A
Check 'D-14' 'ATM withdrawal moves bank to cash' ($a2.Cash - $a1.Cash -eq 50) "cash $($a1.Cash) -> $($a2.Cash), bank $($a1.Bank) -> $($a2.Bank)"

# D-19, the whole row: out of reach is refused, more than A carries is refused, a nearby gift moves exactly once.
$null = Ask B 'stand(find(DowntownDoor,''downtown.single187''))'
Start-Sleep 2
$null = Ask A 'watch(GameManager.BankResultReply)'
$null = Ask A "GameManager.Current.RequestCashGift('20', new, B)"
Expect-Soon 'D-19' 'a gift to B out of reach is refused' { Ask A 'seen(GameManager.BankResultReply)' } 'NoRecipient'
$far = Get-Money A; $farB = Get-Money B
Check 'D-19' 'the out-of-reach gift moved nothing' ($far.Cash -eq $a2.Cash -and $farB.Cash -eq $b1.Cash) "A $($far.Cash), B $($farB.Cash)"

$null = Ask B 'stand(player(A))'
Start-Sleep 2
$null = Ask A 'watch(GameManager.BankResultReply)'
$null = Ask A "GameManager.Current.RequestCashGift('$($a2.Cash + 1)', new, B)"
Expect-Soon 'D-19' 'a gift of more than A carries is refused' { Ask A 'seen(GameManager.BankResultReply)' } 'NotEnoughCash'
Start-Sleep 2
. "$PSScriptRoot\..\Input\Drive.ps1"
# A client draws private replies only when focused, in the window its p key opens.
Enter-Focus B
$null = Ask A "GameManager.Current.RequestCashGift('20', new, B)"
Start-Sleep 2
$null = Drive B 'tap:p'
Expect-Soon 'D-19' 'B sees a notice that A gave cash' { @(Drive B 'find:type=Label text=gave you')[0] } '^[1-9]' 8
# The menu must not cover B's HUD and the dropped cash in the next pictures: Escape goes Home first, then closes.
foreach ($try in 1, 2) { if (@(Drive B 'find:type=DrnMenuShell')[0] -match '^[1-9]') { $null = Drive B 'tap:escape'; Start-Sleep 1 } }
Start-Sleep 2
$a3 = Get-Money A; $b3 = Get-Money B
# The screenshots saved with this check show both HUDs: A's cash is 20 less and B's 20 more, beside each other.
Check 'D-19' "A gives nearby B 20 cash (A's HUD cash $($a3.Cash), B's $($b3.Cash))" ($a2.Cash - $a3.Cash -eq 20 -and $b3.Cash - $b1.Cash -eq 20) "A $($a3.Cash), B $($b3.Cash)"

. "$PSScriptRoot\..\Open\21-death-cash.ps1"
# The Payments page as the payer sees it: pick B, type an amount, review the fee, cancel.
$nameB = Ask Server 'conn(B).DisplayName'
Enter-Focus A
$null = Drive A 'tap:m', 'click:text=Payments'
Start-Sleep 3
$null = Drive A "click:text=$nameB", 'click:type=DrnField', 'text:10'
Start-Sleep 1
$null = Drive A 'click:text=Review payment'
Expect-Soon 'U4-06' 'the Payments page reviews the transfer before sending' { @(Drive A 'find:text=Pay $')[0] } '^[1-9]' 8
See 'U4-06' 'In the screenshots: the review shows the recipient, amount and fee clearly.'
$null = Drive A 'click:text=Cancel'
Exit-Focus A

$null = Drive B 'blur'
