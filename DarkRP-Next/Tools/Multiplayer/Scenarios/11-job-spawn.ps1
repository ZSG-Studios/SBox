# Rows: H1-01. A respawns at a job spawn point on the dedicated server. The test map has no markers, so jobspawn.cs puts
# some beside the ordinary spawn points for A's current job and removes them afterwards.
$points = "$(Invoke-Script Server "$PSScriptRoot\jobspawn.cs" @{ OWNER = $Mp.A; REMOVE = 'false' })"
Check 'setup' 'job spawn markers are on the map' ($points -match '-?\d+:-?\d+') $points
if ($points -notmatch '-?\d+:-?\d+') { return }
$spots = @([regex]::Matches($points, '(-?\d+):(-?\d+)') | ForEach-Object { , @([double]$_.Groups[1].Value, [double]$_.Groups[2].Value) })
# Distance on the ground from A to the nearest marker.
function Get-SpotDistance {
    $n = @([regex]::Matches((Ask Server 'player(A).WorldPosition'), '-?\d+(\.\d+)?') | ForEach-Object { [double]$_.Value })
    if ($n.Count -lt 3) { return 1e9 }
    ($spots | ForEach-Object { [math]::Sqrt([math]::Pow($n[0] - $_[0], 2) + [math]::Pow($n[1] - $_[1], 2)) } | Measure-Object -Minimum).Minimum
}
$null = Ask Server 'kill(A)'
$there = Wait-Until { (Ask Server 'player(A).Health') -match '^[1-9]' -and (Get-SpotDistance) -lt 24 } 40
Check 'H1-01' 'A respawns at a job spawn point on the dedicated server' $there "nearest marker $([int](Get-SpotDistance)) units; A at $(Ask Server 'player(A).WorldPosition')"
$null = Invoke-Script Server "$PSScriptRoot\jobspawn.cs" @{ OWNER = $Mp.A; REMOVE = 'true' }
