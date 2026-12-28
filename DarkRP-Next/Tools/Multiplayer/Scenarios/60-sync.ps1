# Rows: P-41. Public state (another player's job) arrives by host sync, personal state (own cash and bank) by the host's
# answer to its owner, and both are current again after a rejoin. The Payments page shows all three on one screen: the
# other player with their job, and your own balances. Every result below saves a picture of both clients.
function Show-Payments([string[]]$who = @('A', 'B')) { foreach ($w in $who) { $null = Ask $w "DrnMenu.ShowPage('payments')" }; Start-Sleep 3 }
function Get-Own([string]$who) { (Invoke-Probe $who @('GameManager.LocalBankBalances.Item1', 'GameManager.LocalBankBalances.Item2')) -join '/' }
function Get-Held([string]$who) { $m = Get-Money $who; "$($m.Cash)/$($m.Bank)" }
# Balances are waited for: a rejoined client has none until the host has answered it.
function Expect-Own([string]$who, [string]$name) {
    $want = Get-Held $who; $script:own = ''
    $null = Wait-Until { $script:own = Get-Own $who; $script:own -eq $want } 20
    Check 'P-41' $name ($script:own -eq $want) "screen cash/bank $($script:own), server $want"
}

foreach ($who in 'A', 'B') { $null = Ask $who "GameManager.RoleplayCommand('citizen')" }
Start-Sleep 9
$null = Ask B "GameManager.RoleplayCommand('courier')"
Expect 'P-41' 'A is told B''s new job (public)' (Wait-Ask A 'PlayerData.For(conn(B)).PublicJobLabel' '^Courier$') '^Courier$'

# A change to personal money that makes the two players' balances differ.
$held = Get-Held A
$null = Ask B "GameManager.Current.RequestPaymentQuote(As, '10')"
$code = Wait-Ask Server 'GameManager.paymentQuotes.pending.Values.last.Code' '^[0-9a-f-]{36}$'
Start-Sleep 2
$null = Ask B "GameManager.Current.RequestPaymentConfirmation('$($code -replace '-', '')')"
$null = Wait-Until { (Get-Held A) -ne $held } 15
Check 'P-41' 'B''s transfer reached A''s account' ((Get-Held A) -ne $held) "$held -> $(Get-Held A)"
Show-Payments
Expect-Own A 'A''s screen has A''s own balances (personal)'
Expect-Own B 'B''s screen has B''s own balances (personal)'
Check 'P-41' 'each screen holds its own balances, not the other''s' ((Get-Own A) -ne (Get-Own B)) "A $(Get-Own A), B $(Get-Own B)"
See 'P-41' 'Payments, both clients: each lists the other player with their job (B reads Courier on A''s screen, A reads Citizen on B''s) and shows its own Cash and Bank.'

# Reconnect: B's job changes while A is away.
$null = Ask A 'DrnMenu.Toggle()'
$null = Send-Console A 'disconnect'
Start-Sleep 9
$null = Ask B "GameManager.RoleplayCommand('citizen')"
$null = Wait-Ask Server 'GameManager.profiles.Get(conn(B).Id).Job' 'citizen'
Check 'P-41' 'A reconnects' (Restart-Client A) ''
Expect 'P-41' 'after the rejoin A has B''s current job, not the old one' (Wait-Ask A 'PlayerData.For(conn(B)).PublicJobLabel' '^Citizen$') '^Citizen$'
Show-Payments
Expect-Own A 'after the rejoin A''s screen has A''s own balances again'
See 'P-41' 'Payments on A after its rejoin: B is listed as Citizen and A''s Cash and Bank match the pictures before the rejoin.'
foreach ($who in 'A', 'B') { $null = Ask $who 'DrnMenu.Toggle()' }
