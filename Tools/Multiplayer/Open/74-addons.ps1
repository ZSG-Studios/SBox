# Rows: K-1, K-2. Every Buildkit add-on does its basic action for an ordinary player (B) on a real server, other props stay
# unbreakable, and the server log has no script error.
# B's engine is told it has focus (inside the game only): without it notices are not drawn. Rope is not offered in this city.
$needs = 'B'
. "$PSScriptRoot\..\Input\Drive.ps1"
$scripts = "$PSScriptRoot\..\Scenarios"
$chairModel = 'models/sbox/home/bentwood_chair/bentwood_chair.vmdl'
$mine = "find(Ownable).where('Owner.SteamId', Bs)"
function Act([string]$act, [string]$id = '', [string]$second = '') { "$(Invoke-Script B "$scripts\build-act.cs" @{ ACT = $act; ID = $id; ID2 = $second })" }
function Tool([string]$act, [string]$id, [string]$second = '') { "$(Invoke-Script B "$scripts\addon-act.cs" @{ ACT = $act; ID = $id; ID2 = $second })" }
function State([string]$mode, [string]$id = '', [string]$second = '', [string]$text = '') { "$(Invoke-Script Server "$scripts\addon-state.cs" @{ MODE = $mode; ID = $id; ID2 = $second; WHO = "$($Mp.B)"; TEXT = $text })" }
function Owned { [int](Ask Server "$mine.count") }
function Newest { Ask Server "$mine.last.GameObject.Id" }
function New-Chair { $null = Send-Console B "spawn prop:$chairModel"; Start-Sleep 3; Newest }

$errors = @(Get-ServerLog 0 'DrnBuildkit|Script error|script module|\.csx')
Check 'K-1' 'the server loads every add-on script without an error' (!@($errors | Where-Object { $_ -match '(?i)error|unavailable|exception|fail' })) "$(($errors | Where-Object { $_ -match '(?i)error|unavailable|exception|fail' } | Select-Object -First 4) -join ' / ')"

Enter-Focus B
$null = Ask B 'stand(find(DrnAtm))'
$chair = New-Chair
Require 'K-1' 'B has a prop to work on' ($chair -match '^[0-9a-f-]{36}$') $chair
$prop = "$mine.where('GameObject.Id', '$chair').first"
$look = { $null = Ask B "stand($mine.where('GameObject.Id', '$chair'))" }
& $look
Start-Sleep 2
$health = Ask Server "$prop.component('Prop').Health"
Check 'K-2' 'an ordinary prop is still unbreakable' ($health -match '^0') "health $health"

$z = { [double](Ask Server "$prop.GameObject.WorldPosition.z") }
$before = & $z; $sent = Tool 'align' $chair; $after = & $z
Check 'K-1' 'Align moves the prop up one step' (($after - $before) -gt 10) "$before to $after; $sent"
# The other half: on another player's prop Align refuses, and says why in words the player sees.
$null = Ask A 'stand(find(DrnAtm))'
$null = Send-Console A "spawn prop:$chairModel"; Start-Sleep 3
$theirs = Ask Server "find(Ownable).where('Owner.SteamId', As).last.GameObject.Id"
$at = { Ask Server "find(Ownable).where('GameObject.Id', '$theirs').first.GameObject.WorldPosition" }
$before = & $at; $sent = Tool 'align' $theirs; $after = & $at
Check 'K-1' 'Align refuses another player''s prop and says why' ($before -match '\d' -and $before -eq $after -and $sent -match "isn.t yours") "$before to $after; $sent"
See 'K-1' 'picture: B reads why Align refused.'
$n = Owned; $sent = Act 'stack' $chair; Start-Sleep 2
Check 'K-1' 'Stack makes a copy' ((Owned) -gt $n) "$n to $(Owned); $sent"
$sent = Act 'copy' $chair
$n = Owned; $paste = Act 'paste'; Start-Sleep 4
Check 'K-1' 'Blueprint copies and pastes' ((Owned) -gt $n) "$n to $(Owned); copy $sent; paste $paste"
# Surface and Sign work where the player aims, and a chair is mostly gaps: they get a solid block.
$null = Send-Console B 'spawn builder:05x05x05'; Start-Sleep 3
$block = Newest
$null = Ask B "stand($mine.where('GameObject.Id', '$block'))"
Start-Sleep 2
$sent = Tool 'aim' $block; $aim = State 'aim'
Check 'K-1' 'B owns a solid block and, on the server too, aims at it' ($block -match '^[0-9a-f-]{36}$' -and $block -ne $chair -and $aim -match "hits=$block") "$sent; $aim; block $block"
$before = State 'surface' $block; $sent = Tool 'surface' $block; $after = State 'surface' $block
Check 'K-1' 'Surface gives the block a look on the server' ($before -eq 'look=none' -and $after -match '^look=(?!none)') "$before to $after; $sent"
$words = "DRN$(Get-Random -Minimum 1000 -Maximum 9999)"
$sent = Tool 'sign' $block $words; $after = State 'sign' '' '' $words
Check 'K-1' 'Sign leaves one sign of B''s with these words on the server' ($after -eq 'signs=1') "$after; $sent"
See 'K-1' 'picture: B''s props with the sign and the copies.'
$null = Act 'place-button'; $button = Newest
$null = Act 'place-lamp'; $lamp = Newest
$before = State 'wire' $button $lamp; $sent = Tool 'wire' $button $lamp; $after = State 'wire' $button $lamp
Check 'K-1' 'Circuit places a button and a light, and the light holds a live wire from the button' ($button -ne $lamp -and $before -match 'fromButton=0' -and $after -match 'fromButton=1') "$before to $after; button $button, light $lamp; $sent"

# The Door tool on a door B owns, before and after the first turret loads its script parts.
function Get-Why([string]$id, [string]$fit = '0') { "$(Invoke-Script Server "$scripts\door-why.cs" @{ ID = $id; WHO = "$($Mp.B)"; FIT = $fit })" }
function Buy-Flat([string[]]$ids) {
    foreach ($id in $ids) {
        $script:flat = "find(DowntownDoor,'downtown.$id')"
        if ((Buy-Door B "$script:flat.first") -match '~ None$') { return $true }
    }
    $false
}
# A door costs more than a new player has.
$null = Ask Server 'GameManager.profiles.CreditOnce(B, 200000, new, null)'
function Test-Handle([string]$when, [string[]]$ids) {
    if (!(Buy-Flat $ids)) { Check 'K-1' "$when, B buys a door" $false ($ids -join ', '); return }
    $id = Ask Server "$script:flat.first.GameObject.Id"
    $null = Ask B "stand($script:flat)"
    $before = Get-Why $id; $bare = State 'lock' $id
    $sent = Tool 'handle' $id
    $fitted = State 'lock' $id
    $ok = $bare -eq 'hardware=none' -and $fitted -match 'hardware=handle'
    Check 'K-1' "$when, the Door tool fits a handle to B's own door" $ok "$bare to $fitted; $sent; before: $before$(if (!$ok) { "; asked directly: $(Get-Why $id '1')" })"
    See 'K-1' "picture: the handle on B's door, $when."
}
Test-Handle 'before any turret' @('single187', 'door112', 'single191')
$null = Ask A 'stand(find(DrnAtm))'
$null = Ask A "GameManager.Spawn('entity:turret/kestrel.sent')"
$null = Wait-Ask Server 'find(KestrelTurret).count' '^1$' 12
Start-Sleep 4
Test-Handle 'after the first turret' @('single198', 'single209', 'single191')
$null = Ask Server 'find(KestrelTurret).first.GameObject.Root.Destroy()'
$null = Wait-Ask Server 'find(KestrelTurret).count' '^0$' 5
Exit-Focus B
$late = @(Get-ServerLog 0 '(?i)exception|script error|unavailable in this script|collision reporting stopped|binding failed')
Check 'K-1' 'no script error on the server during the actions' (!$late) "$(($late | Select-Object -First 4) -join ' / ')"
