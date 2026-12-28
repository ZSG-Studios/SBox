# Rows: U5-28. The equipment user: equip armour, take damage, change it, reconnect; nothing is copied or lost. No armour
# item ships, so 63_equipment.cs registers two on the private server for this run, and both are discarded at the end.
$a = 'GameManager.profiles.Get(conn(A).Id)'
$record = 'GameManager.Current.sessions.at(conn(A).Id)'
$worn = "$record.Equipment.InSlot('armor')"
$none = '00000000-0000-0000-0000-000000000000'
function Get-Worn { "$(Ask Server "$worn.Product") $(Ask Server "$worn.Condition") armour $(Ask Server 'player(A).Armour') units $(Ask Server "$record.Equipment.Units.count")" }
function Set-Worn([string]$product) {
    $null = Ask A "GameManager.RequestEquip(new, $(Ask Server "$record.ShapeRevision"), 'armor', '$product', '$none')"
    Start-Sleep 3
}

Expect 'U5-28' 'the server takes the two test vests' (Invoke-Script Server "$PSScriptRoot\63_equipment.cs") 'test\.vest=True test\.plate=True'
foreach ($product in 'test.vest', 'test.plate') {
    $null = Ask Server "GameManager.profiles.TryCreditItem(conn(A).Id, $a, '$product', 1, new, new)"
    Start-Sleep 1
}
$null = Ask A 'GameManager.ReadEquipment(new)'
Start-Sleep 3

Set-Worn 'test.vest'
Expect-Soon 'U5-28' 'A equips the vest' { Get-Worn } '^test\.vest 50 armour 50 units 1$'
$null = Invoke-Script Server "$PSScriptRoot\63_damage.cs"
Start-Sleep 3
$left = Ask Server "$worn.Condition"
Check 'U5-28' 'damage wears the vest' ($left -match '^\d+$' -and [int]$left -lt 50) (Get-Worn)

Set-Worn 'test.plate'
Expect-Soon 'U5-28' 'A changes to the plate and the worn vest is stored' { Get-Worn } '^test\.plate 80 armour 80 units 2$'
$held = Ask Server "$a.Inventory"

Check 'U5-28' 'A reconnects' (Restart-Client A) ''
Start-Sleep 5
Expect-Soon 'U5-28' 'the plate is still worn' { Get-Worn } '^test\.plate 80 armour 80 units 2$'
$after = Ask Server "$a.Inventory"
Check 'U5-28' 'items came back, none added or lost' ($after -eq $held -and $after -match 'test\.vest( => | Value=)1\b' -and $after -match 'test\.plate( => | Value=)1\b') "$held -> $after"

$null = Ask A 'GameManager.ReadEquipment(new)'
Start-Sleep 3
Set-Worn 'test.vest'
Expect-Soon 'U5-28' 'the old vest goes back on as worn as it was, not as a fresh one' { Get-Worn } "^test\.vest $left armour $left units 2$"
# Open A's Inventory with the armour slot picked: its condition is in the details.
. "$PSScriptRoot\..\Input\Drive.ps1"
Enter-Focus A
$null = Drive A 'tap:m', 'click:text=Inventory'
Start-Sleep 2
$null = Drive A 'click:type=DrnItemTile in=inv-equip nth=1'
Start-Sleep 2
$detail = @(Drive A "find:text=Condition $left /")[0]
Check 'U5-28' 'A''s Inventory shows the worn vest at its worn condition' ($detail -match '^[1-9]') $detail
See 'U5-28' 'screenshot verdict, A''s picture: the Inventory page, the worn vest (usable name and picture, the server-only test item), its condition and the HUD armour bar after the change and the reconnect.'
Exit-Focus A

# Leave nothing behind: a later server restart forgets the test items.
$null = Ask A "GameManager.RequestUnequip(new, $(Ask Server "$record.ShapeRevision"), 'armor')"
Start-Sleep 3
foreach ($product in 'test.vest', 'test.plate') {
    $null = Ask A "GameManager.RequestInventoryDiscard('$product', 1, '$([guid]::NewGuid().ToString('N'))')"
    Start-Sleep 5
}
$clean = Ask Server "$a.Inventory"
Check 'U5-28' 'the test vests are discarded' ($clean -notmatch 'test\.(vest|plate)( => | Value=)[1-9]|^ERR') $clean
