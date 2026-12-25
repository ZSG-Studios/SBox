# Rows: B-23. The station ambulance: nobody off EMS duty can drive it or lift it with the physgun.
$vans = "find(FourWheelVehicle,'drn_ambulance')"
Check 'B-23' 'an ambulance is parked at a station' ([int](Ask Server "$vans.count") -ge 1) (Ask Server "$vans.count")
if ([int](Ask Server "$vans.count") -lt 1) { return }
$van = "$vans.first"
$seat = "$van.Seat"
Expect 'B-23' 'the ambulance refuses the physgun' (Ask Server "$van.GameObject.Tags.Has('physgun_disabled')") 'True'
$null = Ask B "stand($seat)"
$said = Ask B "press($seat)"
Start-Sleep 3
Check 'B-23' 'B, not on EMS duty, is put out of the driver seat' ($said -match 'pressed=True' -and (Ask Server "$seat.IsOccupied") -eq 'False') $said

$null = Send-Console Server "rp_business_setowner drn.ems $($Mp.A)"
Start-Sleep 3
$null = Ask Server "Businesses.SetSite('drn.ems', player(A).WorldPosition)"
$null = Send-Console A 'rp_business_duty drn.ems on'
Start-Sleep 6
$null = Ask A "stand($seat)"
$said = Ask A "press($seat)"
Start-Sleep 3
Check 'B-23' 'A, on EMS duty, can drive it' ((Ask Server "$seat.IsOccupied") -eq 'True') $said
$null = Ask A "$seat.AskToLeave(me.Controller)"
Start-Sleep 3
$null = Send-Console A 'rp_business_duty drn.ems off'
$null = Send-Console Server 'rp_business_setowner drn.ems 0'
See 'B-23' 'The ambulance drives and steers with real keys and returns to its bay when left.'
