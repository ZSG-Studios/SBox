using System.Reflection;
using DarkRPNext.Client;
using Sandbox;

var passed = 0;
var failed = new List<string>();
void Check( bool ok, string what ) { if ( ok ) passed++; else failed.Add( what ); Console.WriteLine( (ok ? "ok   " : "FAIL ") + what ); }

return GuardedRunner.Run( () =>
{
	Scene scene = null;
	NpcPlate npc = null;
	PlayerPlate other = null;
	void Fresh( float camera = 300f )
	{
		Game.ActiveScene = scene = new Scene();
		GamePreferences.DrawHud = true;
		Hud.Nameplates = true;
		global::Player.Local = new global::Player();
		scene.Camera.WorldPosition = new Vector3( camera );
		npc = new NpcPlate { Scene = scene };
		other = new PlayerPlate { Scene = scene };
	}
	void Frame( double later = 0.11 ) { Clock.Now += later; npc.Frame(); other.Frame(); }
	bool At( float distance, Action<Scene> arrange = null ) { Fresh( distance ); arrange?.Invoke( scene ); Frame(); return npc.Shown; }

	Fresh();
	Check( !npc.Shown, "before it has looked once, nothing is shown" );
	Check( At( 100 ) && At( 300 ) && At( 600 ), "up close the name is shown, out to 600 units" );
	Check( !At( 601 ) && !At( 800 ) && !At( 5000 ) && !At( -601 ), "beyond 600 units it is not, in either direction" );

	Fresh( 300 ); Frame(); var near = npc.Shown;
	scene.Camera.WorldPosition = new Vector3( 900 ); Frame( 0.01 ); var soon = npc.Shown; Frame( 0.11 ); var gone = npc.Shown;
	scene.Camera.WorldPosition = new Vector3( 200 ); Frame( 0.11 );
	Check( near && soon && !gone && npc.Shown, "walking away hides it and coming back shows it, looked at ten times a second" );

	Check( !At( 300, s => s.Obstacles.Add( new( 150, new GameObject(), "solid" ) ) ), "a wall between the camera and the head hides it" );
	Check( At( 300, s => { s.Obstacles.Add( new( 100, new GameObject(), "player" ) ); s.Obstacles.Add( new( 150, new GameObject(), "trigger" ) ); } ),
		"other players and triggers do not hide it" );
	Check( At( 300, s => { s.Obstacles.Add( new( 0, npc.Npc.GameObject.Root ) ); s.Obstacles.Add( new( 300, global::Player.Local.GameObject ) ); } ),
		"neither the NPC's own body nor the viewer's hides it" );
	Check( At( 300, s => s.Obstacles.Add( new( 450, new GameObject(), "solid" ) ) ), "a wall behind the viewer does not" );

	Check( !At( 300, _ => GamePreferences.DrawHud = false ) && !At( 300, _ => Hud.Nameplates = false ), "it follows the HUD and nameplate switches" );
	Check( !At( 300, _ => npc.Npc.Gone = true ) && !At( 300, _ => npc.Npc.GameObject.IsDestroyed = true ) && !At( 300, s => s.IsDestroyed = true )
		&& !At( 300, _ => Game.ActiveScene = new Scene() ), "a removed NPC or a left scene shows nothing" );

	// Like a player: the same answer from both plates at every distance and behind every kind of obstacle.
	var differences = new List<string>();
	foreach ( var kind in new[] { null, "solid", "player", "trigger" } )
		for ( var distance = 0; distance <= 1500; distance += 25 )
		{
			Fresh( distance );
			if ( kind is not null ) scene.Obstacles.Add( new( distance / 2f, new GameObject(), kind ) );
			Frame();
			if ( npc.Shown != other.Seen ) differences.Add( $"{kind ?? "clear"}@{distance}" );
		}
	Check( differences.Count == 0, "an NPC's name appears and disappears exactly where a player's does: " + string.Join( ",", differences.Take( 6 ) ) );
	Fresh( 599 ); Frame(); Check( other.Seen && npc.Shown, "the comparison is not between two hidden plates" );

	// Source: every business NPC gets this plate, and nothing else in the client draws an NPC's label.
	var root = typeof( NpcPlate ).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single( a => a.Key == "DrnRoot" ).Value;
	var client = Path.Combine( root, "Code", "Roleplay", "Client" );
	var mount = File.ReadAllText( Path.Combine( client, "Interface", "RosterWorld", "DrnNpcNameplateMount.cs" ) );
	Check( mount.Contains( "foreach ( var npc in Scene.GetAll<DrnBusinessNpc>() )" ) && mount.Contains( "plate.Components.Create<WorldPanel>()" )
		&& mount.Contains( "plate.Components.Create<DrnNpcNameplate>()" ) && mount.Contains( "label.Npc = npc;" ), "every business NPC is given one of these plates" );
	var users = Directory.EnumerateFiles( client, "*.*", SearchOption.AllDirectories ).Where( f => f.EndsWith( ".cs" ) || f.EndsWith( ".razor" ) )
		.Where( f => File.ReadAllText( f ).Contains( "DrnNpcLabels." ) ).Select( Path.GetFileName ).ToList();
	Check( users is ["DrnNpcNameplate.razor"], "only the plate reads an NPC's label in the client: " + string.Join( ",", users ) );

	Console.WriteLine( failed.Count == 0 ? $"NpcPlate passed {passed} checks" : $"{failed.Count} FAILED" );
	if ( failed.Count > 0 ) throw new Exception( string.Join( " | ", failed ) );
} );
