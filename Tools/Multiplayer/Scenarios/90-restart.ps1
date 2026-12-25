# Rows: D-50, D-53, H1-11, U5-09, U5-20, U5-46, H1-09, U4-41, P-34, C-02. Runs last.
# Setup: flat, party, mail
$a = Get-Money A; $b = Get-Money B
# The client only holds a copy of the saved layout: ask the host and wait for the answer before comparing.
function Get-Layout {
    $null = Wait-Until { $null = Ask A "DrnLoadout.Read(0, '', false, false)"; Start-Sleep 3; (Ask A 'DrnLoadout.Layout') -match 'w:' } 24
    Ask A 'DrnLoadout.Layout'
}
# The layout the host has on disk for A: the newest of its two save slots, without the digest, account and revision.
function Get-Saved {
    $folder = "$(Split-Path $Mp.Data)\drn_layouts\{0:X16}" -f [long]$Mp.A
    $newest = Get-ChildItem -LiteralPath $folder -Filter *.layout -ErrorAction SilentlyContinue |
        ForEach-Object { , ([IO.File]::ReadAllText($_.FullName) -split "`n", 5) } | Sort-Object { [long]$_[3] } | Select-Object -Last 1
    if ($newest) { $newest[4] } else { '' }
}
# An untouched layout is never saved and is rebuilt the same from what A carries, which would prove nothing. Moving the
# first cell's shortcut to bar 3 saves one that differs from the rebuilt default; it is moved back below.
$null = Get-Layout
$null = Ask A "DrnLoadout.Send('swap', 0, 25, '', null)"
Start-Sleep 3
$layout = Get-Layout
$saved = Get-Saved
$party = Ask Server 'GameManager.partyBook.PartyOf(A).Members.pick(''Account'')'
$owner = Ask Server "find(DowntownDoor,'downtown.single187').first.component('DrnPropertyDoorStatus').OwnerSteamId"
$null = Send-Console B 'spawn prop:models/sbox/home/bentwood_chair/bentwood_chair.vmdl'
$null = Ask B "GameManager.RoleplayCommand('courier')"
Start-Sleep 5
$job = Get-PlayerJob B
$spawned = Ask Server "find(Ownable).where('Owner.SteamId', Bs).count"
# While A is away B may neither remove nor physgun A's prop, and A has it back on rejoining (Persistence Runs).
$mineA = "find(Ownable).where('Owner.SteamId', As)"
$null = Send-Console A 'spawn prop:models/sbox/home/bentwood_chair/bentwood_chair.vmdl'
Start-Sleep 4
$spawnedA = Ask Server "$mineA.count"
$id = Ask Server "$mineA.last.GameObject.Id"
$prop = "find(Ownable).where('GameObject.Id', '$id').first.GameObject"
$null = Send-Console A 'disconnect'
Start-Sleep 3
$left = Ask Server "find(Ownable).where('GameObject.Id', '$id').count"
$remove = Ask Server "DrnPropGrants.HasAccess($prop, conn(B), 32)"
$physgun = Ask Server "DrnPropGrants.HasAccess($prop, conn(B), 1)"
Check 'P-34' 'while A is away B is refused on A''s prop (remover and physgun)' ($left -eq '1' -and $remove -eq 'False' -and $physgun -eq 'False') "props $left, remover $remove, physgun $physgun"
$joined = Restart-Client A
Start-Sleep 5
$back = Ask Server "DrnPropGrants.HasAccess($prop, conn(A), 32)"
Check 'P-34' 'A has the prop back on rejoining' ($joined -and $back -eq 'True') "joined $joined, A may remove $back"
$null = Ask A 'DrnComms.SetBlocked(B, true, new)'
Start-Sleep 3
$inbox = Ask A 'DrnComms.State.Mail.pick(''Body'')'
foreach ($who in 'A', 'B') { $null = Send-Console $who 'disconnect' }
Restart-Server
foreach ($who in 'A', 'B') {
    $before = Get-JoinCount
    $null = Send-Console $who 'connect local'
    Check 'H1-11' "$who rejoins after the restart" (Wait-Until { (Get-JoinCount) -gt $before } 120) ''
}
Start-Sleep 6
$a2 = Get-Money A; $b2 = Get-Money B
Check 'H1-11,U4-41' 'balances and cash are kept' ($a2.Bank -eq $a.Bank -and $a2.Cash -eq $a.Cash -and $b2.Bank -eq $b.Bank -and $b2.Cash -eq $b.Cash) "A $($a.Bank)/$($a.Cash) -> $($a2.Bank)/$($a2.Cash); B $($b.Bank)/$($b.Cash) -> $($b2.Bank)/$($b2.Cash)"
# The same client process can still hold the layout from before the restart: drop it, so only the host's answer counts.
Expect 'U5-46' 'A drops its cached layout' (Ask A 'DrnLoadout.Detach(DrnLoadout.Inventory)') ''
$kept = Get-Layout
$onDisk = Get-Saved
Check 'U5-09,U5-20,U5-46' 'the host still has the layout A saved' ($saved -match 'w:' -and ($saved -split '\|')[2] -eq '' -and $onDisk -ceq $saved) "[$saved] -> [$onDisk]"
Check 'U5-09,U5-20,U5-46' 'A''s hotbar layout is kept' ($kept -eq $layout -and $layout -match 'w:') "$layout -> $kept ($(Ask A 'DrnLoadout.Status'))"
$null = Ask A "DrnLoadout.Send('swap', 0, 25, '', null)"   # back, for later runs on a kept server
# The check's picture: A's Party page. An unfocused client opens no menu.
. "$PSScriptRoot\..\Input\Drive.ps1"
Enter-Focus A
$null = Drive A 'tap:m', 'click:text=Party'
Start-Sleep 2
Check 'D-50' 'the party is kept' ((Ask Server 'GameManager.partyBook.PartyOf(A).Members.pick(''Account'')') -eq $party -and $party -match $Mp.A) $party
Exit-Focus A
Check 'D-53,U5-30' 'the owned door is kept' ((Ask Server "find(DowntownDoor,'downtown.single187').first.component('DrnPropertyDoorStatus').OwnerSteamId") -eq $owner -and $owner -eq $Mp.A) $owner
Check 'P-34' 'spawned props do not come back' ($spawned -match '^[1-9]' -and (Ask Server "find(Ownable).where('Owner.SteamId', Bs).count") -eq '0') "before $spawned"
Check 'P-34' 'A''s prop count starts at 0 and the prop is gone' ($spawnedA -match '^[1-9]' -and (Ask Server "$mineA.count") -eq '0' -and (Ask Server "find(Ownable).where('GameObject.Id', '$id').count") -eq '0') "before $spawnedA"
if ($job -match 'Citizen') { See 'P-34' "B never left Citizen before the restart, so a job not coming back is not proven." }
else { Expect 'P-34' 'the job does not come back' (Get-PlayerJob B) 'Citizen' }
$null = Ask B "DrnComms.SendMessage(A, 'after-restart', new)"
Start-Sleep 4
$mail = Ask A 'DrnComms.State.Mail.pick(''Body'')'
Check 'C-02' 'the block and the saved messages survive the restart' ($mail -notmatch 'after-restart|^ERR' -and $mail -match 'private-1') "before $inbox; after $mail"
$null = Ask A 'DrnComms.SetBlocked(B, false, new)'
