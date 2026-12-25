# Rows: K-3. Notices the add-ons write themselves, brought on by the real cause, listed and drawn on the player's screen: the
# keys' "Already locked", the lockpick's "Someone picked your lock", Surface's and Safeguard's own.
$needs = 'B'
. "$PSScriptRoot\..\Input\Drive.ps1"
$scripts = "$PSScriptRoot\..\Scenarios"
$mine = "find(Ownable).where('Owner.SteamId', Bs)"
function Note([string]$who, [string]$mode, [string]$id = '', [string]$arg = '') { "$(Invoke-Script $who "$scripts\notice-act.cs" @{ MODE = $mode; ID = $id; ARG = $arg })" }
function Tool([string]$act, [string]$id) { "$(Invoke-Script B "$scripts\addon-act.cs" @{ ACT = $act; ID = $id; ID2 = '' })" }
function State([string]$mode, [string]$id = '', [string]$text = '') { "$(Invoke-Script Server "$scripts\addon-state.cs" @{ MODE = $mode; ID = $id; ID2 = ''; WHO = "$($Mp.B)"; TEXT = $text })" }
function Test-Shown([string]$said, [string]$words) { $said -match "listed=[^;]*$words" -and $said -match "drawn=.*$words" }
function New-Block { $was = Ask Server "$mine.last.GameObject.Id"; $null = Send-Console B 'spawn builder:05x05x05'; Start-Sleep 3; $now = Ask Server "$mine.last.GameObject.Id"; if ($now -ne $was) { $now } }
# Holds the mouse button long enough to pick a lock (3 s). A real button inside the game, so the weapon's own code runs.
function Invoke-Pick([string]$who) {
    $held = Note $who 'wield' '' 'AccessLockpickWeapon'
    $null = Ask $who "stand($flat)"
    Start-Sleep 1
    $null = Drive $who 'hold:MouseLeft'
    Start-Sleep 5
    $null = Drive $who 'release:MouseLeft'
    $held
}
Enter-Focus A; Enter-Focus B

# ---- Surface: more than ten changes in a second
$null = Ask B 'stand(find(DrnAtm))'
$block = New-Block
if ($block) {
    $null = Ask B "stand($mine.where('GameObject.Id', '$block'))"
    $aimed = Tool 'aim' $block
    $said = Note B 'rate' $block
    $look = State 'surface' $block
    Check 'K-3' 'Surface tells the player to slow down, and the changes before that count' ((Test-Shown $said 'Slow down: \d+ changes') -and $look -match '^look=(?!none)') "$aimed; $said; $look"
} else { Check 'K-3' 'B has a block for Surface' $false '' }

# ---- Safeguard: a prop that keeps colliding is frozen and its owner told
$saved = "$($Mp.Data)\safeguard.json"
$had = if (Test-Path -LiteralPath $saved) { [IO.File]::ReadAllText($saved) }
$usual = [regex]::Match((State 'rule' '' 'CollisionSpamPerSecond'), '\d+').Value
try {
    Set-ServerData 'safeguard.json' '{"CollisionSpamPerSecond":1}'
    $null = Send-Console Server 'rp_settings_reload'
    Start-Sleep 3
    $rule = State 'rule' '' 'CollisionSpamPerSecond'
    Check 'K-3' 'the server takes the limit from safeguard.json' ($rule -eq 'value=1' -and $usual -ne '1') "$usual to $rule"
    $loose = New-Block
    if ($loose) {
        $null = Ask B 'stand(find(DrnAtm))'
        $froze = State 'bounce' $loose
        $said = Note B 'look'
        Check 'K-3' 'Safeguard freezes a prop that keeps colliding and tells its owner' ($froze -match '^frozen=True' -and (Test-Shown $said 'Safeguard froze')) "$froze; $said"
    } else { Check 'K-3' 'B has a block for Safeguard' $false '' }
} finally {
    if ($usual) { Set-ServerData 'safeguard.json' "{""CollisionSpamPerSecond"":$usual}"; $null = Send-Console Server 'rp_settings_reload'; Start-Sleep 2 }
    if ($had) { [IO.File]::WriteAllText($saved, $had) } else { Remove-Item -LiteralPath $saved -Force -ErrorAction SilentlyContinue }
}

# ---- the keys on a lock of B's own
$flat = $null
# A door costs more than a new player has.
$null = Ask Server 'GameManager.profiles.CreditOnce(B, 200000, new, null)'
foreach ($id in 'single191', 'single209', 'single198', 'door112') { if (!$flat -and (Buy-Door B "find(DowntownDoor,'downtown.$id').first") -match '~ None$') { $flat = "find(DowntownDoor,'downtown.$id')" } }
Require 'K-3' 'B buys a door' ([bool]$flat) ''
$door = Ask Server "$flat.first.GameObject.Id"
$null = Ask B "stand($flat)"
$sent = Tool 'lock' $door
$fitted = State 'lock' $door
Require 'K-3' 'B fits a key lock to that door' ($fitted -match 'hardware=key ') "$fitted; $sent"
foreach ($pair in @('B', 'keys'), @('B', 'lockpick'), @('A', 'lockpick')) { $null = Ask Server "player($($pair[0])).component('PlayerInventory').Pickup('access/weapons/$($pair[1]).prefab', false)" }
Start-Sleep 2
$null = Ask B "stand($flat)"
$said = Note B 'keys'
$state = State 'lock' $door
Check 'K-3' 'a second turn of the keys says "Already locked", and the door is locked' ((Test-Shown $said 'Already locked') -and $state -match 'locked=True') "$said; $state"

# ---- picking. As the city is set up now nobody may pick another player's lock, so the notice has no cause; if a build
# allows it, the owner must be told. Either way the lock and the notice have to agree. The owner's own pick is the control.
$held = Invoke-Pick B
$own = State 'lock' $door
Check 'K-3' 'control: the lockpick opens B''s own lock' ($held -match '^holding' -and $own -match 'locked=False') "$held; $own"
if ($own -match 'locked=False') {
    $null = Note B 'keys'
    $before = State 'lock' $door
    $held = Invoke-Pick A
    $said = Note B 'look'
    $after = State 'lock' $door
    $told = $said -match 'picked your lock'
    $picked = $before -match 'locked=True' -and $after -match 'locked=False'
    Check 'K-3' "A at B's lock: $(if ($picked) { 'it opens and B is told "Someone picked your lock"' } else { 'it stays locked and B is told nothing' })" `
        ($held -match '^holding' -and $before -match 'locked=True' -and $(if ($picked) { Test-Shown $said 'Someone picked your lock' } else { $after -match 'locked=True' -and !$told })) "$held; $before to $after; $said"
    if (!$picked) { See 'K-3' '"Someone picked your lock" was not brought on: this city lets nobody pick another player''s lock.' }
}
Exit-Focus A; Exit-Focus B
