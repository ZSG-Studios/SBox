# Rows: D-44. InGame-Pass.md group F, line 48: A drives a prop into B, which must neither hurt nor fling B. Also part of 72.
$needs = 'B'
. "$PSScriptRoot\..\Input\Drive.ps1"
$scripts = "$PSScriptRoot\..\Scenarios"
$chairModel = 'models/sbox/home/bentwood_chair/bentwood_chair.vmdl'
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
$null = Ask A 'stand(find(DrnAtm))'
$ram = New-Prop A
if (!$ram) { Check 'D-44' '48: A has a prop to drive' $false '' }
else {
    $null = Ask B "stand(find(Ownable).where('GameObject.Id', '$ram'))"
    Enter-Focus A
    $null = Act A 'drive' $ram
    # The driven prop keeps the direction the drive started with, so it is aimed at B itself.
    $aim = "$(Invoke-Script A "$scripts\drive-aim.cs")"
    $null = Drive A 'down:w'
    $hit = Get-Build $ram 'ram'
    $null = Drive A 'up:w'
    $null = Act A 'drive-stop' $ram
    Exit-Focus A
    $n = @{}; foreach ($m in [regex]::Matches($hit, '(\w+)=(-?\d+)(?:->(-?\d+))?')) { $n[$m.Groups[1].Value] = [int]$m.Groups[2].Value; if ($m.Groups[3].Success) { $n["$($m.Groups[1].Value)After"] = [int]$m.Groups[3].Value } }
    if ($n.moved -lt 20 -or $n.nearest -gt 25) { See 'D-44' "48: not proven, the driven prop did not reach B: $aim; $hit" }
    else { Check 'D-44' '48: a prop driven into B does no damage and does not fling B' ($n.healthAfter -ge $n.health -and $n.playerSpeed -lt 400 -and $n.playerMoved -lt 200) $hit }
}
