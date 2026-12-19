# Places & NPCs shot list
Commit the code is at: HEAD (Places bf06dca3 and later: built-in posts at Downtown's R1 positions, Sites.md ad3b2a95. Look first whether the teller behind the bank window and the City Hall desk stand clear of walls; both are marked "check" in the survey)
Status rows: B-32 (01–05, 14), B-33 (12, 15, 16, 17), B-35 (01, 07, 18), B-39 (04, 10), D-29 (18, 19). Each row is NV until its shots pass.
UI-Matrix rows: none of their own. These are world shots of the NPC posts, plus the screens they open (City, Jobs, Garage, City · Permits, the ATM screen), whose own rows belong to UI City, UI Commerce, Settings and Banking.

The posts are placed by `DrnNpcPostsSystem` on the host, about 3 seconds after the map loads, only with `rp_dev_session 1`
(or on a dedicated host). Map: `thieves.rpdowntown3t`. Each NPC is tagged `drn_npc_post` and has a `DarkRPNext.DrnNpcPost`.

## Setup (once)
- Load `thieves.rpdowntown3t` in play mode, then console: `rp_dev_session 1`. Wait 5 seconds.
- List the posts (run_csharp):
  `string.Join( "\n", DarkRPNext.DrnPlaces.Posts( Game.ActiveScene ).Select( p => $"{p.PostId} {p.Kind} {p.Position}" ) )`
  It must list `downtown.greeter`, `downtown.jobcenter`, `downtown.garage`, `downtown.bank` and `downtown.cityhall_desk`
  (and `downtown.police_desk` once Downtown's survey placed it).
- To stand in front of a post (run_csharp, replace the id):
  ```
  var p = Game.ActiveScene.GetAll<DarkRPNext.DrnNpcPost>().First( x => x.PostId == "downtown.bank" );
  var me = Player.FindLocalPlayer(); var fwd = p.WorldRotation.Forward.WithZ( 0 ).Normal;
  me.WorldPosition = p.WorldPosition + fwd * 90f; me.Controller.EyeAngles = Rotation.LookAt( -fwd ).Angles();
  ```
- "Use" without real keys (run_csharp, as Press does; the host then checks reach and sight):
  `DarkRPNext.GameManager.RequestNpcPostOpen( p.GameObject.Id );` (p as above).
- Afterwards: close any menu (`DarkRPNext.Client.DrnMenu.Toggle()` or Escape), and leave the dev session as you found it.

## Shots
Default size only (`rp_dev_viewport 1920 1080`) for world shots. The screens they open are shot by their own owners' lists.

| id | Screen · state | How to reach it | What must be true (pass rule) |
|---|---|---|---|
| 01 | Greeter standing | stand in front of `downtown.greeter` | An NPC in the greeter outfit, standing upright, facing the player, feet on the ground, not inside a wall or prop. No floating label, arrow or marker anywhere. |
| 02 | Job center clerk standing | stand in front of `downtown.jobcenter` | Clerk outfit, same rules as 01. |
| 03 | Garage attendant standing | stand in front of `downtown.garage` | Mechanic outfit, same rules as 01. |
| 04 | Bank teller standing | stand in front of `downtown.bank` | Teller outfit, same rules as 01. No ATM model is drawn in front of the teller (the desk ATM is invisible). |
| 05 | City Hall desk standing | stand in front of `downtown.cityhall_desk` | Greeter outfit, same rules as 01. |
| 06 | Look-at prompt | stand in front of any post, looking at the NPC's chest | Sandbox's use tooltip shows the post name (e.g. "Bank teller") with its icon and one-line hint ("Deposit, withdraw or transfer"). Shown only while looking at the NPC up close. |
| 07 | Greeter → City | Use on `downtown.greeter` (run_csharp above) | The M menu opens on City. |
| 08 | Job center → Jobs | Use on `downtown.jobcenter` | The M menu opens on Jobs. |
| 09 | Garage → Garage | Use on `downtown.garage` | The M menu opens on Garage. |
| 10 | Teller → ATM | Use on `downtown.bank` | Banking's ATM screen opens, label "Bank teller". |
| 11 | City Hall desk → Permits | Use on `downtown.cityhall_desk` | The M menu opens on City with the Permits tab selected. |
| 12 | Too far | stand 250 units in front of any post (`fwd * 250f`), then Use | Nothing opens; the HUD notice stack shows "Move closer to them." (HUD bc7a930). |
| 13 | Respawn | run_csharp: `Game.ActiveScene.GetAll<DarkRPNext.DrnNpcPost>().First( x => x.PostId == "downtown.garage" ).GameObject.Destroy();`, wait 5 s | The garage attendant is back at its post. |
| 14 | Greeting and turn | from 250 units in front of `downtown.bank`, walk (set position) to 120 units in front, wait 1 s | The teller turns its head and body toward the player. Looking at the teller within 6 s (HUD b290482): the look-at prompt shows "Bank teller", its action, and under them, quoted and italic, "Hello. How can I help with your account?". No engine subtitle panel, toast or marker anywhere. Move the player 300 units away and wait 1 s: the teller turns back to its post facing. |
| 15 | Wall refusal (B-33) | run_csharp below with `downtown.jobcenter` (try `downtown.cityhall_desk`, then `downtown.bank`, if it prints a hit distance over 110 or `False`), then Use | It prints `True <distance>` with distance ≤ 110. The player stands behind a wall, still within 160 of the NPC's chest. Nothing opens; the HUD notice shows "Move closer to them." |
| 16 | NPC cannot be killed (B-33) | run_csharp below (damage), on `downtown.bank` | It prints `alive=True` with the same NPC object id before and after 1000 damage; the teller is still standing in a shot taken right after. |
| 17 | NPC cannot be moved (B-33) | run_csharp below (tags), then console `rp_dev_physics clerk` (Physics Safety's dev case, the same `drn_fixture` opt-in the posts use) | Every post prints `drn_fixture=True physgun_disabled=True`. The console line `[drn.physics dev] clerk: ...` ends in PASS. |
| 18 | Arriving at spawn (B-35, D-29) | run_csharp below (spawn view) | Full 1920×1080 view from the nearest player spawn toward `downtown.greeter`: the greeter NPC is visible. No arrow, distance label ("· N m"), floating icon or marker anywhere on screen; only the HUD and look-at prompts. |
| 19 | No world marker objects (D-29) | run_csharp below (world panels) | Every line is a nameplate on a player or NPC (`drn_npc_plate`, roster nameplates) or a door or owner label on a real door or object. No line names DowntownServices, CourierIndicator, a city guide, a waypoint or a marker. |

### Commands for 15–19 (run_csharp, in play mode after Setup)
Wall (15), with the id to try:
```
var p = Game.ActiveScene.GetAll<DarkRPNext.DrnNpcPost>().First( x => x.PostId == "downtown.jobcenter" );
var me = Player.FindLocalPlayer(); var chest = p.WorldPosition + Vector3.Up * 48f;
var back = -p.WorldRotation.Forward.WithZ( 0 ).Normal;
var tr = Game.ActiveScene.Trace.Ray( chest, chest + back * 400f ).IgnoreGameObjectHierarchy( p.GameObject ).Run();
me.WorldPosition = ( tr.Hit ? tr.EndPosition + back * 40f : chest + back * 150f ).WithZ( p.WorldPosition.z );
me.Controller.EyeAngles = Rotation.LookAt( -back ).Angles();
$"{tr.Hit} {tr.Distance:0}"
```
Then Use: `DarkRPNext.GameManager.RequestNpcPostOpen( p.GameObject.Id );`

Damage (16):
```
var p = Game.ActiveScene.GetAll<DarkRPNext.DrnNpcPost>().First( x => x.PostId == "downtown.bank" );
var id = p.GameObject.Id; var d = p.GameObject.Components.Get<Component.IDamageable>( FindMode.EverythingInSelfAndDescendants );
d?.OnDamage( new DamageInfo( 1000, Player.FindLocalPlayer().GameObject, null ) );
$"damageable={d is not null} alive={p.GameObject.IsValid() && !p.GameObject.IsDestroyed} sameId={p.GameObject.Id == id}"
```
Tags (17):
```
string.Join( "\n", Game.ActiveScene.GetAll<DarkRPNext.DrnNpcPost>().Select( p => $"{p.PostId} drn_fixture={p.GameObject.Tags.Has( "drn_fixture" )} physgun_disabled={p.GameObject.Tags.Has( "physgun_disabled" )}" ) )
```
Spawn view (18):
```
var g = Game.ActiveScene.GetAll<DarkRPNext.DrnNpcPost>().First( x => x.PostId == "downtown.greeter" );
var s = Game.ActiveScene.GetAll<SpawnPoint>().OrderBy( x => x.WorldPosition.Distance( g.WorldPosition ) ).First();
var me = Player.FindLocalPlayer(); me.WorldPosition = s.WorldPosition;
me.Controller.EyeAngles = Rotation.LookAt( ( g.WorldPosition - s.WorldPosition ).WithZ( 0 ).Normal ).Angles();
$"{s.WorldPosition} -> {g.WorldPosition}"
```
World panels (19):
```
string.Join( "\n", Game.ActiveScene.GetAll<Sandbox.WorldPanel>().Select( w => $"{w.GameObject.Name} on {w.GameObject.Root.Name}" ) )
```

## Buttons to click (through their handlers)
- None of Places' own: Use on each post (07–11) is the only action.

## Not seen here (needs real keys, focus or a second player)
- A real Use key press (E on each post), a second player watching, and the dedicated host: needs the user, or the Coordinator's local run (asked QA v2 for a LocalRun-Checklist row, 2026-12-19).
- Another player seeing the same NPCs on a dedicated host (networked spawn).
