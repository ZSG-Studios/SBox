# Rows: U5-28. Request 26, the part that needs two players (steps from Body Armor): B sees the vest A wears, each of the
# five levels, sees it go, sees it on A's corpse and still sees it after joining late. Fit is not judged here: a known
# fault at the right shoulder blade is open, so a pass records only that the second player sees the vest. Never run.
$a = 'GameManager.profiles.Get(conn(A).Id)'
$record = 'GameManager.Current.sessions.at(conn(A).Id)'
$none = '00000000-0000-0000-0000-000000000000'
function Get-Seen([string]$side = 'none') { Invoke-Script B "$PSScriptRoot\worn.cs" @{ ACCOUNT = $Mp.A; SIDE = $side } }
function Set-Vest([string]$id) {
    $null = Ask A "GameManager.RequestEquip(new, $(Ask Server "$record.ShapeRevision"), 'armor', '$id', '$none')"
    Start-Sleep 2
}
function Get-Pattern([int]$level) {
    $packed = @(329, 650, 971, 1292, 1613)[$level - 1]
    $tier = @('HG1', 'HG2', 'RF1', 'RF2', 'RF3')[$level - 1]
    "tier=$tier packed=$packed vests=1 drawn=True model=models/drn/armor/armor_$level(_over|_big)?\.vmdl"
}

$null = Ask A 'GameManager.ReadEquipment(new)'
Start-Sleep 3
$null = Ask A 'stand(find(DrnAtm))'
$null = Ask B 'stand(player(A))'

foreach ($level in 1..5) {
    $id = 'drn.vest_' + @('hg1', 'hg2', 'rf1', 'rf2', 'rf3')[$level - 1]
    # One level failing must not cost the others.
    try {
        $null = Ask Server "GameManager.profiles.TryCreditItem(conn(A).Id, $a, '$id', 1, new, new)"
        Start-Sleep 1
        Set-Vest $id
        $null = Get-Seen 'front'   # stands B in front of A before the check takes its pictures
        Expect-Soon 'REQ-26' "B sees A in level $level" { Get-Seen 'front' } (Get-Pattern $level) 12
        See 'REQ-26' "screenshot verdict, B's picture: A wears the level $level vest on the chest, following the body, not pink, floating or missing."
    } catch { Check 'REQ-26' "level $level could be tried" $false $_.Exception.Message }
}
$null = Get-Seen 'back'
See 'REQ-26' "screenshot verdict, B's picture: the level 5 vest from behind (shirt poking through at the right shoulder blade is the known open fault)."

# Late join: B's client builds its own vest for a player who already wears one.
Check 'REQ-26' 'B reconnects while A wears a vest' (Restart-Client B) ''
Start-Sleep 5
$null = Ask B 'stand(player(A))'
Expect-Soon 'REQ-26' 'B sees the vest after joining late' { Get-Seen 'front' } (Get-Pattern 5) 20

# Unequip, then equip again and die.
$null = Ask A "GameManager.RequestUnequip(new, $(Ask Server "$record.ShapeRevision"), 'armor')"
Expect-Soon 'REQ-26' 'B sees the vest go when A takes it off' { Get-Seen } 'packed=0 vests=0 drawn=False model=none' 12
Set-Vest 'drn.vest_rf3'
Expect-Soon 'REQ-26' 'A puts a vest back on' { Get-Seen 'front' } (Get-Pattern 5) 12
$null = Ask Server 'kill(A)'
Expect-Soon 'REQ-26' 'B sees the vest stay on A''s corpse' { Get-Seen } 'corpses=[1-9]' 6
# A dead player has no pawn: the number is read from the PlayerData, which stays.
Expect 'REQ-26' 'the server no longer shows A wearing it' (Ask Server 'PlayerData.For(conn(A)).WornArmor') '^0$'
See 'REQ-26' 'screenshot verdict, B''s picture: A''s body on the ground still wears the vest.'
$null = Wait-Ask Server 'player(A).Health' '^[1-9]' 30

# Leave nothing behind.
$null = Ask A "GameManager.RequestUnequip(new, $(Ask Server "$record.ShapeRevision"), 'armor')"
Start-Sleep 3
foreach ($id in 'drn.vest_hg1', 'drn.vest_hg2', 'drn.vest_rf1', 'drn.vest_rf2', 'drn.vest_rf3') {
    $null = Ask A "GameManager.RequestInventoryDiscard('$id', 1, '$([guid]::NewGuid().ToString('N'))')"
    Start-Sleep 2
}
