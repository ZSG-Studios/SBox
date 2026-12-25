# Rows: U1-05, U1-06. On the dedicated server's scene: the client's camera, HUD and menus, and Sandbox's weapons,
# building, physics and tool still working. Vehicles: scenario vehicles.
. "$PSScriptRoot\..\Input\Drive.ps1"
Enter-Focus A
foreach ($type in 'CameraComponent', 'HudLayer', 'SpawnMenuHost', 'DrnPlayerHud') {
    Expect 'U1-05' "the client's scene has a $type" (Ask A "find($type).count") '^[1-9]'
}
# Sandbox's own notice host stays hidden: DarkRP Next draws its own.
See 'U1-05' 'In the screenshots: the world is lit and post-processed, with the DarkRP Next HUD and no Sandbox HUD.'

$inv = "me.component('PlayerInventory')"
$held = @()
# The first press may find its weapon already in hand; the three after it each have to switch.
foreach ($key in '2', '1', '2', '1') { $null = Drive A "tap:$key"; Start-Sleep 1; $held += Ask A "$inv.ActiveWeapon.GameObject" }
Check 'U1-06' 'the physics gun and tool gun come to hand by their keys' ($held[1] -match 'physgun' -and $held[2] -match 'toolgun' -and $held[3] -match 'physgun') "$held"

$mine = "find(Ownable).where('Owner.SteamId', As)"
$had = [int](Ask Server "$mine.count")
$null = Send-Console A 'spawn prop:models/sbox/home/bentwood_chair/bentwood_chair.vmdl'
Start-Sleep 4
Check 'U1-05,U1-06' 'a prop spawns, owned by its builder' ([int](Ask Server "$mine.count") -eq $had + 1) (Ask Server "$mine.count")
if ([int](Ask Server "$mine.count") -gt $had) {
    $prop = "$mine.last.GameObject"
    Expect 'U1-06' 'the prop is a physics body that can move' (Ask Server "$prop.component('Rigidbody').MotionEnabled") '^True$'
    $null = Ask A "stand($prop)"
    Start-Sleep 2
    See 'U1-06' 'In the screenshot: the spawned chair rests on the ground in front of A, holding a tool.'
    $sent = Invoke-Script A "$PSScriptRoot\remove.cs" @{ ID = (Ask Server "$prop.Id") }
    Start-Sleep 2
    Check 'U1-06' 'the Remover tool removes it' ($sent -match 'remover sent' -and [int](Ask Server "$mine.count") -eq $had) "$sent; $(Ask Server "$mine.count")"
}
$null = Drive A 'down:q'
Start-Sleep 2
Expect 'U1-05,U1-06' 'Q opens the spawn menu' (Ask A 'SpawnMenuHost.IsOpen') '^True$'
$null = Drive A 'up:q', 'tap:escape'
Exit-Focus A
See 'U1-06' 'Hold, move, rotate and freeze a prop with the physics gun by real input.'
