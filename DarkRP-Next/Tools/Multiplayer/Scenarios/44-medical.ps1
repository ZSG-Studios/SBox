# Rows: B-22, B-23. The NPC doctor and NPC ambulance crew, then A's staff offer and paramedic call with the money.
function Get-Spot { @([regex]::Matches((Ask Server 'player(B).WorldPosition'), '-?\d+(\.\d+)?') | ForEach-Object { [double]$_.Value }) }
function Test-AtBody($from) { $to = Get-Spot; $from.Count -ge 3 -and $to.Count -ge 3 -and [math]::Abs($from[0] - $to[0]) -lt 150 -and [math]::Abs($from[1] - $to[1]) -lt 150 }
Set-ServerData 'medical.json' '{"NpcResponseSeconds":15}'
$null = Send-Console Server 'rp_medical_reload'
Start-Sleep 3
$doctor = 'find(DrnMedicalNpcUse).first'
Check 'B-22' 'an NPC doctor stands in while no staff are on duty' ([int](Ask B 'find(DrnMedicalNpcUse).count') -ge 1) ''
Expect 'B-22' 'B is hurt' (Invoke-Script Server "$PSScriptRoot\hurt.cs" @{ ACCOUNT = $Mp.B; DAMAGE = '60' }) 'health [1-9]'
$null = Ask B "stand($doctor)"
Start-Sleep 2
$hurt = [double](Ask Server 'player(B).Health'); $money = Get-Money B
# The NPC only treats a patient who opened it (Use).
$null = Ask B "press($doctor)"
Start-Sleep 2
$null = Ask B 'watch(GameManager.MedicalResultReply)'
$null = Ask B "GameManager.RequestNpcTreatment($doctor.GameObject.Id, 'Heal', new)"
Start-Sleep 4
$health = [double](Ask Server 'player(B).Health'); $now = Get-Money B
Check 'B-22' 'the NPC doctor heals for a fee' ($health -gt $hurt -and ($now.Bank + $now.Cash) -lt ($money.Bank + $money.Cash)) "health $hurt -> $health; paid $(($money.Bank + $money.Cash) - ($now.Bank + $now.Cash)); $(Ask B 'seen(GameManager.MedicalResultReply)')"

$mark = Get-LogMark
$money = Get-Money B
$body = Get-Spot
$null = Ask Server 'kill(B)'
Start-Sleep 3
$null = Send-Console B 'rp_ems_call'
$health = Wait-Ask Server 'player(B).Health' '^[1-9]' 90
$now = Get-Money B
Check 'B-23' 'the NPC ambulance crew revives B when no paramedic is on duty' ($health -match '^[1-9]' -and (Test-AtBody $body)) "health $health; paid $(($money.Bank + $money.Cash) - ($now.Bank + $now.Cash)); $((Get-ServerLog $mark 'medical') -join ' / ')"

# A runs the hospital and offers care.
$null = Send-Console Server "rp_business_setowner drn.hospital $($Mp.A)"
Start-Sleep 3
$null = Ask Server "Businesses.SetSite('drn.hospital', player(A).WorldPosition)"
$null = Send-Console A 'rp_business_duty drn.hospital on'
Start-Sleep 6
Check 'B-22' 'the NPC doctor leaves while staff are on duty' ((Ask B 'find(DrnMedicalNpcUse).count') -eq '0') ''
$null = Invoke-Script Server "$PSScriptRoot\hurt.cs" @{ ACCOUNT = $Mp.B; DAMAGE = '40' }
$null = Ask A 'stand(player(B))'
Start-Sleep 2
$hurt = [double](Ask Server 'player(B).Health'); $money = Get-Money B; $a0 = Get-Money A; $h0 = [long](Ask Server "Businesses.Balance('drn.hospital')")
$null = Send-Console A "rp_medical_offer heal $($Mp.B)"
Start-Sleep 3
$null = Send-Console B 'rp_medical_accept'
Start-Sleep 4
$health = [double](Ask Server 'player(B).Health'); $now = Get-Money B; $a1 = Get-Money A; $h1 = [long](Ask Server "Businesses.Balance('drn.hospital')")
$paid = ($money.Bank + $money.Cash) - ($now.Bank + $now.Cash)
Check 'B-22' 'an accepted offer heals B and takes the fee' ($health -gt $hurt -and $paid -gt 0) "health $hurt -> $health; paid $paid"
Check 'B-22' 'the fee is split between the staff member and the hospital' ($paid -gt 0 -and ($a1.Bank - $a0.Bank) + ($h1 - $h0) -eq $paid) "staff +$($a1.Bank - $a0.Bank), hospital +$($h1 - $h0) of $paid"
$null = Send-Console A 'rp_business_duty drn.hospital off'
$null = Send-Console Server 'rp_business_setowner drn.hospital 0'

# A runs the ambulance service and answers a call.
$null = Send-Console Server "rp_business_setowner drn.ems $($Mp.A)"
Start-Sleep 3
$null = Ask Server "Businesses.SetSite('drn.ems', player(A).WorldPosition)"
$null = Send-Console A 'rp_business_duty drn.ems on'
Start-Sleep 6
$body = Get-Spot
$null = Ask Server 'kill(B)'
Start-Sleep 3
$money = Get-Money B; $a0 = Get-Money A; $e0 = [long](Ask Server "Businesses.Balance('drn.ems')")
$null = Send-Console B 'rp_ems_call'
Start-Sleep 3
$null = Send-Console A 'rp_ems_accept'
Start-Sleep 2
$null = Ask A 'stand(player(B))'
Start-Sleep 2
$null = Send-Console A 'rp_ems_revive'
$health = Wait-Ask Server 'player(B).Health' '^[1-9]' 40
Start-Sleep 3
$now = Get-Money B; $a1 = Get-Money A; $e1 = [long](Ask Server "Businesses.Balance('drn.ems')")
$paid = ($money.Bank + $money.Cash) - ($now.Bank + $now.Cash)
Check 'B-23' 'the call-out fee is split between the paramedic and the service' ($health -match '^[1-9]' -and (Test-AtBody $body) -and $paid -gt 0 -and ($a1.Bank - $a0.Bank) + ($e1 - $e0) -eq $paid) "health $health; paid $paid; paramedic +$($a1.Bank - $a0.Bank), service +$($e1 - $e0)"
$null = Send-Console A 'rp_business_duty drn.ems off'
$null = Send-Console Server 'rp_business_setowner drn.ems 0'
# An empty object restores the defaults; a missing file is refused on reload.
Set-ServerData 'medical.json' '{}'
$null = Send-Console Server 'rp_medical_reload'
See 'B-22,B-23' 'Treatment screen on Use, offers answered with real Y and J, EMS directions on the menu map, the NPC crew arriving slower than a paramedic.'
