# Rows: U3-05, U3-09, U3-22, U3-30, U5-12, U5-48, U6-29, D-44. Docs/Team/InGame-Pass.md group F, lines 42 to 49 (General 10): B's
# building actions on A's prop, on the city and on the map, and what B is told. Needs bypass.patch in the tree.
. "$PSScriptRoot\..\Input\Drive.ps1"
$scripts = "$PSScriptRoot\..\Scenarios"
$chairModel = 'models/sbox/home/bentwood_chair/bentwood_chair.vmdl'
if (!(Test-Path -LiteralPath "$($Mp.Stage)\Code\Roleplay\Modules\BuildAccess\Server\DrnDriveGuard.Server.cs")) {
    Check 'U6-29' 'bypass.patch is in the tree' $false 'DrnDriveGuard.Server.cs is not there: lines 42 to 49 not run'; return
}
$null = Ask B 'GameManager.RequestPartyLeave(new)'
Start-Sleep 2
function New-Prop([string]$who) {
    $mine = "find(Ownable).where('Owner.SteamId', ${who}s).last.GameObject.Id"
    $had = Ask Server $mine
    $null = Send-Console $who "spawn prop:$chairModel"
    Start-Sleep 3
    $new = Ask Server $mine
    if ($new -ne $had -and $new -match '^[0-9a-f-]{36}$') { $new } else { '' }
}
function Act([string]$who, [string]$act, [string]$id, [string]$second = '') { "$(Invoke-Script $who "$scripts\build-act.cs" @{ ACT = $act; ID = $id; ID2 = $second })" }
function Get-Build([string]$id, [string]$mode = 'state', [string]$account = $Mp.B) { "$(Invoke-Script Server "$scripts\build-state.cs" @{ ID = $id; MODE = $mode; WHO = "$account" })" }
function Grant([int]$rights) { $null = Ask A "GameManager.RequestPartyGrant(B, $rights, new)"; Start-Sleep 2 }
function Get-Owned([string]$who) { [int](Ask Server "find(Ownable).where('Owner.SteamId', ${who}s).count") }
$why = 'told=(NotYours|CityProperty|PlayerBuildsOnly)|(?i)isn.t yours|belongs to'

Grant 0
$id = New-Prop A
if (!$id) { Check 'U6-29' 'A has a prop for the building lines' $false ''; return }
$prop = "find(Ownable).where('GameObject.Id', '$id')"
$null = Ask B "stand($prop)"
Enter-Focus B   # notices are drawn only for a focused client
$found = "$(Get-Build $id 'find')"

# ---- 42: Drive
$drove = Act B 'drive' $id
$held = Get-Build $id 'drive'
Check 'U6-29' '42: B cannot drive A''s prop and reads why' ($drove -match '^sent' -and $held -eq 'driving=False' -and $drove -match $why) "$held; $drove"
$null = Act A 'drive' $id
$held = Get-Build $id 'drive' $Mp.A
$null = Act A 'drive-stop' $id
Check 'U6-29' '42: A drives their own prop' ($held -eq 'driving=True') $held
Grant 1
$drove = Act B 'drive' $id
$held = Get-Build $id 'drive'
$null = Act B 'drive-stop' $id
Check 'U6-29' '42: with Physgun shared, B drives it' ($held -eq 'driving=True') "$held; $drove"
Grant 0
foreach ($kind in 'city', 'mapbody') {
    $other = if ($found -match "$kind=([0-9a-f-]{36})") { $Matches[1] } else { '' }
    if (!$other) { See 'U6-29' "42: nothing of this kind can be driven at all ($kind has no loose body on this map): $found"; continue }
    $drove = Act B 'drive' $other
    $held = Get-Build $other 'drive'
    Check 'U6-29' "42: B cannot drive a $kind object and reads why" ($drove -match '^sent' -and $held -eq 'driving=False' -and $drove -match $why) "$held; $drove"
}

# ---- 43: breakable on a map prop
$map = if ($found -match 'mapprop=([0-9a-f-]{36})') { $Matches[1] } else { '' }
if ($map) {
    $before = Get-Build $map
    $sent = Act B 'breakable' $map
    $after = Get-Build $map
    Check 'U6-29' '43: B''s breakable change on a map prop does nothing' ($sent -match '^sent' -and $before -match 'health=' -and $after -eq $before) "$before -> $after; $sent"
} else { See 'U6-29' "43: this map has no prop to try: $found" }

# ---- 44: everything else on A's prop, refused, told, and unchanged
$before = Get-Build $id
$at = Ask Server "$prop.first.WorldPosition"
$owned = Get-Owned B
foreach ($act in 'delete', 'remove', 'break', 'ignite', 'axis', 'collisions', 'breakable', 'colour', 'material', 'sign', 'surface', 'stack', 'copy') {
    $sent = Act B $act $id
    $after = Get-Build $id
    $same = $sent -match '^sent' -and $before -match '^tint=' -and $after -eq $before -and (Get-Owned B) -eq $owned
    Check 'U6-29,U3-22' "44: B's $act on A's prop is refused" $same "$before -> $after; $sent"
    Check 'U5-48' "44: B reads why $act was refused" ($sent -match $why) $sent
    if ($after -eq 'gone') { break }
}
# Physgun and Use-carry are held inputs, so they are tried as B would, then once more with a grant: a refusal proves
# something only when the same try works once A allows it.
function Try-Grab {
    $null = Ask B "stand($prop)"
    $gun = Ask B "me.component('PlayerInventory').SwitchWeapon(me.component('PlayerInventory').Weapons.where('GameObject', 'physgun').first, false)"
    Start-Sleep 2
    $null = Drive B 'hold:MouseLeft'
    Start-Sleep 1
    $grip = Get-Build $id 'grip'
    $null = Drive B 'release:MouseLeft'
    Start-Sleep 1
    "$grip$(if ($gun -match '^ERR') { "; $gun" })"
}
$refused = Try-Grab
$told = Act B 'none' $id
Grant 1
$allowed = Try-Grab
Grant 0
Check 'U6-29' '44: B''s physgun is refused, and works once Physgun is shared' ($refused -match 'approved=False' -and $allowed -match 'approved=True') "$refused; shared: $allowed"
Check 'U5-48' '44: B reads why the physgun was refused' ($told -match $why) $told
$null = Act B 'carry-stop' $id
$null = Ask B "stand($prop)"
$tried = Act B 'carry' $id
Start-Sleep 1
$carried = Get-Build $id 'carry'
$null = Act B 'carry-stop' $id
$null = Ask A "stand($prop)"
$own = Act A 'carry' $id
Start-Sleep 1
$ownCarried = Get-Build $id 'carry' $Mp.A
$null = Act A 'carry-stop' $id
if ($ownCarried -ne 'carrying=True') { See 'U6-29' "44: Use-carry not proven, A cannot carry this prop either: A $own $ownCarried; B $tried $carried" }
else { Check 'U6-29' '44: B''s Use-carry of A''s prop is refused' ($carried -eq 'carrying=False') "B $tried $carried; A $own $ownCarried" }
See 'U6-29' 'screenshot verdict, A''s picture: the chair is unchanged after B''s tries.'

# Wire: A places two devices, B tries to join them.
$null = Act A 'place-button' ''
$button = Ask Server "find(Ownable).where('Owner.SteamId', As).last.GameObject.Id"
$null = Act A 'place-lamp' ''
$lamp = Ask Server "find(Ownable).where('Owner.SteamId', As).last.GameObject.Id"
if ($button -eq $id -or $lamp -eq $button) { See 'U3-22' "44: wire not tried, A could not place a button and a lamp: $button $lamp" }
else {
    $null = Ask B "stand(find(Ownable).where('GameObject.Id', '$button'))"
    $sent = Act B 'wire' $button $lamp
    Check 'U3-22,U5-48' '44: B''s wire between A''s devices is refused, and B reads why' ($sent -match '^sent' -and $sent -match $why) $sent
}

# ---- 45: only Tool is shared
Grant 2
$before = Get-Build $id
$sent = Act B 'colour' $id
$painted = Get-Build $id
Check 'U5-12' '45: with Tool shared B recolours A''s prop' ($painted -match '^tint=' -and $painted -ne $before) "$before -> $painted; $sent"
foreach ($act in 'remove', 'delete', 'copy') {
    $sent = Act B $act $id
    Check 'U6-29' "45: with only Tool shared B's $act is refused and B reads why" ($sent -match '^sent' -and (Get-Build $id) -eq $painted -and $sent -match $why) $sent
}
$sent = Act B 'drive' $id
$held = Get-Build $id 'drive'
if ($held -eq 'driving=True') { $null = Act B 'drive-stop' $id }
Check 'U6-29' '45: with only Tool shared B cannot drive it' ($sent -match '^sent' -and $held -eq 'driving=False') "$held; $sent"
Grant 0

# ---- 46: spawn with toolgun, and a new toolgun
$null = Ask B 'stand(find(DrnAtm))'
$owned = Get-Owned B
$set = Act B 'spawner' ''
Start-Sleep 2
$null = Drive B 'mouse:MouseLeft'
Start-Sleep 3
$now = Get-Owned B
Check 'U3-09' '46: B places a prop with the toolgun, and it is B''s' ($now -eq $owned + 1) "$owned -> $now; $set"
$given = Get-Build $id 'newgun'
Start-Sleep 2
$sent = Act B 'none' $id
Check 'U3-09,U5-48' '46: a new toolgun brings no refusal' ($given -eq 'given=True' -and $sent -match 'told=nothing' -and $sent -notmatch '(?i)tool isn.t available') "$given; $sent"

# ---- 47: a tool closed to B's job, and the prop limit
$file = "$($Mp.Data)\building-tools.json"
$kept = if (Test-Path -LiteralPath $file) { [IO.File]::ReadAllText($file) }
$jobId = Ask Server "GameManager.profiles.Get(conn(B).Id).Job"
Set-ServerData 'building-tools.json' '{ "Tools": { "ColourTool": { "BlockedJobs": [ "drn.citizen" ] } } }'
$null = Send-Console Server 'rp_settings_reload'
Start-Sleep 2
$tool = "$(Invoke-Script B "$scripts\tool.cs" @{ TOOL = 'ColourTool' })"
$sent = Act B 'none' $id
$last = Ask B 'DrnBuildRefusals.Last'
Check 'U3-30,U5-48' '47: a tool closed to B''s job is refused with the reason' ($tool -match '^active:' -and $tool -notmatch 'ColourTool' -and $last -match 'ToolJob') "job $jobId; $tool; last $last"
if ($null -ne $kept) { [IO.File]::WriteAllText($file, $kept) } else { Remove-Item -LiteralPath $file -Force }
$null = Send-Console Server 'rp_settings_reload'
Start-Sleep 2
$owned = Get-Owned B
$null = Send-Console Server "sandbox.limit.props $owned"
Start-Sleep 7
$null = Send-Console B "spawn prop:$chairModel"
Start-Sleep 2
$last = Ask B 'DrnBuildRefusals.Last'
$now = Get-Owned B
See 'U3-05,U5-48' 'screenshot verdict, B''s picture: the prop limit notice, short and in English.'
$null = Send-Console Server 'sandbox.limit.props -1'
Check 'U3-05,U5-48' '47: at the prop limit B''s spawn is refused with the reason' ($now -eq $owned -and $last -match 'PropLimit') "$owned -> $now; last $last"

# ---- 48: A drives a prop into B
Exit-Focus B
. "$PSScriptRoot\71-prop-damage.ps1"

# ---- 49: a blueprint of A's own build. The outcome is noted, not judged.
$null = Ask A "stand($prop)"
$copy = Act A 'copy' $id
$owned = Get-Owned A
$paste = Act A 'paste' ''
See 'U3-22' "49, for General 10: A copies and pastes their own build: A's objects $owned -> $(Get-Owned A); copy $copy; paste $paste"
foreach ($who in 'A', 'B') { $null = Send-Console $who 'undo' }
