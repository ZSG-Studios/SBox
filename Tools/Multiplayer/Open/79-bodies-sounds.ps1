# Rows: SB-4. What comes from the players' own Sandbox files, seen and heard by both: each player's own body and the other's, the
# shotgun (now the released one: its look and its reload), and sounds that start on the server. The sounds are read from the
# engine's list of playing sounds on each client, in a window without focus: that they reach the ear is for a person to say.
$needs = 'B'
$scripts = "$PSScriptRoot\..\Scenarios"
function Body([string]$who, [string]$of, [string]$view) { "$(Invoke-Script $who "$scripts\bodies.cs" @{ WHO = "$($Mp[$of])"; VIEW = $view })" }
function Gun([string]$who, [string]$mode, [string]$count = '1') { "$(Invoke-Script $who "$scripts\shotgun.cs" @{ MODE = $mode; WHO = "$($Mp.A)"; COUNT = $count })" }
function Start-Sound([string]$mode, [string]$id = '') { "$(Invoke-Script Server "$scripts\sounds.cs" @{ MODE = $mode; WHO = "$($Mp.A)"; ID = $id; SECONDS = '1' })" }
# Listens on these clients in the background while $act runs; answers what each one heard.
function Get-Heard([string[]]$on, [scriptblock]$act) {
    $source = (Get-Content -LiteralPath "$scripts\sounds.cs" -Raw -Encoding UTF8).Replace('@MODE@', 'listen').Replace('@SECONDS@', '12').Replace('@WHO@', '').Replace('@ID@', '')
    $jobs = @(foreach ($who in $on) {
        $path = "$($Mp.Stage)\probes\$who-listen-$([guid]::NewGuid().ToString('N').Substring(0, 8)).cs"
        [IO.File]::WriteAllText($path, $source)
        $ps = [powershell]::Create()
        $null = $ps.AddScript({ param($cli, $id, $json) (& $cli --connect $id --call run_csharp $json 2>&1 | Out-String).Trim() }).AddArgument("$($Mp.Engine)\bin\managed\sbox-cli.exe").AddArgument($Mp.Procs[$who].Id).AddArgument((ConvertTo-NativeJson @{ path = $path.Replace('\', '/') }))
        @{ Who = $who; Ps = $ps; Async = $ps.BeginInvoke() }
    })
    Start-Sleep 4   # both are listening before anything plays
    $answer = @{ Said = "$(& $act)" }
    foreach ($job in $jobs) {
        $answer[$job.Who] = if ($job.Async.AsyncWaitHandle.WaitOne(60000)) { "$(@($job.Ps.EndInvoke($job.Async))[-1])".Trim('"') } else { 'ERR no answer in 60 s' }
        $job.Ps.Dispose()
    }
    $answer
}
function Test-Sound([string]$name, [string]$pattern, [string[]]$on, [scriptblock]$act, [string]$did) {
    $heard = Get-Heard $on $act
    Check 'SB-4' "$name is played on the server's side of the game" ($heard.Said -match $did) $heard.Said
    foreach ($who in $on) { Check 'SB-4' "$who's client plays $name" ($heard[$who] -match "^HEARD \d+: .*($pattern)") $heard[$who] }
}

# ---- bodies
$null = Ask A 'stand(find(DrnAtm))'
$own = Body A A 'own'
$other = Body B A 'other'
$whole = 'shown=True .*errors=0\['
Check 'SB-4' 'A''s own body is drawn from behind, every part with a model' ($own -match $whole -and $own -match 'third=True') $own
Check 'SB-4' 'B sees A''s body, every part with a model' ($other -match $whole) $other
See 'SB-4' 'picture: A''s window shows A''s own body from behind, B''s window shows A from the front: skin, clothes and hands right, no red ERROR, no pink.'
$down = Body A A 'down'
$null = Body B B 'own'
$other = Body A B 'other'
$null = Body A A 'first'
Check 'SB-4' 'A sees B''s body, every part with a model' ($other -match $whole) "$other; looking down: $down"
See 'SB-4' 'picture: A''s window shows B from the front, B''s window B''s own body from behind.'
$null = Body B B 'first'
$null = Body A A 'down'
See 'SB-4' 'picture: A looks down at A''s own body in first person: legs and feet, or nothing, as in the released Sandbox.'
$null = Body A A 'first'

# ---- the shotgun
$given = Gun Server 'give'
Require 'SB-4' 'A gets a shotgun with shells' ($given -match '^given shells=[1-9]') $given
Start-Sleep 2
$held = Gun A 'hold'
$drawn = Body B A 'other'
Check 'SB-4' 'A holds it, and B sees it in A''s hands with its model' ($held -match 'holding=True' -and $drawn -match 'holds=ShotgunWeapon' -and $drawn -match 'errors=0\[' -and $drawn -match 'gun=\S*(shotgun|spaghelli)') "$held; $drawn"
See 'SB-4' 'picture: the shotgun in A''s hands, in first person and as B sees it.'
$fired = Gun A 'fire' '4'
Check 'SB-4' 'it fires' ($fired -match '^fired=4 ') $fired
$took = Gun A 'measure'
$good = $false
if ($took -match 'shells in at ([\d.,]+); took=([\d.]+) first=([\d.]+) next=([\d.]+)') {
    $style = [Globalization.CultureInfo]::InvariantCulture
    $at = @($Matches[1] -split ',' | ForEach-Object { [double]::Parse($_, $style) }); $first = [double]::Parse($Matches[3], $style); $next = [double]::Parse($Matches[4], $style)
    # The released one's times (its prefab: 0.5 s to the first shell, 0.6 s for each one more), with the network's share.
    $good = $first -eq 0.5 -and $next -eq 0.6 -and $at.Count -eq 4 -and [math]::Abs($at[0] - $first) -lt 0.3 -and [math]::Abs(($at[3] - $at[0]) / 3 - $next) -lt 0.15
}
Check 'SB-4' 'it reloads shell by shell in the released one''s time' $good $took
$null = Gun A 'fire' '6'
$null = Gun A 'reload'
See 'SB-4' 'picture: the reload under way, the hand at the loading gate; B sees A reload.'
Start-Sleep 4
$heard = Get-Heard @('B') { Gun A 'fire' '1' }
Check 'SB-4' 'B''s client plays the shot A fires' ($heard.Said -match '^fired=1' -and $heard.B -match '^HEARD \d+: .*shotgun') "$($heard.Said); $($heard.B)"

# ---- sounds that start on the server
$null = Ask B 'stand(player(A))'
$none = Get-Heard @('A', 'B') { 'nothing' }
Check 'SB-4' 'control: with nothing going on neither client plays a shot, a door or a button' (@('A', 'B' | Where-Object { $none[$_] -notmatch '^HEARD ' -or $none[$_] -match 'shotgun|/door/|circuit/sounds/button' }).Count -eq 0) "A $($none.A); B $($none.B)"
Test-Sound 'a gunshot' 'shotgun1_shoot' @('A', 'B') { Start-Sound 'gunshot' } '^fired=True'
$button = Invoke-Script A "$scripts\build-act.cs" @{ ACT = 'place-button'; ID = ''; ID2 = '' }
Start-Sleep 2
$null = Ask B 'stand(find(CircuitButton))'
$null = Ask A 'stand(find(CircuitButton))'
Test-Sound 'a Circuit button' 'circuit/sounds/button' @('A', 'B') { "$(Start-Sound 'button'); placed: $button" } '^pressed on=True'
$flat = "find(DowntownDoor,'downtown.single187')"
$door = Ask Server "$flat.first.GameObject.Id"
foreach ($who in 'A', 'B') { $null = Ask $who "stand($flat)" }
Test-Sound 'a door' '/door/' @('A', 'B') { Start-Sound 'door' $door } '^moved'
$null = Start-Sound 'door' $door
