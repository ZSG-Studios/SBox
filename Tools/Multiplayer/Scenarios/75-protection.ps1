# Rows: P-16, H2-02, H2-09, D-39, U5-21, U5-49, U6-29
$null = Ask A 'stand(find(DrnAtm))'
$null = Send-Console A 'spawn prop:models/sbox/home/bentwood_chair/bentwood_chair.vmdl'
Start-Sleep 4
$id = Ask Server "find(Ownable).where('Owner.SteamId', As).last.GameObject.Id"
Expect 'H2-02' 'A''s prop is recorded as A''s' $id '^[0-9a-f-]{36}$'
$null = Ask B 'stand(player(A))'
# Ask about this one object: a list of every Ownable is cut at 60 entries, and city objects have records too.
function Get-Left { Ask Server "find(Ownable).where('GameObject.Id', '$id').count" }
$allowed = Ask Server "DrnPropGrants.HasAccess(find(Ownable).where('GameObject.Id', '$id').first.GameObject, conn(B), 32)"
Check 'U5-49,U6-29,D-39,U5-21' 'the host refuses B the removal of A''s prop' ($allowed -eq 'False') $allowed
$sent = Invoke-Script B "$PSScriptRoot\remove.cs" @{ ID = $id }
$left = Get-Left
Check 'U5-49,U6-29,D-39,U5-21' 'B''s Remover is refused on A''s prop' ($sent -match 'remover sent' -and $left -eq '1') "$sent; left $left"
$sent = Invoke-Script A "$PSScriptRoot\remove.cs" @{ ID = $id }
$left = Get-Left
Check 'U5-49' 'A''s own Remover works' ($left -eq '0') "$sent; left $left"
See 'P-16,H2-09' 'A builds, disconnects and returns inside the grace time, then stays away past it: props freeze, restore, then clean.'
See 'D-44' 'Prop safety (ghosting, prop push, prop surf, prop kill) with real input: throw and hold a prop at the other player.'
