# Rows: D-13, D-20. A dies with cash: it drops, B picks it up once, the bank is untouched; then the same with a 50% share.
$needs = 'B'
if ([long](Get-Money A).Cash -lt 20) {
    $null = Ask A 'stand(find(DrnAtm))'
    $null = Ask A 'GameManager.Current.RequestAtmSession(find(DrnAtm).first.GameObject.Id)'
    Start-Sleep 2
    $null = Ask A 'GameManager.Current.RequestAtmMove(find(DrnAtm).first.GameObject.Id, 50, new, false)'
    Start-Sleep 2
}
$a3 = Get-Money A; $b3 = Get-Money B
See 'D-20' "screenshot verdict, A before death: the HUD shows cash $($a3.Cash) and bank $($a3.Bank)."
$null = Ask Server 'kill(A)'
Start-Sleep 4
$drop = Ask B 'find(DrnCashDrop).first.GameObject.Id'
$a4 = Get-Money A
Check 'D-20' 'A''s carried cash drops and the bank is kept' ($a4.Cash -eq 0 -and $a4.Bank -eq $a3.Bank -and $drop -match '^[0-9a-f-]{36}$') "cash $($a4.Cash), bank $($a4.Bank), drop $drop"
$null = Wait-Ask Server 'player(A).Health' '^[1-9]' 30
# "no spot" would otherwise leave B in the street unnoticed.
Expect 'D-20' 'B stands by the drop' (Ask B 'stand(find(DrnCashDrop))') '^standing'
Start-Sleep 2
See 'D-20' "screenshot verdict, after death: A's HUD shows cash 0 and bank $($a4.Bank) as before; B sees the dropped cash on the ground."
$null = Ask B "GameManager.Current.RequestPickup('$drop')"
Start-Sleep 2
$null = Ask B "GameManager.Current.RequestPickup('$drop')"
Start-Sleep 2
$b4 = Get-Money B
Check 'D-13,D-20' 'B picks the cash up once' ($b4.Cash - $b3.Cash -eq $a3.Cash) "B $($b3.Cash) -> $($b4.Cash), dropped $($a3.Cash)"
See 'D-20' "screenshot verdict, after the pickup: B's HUD shows cash $($b4.Cash) and the drop is gone."

# The share that drops is the server owner's setting: at 50%, half the carried cash stays with A.
$settings = if ($Mp.Baseline -and $Mp.Baseline['settings.json']) { $Mp.Baseline['settings.json'] } else { '{"VoteDurationSeconds":20,"StartingBalance":20000}' }
try {
    Set-ServerData 'settings.json' ($settings -replace '\}\s*$', ',"CashDropOnDeathPercent":50}')
    $null = Send-Console Server 'rp_settings_reload'
    Expect 'D-20' 'the server takes a 50% death drop' (Wait-Ask Server 'RpConfig.Current.CashDropOnDeathPercent' '^50$' 10) '^50$'
    $null = Ask A 'stand(find(DrnAtm))'
    $null = Ask A 'GameManager.Current.RequestAtmSession(find(DrnAtm).first.GameObject.Id)'
    Start-Sleep 2
    $null = Ask A 'GameManager.Current.RequestAtmMove(find(DrnAtm).first.GameObject.Id, 40, new, false)'
    Start-Sleep 2
    $a5 = Get-Money A; $b5 = Get-Money B
    $null = Ask Server 'kill(A)'
    Start-Sleep 4
    $drop = Ask B 'find(DrnCashDrop).first.GameObject.Id'
    $a6 = Get-Money A
    Check 'D-20' 'at 50%, half of A''s cash drops, half is kept and the bank is untouched' ($a5.Cash -ge 40 -and $a5.Cash - $a6.Cash -eq [math]::Floor($a5.Cash / 2) -and $a6.Bank -eq $a5.Bank -and $drop -match '^[0-9a-f-]{36}$') "cash $($a5.Cash) -> $($a6.Cash), bank $($a5.Bank) -> $($a6.Bank), drop $drop"
    $null = Wait-Ask Server 'player(A).Health' '^[1-9]' 30
    $null = Ask B 'stand(find(DrnCashDrop))'
    $null = Ask B "GameManager.Current.RequestPickup('$drop')"
    Start-Sleep 2
    $b6 = Get-Money B
    Check 'D-20' 'B picks up exactly the dropped half' ($b6.Cash - $b5.Cash -eq $a5.Cash - $a6.Cash) "B $($b5.Cash) -> $($b6.Cash)"
    See 'D-20' "screenshot verdict, 50% share: A's HUD shows cash $($a6.Cash) and bank $($a6.Bank)."
} finally {
    Set-ServerData 'settings.json' $settings
    $null = Send-Console Server 'rp_settings_reload'
}
