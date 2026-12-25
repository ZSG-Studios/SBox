# Rows: M-4, M-5, M-6, M-7. Blueprint on city fixtures (refused for everyone, admins too), and a modified client that sends
# Sandbox's own copy, spawn and removal requests itself. Every refusal has the same request going through where it is allowed,
# so a request that never arrived cannot pass for a refused one. Run with -Turret: that makes A an admin in the test copy.
$needs = 'B'
$scripts = "$PSScriptRoot\..\Scenarios"
$chairModel = 'models/sbox/home/bentwood_chair/bentwood_chair.vmdl'
function Act([string]$who, [string]$act, [string]$id = '') { "$(Invoke-Script $who "$scripts\build-act.cs" @{ ACT = $act; ID = $id; ID2 = '' })" }
function Call([string]$who, [string]$mode, [string]$arg = '', [string]$id = '') { "$(Invoke-Script $who "$scripts\sandbox-call.cs" @{ MODE = $mode; ARG = $arg; ID = $id })".Trim('"', ' ', "`r", "`n") }
function State([string]$mode, [string]$account = '', [string]$id = '') { "$(Invoke-Script Server "$scripts\sandbox-state.cs" @{ MODE = $mode; WHO = $account; ID = $id })".Trim('"', ' ', "`r", "`n") }
function Get-Owned { [int](Ask Server "find(Ownable).where('Owner.SteamId', Bs).count") }
function Test-There([string]$id) { (Ask Server "find(ModelRenderer).where('GameObject.Root.Id', '$id').count") -match '^[1-9]' }
function New-Chair([string]$who) { $null = Send-Console $who "spawn prop:$chairModel"; Start-Sleep 3; Ask Server "find(Ownable).where('Owner.SteamId', ${who}s).last.GameObject.Id" }
function Test-Copied([string]$before, [string]$after) { $after -match '^clip=(\d+) done=(True|none) refusal=none' -and $after.Split(' ')[0] -ne $before.Split(' ')[0] }
$guid = '^[0-9a-f-]{36}$'
$city = 'told=CityProperty|(?i)belongs to|isn.t yours'

Require 'M-4' 'A is an admin and B is not' ((Ask Server "Permissions.Has(conn(A), 'admin')") -eq 'True' -and (Ask Server "Permissions.Has(conn(B), 'admin')") -eq 'False') ''
$null = Ask B 'GameManager.RequestPartyLeave(new)'
$null = Ask A 'GameManager.RequestPartyGrant(B, 0, new)'
foreach ($who in 'A', 'B') { $null = Ask $who 'stand(find(DrnAtm))' }
Start-Sleep 2

# ---- Blueprint on a city fixture
$fixtures = State 'fixtures'
$fixture = Call A 'known' '' $fixtures
Require 'M-4' 'the city has a fixture both players'' games know' ($fixture -match $guid -and (Call B 'known' '' $fixture) -eq $fixture) "$fixture of $(@($fixtures -split ',').Count)"
$name = Ask Server "find(ModelRenderer).where('GameObject.Root.Id', '$fixture').first.GameObject.Root.Name"
$before = State 'clip' $Mp.A; $sent = Act A 'copy' $fixture; $after = State 'clip' $Mp.A
Check 'M-4' 'an admin''s copy of a city fixture with Blueprint is refused' ($sent -match '^\W*sent' -and $after -eq $before) "${name}: $before to $after; $sent"
$before = State 'clip' $Mp.B; $sent = Act B 'copy' $fixture; $after = State 'clip' $Mp.B
Check 'M-4' 'a player''s copy of the same fixture is refused, with the reason' ($sent -match '^\W*sent' -and $sent -match $city -and $after -eq $before) "${name}: $before to $after; $sent"
$mine = New-Chair B; $theirs = New-Chair A
Require 'M-4' 'both players have a prop of their own' ($mine -match $guid -and $theirs -match $guid -and $mine -ne $theirs) "$mine $theirs"
$before = State 'clip' $Mp.B; $sent = Act B 'copy' $mine; $after = State 'clip' $Mp.B
Check 'M-4' 'control: the player''s same request on their own prop makes a copy' (Test-Copied $before $after) "$before to $after; $sent"
$before = State 'clip' $Mp.A; $sent = Act A 'copy' $theirs; $after = State 'clip' $Mp.A
Check 'M-4' 'control: the admin''s same request on their own prop makes a copy' (Test-Copied $before $after) "$before to $after; $sent"

# ---- a modified client: copy
$null = Call B 'duplicator'
$tools = State 'duplicators'
Check 'M-5' 'asking for Sandbox''s duplicator gives none' ($tools -eq 'count=0 copies=0') $tools
$owned = Get-Owned
foreach ($target in @(@('A''s prop', $theirs), @('a city fixture', $fixture), @('B''s own prop', $mine))) {
    $sent = Call B 'forged' '' $target[1]; $tools = State 'duplicators'
    Check 'M-5' "a duplicator B gave itself copies and pastes nothing: $($target[0])" ($sent -match '^sent' -and $tools -eq 'count=0 copies=0' -and (Get-Owned) -eq $owned) "$sent; $tools; B's objects $owned to $(Get-Owned)"
}
$lent = State 'lend' $Mp.B
$empty = State 'held' '' $lent; $sent = Call B 'copy' $lent $mine; $copied = State 'held' '' $lent
Check 'M-5' 'control: the same copy request does copy on a duplicator the server has' ($empty -eq 'copy=0' -and $copied -match '^copy=[1-9]') "$empty to $copied; $sent"
$null = State 'take' '' $lent

# ---- a modified client: spawn
foreach ($ident in 'prop:models/citizen/citizen.vmdl', 'entity:entities/pickup/ammo_pistol.sent', 'mount:test/model.vmdl', 'dupe.workshop:1') {
    $owned = Get-Owned; $sent = Call B 'spawn' $ident; $now = Get-Owned
    Check 'M-6' "the spawn request '$ident' is refused, with the reason" ($sent -match 'told=(ModelPolicy|ToolNotApproved)' -and $now -eq $owned) "$owned to $now; $sent"
}
$owned = Get-Owned; $sent = Call B 'spawn' "prop:$chairModel"; $now = Get-Owned
Check 'M-6' 'control: the same request with a prop from our list makes one' ($now -eq $owned + 1 -and $sent -match 'told=nothing') "$owned to $now; $sent"
$sent = Call B 'spawner' 'prop:models/citizen/citizen.vmdl'; $holds = State 'spawner' $Mp.B
Check 'M-6' 'the tool gun is not loaded with a prop outside our list' ($sent -match 'told=ModelPolicy' -and $holds -notmatch 'citizen') "$holds; $sent"
$sent = Call B 'spawner' "prop:$chairModel"; $holds = State 'spawner' $Mp.B
Check 'M-6' 'control: the same request loads one from our list' ($holds -match 'bentwood_chair') "$holds; $sent"

# ---- a modified client: removal, through the inspector's request and the Remover's
foreach ($act in 'delete', 'remove') {
    foreach ($target in @(@('A''s prop', $theirs), @('a city fixture', $fixture))) {
        $sent = Act B $act $target[1]
        Check 'M-7' "B's $act request on $($target[0]) is refused, with the reason" ($sent -match '^\W*sent' -and (Test-There $target[1]) -and $sent -match "$city|told=NotYours") $sent
    }
    $own = New-Chair B
    $was = Test-There $own; $sent = Act B $act $own; Start-Sleep 1; $left = Test-There $own
    Check 'M-7' "control: the same $act request removes B's own prop" ($own -match $guid -and $was -and !$left) "there $was, then $left; $sent"
}
foreach ($who in 'A', 'B') { foreach ($i in 1..4) { $null = Send-Console $who 'undo' } }
