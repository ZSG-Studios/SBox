# Rows: P-07, P-13, U4-12. A door the server owner gates to a job refuses everyone else and says why; an owned, locked
# garage does not open for another player. Needs A's flat from scenario property.
# Setup: flat
$flat = "find(DowntownDoor,'downtown.single187').first"
if ((Ask Server "$flat.component('DrnPropertyDoorStatus').OwnerSteamId") -ne $Mp.A) { $null = Buy-Door A $flat }
foreach ($who in 'A', 'B') { $null = Ask $who "GameManager.RoleplayCommand('citizen')" }
Start-Sleep 5
$null = Ask A "stand($flat)"
$null = Ask A "$flat.UseKeys(false)"
Start-Sleep 2
if ((Ask Server "$flat.IsOpen") -eq 'True') { $null = Ask A "$flat.RequestUse($flat.Revision)"; Start-Sleep 4 }

Set-ServerData 'job-doors.json' '{"downtown-single187":["drn.courier"]}'
$null = Send-Console Server 'rp_job_doors_reload'
$null = Ask B "GameManager.RoleplayCommand('courier')"
Expect-Soon 'P-07' 'B takes the courier job' { Get-PlayerJob B } 'courier' 20
$null = Ask A "stand($flat)"
$null = Ask A 'watch(GameManager.DoorRefusalReply)'
$null = Ask A "$flat.RequestUse($flat.Revision)"
Expect-Soon 'P-07,U4-12' 'A, without the job, is refused and told why, even as the owner' { Ask A 'seen(GameManager.DoorRefusalReply)' } '^JobOnly ~ .+' 18
Expect 'P-07' 'the gated door stays shut' (Ask Server "$flat.IsOpen") 'False'
$null = Ask B "stand($flat)"
$null = Ask B "$flat.RequestUse($flat.Revision)"
Expect-Soon 'P-07' 'B, holding the job, opens it' { Ask Server "$flat.IsOpen" } 'True' 19
Start-Sleep 3   # let it finish opening before it is closed
$null = Ask B "$flat.RequestUse($flat.Revision)"
Start-Sleep 4
Set-ServerData 'job-doors.json' '{}'
$null = Send-Console Server 'rp_job_doors_reload'
$null = Ask B "GameManager.RoleplayCommand('citizen')"
Start-Sleep 5

$garage = "find(DowntownDoor,'downtown.roller010').first"
$quote = Buy-Door B $garage
$owner = Ask Server "$garage.component('DrnPropertyDoorStatus').OwnerSteamId"
Check 'P-13' 'B buys a garage' ($owner -eq $Mp.B) "owner $owner; quote $quote"
if ($owner -ne $Mp.B) { return }
$null = Ask B "stand($garage)"
$null = Ask B "$garage.UseKeys(true)"
Expect-Soon 'P-13' 'B locks the shut garage' { Ask Server "$garage.IsLocked" } 'True' 18
$button = "find(ButtonEntity).where('GameObject', 'roller010 inside button').first"
$key = (Ask Server "$button.GameObject.Name") -replace ' inside button$', ''
$press = @("find(DowntownGarageSignals,'$key').first.ConfirmGarageUse($button.GameObject.Id, $garage.Revision)", "press($button)")
$null = Ask A "inside($button)"
Start-Sleep 1
$null = Ask A 'watch(GameManager.DoorRefusalReply)'
$said = Invoke-Probe A $press
Start-Sleep 8
# A shut door alone could mean the press never arrived; the refusal shows the lock stopped it.
$told = Ask A 'seen(GameManager.DoorRefusalReply)'
Check 'P-13,U4-12' 'A''s inside button does not open B''s locked garage' ((Ask Server "$garage.IsOpen") -eq 'False' -and $told -match '^Locked ~') "$($said -join ' / '); $told"
$null = Ask B "inside($button)"
Start-Sleep 1
$said = Invoke-Probe B $press
$null = Wait-Ask Server "$garage.IsOpen" '^True$' 12
Check 'P-13' 'B''s own button opens it' ((Ask Server "$garage.IsOpen") -eq 'True') ($said -join ' / ')
# Leave nothing owned or locked behind.
$null = Ask B "stand($garage)"
$null = Ask B "$garage.RequestUse($garage.Revision)"
Start-Sleep 6
$null = Ask B "$garage.UseKeys(false)"
Start-Sleep 2
$null = Ask B 'watch(GameManager.PropertyReleaseReply)'
$null = Ask B 'GameManager.RequestPropertyRelease(new)'
Start-Sleep 3
$offer = @((Ask B 'seen(GameManager.PropertyReleaseReply)') -split ' ~ ')
if ($offer.Count -eq 5 -and $offer[4] -eq 'None') { $null = Ask B "GameManager.ConfirmPropertyRelease('$($offer[1])')"; Start-Sleep 4 }
See 'P-13,U4-12' 'The locked garage panel says it is locked to the other player.'
