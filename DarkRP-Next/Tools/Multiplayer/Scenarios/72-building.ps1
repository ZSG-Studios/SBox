# Rows: U3-05, U3-09, U3-14, U3-30, U3-31, U5-48, U6-28. The server's limits and refused tools, asked for by a client.
# Refusals are notices that last 4 s and are drawn only for a focused client: B is focused and each is shot at once.
. "$PSScriptRoot\..\Input\Drive.ps1"
Enter-Focus B
foreach ($tool in 'MotorTool', 'HoverballTool', 'SpawnerTool') {
    $said = Invoke-Script B "$PSScriptRoot\tool.cs" @{ TOOL = $tool }
    See 'D-04,U3-09' "B: what the screen says when $tool is refused."
    Check 'U3-09,U3-30,U6-28,U5-48' "the server refuses $tool" ($said -match '^active:' -and $said -notmatch $tool) $said
}
$said = Invoke-Script B "$PSScriptRoot\tool.cs" @{ TOOL = 'RemoverTool' }
Expect 'U3-31,U5-48' 'a permitted tool is still available' $said 'RemoverTool'

$mine = "find(Ownable).where('Owner.SteamId', Bs).count"
$start = [int](Ask Server $mine)
$null = Send-Console Server "sandbox.limit.props $($start + 2)"
Start-Sleep 7
1..4 | ForEach-Object { $null = Send-Console B 'spawn prop:models/sbox/home/bentwood_chair/bentwood_chair.vmdl'; Start-Sleep 2 }
See 'D-04,U3-05' 'B: the prop limit refusal notice gives a short English reason.'
$now = [int](Ask Server $mine)
Check 'U3-05' 'the prop limit stops the third prop' ($now -eq $start + 2) "had $start, limit $($start + 2), now $now"
$null = Send-Console B 'undo'
Start-Sleep 2
Check 'U3-14' 'undo removes B''s last prop only' ([int](Ask Server $mine) -eq $now - 1) "$now -> $(Ask Server $mine)"
$null = Send-Console Server 'sandbox.limit.props -1'
$null = Send-Console Server 'cleanup'
$null = Drive B 'blur'
