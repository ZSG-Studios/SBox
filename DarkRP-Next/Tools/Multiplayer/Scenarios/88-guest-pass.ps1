# Rows: U5-22, U6-37, P-13. Guest passes on a map car assigned to A: B is refused, let in by a pass, refused once it is
# revoked, expires or B rejoins. The test map has no car and the test accounts are not real Steam accounts, so the STAGED
# copy gets the CanalGarage buggy definition and accepts B as a guest; guestcar.cs adds the car. All of it is undone at
# the end. The repository is not changed. A pass between real Steam accounts stays unproven.
$pack = "$($Mp.Repo)\Examples\Addons\CanalGarage\Assets\canalgarage"
if (!(Test-Path -LiteralPath "$pack\fleet\quay_buggy.drnveh_c")) {
    See 'U5-22' "Guest passes not run: open $pack\fleet\quay_buggy.drnveh in the editor once so it has a compiled copy."
    return
}
$guestFile = "$($Mp.Stage)\Code\Roleplay\Modules\Vehicles\Server\GameManager.GarageGuest.Server.cs"
$old = '&& target > individualBase && target <= individualBase + uint.MaxValue && target != owner;'
$new = "&& ((target > individualBase && target <= individualBase + uint.MaxValue) || target == $($Mp.B)L) && target != owner;"
$original = [IO.File]::ReadAllText($guestFile)
if (!$original.Contains($old)) { Check 'U5-22' 'the guest account check is where this scenario expects it' $false $guestFile; return }

function Restart-Guest {
    foreach ($who in 'A', 'B') { $null = Send-Console $who 'disconnect' }
    $null = Restart-Server
}
$seat = "find(FourWheelVehicle,'drn_guest_car').first.Seat"
function Sit([string]$who) {
    $null = Ask $who "stand($seat)"
    $null = Ask $who "press($seat)"
    Start-Sleep 3
    Ask Server "$seat.IsOccupied"
}
function Stand-Up([string]$who) { $null = Ask $who "$seat.AskToLeave(me.Controller)"; Start-Sleep 3 }
function Send-Pass([string]$who, [string]$call) {
    $null = Ask $who 'watch(GameManager.GarageGuestReply)'
    $null = Ask $who "GameManager.$call"
    Start-Sleep 3
    Ask $who 'seen(GameManager.GarageGuestReply)'
}

try {
    [IO.File]::WriteAllText($guestFile, $original.Replace($old, $new))
    Copy-Item -LiteralPath $pack -Destination "$($Mp.Stage)\Assets\canalgarage" -Recurse -Force
    Set-ServerData 'vehicle-prices.json' '{"canalgarage.quay_buggy":{"Price":12500}}'
    Restart-Guest
    foreach ($who in 'A', 'B') { Check 'U5-22' "$who joins the guest pass server" (Restart-Client $who) '' }
    Start-Sleep 6
    $null = Ask A 'stand(find(SpawnPoint).first)'
    $id = Invoke-Script Server "$PSScriptRoot\guestcar.cs" @{ OWNER = $Mp.A }
    $id = [regex]::Match("$id", '[0-9a-f]{32}').Value
    Check 'U5-22' 'the test car is added' ($id.Length -eq 32) $id
    if (!$id) { return }
    Start-Sleep 3
    $mark = Get-LogMark
    $null = Send-Console Server "rp_garage_bind $($Mp.A) $id canalgarage.quay_buggy"
    Start-Sleep 4
    $bound = @(Get-ServerLog $mark 'Garage|Vehicle') -join ' '
    Check 'U5-22' 'the car is assigned to A' ($bound -match 'Garage vehicle assigned') $bound
    if ($bound -notmatch 'Garage vehicle assigned') { return }
    $null = Ask B "stand($seat)"

    Check 'U5-22,P-13' 'B is refused the driver seat without a pass' ((Sit B) -eq 'False') ''
    Check 'U5-22' 'A can drive their car' ((Sit A) -eq 'True') ''
    Stand-Up A
    $said = Send-Pass B "RequestGarageGuest('$id', Bs, false, new)"
    Check 'U5-22' 'B cannot issue a pass for A''s car' ($said -match 'blocked') $said
    $said = Send-Pass A "RequestGarageGuest('$id', Bs, false, new)"
    Check 'U5-22,U6-37' 'A gives B a pass' ($said -match 'granted') $said
    Check 'U5-22,U6-37' 'B can drive with the pass' ((Sit B) -eq 'True') ''
    Stand-Up B
    $said = Send-Pass A "RequestGarageGuest('$id', '', true, new)"
    Check 'U5-22' 'A revokes the pass' ($said -match 'revoked') $said
    Check 'U5-22,P-13' 'B is refused after the revocation' ((Sit B) -eq 'False') ''

    $said = Send-Pass A "RequestShortGarageGuest('$id', Bs, new)"
    Check 'U5-22' 'A gives B the two-minute pass' ($said -match 'short_granted') $said
    Check 'U5-22' 'B can drive with it' ((Sit B) -eq 'True') ''
    Stand-Up B
    Start-Sleep 125
    Check 'U5-22' 'B is refused once the two minutes are over' ((Sit B) -eq 'False') ''

    $said = Send-Pass A "RequestGarageGuest('$id', Bs, false, new)"
    Check 'U5-22' 'A gives B a pass again' ($said -match 'granted') $said
    Check 'U5-22' 'B rejoins' (Restart-Client B) ''
    Start-Sleep 6
    Check 'U5-22' 'the pass does not survive B rejoining' ((Sit B) -eq 'False') ''
    See 'U5-22' 'Guest passes on the Garage screen (pick a player, duration, revoke) with real clicks.'
} finally {
    [IO.File]::WriteAllText($guestFile, $original)
    Remove-Item -LiteralPath "$($Mp.Stage)\Assets\canalgarage" -Recurse -Force -ErrorAction SilentlyContinue
    Set-ServerData 'vehicle-prices.json' '{}'
    Restart-Guest
    foreach ($who in 'A', 'B') { $null = Restart-Client $who }
}
