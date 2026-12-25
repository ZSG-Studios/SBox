# Rows: B-22, B-23. A runs the ambulance service; B goes down, calls, and A revives.
function Get-Spot { @([regex]::Matches((Ask Server 'player(B).WorldPosition'), '-?\d+(\.\d+)?') | ForEach-Object { [double]$_.Value }) }
function Test-AtBody($from) { $to = Get-Spot; $from.Count -ge 3 -and $to.Count -ge 3 -and [math]::Abs($from[0] - $to[0]) -lt 150 -and [math]::Abs($from[1] - $to[1]) -lt 150 }
$null = Send-Console Server "rp_business_setowner drn.ems $($Mp.A)"
Start-Sleep 3
$null = Ask Server "Businesses.SetSite('drn.ems', player(A).WorldPosition)"
$null = Send-Console A 'rp_business_duty drn.ems on'
Start-Sleep 6
$members = Ask Server "GameManager.businessBook.Get('drn.ems')"
Expect 'B-23' 'A owns the ambulance service' $members $Mp.A
$null = Ask B 'stand(player(A))'
$body = Get-Spot
$null = Ask Server 'kill(B)'
Start-Sleep 3
$mark = Get-LogMark
$null = Send-Console B 'rp_ems_call'
Start-Sleep 3
$null = Send-Console A 'rp_ems_accept'
Start-Sleep 3
$null = Ask A 'stand(player(B))'
Start-Sleep 2
See 'B-23' 'screenshot verdict: A''s picture shows B''s body and the revive prompt; B''s shows the down screen with the paramedic call.'
$null = Send-Console A 'rp_ems_revive'
$health = Wait-Ask Server 'player(B).Health' '^[1-9]' 30
Check 'B-23' 'B is revived by the paramedic' ($health -match '^[1-9]' -and (Test-AtBody $body)) "health $health; $((Get-ServerLog $mark 'medical|ems|duty') -join ' / ')"
$null = Send-Console A 'rp_business_duty drn.ems off'
$null = Send-Console Server 'rp_business_setowner drn.ems 0'
See 'B-22,B-23' 'Hospital desk and NPC doctor fees, care offers answered with Y or J, the fee split, and the NPC ambulance crew.'
