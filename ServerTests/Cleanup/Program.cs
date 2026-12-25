using System.Reflection;
using System.Text.RegularExpressions;
using DarkRPNext;

// A whole-map cleanup ("cleanup", or the staff Clean up map action) must keep the fitted city and Buildkit's Safeguard,
// and still remove loose props. Cleanup restores only what the map file made, so anything else it takes is gone until
// the map reloads (MAIN, 2026-12-22: 290 doors, 217 windows, 9 garage buttons, 3 ladders, 11 custody points and the
// Safeguard host were lost).
return GuardedRunner.Run( () =>
{
	var checks = 0;
	void Check( bool pass, string label )
	{
		if ( !pass ) throw new Exception( label );
		checks++;
	}
	HostChecks.Run( Check );
	ClientChecks.Run( Check );
	AdminGateChecks.Run( Check );
	SourceChecks.Run( Check );
	StoreChecks.Run( Check );
	PickupChecks.Run( Check );
	Console.WriteLine( $"Cleanup passed {checks} checks" );
} );

/// <summary>A loaded map with its baseline taken, then the city fitted on top, as on a real host.</summary>
sealed class City
{
	internal readonly Scene Scene = new();
	internal readonly GameObject Map;
	internal readonly CleanupSystem Cleanup;
	internal readonly DowntownOverlay Overlay;
	internal readonly DrnSafeguardKeep Keep;

	internal City( bool host = true )
	{
		Networking.IsHost = host;
		RealTimeSince.Now = 5000;
		Game.ActiveScene = Scene;
		Cleanup = new( Scene );
		Overlay = new( Scene );
		Keep = new( Scene );
		Map = Add( "Map" );
		Add( "map crate", Map );
		Cleanup.CaptureBaseline( host );
		Overlay.Bind( Map.AddComponent<MapInstance>() );
	}

	internal GameObject Add( string name, GameObject parent = null ) => new( parent ) { Name = name };
	internal void Tick( double seconds = 0 ) { RealTimeSince.Now += seconds; foreach ( var action in Keep.Listeners ) action(); }
}

static class HostChecks
{
	internal static void Run( Action<bool, string> check )
	{
		// Every fitted list, one at a time: a list missing from the hook fails under its own name.
		foreach ( var list in new[] { "roots", "garageRoots", "ladderRoots", "openLadderRoots" } )
		{
			var city = new City();
			var kept = city.Add( "fitted " + list );
			city.Overlay.Lists[list].Add( kept );
			var loose = city.Add( "loose prop" );
			city.Cleanup.Cleanup();
			check( kept.IsValid(), $"map cleanup keeps every object in {list}" );
			check( !loose.IsValid(), $"map cleanup still removes a loose prop beside {list}" );
		}

		// Everything together, with the empty slots the overlay keeps for blocked openings.
		{
			var city = new City();
			city.Overlay.Lists["roots"].Add( null );
			var fitted = city.Overlay.Lists.SelectMany( l => Enumerable.Range( 0, 3 ).Select( i =>
			{
				var go = city.Add( $"{l.Key} {i}" );
				l.Value.Add( go );
				return go;
			} ) ).ToList();
			var part = city.Add( "door part", fitted[0] );
			var custody = city.Add( "custody point", city.Map );
			custody.AddComponent<CustodyPointMarker>();
			var stuck = city.Add( "impact stuck to the map", city.Map );
			var loose = city.Add( "loose prop" );
			var pawn = city.Add( "player" );
			pawn.AddComponent<Player>();
			city.Map.Children.Single( c => c.Name == "map crate" ).Destroy();

			city.Cleanup.Cleanup();
			check( fitted.All( go => go.IsValid() ) && part.IsValid(), "map cleanup keeps the whole fitted city and its parts" );
			check( custody.IsValid(), "map cleanup keeps custody points under the map" );
			check( !loose.IsValid() && !stuck.IsValid(), "map cleanup removes a loose prop and one stuck to the map" );
			check( pawn.IsValid(), "map cleanup never removes a player" );
			check( city.Map.Children.Count( c => c.Name == "map crate" ) == 1, "map cleanup restores a destroyed map object once" );
			city.Cleanup.Cleanup();
			check( fitted.All( go => go.IsValid() ) && custody.IsValid(), "a second cleanup keeps the city too" );
		}

		// The hook keeps nothing once Downtown is no longer bound to a map.
		{
			var city = new City();
			var old = city.Add( "old door" );
			city.Overlay.Lists["roots"].Add( old );
			city.Overlay.Bind( null );
			city.Cleanup.Cleanup();
			check( !old.IsValid(), "an unbound overlay does not hold objects back" );
		}

		// Per-player cleanup: the hook must leave the list exactly as Sandbox built it.
		{
			var city = new City();
			var player = new Connection();
			var door = city.Add( "door" );
			city.Overlay.Lists["roots"].Add( door );
			var custody = city.Add( "custody point", city.Map );
			custody.AddComponent<CustodyPointMarker>();
			var objects = new List<GameObject> { door, custody };
			((ICleanupEvents)city.Overlay).OnCleaningUp( new CleanupEvent { Client = player, Objects = objects } );
			check( objects.SequenceEqual( new[] { door, custody } ), "a per-player cleanup is untouched by the city hook" );

			var mine = city.Add( "my prop" );
			mine.AddComponent<Ownable>().Owner = player;
			var theirs = city.Add( "their prop" );
			theirs.AddComponent<Ownable>().Owner = new Connection();
			CleanupSystem.CleanupPlayer( player );
			check( !mine.IsValid() && theirs.IsValid() && door.IsValid(), "a per-player cleanup removes only that player's props" );
		}

		// Safeguard: made after the baseline, by name, at the scene root.
		{
			var city = new City();
			var ledger = city.Add( "Safeguard" );
			var view = city.Add( "Safeguard Ghost View" );
			var similar = city.Add( "Safeguard copy" );
			var nested = city.Add( "Safeguard", city.Add( "loose prop" ) );
			city.Tick();
			check( ledger.Flags.Contains( GameObjectFlags.Hidden ) && view.Flags.Contains( GameObjectFlags.Hidden ), "both Safeguard roots are marked hidden" );
			check( !similar.Flags.Contains( GameObjectFlags.Hidden ) && !nested.Flags.Contains( GameObjectFlags.Hidden ), "only exact root names are marked" );
			city.Cleanup.Cleanup();
			check( ledger.IsValid() && view.IsValid(), "map cleanup keeps Safeguard's ledger and ghost view" );
			check( !similar.IsValid() && !nested.IsValid(), "a prop can't hide from cleanup by a similar name or by nesting" );

			ledger.Destroy();
			var remade = city.Add( "Safeguard" );
			city.Tick( 1.5 );
			city.Cleanup.Cleanup();
			check( remade.IsValid(), "a remade Safeguard ledger is marked again within about a second" );
		}
	}
}

// U3-17: the real admin cleanup RPCs act only for a permitted caller, and stop when the permission is taken away.
static class AdminGateChecks
{
	internal static void Run( Action<bool, string> check )
	{
		var city = new City();
		var (staff, player) = (new Connection(), new Connection());
		var prop = city.Add( "player prop" );
		prop.AddComponent<Ownable>().Owner = player;
		var loose = city.Add( "loose prop" );
		Permissions.Staff = null;
		Rpc.Caller = player;
		CleanupSystem.RpcCleanUpAll();
		CleanupSystem.RpcCleanUpTarget( player );
		check( prop.IsValid() && loose.IsValid(), "admin cleanup: a player without the permission removes nothing" );
		Permissions.Staff = staff;
		Rpc.Caller = staff;
		CleanupSystem.RpcCleanUpTarget( player );
		check( !prop.IsValid() && loose.IsValid(), "admin cleanup: staff remove one player's props" );
		Permissions.Staff = null;
		CleanupSystem.RpcCleanUpAll();
		check( loose.IsValid(), "admin cleanup: revoked staff remove nothing" );
		Rpc.Caller = null;
	}
}

static class ClientChecks
{
	// After the host's cleanup each client clears its own local leftovers. The ghost view is local, so only the mark saves it.
	internal static void Run( Action<bool, string> check )
	{
		var broadcast = typeof( CleanupSystem ).GetMethod( "BroadcastCleanup", BindingFlags.NonPublic | BindingFlags.Static );
		check( broadcast is not null, "CleanupSystem still tells clients about a cleanup through BroadcastCleanup" );
		var city = new City( host: false );
		var view = city.Add( "Safeguard Ghost View" );
		var door = city.Add( "networked door" );
		door.IsNetworkRoot = true;
		var gib = city.Add( "local gib" );
		city.Tick();
		broadcast.Invoke( null, new object[] { 1, 0 } );
		check( view.IsValid(), "a client keeps its Safeguard ghost view" );
		check( door.IsValid(), "a client leaves networked doors and windows to the host" );
		check( !gib.IsValid(), "a client still clears its own loose leftovers" );
		Networking.IsHost = true;
	}
}

static class SourceChecks
{
	internal static void Run( Action<bool, string> check )
	{
		var root = typeof( SourceChecks ).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single( a => a.Key == "DrnRoot" ).Value;
		var downtown = Path.Combine( root, "Code/Roleplay/Modules/Downtown" );
		var partials = System.IO.Directory.GetFiles( downtown, "*.cs" ).Select( File.ReadAllText )
			.Where( s => Regex.IsMatch( s, @"\bpartial class DowntownOverlay\b" ) ).ToArray();

		// A new list of fitted objects has to be kept as well, so it fails here until the hook and this suite know it.
		var lists = partials.SelectMany( s => Regex.Matches( s, @"private readonly List<GameObject> (\w+) = new\(\);" ) )
			.Select( m => m.Groups[1].Value ).Order( StringComparer.Ordinal ).ToArray();
		check( lists.SequenceEqual( new[] { "garageRoots", "ladderRoots", "openLadderRoots", "roots" } ),
			"DowntownOverlay's fitted-object lists are the four that cleanup keeps: " + string.Join( ", ", lists ) );
		check( partials.Any( s => s.Contains( "private MapInstance bound;" ) ), "the hook's bound map is DowntownOverlay's own" );
		check( partials.Count( s => s.Contains( "private readonly List<GameObject> garageRoots" ) && s.StartsWith( "#if SANDBOX" ) ) == 1,
			"garageRoots exists under the same SANDBOX switch the hook uses" );

		var keep = File.ReadAllText( Path.Combine( root, "Code/Roleplay/Modules/BuildAccess/Shared/DrnSafeguardKeep.cs" ) );
		var names = Regex.Matches( Regex.Match( keep, @"string\[\] Names = \[([^\]]*)\];" ).Groups[1].Value, "\"([^\"]+)\"" )
			.Select( m => m.Groups[1].Value ).ToArray();
		check( names.SequenceEqual( new[] { "Safeguard", "Safeguard Ghost View" } ), "DrnSafeguardKeep marks the two Safeguard roots" );

		// Buildkit is a separate project beside this one. Without it this comparison can't be made, and that is said out loud.
		var buildkit = Environment.GetEnvironmentVariable( "DRN_BUILDKIT" );
		if ( string.IsNullOrEmpty( buildkit ) ) buildkit = Path.GetFullPath( Path.Combine( root, "../buildkit" ) );
		var safeguard = Path.Combine( buildkit, "safeguard/Assets/safeguard" );
		if ( !System.IO.Directory.Exists( safeguard ) )
		{
			Console.WriteLine( $"NOT CHECKED: Safeguard names against the Buildkit source. Not found at {safeguard}; set DRN_BUILDKIT." );
			return;
		}
		string RootName( string file, string type )
		{
			var source = File.ReadAllText( Path.Combine( safeguard, file ) );
			var made = Regex.Match( source, @"var go = scene\.CreateObject\( true \);\s*go\.Name = ""([^""]+)"";[\s\S]*?go\.AddComponent<" + type + @">\(\)" );
			return made.Success ? made.Groups[1].Value : $"(no root made for {type})";
		}
		check( RootName( "Server/SafeguardHost.server.csx", "SafeguardHost" ) == names[0], "Buildkit's Safeguard host root still has the kept name" );
		check( RootName( "Client/SafeguardGhostView.csx", "SafeguardGhostView" ) == names[1], "Buildkit's Safeguard ghost view root still has the kept name" );
	}
}
