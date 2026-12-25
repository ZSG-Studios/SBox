# Rows: R-71. Run.ps1 gives the courier job a pistol.
function Get-Weapons([string]$who) { Ask Server "player($who).component('PlayerInventory').Weapons.pick('GameObject')" }
$null = Ask A "GameManager.RoleplayCommand('courier')"
Expect-Soon 'R-71' 'the courier job gives its weapon' { Get-Weapons A } 'colt' 20
$null = Wait-Ask A "me.component('PlayerInventory').Weapons.where('GameObject', 'colt').count" '^[1-9]' 8
$null = Ask A "me.component('PlayerInventory').SwitchWeapon(me.component('PlayerInventory').Weapons.where('GameObject', 'colt').first)"
Start-Sleep 2
Expect 'R-71' 'A holds the job''s weapon' (Ask A "me.component('PlayerInventory').ActiveWeapon.GameObject") 'colt'
$null = Ask A 'watch(GameManager.ItemDropResult)'
$null = Ask A 'GameManager.RequestHeldWeaponDrop(new)'
Start-Sleep 3
# The host's answer proves the request arrived: a gun still held says nothing about a request that never did.
$said = Ask A 'seen(GameManager.ItemDropResult)'
Check 'R-71' 'job gear cannot be dropped' ($said -match '~ NotDroppable ~' -and (Get-Weapons A) -match 'colt' -and (Ask Server 'find(DrnItemDrop).count') -eq '0') "$said; $(Get-Weapons A)"
$null = Ask A "GameManager.RoleplayCommand('citizen')"
Start-Sleep 5
Check 'R-71' 'leaving the job takes it back' ((Get-Weapons A) -notmatch 'colt|^ERR') (Get-Weapons A)
