# Rows: P-34. Sandbox's world restore is separate from player persistence: a world saved and loaded again by Sandbox's own
# SaveSystem brings the world back, but not the money, job or payments of that moment. Runs last: it reloads the city.
$null = Ask B "GameManager.RoleplayCommand('courier')"
Start-Sleep 5
$null = Send-Console B 'spawn prop:models/sbox/home/bentwood_chair/bentwood_chair.vmdl'
Start-Sleep 3
$jobAtSave = Get-PlayerJob B
$bAtSave = Get-Money B
$saved = Ask Server "SaveSystem.Save('drn-p34.sav')"
$propsAtSave = Ask Server "find(Ownable).where('Owner.SteamId', Bs).count"
Check 'P-34' 'Sandbox saves the world while B holds a job and has a prop out' ($saved -eq 'True' -and $jobAtSave -match 'Courier' -and $propsAtSave -match '^[1-9]') "saved $saved, job $jobAtSave, props $propsAtSave"
# After the save: a second chair (the load must remove it, or it replaced nothing), B leaves the job and A pays B.
# The payment is larger than any salary that could arrive meanwhile, so neither balance check can be met by wages.
$null = Send-Console B 'spawn prop:models/sbox/home/bentwood_chair/bentwood_chair.vmdl'
Start-Sleep 3
$later = Ask Server "find(Ownable).where('Owner.SteamId', Bs).last.GameObject.Id"
$laterThere = Ask Server "find(Ownable).where('GameObject.Id', '$later').count"
$null = Ask Server 'GameManager.profiles.CreditOnce(A, 10000, new, null)'
$null = Ask B "GameManager.RoleplayCommand('citizen')"
$null = Ask A "GameManager.Current.RequestPaymentQuote(Bs, '5000')"
$code = Wait-Ask Server 'GameManager.paymentQuotes.pending.Values.first.Code' '^[0-9a-f-]{36}$'
$null = Ask A "GameManager.Current.RequestPaymentConfirmation('$($code -replace '-', '')')"
Start-Sleep 3
$aPaid = Get-Money A; $bPaid = Get-Money B
Check 'P-34' 'B is paid after the save' ($bPaid.Bank -ge $bAtSave.Bank + 5000) "B $($bAtSave.Bank) -> $($bPaid.Bank)"
$loaded = Ask Server "SaveSystem.Load('drn-p34.sav')"
Start-Sleep 20
Check 'P-34' 'Sandbox loads the saved world' ($loaded -eq 'True') $loaded
$a = Get-Money A; $b = Get-Money B; $job = Get-PlayerJob B
$gone = Ask Server "find(Ownable).where('GameObject.Id', '$later').count"
Check 'P-34' 'the load replaced the world: the chair spawned after the save is gone' ($later -match '^[0-9a-f-]{36}$' -and $laterThere -eq '1' -and $gone -eq '0') "before $laterThere, after $gone"
# An undone payment would leave B 5000 lower and give A the 5000 back; salary is far smaller.
Check 'P-34' 'the world restore does not undo the payment' ($bPaid.Bank -ge $bAtSave.Bank + 5000 -and $b.Bank -ge $bPaid.Bank -and $a.Bank -ge $aPaid.Bank -and $a.Bank -lt $aPaid.Bank + 5000) "A $($aPaid.Bank) -> $($a.Bank), B $($bPaid.Bank) -> $($b.Bank)"
Check 'P-34' 'the world restore does not bring the job back' ($job -match 'Citizen') "at save $jobAtSave, after load $job"
# A loaded prop has no owner (Owner is not saved), so B looks at any prop rather than counting B's.
$aim = Ask B 'stand(find(Ownable).last)'
See 'P-34' "After the load: B is back in the city with the HUD showing Citizen and the paid balance. B looks at a restored prop, if one came back: $aim."
