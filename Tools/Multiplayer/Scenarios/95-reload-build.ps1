# Rows: H2-04, U6-29. Protection's build / reload server scripts twice / build again. Needs buildkit-guard-objects in the
# tree. B is the player without staff rank. The guards themselves are asked (reload-guards.cs), no tool is clicked.
function Get-Owned([string]$who) { "find(Ownable).where('Owner.SteamId', ${who}s)" }
function New-Chair([string]$who) {
    $had = Ask Server "$(Get-Owned $who).last.GameObject.Id"
    $null = Send-Console $who 'spawn prop:models/sbox/home/bentwood_chair/bentwood_chair.vmdl'
    Start-Sleep 4
    $new = Ask Server "$(Get-Owned $who).last.GameObject.Id"
    if ($new -ne $had -and $new -match '^[0-9a-f-]{36}$') { $new } else { '' }
}
$null = New-Chair B
$p = New-Chair B
$q = New-Chair A
if (!$p -or !$q) { Check 'H2-04' 'reload: B and A spawn their props' $false "B '$p', A '$q'"; return }
# The grant: A joins B's party and holds Tool (party set 31 covers it).
foreach ($who in 'A', 'B') { $null = Ask $who 'GameManager.RequestPartyLeave(new)' }
Start-Sleep 2
$null = Ask B 'GameManager.RequestPartyInvite(A, new)'
Start-Sleep 2
$null = Ask A 'GameManager.PartyAcceptCommand()'
Start-Sleep 2
$null = Ask B 'GameManager.RequestPartyPermissions(31, new)'
Start-Sleep 2

function Get-Guards([string]$share = '') {
    Invoke-Script Server "$PSScriptRoot\reload-guards.cs" @{ A = "$($Mp.A)"; B = "$($Mp.B)"; P = $p; Q = $q; SHARE = $share }
}
function Get-Answers([string]$text) { $text -replace '; assembly=-?\d+', '' -replace 'share\.made=[^;]*; ', '' }
$before = Get-Guards 'share'
$guards = 'StackBuildGuard', 'AlignBuildGuard', 'BlueprintBuildGuard', 'CircuitBuildGuard', 'SignBuildGuard', 'SurfaceBuildGuard'
$wrong = @($guards | Where-Object { $before -notmatch "$_\.own=True; $_\.other=False; $_\.grant=True" })
Check 'H2-04' 'reload 1: every build guard allows B on B''s prop, A with B''s grant on it, and refuses B (no grant) on A''s' ($wrong.Count -eq 0) $before
Check 'H2-04' 'reload 1: the Stack rule is in place' ($before -match 'stack\.lost=False; stack\.rule=DrnStackRule') $before
Check 'H2-04' 'reload 2: B shares the keypad with A and A holds the party grant' ($before -match 'share\.made=True' -and $before -match 'a\.axis=True') $before
Check 'H2-04' 'reload 2: the door bridge is DrnDoorApi' ($before -match 'door\.host=DrnDoorApi' -and $before -notmatch 'door\.[a-z]+=ERR') $before

# A's flat, locked before the reloads.
$null = Ask Server 'GameManager.profiles.CreditOnce(A, 100000, new, null)'
foreach ($id in 'single187', 'door112', 'single191', 'single198', 'single209') {
    $door = "find(DowntownDoor,'downtown.$id')"
    if ((Buy-Door A "$door.first") -match '~ None$') { break }
}
$null = Ask A "stand($door)"
$null = Ask A "$door.first.UseKeys(true)"
$held = (Wait-Ask Server "$door.first.IsLocked" '^True$' 17) -eq 'True'
Check 'H2-04' 'reload: before it, A buys a flat and locks its door' $held "$door locked $held"

$script = "$($Mp.Stage)\Assets\drn\Server\DrnBuildkit.server.csx"
$last = $before
foreach ($round in 1, 2) {
    $mark = Get-LogMark
    $was = [regex]::Match($last, 'assembly=(-?\d+)').Groups[1].Value
    [IO.File]::AppendAllText($script, "`r`n// reload check $round`r`n")
    $compiled = Wait-Until { $script:last = Get-Guards; [regex]::Match($script:last, 'assembly=(-?\d+)').Groups[1].Value -notin '', $was } 120
    Start-Sleep 10
    $last = Get-Guards
    Check 'H2-04' "reload 3: the server scripts compiled again (reload $round)" $compiled "was $was; $last"
    Check 'H2-04,U6-29' "reload 4: the same answers after reload $round (a fail: building stays refused)" ((Get-Answers $last) -eq (Get-Answers $before)) "before $(Get-Answers $before) || after $(Get-Answers $last)"
    $bad = @(Get-ServerLog $mark 'Cannot retain|Dropping a callback' | Where-Object { $_ -match 'DrnBuildkit|BuildGuard' })
    Check 'H2-04' "reload 5: no lost Buildkit callback in the server log (reload $round)" ($bad.Count -eq 0) ($bad -join ' / ')
    $paused = @(Get-ServerLog $mark 'Building is paused')
    Check 'H2-04' "reload 4: no 'Building is paused' in the server log (reload $round)" ($paused.Count -eq 0) ($paused -join ' / ')
    Check-Hud "script reload $round"
}
# The lock across the reloads: still locked, B stays out, A's key still turns it both ways.
$locked = Ask Server "$door.first.IsLocked"
$null = Ask B "stand($door)"
$null = Ask B "$door.first.RequestUse($door.first.Revision)"
Start-Sleep 2
$open = Ask Server "$door.first.IsOpen"
Check 'H2-04' 'reload 6: the door is still locked and B cannot open it' ($held -and $locked -eq 'True' -and $open -eq 'False') "locked $locked, open $open"
$null = Ask A "stand($door)"
$null = Ask A "$door.first.UseKeys(false)"
$unlocked = Wait-Ask Server "$door.first.IsLocked" '^False$' 17
$null = Ask A "$door.first.UseKeys(true)"
$again = Wait-Ask Server "$door.first.IsLocked" '^True$' 17
Check 'H2-04' 'reload 6: A''s key still unlocks and locks it' ($unlocked -eq 'False' -and $again -eq 'True') "unlocked: $unlocked, locked again: $again"
$null = Ask A "$door.first.UseKeys(false)"
$null = New-Chair B
See 'H2-04' 'Shot B after two reloads: the chair just spawned and no "Building is paused" notice.'
$null = Ask A 'GameManager.RequestPartyLeave(new)'
$null = Send-Console B 'undo'
