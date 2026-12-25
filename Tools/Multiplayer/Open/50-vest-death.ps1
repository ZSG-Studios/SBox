# Rows: U5-28. Only the vest step that has no result: after death the server's worn number is 0.
$record = 'GameManager.Current.sessions.at(conn(A).Id)'
$null = Ask A 'GameManager.ReadEquipment(new)'
Start-Sleep 3
$null = Ask Server "GameManager.profiles.TryCreditItem(conn(A).Id, GameManager.profiles.Get(conn(A).Id), 'drn.vest_rf3', 1, new, new)"
Start-Sleep 1
$null = Ask A "GameManager.RequestEquip(new, $(Ask Server "$record.ShapeRevision"), 'armor', 'drn.vest_rf3', '00000000-0000-0000-0000-000000000000')"
$worn = Wait-Ask Server 'PlayerData.For(conn(A)).WornArmor' '^1613$' 12
Check 'U5-28' 'setup: A wears the level 5 vest' ($worn -eq '1613') "worn $worn"
$null = Ask Server 'kill(A)'
Start-Sleep 1
Expect 'U5-28' 'the server no longer shows A wearing it' (Ask Server 'PlayerData.For(conn(A)).WornArmor') '^0$'
$null = Wait-Ask Server 'player(A).Health' '^[1-9]' 30
