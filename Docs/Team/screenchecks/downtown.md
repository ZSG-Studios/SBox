# Downtown shot list
Commit the code is at: HEAD (Downtown 9f5b5e08 and later: drn_glass panes before frames; custody cells 1a5100c/106ee2b; Keys prefab a4172aa)
UI-Matrix rows: none of their own. These are world shots for Status rows D-67 (windows), D-71 (custody cells and release points) and R-63 (Keys tool).

Downtown's doors, windows and custody points are built on the host about 3 seconds after `thieves.rpdowntown3t` loads, only with `rp_dev_session 1` (or on a dedicated host). The console then shows `Downtown ... Doors 275, windows 355` (the counts may differ by a few). Downtown types are internal, so the snippets below find objects by name and use reflection.

## Setup (once)
- Load `thieves.rpdowntown3t` in play mode, then console: `rp_dev_session 1`. Wait 8 seconds.
- Check the build (run_csharp):
  `var s = Game.ActiveScene.GetAllObjects( true ); return $"doors {s.Count( g => g.Name.StartsWith( "Downtown door " ) )} windows {s.Count( g => g.Name.StartsWith( "Downtown window " ) )} custody {s.Count( g => g.Name.StartsWith( "Downtown custody " ) )}";`
  Pass: doors over 250, windows over 300, custody 11.
- To stand the player at a spot looking at a target (run_csharp; set `at` and `look`):
  ```
  var me = Player.FindLocalPlayer(); var at = new Vector3( -2300, 1250, 0 ); var look = new Vector3( -2300, 1000, 120 );
  me.WorldPosition = at; me.Controller.EyeAngles = Rotation.LookAt( look - me.EyeTransform.Position ).Angles();
  ```
- To stand in front of a named object (run_csharp; replace the name; `d` is the distance in front, `side` 1 or -1 picks the face):
  ```
  var g = Game.ActiveScene.GetAllObjects( true ).First( x => x.Name == "Downtown window downtown.window127" );
  var me = Player.FindLocalPlayer(); float d = 140, side = 1; var n = g.WorldRotation.Forward.WithZ( 0 ).Normal * side;
  var p = g.WorldPosition + n * d; var tr = Game.ActiveScene.Trace.Ray( p + Vector3.Up * 20, p + Vector3.Down * 300 ).WithoutTags( "player" ).Run();
  me.WorldPosition = tr.Hit ? tr.HitPosition : p; me.Controller.EyeAngles = Rotation.LookAt( g.WorldPosition - me.EyeTransform.Position ).Angles();
  ```
  If the shot shows a wall instead of the window, use `side = -1`.

## Shots
Default size only (`rp_dev_viewport 1920 1080`): these are world shots, not UI.

| id | Screen · state | How to reach it | What must be true (pass rule) |
|---|---|---|---|
| 01 | Street window, room behind (D-67) | stand in front of `Downtown window downtown.window127`, d 140 | The pane is see-through: the room behind shows through the glass, tinted slightly, with a faint reflection. No flat black pane. A thin dark frame sits inside the map's opening with no gap or overlap against the wall. |
| 02 | Upper window over a sealed void (D-67) | stand in front of `Downtown window downtown.window257`, d 300, then raise the view (`look` at the window's position) | Smoked glass over a warm lit room card just inside: reads as a lit room, never a black hole. The card does not poke through the wall or show its edges at this angle. |
| 03 | Close window (D-67) | stand in front of `Downtown window downtown.window007`, d 70 | Frame edges meet the wall cleanly; glass not black; blinds or curtains, if present, sit behind the glass, not in front of it. |
| 04 | Window row from the street (D-67) | stand at (-2300, 1250, 0) looking at (-2300, 900, 200) | Every visible pane is see-through or smoked over a lit card; none are flat black or missing. |
| 05 | Custody cell door, closed and locked (D-71) | stand in front of `Downtown door downtown.singlecell001`, d 70, both sides | A barred cell door closed in its frame. Run_csharp: `var g = Game.ActiveScene.GetAllObjects( true ).First( x => x.Name == "Downtown door downtown.singlecell001" ); var c = g.Components.GetAll().First( x => x.GetType().Name == "DowntownDoor" ); return c.GetType().GetProperty( "IsLocked", System.Reflection.BindingFlags.Instance \| System.Reflection.BindingFlags.NonPublic \| System.Reflection.BindingFlags.Public ).GetValue( c );` returns `True`. |
| 06 | Cell door refuses a civilian (D-71) | as 05, then run_csharp: same `c`, then `c.GetType().GetMethod( "RequestUse", System.Reflection.BindingFlags.Instance \| System.Reflection.BindingFlags.NonPublic \| System.Reflection.BindingFlags.Public ).Invoke( c, new object[] { (int)c.GetType().GetProperty( "Revision", System.Reflection.BindingFlags.Instance \| System.Reflection.BindingFlags.NonPublic \| System.Reflection.BindingFlags.Public ).GetValue( c ) } );`, wait 1 s | The door stays shut; the HUD notice shows the locked-door refusal. Nothing else opens. |
| 07 | Inside a cell (D-71) | stand at (-1480, -2560, -160) looking at (-1480, -2460, -110) | The cell interior: floor under the feet, door ahead. No floating marker, label or arrow anywhere (custody points are invisible). |
| 08 | Release point (D-71) | stand at (-864, -1180, 0) looking at (-864, -1080, 40) | The courthouse corridor at the release point: open floor, clear of walls and doors. No marker drawn. |
| 09 | Keys in the inventory (R-63) | open the Inventory page (M menu, rail "inventory") | A "Keys" item in the grid, on hotbar slot 2 if the hotbar was empty; run_csharp `Game.ActiveScene.GetAllObjects( true ).Count( g => g.Name == "Keys" && g.Components.GetAll().Any( c => c.GetType().Name == "DowntownKeys" ) )` returns 1. |
| 10 | Keys held (R-63) | run_csharp: `var me = Player.FindLocalPlayer(); var k = me.GameObject.GetAllObjects( true ).First( g => g.Name == "Keys" ); me.GetComponent<PlayerInventory>().SwitchWeapon( k.Components.Get<DarkRPNext.DowntownKeys>( true ) );` | The player holds Keys (no gun, no crowbar). The HUD hotbar highlights slot 2. |

## Buttons to click (through their handlers)
- None of Downtown's own: doors are pressed in the world (06 drives the press handler).

## Not seen here (needs real keys, focus or a second player)
- Re-equip Last restoring Keys after switching weapons (Sandbox's own key): needs real keys, so "needs the user".
- A cell door opening for on-duty police and the lockdown refusing civilians at City Hall and the courthouse: needs a second player in a police job and a mayor; on the Coordinator's local run (Docs/QA/LocalRun-Checklist.md).
- Another client seeing the same door and window state on a dedicated host.
