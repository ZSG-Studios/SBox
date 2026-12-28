# Rows: T-1, T-2, T-3, T-4. The Kestrel turret on a real server: an admin places one that works, a player without the right
# gets none by any route, an RPG kill names its owner, and arrest switches it off. Run with -Turret: that makes A an
# admin in the test copy. Citizens can't have job weapons, so A takes the courier job, which gives the RPG here.
#   Run.ps1 -Turret -Files 'Open\73-turret'
# B's engine is told it has focus (inside the game only) for the refusals. The kill message must show without it, on both.
$needs = 'B'
. "$PSScriptRoot\..\Input\Drive.ps1"
$scripts = "$PSScriptRoot\..\Scenarios"
$entity = 'entity:turret/kestrel.sent'
$since = [DateTimeOffset]::UtcNow.ToUnixTimeMilliseconds()
function Turret([string]$who, [string]$mode, [string]$arg = '', [string]$at = '0,0,0', [string]$look = '0,0,0') {
    "$(Invoke-Script $who "$scripts\turret.cs" @{ MODE = $mode; ARG = $arg; AT = $at; LOOK = $look })"
}
function Get-Turret { Turret Server 'state' }
# Waits until the server's turret line matches, and answers it.
function Wait-Turret([string]$pattern, [int]$seconds = 10) {
    $script:turretLine = ''
    $null = Wait-Until { $script:turretLine = Get-Turret; $script:turretLine -match $pattern } $seconds
    $script:turretLine
}
function Act([string]$who, [string]$act, [string]$id = '') { "$(Invoke-Script $who "$scripts\build-act.cs" @{ ACT = $act; ID = $id; ID2 = '' })" }
function Told([string]$who) { Act $who 'none' }
$mineA = "owner=$($Mp.A) "
$mineB = "owner=$($Mp.B) "

Require 'T-1' 'A is an admin and B is not' ((Ask Server "Permissions.Has(conn(A), 'admin')") -eq 'True' -and (Ask Server "Permissions.Has(conn(B), 'admin')") -eq 'False') ''
# One left by an earlier try on the same server.
if ((Get-Turret) -match 'count=[1-9]') { $null = Send-Console A 'undo'; $null = Wait-Turret 'count=0' 6 }
Set-ServerData 'job-loadouts.json' '{"drn.courier":["weapons/rpg/rpg.prefab"]}'
$null = Send-Console Server 'rp_job_loadouts_reload'
$null = Ask A "GameManager.RoleplayCommand('courier')"
$job = Wait-Ask Server "GameManager.profiles.Get(conn(A).Id).Job" '(?i)courier' 10
Check 'T-1' 'the first job command after a join is accepted' ($job -match '(?i)courier') "$job"
if ($job -notmatch '(?i)courier') { $null = Ask A "GameManager.RoleplayCommand('courier')"; $null = Wait-Ask Server "GameManager.profiles.Get(conn(A).Id).Job" '(?i)courier' 10 }
Start-Sleep 2
$spot = Turret Server 'spot'
$places = @($spot -split ' ')
Require 'T-1' 'there is open ground for the turret and a target' ($places.Count -eq 3) $spot
$ownerAt, $gunAt, $goalAt = $places
$aimAt = { param($p, $up) $n = $p -split ','; "$($n[0]),$($n[1]),$([double]$n[2] + $up)" }

# ---- an admin places it and it works
$null = Turret B 'go' '' $goalAt $gunAt
$null = Turret A 'go' '' $ownerAt $gunAt
$null = Ask A "GameManager.Spawn('$entity')"
$line = Wait-Turret "count=1 .*$mineA" 12
Require 'T-1' 'an admin places a turret from the Q menu route' ($line -match "count=1 .*$mineA" -and $line -match 'enabled=True') $line
Start-Sleep 3
$line = Get-Turret
Check 'T-1' 'it is still there, with health' ($line -match 'count=1 ' -and $line -match 'health=(?!0\b)\d+') $line
$turretAt = [regex]::Match($line, 'at=(\S+)').Groups[1].Value
$turretId = Ask Server 'find(KestrelTurret).first.GameObject.Root.Id'
$look = & $aimAt $turretAt 24
See 'T-1' 'picture: A looks at the turret, which stands on the ground with all its parts.'
# On 24 December the courier's list gave no RPG and the rest was never run. That is a fault of its own, not the turret's.
$held = Turret A 'hold' 'RpgWeapon'
Check 'T-1' 'the courier job gives the RPG its list names' ($held -match '^holding') "job $(Ask Server 'GameManager.profiles.Get(conn(A).Id).Job'): $held"
if ($held -notmatch '^holding') {
    $null = Ask Server "player(A).component('PlayerInventory').Pickup('weapons/rpg/rpg.prefab', false)"; Start-Sleep 2
    $held = Turret A 'hold' 'RpgWeapon'
}
$aimed = Turret A 'go' 'turret' $ownerAt $look
$null = Turret A 'operate' 'use'
$line = Wait-Turret 'gun=(?!none)' 5
Require 'T-1' 'its owner mounts an RPG on it' ($line -match 'gun=(?!none)') "$held; $aimed; $line; $(Told A)"
$null = Turret A 'operate' 'mode'
$null = Turret A 'operate' 'mode'
$line = Get-Turret
Require 'T-1' 'its owner sets it to other players' ($line -match 'mode=2 ' -and $line -match 'armed=False') $line
See 'T-1' 'picture: the RPG sits on the turret.'

# ---- a player without the right: every route
$offerA = Ask A 'DrnTurret.Offered(null)'; $offerB = Ask B 'DrnTurret.Offered(null)'
Check 'T-2' 'the Q menu offers it to the admin only' ($offerA -eq 'True' -and $offerB -eq 'False') "admin $offerA, player $offerB"
Enter-Focus B
# One refusal is one message, in the player's sight, on every route.
function Test-OneMessage([string]$route, [string]$said, [string]$code = 'TurretNotAllowed') {
    Check 'T-2' "$route refuses with exactly one message, the right one, and it is drawn" ($said -match "^\W*sent; told=($code); shown=1; drawn=1;") $said
}
$told = Act B 'q-turret'; $line = Get-Turret
Test-OneMessage 'the Q menu route' $told
Check 'T-2' 'a player''s request through the Q menu route places nothing' ($line -match 'count=1 ' -and $line -notmatch $mineB) "$told; $line"
Check 'T-2' 'the player is told why' ($told -match 'TurretNotAllowed') $told
$button = Act B 'place-button'
Start-Sleep 1
Check 'T-2' 'the same player can place an ordinary Circuit part' ($button -match 'told=nothing') $button
$told = Act B 'place-turret'
Start-Sleep 2
$line = Get-Turret
Test-OneMessage 'Circuit''s Spawn' $told
Check 'T-2' 'Circuit''s Spawn refuses the turret' ($told -match 'TurretNotAllowed' -and $line -match 'count=1 ' -and $line -notmatch $mineB) "$told; $line"
# A lets B copy, so the paste itself is what has to refuse.
$null = Ask A 'GameManager.RequestPartyGrant(B, 127, new)'
Start-Sleep 2
$null = Ask B 'stand(find(KestrelTurret).first)'
$copy = Act B 'copy' $turretId
$null = Turret B 'go' '' $goalAt $gunAt
$paste = Act B 'paste'
Start-Sleep 5
$line = Get-Turret
Test-OneMessage 'the paste' $paste 'PrefabLink|TurretNotAllowed'
Check 'T-2' 'a copy of the turret is refused when the player pastes it' ($paste -match 'told=(PrefabLink|TurretNotAllowed)' -and $line -match 'count=1 ' -and $line -notmatch $mineB) "copy: $copy; paste: $paste; $line"
$null = Ask A 'GameManager.RequestPartyGrant(B, 0, new)'

# ---- the RPG kill, with neither window in focus: a player who looked away still gets the message
Exit-Focus B
foreach ($who in 'A', 'B') { Expect 'T-3' "$who has no focus for the kill" (@(Drive $who 'blur')[0]) 'focused=False' }
foreach ($who in 'A', 'B') { $null = Ask $who 'watch(GameManager.EliminationReply)' }
$null = Turret B 'go' '' $goalAt $gunAt
$null = Turret A 'go' 'turret' $ownerAt $look
$before = Ask Server 'player(B).Health'
$null = Turret A 'operate' 'use'
$armed = Get-Turret
$null = Wait-Until { (Ask A 'seen(GameManager.EliminationReply)') -match 'Attacker' } 25
$killA = Ask A 'seen(GameManager.EliminationReply)'
# Asked again for a few seconds: the message is drawn a moment after the event, and leaves again.
$drawn = @{ A = ''; B = '' }
$victim = [regex]::Escape((Ask Server 'conn(B).DisplayName'))
$null = Wait-Until { foreach ($who in 'A', 'B') { if ($drawn[$who] -notmatch $victim) { $drawn[$who] = Turret $who 'feed' } }; $drawn.A -match $victim -and $drawn.B -match $victim } 6
See 'T-3' 'picture: the kill message names A and the RPG, on both screens.'
foreach ($who in 'A', 'B') { Check 'T-3' "the kill message is drawn on $who's screen" ($victim -and $drawn[$who] -match $victim) $drawn[$who] }
$killB = Ask B 'seen(GameManager.EliminationReply)'
$after = Get-Turret
if ($after -match 'armed=True') { $null = Turret A 'operate' 'use' }
foreach ($pair in @('A', $killA), @('B', $killB)) {
    Check 'T-3' "$($pair[0])'s kill message names the turret's owner" ($pair[1] -match "AttackerSteamId=$($Mp.A)\b" -and $pair[1] -match "VictimSteamId=$($Mp.B)\b") $pair[1]
    Check 'T-3' "$($pair[0])'s kill message names the RPG" ($pair[1] -match '\bWeapon=[^,;}]*(RPG|Rocket)') $pair[1]
}
Start-Sleep 4   # the server writes its log every 2 s
$logs = @(Get-ChildItem -LiteralPath "$(Split-Path $Mp.Data)\drn_logs" -Filter *.jsonl -ErrorAction SilentlyContinue | Get-Content -Encoding UTF8 |
    ForEach-Object { try { $_ | ConvertFrom-Json } catch {} } | Where-Object { $_.t -ge $since })
$kill = @($logs | Where-Object { $_.c -eq 3 -and $_.a -eq 'killed' -and $_.u -eq $Mp.A })
Check 'T-3' 'the admin log names the turret''s owner as the killer' ($kill.Count -gt 0) "health before $before; armed: $armed; combat entries: $(($logs | Where-Object { $_.c -eq 3 } | ForEach-Object { "$($_.a) by $($_.u): $($_.d)" }) -join ' / ')"
Check 'T-3' 'the admin log names the RPG' (@($kill | Where-Object { "$($_.d)" -match 'RPG|Rocket' }).Count -gt 0) "$(($kill | ForEach-Object d) -join ' / ')"
Check 'T-1' 'the admin log has the placing' (@($logs | Where-Object { $_.c -eq 5 -and $_.a -eq 'turret' -and $_.u -eq $Mp.A }).Count -gt 0) "$(($logs | Where-Object { $_.a -eq 'turret' } | ForEach-Object { "$($_.u): $($_.d)" }) -join ' / ')"

# ---- arrest
$null = Wait-Ask Server 'player(B).Health' '^[1-9]' 30
try { Use-Police } catch { Skip-Rest "no police officer to make the arrest: $($_.Exception.Message)" }
Set-ServerData 'custody-policy.json' '{"DurationSeconds":45}'
# The mayor's job has no RPG: the server hands A one that is not from a job.
if ((Get-Turret) -match 'gun=none') {
    if ((Turret A 'hold' 'RpgWeapon') -notmatch '^holding') { $null = Ask Server "player(A).component('PlayerInventory').Pickup('weapons/rpg/rpg.prefab', false)"; Start-Sleep 1; $null = Turret A 'hold' 'RpgWeapon' }
    $null = Turret A 'go' 'turret' $ownerAt $look; $null = Turret A 'operate' 'use'
}
$null = Turret A 'go' 'turret' $ownerAt $look
$null = Ask B 'stand(player(A))'
if ((Get-Turret) -match 'armed=False') { $null = Turret A 'operate' 'use' }
$line = Get-Turret
Require 'T-4' 'the turret is armed before the arrest' ($line -match 'armed=True') $line
$null = Send-Console B "rp_arrest $(Ask Server 'conn(A).DisplayName') turret"
$left = Wait-Ask Server 'GameManager.Current.CustodySecondsLeft(A)' '^[1-9]' 8
Require 'T-4' 'A is in custody' ($left -match '^[1-9]') "$left"
$line = Wait-Turret 'enabled=False' 5
Check 'T-4' 'the turret is off and unarmed, its gun gone' ($line -match 'enabled=False' -and $line -match 'armed=False' -and $line -match 'gun=none') $line
$null = Turret A 'operate' 'use'
$null = Turret A 'operate' 'mode'
$null = Ask Server 'player(A).Health'
$line = Get-Turret
Check 'T-4' 'the prisoner''s own commands change nothing' ($line -match 'enabled=False' -and $line -match 'armed=False') $line
See 'T-4' 'picture: A is in custody.'
$null = Wait-Ask Server 'GameManager.Current.CustodySecondsLeft(A)' '^0$' 70
$line = Wait-Turret 'enabled=True' 5
Check 'T-4' 'after release it is on again, still unarmed' ($line -match 'enabled=True' -and $line -match 'armed=False') $line
# Free means: nothing left pending, and A stays where A walks to. Before, the server kept sending A back to the exit.
$pending = Wait-Ask Server 'GameManager.Current.custodyState.recovery.PendingCount' '^0$' 15
Check 'T-4' 'the release is finished within 15 s' ($pending -eq '0') "still pending: $pending"
$null = Turret A 'go' '' $ownerAt $gunAt
$stood = @(foreach ($i in 1..8) { Start-Sleep 2; Turret Server 'where' "$($Mp.A)" $ownerAt })
$far = @($stood | Where-Object { $_ -notmatch '^off=(\d+)' -or [int]([regex]::Match($_, '^off=(\d+)').Groups[1].Value) -gt 60 })
Check 'T-4' 'the released prisoner walks away and stays free for 16 s' ($stood.Count -eq 8 -and !$far) ($stood -join ' / ')
Set-ServerData 'custody-policy.json' '{}'
