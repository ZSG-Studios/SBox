# Rows: U5-12. What A does with Surface and Sign is there on B's client.
# Setup: flat
$null = Send-Console A 'spawn prop:models/sbox/home/bentwood_chair/bentwood_chair.vmdl'
Start-Sleep 4
$chair = "find(Prop).where('GameObject', 'bentwood_chair').last.GameObject"
$id = Ask A "$chair.Id"
if ($id -notmatch '^[0-9a-f-]{36}$') { Check '-' 'A has a prop for Surface and Sign' $false $id; return }
$signs = [int](Ask B 'find(SignScreen).count')
$looks = [int](Ask B 'find(SurfaceState).count')
$sent = Invoke-Script A "$PSScriptRoot\..\Scenarios\look.cs" @{ ID = $id }
$null = Ask B "stand($chair)"
Start-Sleep 3
$nowLooks = [int](Ask B 'find(SurfaceState).count')
$nowSigns = [int](Ask B 'find(SignScreen).count')
Check '-' 'B''s client has A''s Surface on the prop' ($nowLooks -eq $looks + 1) "$looks -> $nowLooks; $sent"
Check '-' 'B''s client has A''s Sign' ($nowSigns -eq $signs + 1) "$signs -> $nowSigns; $sent"
See '-' 'screenshot verdict, B''s picture: the chair is red and carries A''s sign.'
