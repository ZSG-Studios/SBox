# Rows: B-19 (Businesses M4). B, hired with a Build role, may work on A's props inside the shop; after being fired, B may not.
# Setup: store
$id = 'downtown.general_2'
$site = "find(DrnStoreSite).where('GameObject', 'general_2').first"
$spawn = 'spawn prop:models/sbox/home/bentwood_chair/bentwood_chair.vmdl'
$null = Buy-Store
$null = Ask A "GameManager.RequestBusinessFire('$id', B, new)"
Start-Sleep 3
$null = Ask A "GameManager.RequestBusinessInvite('$id', B, 'manager', new)"
Start-Sleep 3
$null = Send-Console B "rp_business_accept $id"
Start-Sleep 3
# There is no rule on where a player may spawn. The shop rule is about each other's props: staff with Build may work on
# them inside the site (BusinessInteriorAllows), and firing ends that.
$null = Ask A "stand($site)"
$mine = "find(Ownable).where('Owner.SteamId', As)"
$before = [int](Ask Server "$mine.count")
$null = Send-Console A $spawn
Start-Sleep 2
# Without a new prop, "last" is an older one of A's and the checks below say nothing about the shop.
$spawned = [int](Ask Server "$mine.count") -eq $before + 1
Check 'B-19' 'A''s chair spawned in the shop' $spawned "props $before -> $(Ask Server "$mine.count")"
$prop = "$mine.last.GameObject"
function May-Work { Ask Server "GameManager.BusinessInteriorAllows(A, conn(B), $prop.WorldPosition)" }
# The host rule a physgun grab or carry asks (DrnBuildLifetime.OnPhysgunGrab).
function May-Touch { Ask Server "BuildLedger.Get(scene).MayHandle($prop, conn(B))" }
$hired = May-Work; $hiredTouch = May-Touch
Check 'B-19' 'the host rule allows hired B (with Build) to work on the owner''s prop inside the shop' ($spawned -and $hired -eq 'True') "$hired; members $(Ask Server "GameManager.businessBook.Get('$id').Members.pick('Account')")"
Check 'B-19' 'the physgun grab rule allows hired B' ($spawned -and $hiredTouch -eq 'True') $hiredTouch
# Shot: B's view of A's chair inside the shop, while hired.
$null = Ask B "stand(find(Ownable).where('Owner.SteamId', As).last)"
Start-Sleep 2
See 'B-19' 'screenshot verdict, B''s picture: A''s chair standing inside the shop, seen by the hired B.'
$null = Ask A "GameManager.RequestBusinessFire('$id', B, new)"
Start-Sleep 3
$fired = May-Work; $firedTouch = May-Touch
# A refusal because B dropped would prove nothing about the firing.
$here = Ask Server 'conn(B).IsActive'
Check 'B-19' 'after A fires B, the host rule refuses' ($spawned -and $hired -eq 'True' -and $fired -eq 'False' -and $here -eq 'True') "$hired -> $fired; B connected $here"
Check 'B-19' 'after A fires B, the physgun grab rule refuses' ($spawned -and $hiredTouch -eq 'True' -and $firedTouch -eq 'False' -and $here -eq 'True') "$hiredTouch -> $firedTouch; B connected $here"
