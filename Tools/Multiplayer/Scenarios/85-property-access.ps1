# Rows: U6-37, U5-30. The property owner journey: A lets B lock A's flat from the Property page's own requests, B locks
# and unlocks it, A takes the right back while the door is locked, and B's next unlock is refused.
# Setup: flat
$door = "find(DowntownDoor,'downtown.single187')"
$property = Ask Server "$door.first.component('DrnPropertyDoorStatus').GroupId"

function Set-Lock([string]$who, [bool]$lock) {
    $revision = Ask Server "$door.first.Revision"
    $null = Ask $who "stand($door)"
    $null = Ask $who "$door.first.UseKeys($("$lock".ToLower()))"
    Start-Sleep 2
    @{ Locked = Ask Server "$door.first.IsLocked"; Moved = (Ask Server "$door.first.Revision") -ne $revision }
}
function Set-Access([bool]$allow) {
    # The host takes a change only against the list it last sent this player.
    $review = [guid]::NewGuid()
    $null = Ask A 'watch(GameManager.MyPropertyAccessReply)'
    $null = Ask A "GameManager.RequestMyPropertyAccess('$review')"
    Start-Sleep 6
    $null = Ask A 'watch(GameManager.PropertyAccessChangeReply)'
    $null = Ask A "GameManager.RequestPropertyAccessChange('$property', $($Mp.B), 1, $("$allow".ToLower()), new, '$review')"
    Start-Sleep 3
    Ask A 'seen(GameManager.PropertyAccessChangeReply)'
}

if ((Ask Server "$door.first.IsOpen") -eq 'True') {
    $null = Ask A "stand($door)"
    $null = Ask A "$door.first.RequestUse($door.first.Revision)"
    Start-Sleep 4
}
# A's own keys have to work first, or B's refusal would say nothing (a vacant door never locks either).
$owned = Set-Lock A $true
$start = Set-Lock A $false
Check 'U5-30' 'A locks and unlocks A''s own door' ($owned.Locked -eq 'True' -and $start.Locked -eq 'False') "$($owned.Locked) -> $($start.Locked)"
$before = Set-Lock B $true
Check 'U5-30' 'B cannot lock A''s door without a grant' ($start.Locked -eq 'False' -and $before.Locked -eq 'False' -and $before.Moved) "locked $($before.Locked); the request reached the door: $($before.Moved)"

Expect 'U6-37,U5-30' 'A grants B the lock' (Set-Access $true) '~ Done$'
$locked = Set-Lock B $true
Check 'U6-37' 'B locks the door with the grant' ($locked.Locked -eq 'True') "locked $($locked.Locked)"
$unlocked = Set-Lock B $false
Check 'U6-37' 'B unlocks it with the grant' ($locked.Locked -eq 'True' -and $unlocked.Locked -eq 'False') "locked $($locked.Locked) -> $($unlocked.Locked)"
$null = Set-Lock A $true

Start-Sleep 5
Expect 'U6-37,U5-30' 'A takes the grant back' (Set-Access $false) '~ Done$'
$after = Set-Lock B $false
Check 'U6-37,U5-30' 'after that B cannot unlock' ($after.Locked -eq 'True' -and $after.Moved) "locked $($after.Locked); the request reached the door: $($after.Moved)"

$null = Ask B "stand($door)"
Start-Sleep 2
. "$PSScriptRoot\..\Input\Drive.ps1"
$card = @(Drive B 'find:class=door-card')[0]
Check 'U6-37' 'the locked door''s card is on B''s screen' ($card -match '^[1-9]' -and (Ask Server "$door.first.IsLocked") -eq 'True') $card
See 'U6-37' 'B stands at A''s locked flat door: the card shows A as owner and Locked.'
$null = Set-Lock A $false
