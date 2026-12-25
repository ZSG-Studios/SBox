# Rows: P-11. Processing on the real server: A cooks a sandwich at a stove once, a cancel returns the inputs, and B cannot
# use the stove from across the map. The stove is made for this run (processing.cs): no map places one.
$a = 'GameManager.profiles.Get(conn(A).Id)'
function Get-Units([string]$product) {
    $all = Ask Server "$a.Inventory"
    if ($all -match "$([regex]::Escape($product))( => | Value=)(\d+)") { [int]$Matches[2] } else { 0 }
}
function Get-Larder { "bread $(Get-Units 'drn.bread') apple $(Get-Units 'drn.apple') sandwich $(Get-Units 'drn.sandwich')" }
foreach ($product in 'drn.bread', 'drn.apple') {
    $null = Ask Server "GameManager.profiles.TryCreditItem(conn(A).Id, $a, '$product', 2, new, new)"
    Start-Sleep 1
}
$id = Invoke-Script Server "$PSScriptRoot\processing.cs" @{ OWNER = $Mp.A }
Check 'P-11' 'a stove stands beside A' ($id -match '^[0-9a-f-]{36}$') $id
if ($id -notmatch '^[0-9a-f-]{36}$') { return }
Start-Sleep 3
$had = @{ bread = Get-Units 'drn.bread'; apple = Get-Units 'drn.apple'; sandwich = Get-Units 'drn.sandwich' }
. "$PSScriptRoot\..\Input\Drive.ps1"
Enter-Focus A   # the stove screen closes itself on a client without focus
$null = Ask A "stand(find(DrnProcessingStation).first)"
$null = Ask A 'watch(GameManager.ProcessUpdate)'
$null = Ask A "GameManager.RequestProcessStation(new, '$id')"
Start-Sleep 2
Check 'P-11' 'the stove screen is open' (@(Drive A 'find:type=DrnProcessScreen')[0] -match '^[1-9]') ''
$null = Ask A "GameManager.RequestProcessStart(new, 'drn.sandwich', '$id')"
Start-Sleep 3
$started = Ask A 'seen(GameManager.ProcessUpdate)'
Check 'P-11' 'the inputs are taken once when A starts' ($started -match '~ Started ~' -and (Get-Units 'drn.bread') -eq $had.bread - 1 -and (Get-Units 'drn.apple') -eq $had.apple - 1) "$(Get-Larder); $started"
See 'P-11' 'screenshot verdict, processing: A''s picture shows the stove screen with the sandwich cooking.'
$null = Wait-Ask A 'seen(GameManager.ProcessUpdate)' '~ Finished ~' 30
Check 'P-11' 'the sandwich arrives once' ((Get-Units 'drn.sandwich') -eq $had.sandwich + 1) (Get-Larder)

$before = Get-Larder
$null = Ask A "GameManager.RequestProcessStart(new, 'drn.sandwich', '$id')"
Start-Sleep 3
$taken = Get-Larder
$null = Ask A 'GameManager.RequestProcessCancel(new)'
Start-Sleep 3
Check 'P-11' 'a cancel returns the inputs' ($taken -ne $before -and (Get-Larder) -eq $before) "$before, cooking $taken, cancelled $(Get-Larder)"

$null = Ask B 'stand(find(SpawnPoint).last)'
$null = Ask B 'watch(GameManager.ProcessUpdate)'
$null = Ask B "GameManager.RequestProcessStart(new, 'drn.sandwich', '$id')"
Start-Sleep 3
$said = Ask B 'seen(GameManager.ProcessUpdate)'
Check 'P-11' 'B is refused from out of reach' ($said -match '~ Refused ~ WrongStation ~') "$said; B at $(Ask Server 'player(B).WorldPosition'), stove beside $(Ask Server 'player(A).WorldPosition')"

$null = Drive A 'click:text=Close'
Exit-Focus A
$null = Ask Server 'find(DrnProcessingStation).first.GameObject.Destroy()'
