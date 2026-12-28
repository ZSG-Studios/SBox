# Rows: D-56. A's party gets the Doors permission: B may work A's locks like a co-owner, and loses that when it is taken back.
# Setup: flat, party
$door = "find(DowntownDoor,'downtown.single187')"
$null = Ask A 'GameManager.RequestPartyPermissions(8, new)'
Start-Sleep 3
if ((Ask Server "$door.first.IsOpen") -eq 'True') {
    $null = Ask A "stand($door)"
    $null = Ask A "$door.first.RequestUse($door.first.Revision)"
    Start-Sleep 4
}
# Start from A's own door, unlocked, so a lock seen below can only be B's.
$null = Ask A "stand($door)"
$null = Ask A "$door.first.UseKeys(false)"
Start-Sleep 2
$owner = Ask Server "$door.first.component('DrnPropertyDoorStatus').OwnerSteamId"
$was = Ask Server "$door.first.IsLocked"
$null = Ask B "stand($door)"
$null = Ask B "$door.first.UseKeys(true)"
Start-Sleep 2
$locked = Ask Server "$door.first.IsLocked"
Check 'D-56' 'B locks A''s door with the party permission' ($owner -eq $Mp.A -and $was -eq 'False' -and $locked -eq 'True') "owner $owner; locked $was -> $locked"
$null = Ask A 'GameManager.RequestPartyPermissions(0, new)'
Start-Sleep 3
# A refused key still moves the revision, which shows the request reached the door.
$revision = Ask Server "$door.first.Revision"
$null = Ask B "$door.first.UseKeys(false)"
Start-Sleep 2
$after = Ask Server "$door.first.Revision"
$locked = Ask Server "$door.first.IsLocked"
Check 'D-56' 'without it B cannot unlock' ($after -match '^\d+$' -and $after -ne $revision -and $locked -eq 'True') "locked $locked; revision $revision -> $after"
$null = Ask A "stand($door)"
$null = Ask A "$door.first.UseKeys(false)"
