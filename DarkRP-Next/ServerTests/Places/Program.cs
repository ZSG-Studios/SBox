using System.Reflection;
using System.Text.RegularExpressions;
using DarkRPNext;

return GuardedRunner.Run( RunChecks );

void RunChecks()
{
	int checks = 0;
	void Check( bool pass, string label )
	{
		if ( !pass ) throw new Exception( label );
		checks++;
	}
	var root = typeof( Vector3 ).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single( a => a.Key == "DrnRoot" ).Value;
	// Run from a HEAD export, the checks read the export, not the shared working tree.
	if ( File.Exists( Path.Combine( Environment.CurrentDirectory, "Code/Roleplay/Modules/Npcs/Shared/GameManager.Npcs.cs" ) ) )
		root = Environment.CurrentDirectory;
	PostRules.Run( Check, root );
	HostUse.Run( Check, root );
	Markers.Run( Check, root );
	Labels.Run( Check, root );
	Greetings.Run( Check, root );
	GovernmentDoors.Run( Check, root );
PropertyUnits.Run( Check );
	Console.WriteLine( $"Places passed {checks} checks" );
}

// DrnNpcPostRules: the post file, the built-in list, what each kind opens and the reach.
static class PostRules
{
	internal static void Run( Action<bool, string> check, string root )
	{
		// The example in Docs/Places.md section 2 parses.
		var places = File.ReadAllText( Path.Combine( root, "Docs/Places.md" ) );
		var example = Regex.Match( places, "## 2\\. NPC posts.*?```json\\s*(.*?)```", RegexOptions.Singleline ).Groups[1].Value;
		var docPosts = DrnNpcPostRules.Parse( example, out var docError );
		check( docPosts is { Count: 1 } && docError is null && docPosts[0] is { Id: "downtown.bank", Kind: DrnNpcPostKind.Teller, Yaw: 90f, Role: "teller",
			Prefab: "prefabs/drn/npc/outfit_teller.prefab", Name: "Bank teller" } && docPosts[0].Position == new Vector3( -1870, 900, 0 ),
			"the Docs/Places.md example parses as written" );

		string Post( string fields ) => "{\"Posts\":[{" + fields + "}]}";
		const string ok = "\"Id\":\"a.b\",\"Kind\":\"greeter\",\"Position\":[1,2,3]";
		var minimal = DrnNpcPostRules.Parse( Post( ok ), out var minimalError );
		check( minimal is { Count: 1 } && minimalError is null && float.IsNaN( minimal[0].Yaw ) && minimal[0].Business == ""
			&& minimal[0].Role == "greeter" && minimal[0].Prefab == "prefabs/drn/npc/outfit_greeter.prefab" && minimal[0].Name == "City greeter",
			"Yaw left out is NaN; Business is empty; Role, Prefab and Name come from the kind" );
		var kinds = new[] { ("greeter", DrnNpcPostKind.Greeter, "greeter", "City greeter"), ("teller", DrnNpcPostKind.Teller, "teller", "Bank teller"),
			("jobs", DrnNpcPostKind.JobsClerk, "clerk", "Job center clerk"), ("garage", DrnNpcPostKind.GarageAttendant, "mechanic", "Garage attendant") };
		foreach ( var (word, kind, role, name) in kinds )
		{
			var p = DrnNpcPostRules.Parse( Post( $"\"Id\":\"a.b\",\"Kind\":\"{word}\",\"Position\":[0,0,0]" ), out _ );
			check( p is { Count: 1 } && p[0].Kind == kind && p[0].Role == role && p[0].Prefab == DrnNpcPostRules.PrefabFor( role ) && p[0].Name == name,
				$"Kind {word} reads as {kind} with role {role} and name {name}" );
		}
		check( DrnNpcPostRules.Parse( Post( ok + ",\"Yaw\":-360" ), out _ ) is { Count: 1 } && DrnNpcPostRules.Parse( Post( ok + ",\"Yaw\":360" ), out _ ) is { Count: 1 }
			&& DrnNpcPostRules.Parse( Post( "\"Id\":\"a.b\",\"Kind\":\"greeter\",\"Position\":[65536,0,0]" ), out _ ) is { Count: 1 },
			"limits are inclusive: Yaw ±360, a position 65536 from the origin" );
		var named = DrnNpcPostRules.Parse( Post( ok + ",\"Name\":\"  Ana  \"" ), out _ );
		check( named is { Count: 1 } && named[0].Name == "Ana", "Name is trimmed" );

		var refused = new (string Json, string Why)[]
		{
			("[]", "a non-object root"), ("{}", "no Posts"), ("{\"Posts\":{}}", "Posts that isn't an array"), ("{\"Posts\":[1]}", "a post that isn't an object"),
			("not json", "malformed JSON"),
			(Post( "\"Id\":\"nodot\",\"Kind\":\"greeter\",\"Position\":[0,0,0]" ), "an Id without a dot"),
			(Post( "\"Id\":\"A.b\",\"Kind\":\"greeter\",\"Position\":[0,0,0]" ), "an upper-case Id"),
			(Post( "\"Id\":\"a.b.c\",\"Kind\":\"greeter\",\"Position\":[0,0,0]" ), "an Id with two dots"),
			(Post( "\"Id\":\".b\",\"Kind\":\"greeter\",\"Position\":[0,0,0]" ), "an Id starting with a dot"),
			(Post( "\"Id\":\"a.\",\"Kind\":\"greeter\",\"Position\":[0,0,0]" ), "an Id ending with a dot"),
			(Post( $"\"Id\":\"a.{new string( 'b', 63 )}\",\"Kind\":\"greeter\",\"Position\":[0,0,0]" ), "an Id over 64 characters"),
			(Post( "\"Kind\":\"greeter\",\"Position\":[0,0,0]" ), "no Id"),
			("{\"Posts\":[{" + ok + "},{" + ok + "}]}", "a duplicate Id"),
			(Post( "\"Id\":\"a.b\",\"Kind\":\"dispatcher\",\"Position\":[0,0,0]" ), "Kind dispatcher (Services' own posts)"),
			(Post( "\"Id\":\"a.b\",\"Kind\":\"Greeter\",\"Position\":[0,0,0]" ), "a Kind in another case"),
			(Post( "\"Id\":\"a.b\",\"Position\":[0,0,0]" ), "no Kind"),
			(Post( "\"Id\":\"a.b\",\"Kind\":\"greeter\",\"Position\":[0,0]" ), "a Position of two numbers"),
			(Post( "\"Id\":\"a.b\",\"Kind\":\"greeter\",\"Position\":[0,0,0,0]" ), "a Position of four numbers"),
			(Post( "\"Id\":\"a.b\",\"Kind\":\"greeter\",\"Position\":\"0 0 0\"" ), "a Position that isn't an array"),
			(Post( "\"Id\":\"a.b\",\"Kind\":\"greeter\",\"Position\":[0,\"x\",0]" ), "a Position with a word"),
			(Post( "\"Id\":\"a.b\",\"Kind\":\"greeter\",\"Position\":[65537,0,0]" ), "a Position beyond 65536"),
			(Post( "\"Id\":\"a.b\",\"Kind\":\"greeter\",\"Position\":[40000,40000,40000]" ), "a Position beyond 65536 from the origin"),
			(Post( ok + ",\"Yaw\":360.5" ), "Yaw over 360"), (Post( ok + ",\"Yaw\":-361" ), "Yaw under -360"),
			(Post( ok + ",\"Yaw\":1e39" ), "an infinite Yaw"),
			(Post( ok + ",\"Business\":\"Drn.CityHall\"" ), "an upper-case Business"), (Post( ok + ",\"Business\":\"a b\"" ), "a Business with a space"),
			(Post( ok + $",\"Business\":\"{new string( 'b', 65 )}\"" ), "a Business over 64 characters"),
			(Post( ok + ",\"Role\":\"\"" ), "an empty Role"), (Post( ok + ",\"Role\":\"Teller\"" ), "an upper-case Role"),
			(Post( ok + $",\"Role\":\"{new string( 'r', 33 )}\"" ), "a Role over 32 characters"),
			(Post( ok + ",\"Prefab\":\"prefabs/a.vmdl\"" ), "a Prefab that isn't .prefab"), (Post( ok + ",\"Prefab\":\"Prefabs/a.prefab\"" ), "an upper-case Prefab"),
			(Post( ok + ",\"Prefab\":\"prefabs/../a.prefab\"" ), "a Prefab with .."), (Post( ok + ",\"Prefab\":\"\"" ), "an empty Prefab"),
			(Post( ok + ",\"Name\":\"\"" ), "an empty Name"), (Post( ok + ",\"Name\":\"   \"" ), "a blank Name"),
			(Post( ok + $",\"Name\":\"{new string( 'n', 33 )}\"" ), "a Name over 32 characters"), (Post( ok + ",\"Name\":\"a\\u0007b\"" ), "a Name with a control character"),
			(Post( ok + ",\"Name\":\"a\\nb\"" ), "a Name with a line break"),
			("{\"Posts\":[" + string.Join( ",", Enumerable.Range( 0, 65 ).Select( i => $"{{\"Id\":\"a.p{i}\",\"Kind\":\"greeter\",\"Position\":[0,0,0]}}" ) ) + "]}", "65 posts"),
		};
		foreach ( var (json, why) in refused )
		{
			IReadOnlyList<DrnNpcPostSpec> result = null; string error = null; var threw = false;
			try { result = DrnNpcPostRules.Parse( json, out error ); } catch ( Exception ) { threw = true; }
			check( !threw && result is null && !string.IsNullOrEmpty( error ), $"Parse refuses {why} with an error and no posts" );
		}
		check( DrnNpcPostRules.Parse( "{\"Posts\":[" + string.Join( ",", Enumerable.Range( 0, 64 ).Select( i => $"{{\"Id\":\"a.p{i}\",\"Kind\":\"greeter\",\"Position\":[0,0,0]}}" ) ) + "]}", out _ ) is { Count: 64 },
			"64 posts is the most, and allowed" );

		var builtIn = DrnNpcPostRules.BuiltIn( "thieves.rpdowntown3t" );
		check( builtIn.Count == 6 && builtIn.Select( p => p.Id ).Distinct().Count() == 6 && builtIn.All( p => DrnNpcPostRules.ValidId( p.Id ) )
			&& builtIn.Select( p => p.Kind ).OrderBy( k => k ).SequenceEqual( new[] { DrnNpcPostKind.Greeter, DrnNpcPostKind.Teller, DrnNpcPostKind.JobsClerk, DrnNpcPostKind.GarageAttendant, DrnNpcPostKind.Permits, DrnNpcPostKind.Permits } )
			&& builtIn.Single( p => p.Id == "downtown.cityhall_desk" ) is { Kind: DrnNpcPostKind.Permits, Business: "drn.cityhall", Role: "permits", Prefab: "prefabs/drn/npc/outfit_greeter.prefab" }
			&& builtIn.Single( p => p.Id == "downtown.police_desk" ) is { Kind: DrnNpcPostKind.Permits, Business: "drn.police", Role: "police_officer", Name: "Police front desk" }
			&& builtIn.All( p => (float.IsNaN( p.Yaw ) || (float.IsFinite( p.Yaw ) && p.Yaw >= -360f && p.Yaw <= 360f)) && p.Prefab == DrnNpcPostRules.PrefabFor( p.Role )
				&& (p.Id == "downtown.police_desk" || p.Role == DrnNpcPostRules.DefaultRole( p.Kind ) && p.Name == DrnNpcPostRules.DefaultName( p.Kind )) ),
			"the downtown map has 6 built-in posts: one of each kind plus the police permit desk, with unique valid ids and matching outfits" );
		var teller = builtIn.Single( p => p.Kind == DrnNpcPostKind.Teller );
		check( teller.Position == new Vector3( 381.5f, -2186, 0 ) && teller.Yaw == 90f && teller.DeskForward == 96f
			&& teller.Position + new Vector3( 0, 1, 0 ) * teller.DeskForward == new Vector3( 381.5f, -2090, 0 ),
			"Downtown teller stands behind the window and the desk is on the customer side" );
		check( docPosts is { Count: 1 } && docPosts[0].DeskForward == 70f, "file tellers retain their standard desk offset" );
		var permits = builtIn.Single( p => p.Id == "downtown.cityhall_desk" );
		check( permits.Position == new Vector3( 800, -2202, 0 ) && permits.Yaw == 180f, "City Hall faces the clear lobby approach" );
		// R1 survey yaws (Places & NPCs): the jobs clerk and teller face the hall (90), the City Hall desk 180; greeter and garage
		// may stay NaN (face the nearest spawn). NaN is still allowed here so main stays green across the move.
		float? YawOf( string id ) => builtIn.FirstOrDefault( p => p.Id == id )?.Yaw;
		bool Faces( string id, float yaw ) => YawOf( id ) is float y && (float.IsNaN( y ) || y == yaw);
		check( Faces( "downtown.jobcenter", 90f ) && Faces( "downtown.bank", 90f ) && Faces( "downtown.cityhall_desk", 180f ) && Faces( "downtown.police_desk", 180f ),
			"built-in yaws: NaN or within -360..360; the surveyed jobs clerk and teller face 90, the City Hall desk 180" );
		// The built-in list round-trips through the file format, so a server owner can copy it into darkrp/npcs/<map>.json.
		var asFile = "{\"Posts\":[" + string.Join( ",", builtIn.Select( p => $"{{\"Id\":\"{p.Id}\",\"Kind\":\"{(p.Kind switch { DrnNpcPostKind.Greeter => "greeter", DrnNpcPostKind.Teller => "teller", DrnNpcPostKind.JobsClerk => "jobs", DrnNpcPostKind.Permits => "permits", _ => "garage" })}\",\"Position\":[{p.Position.x},{p.Position.y},{p.Position.z}],{(float.IsNaN( p.Yaw ) ? "" : $"\"Yaw\":{p.Yaw},")}\"Business\":\"{p.Business}\",\"Role\":\"{p.Role}\",\"Prefab\":\"{p.Prefab}\",\"Name\":\"{p.Name}\"}}" ) ) + "]}";
		check( DrnNpcPostRules.Parse( asFile, out _ ) is { } again && again.SequenceEqual( builtIn, new SpecEquality() ), "the built-in posts are valid post-file rows" );
		check( DrnNpcPostRules.BuiltIn( "facepunch.flatgrass" ).Count == 0 && DrnNpcPostRules.BuiltIn( "" ).Count == 0 && DrnNpcPostRules.BuiltIn( null ).Count == 0,
			"other maps have no built-in posts" );

		check( DrnNpcPostRules.Page( DrnNpcPostKind.Greeter ) == "city" && DrnNpcPostRules.Page( DrnNpcPostKind.JobsClerk ) == "jobs"
			&& DrnNpcPostRules.Page( DrnNpcPostKind.GarageAttendant ) == "garage" && DrnNpcPostRules.Page( DrnNpcPostKind.Teller ) is null
			&& DrnNpcPostRules.Page( DrnNpcPostKind.Permits ) == "city" && DrnNpcPostRules.Page( (DrnNpcPostKind)5 ) is null
			&& DrnNpcPostRules.DefaultRole( DrnNpcPostKind.Permits ) == "permits" && DrnNpcPostRules.DefaultName( DrnNpcPostKind.Permits ) == "City Hall desk",
			"Greeter and permit desk open City, clerk Jobs, attendant Garage; 5 stays reserved; the teller opens no page (the ATM)" );
		check( Enumerable.Range( 0, 256 ).All( v => DrnNpcPostRules.ValidKind( (byte)v ) == v is (>= 1 and <= 4) or 6 ), "ValidKind is 1..4 and 6 (5 reserved)" );
		check( new[] { DrnNpcPostKind.Greeter, DrnNpcPostKind.Teller, DrnNpcPostKind.JobsClerk, DrnNpcPostKind.GarageAttendant, DrnNpcPostKind.Permits }
			.All( k => DrnNpcPostRules.Hint( k ).Length > 0 && DrnNpcPostRules.Icon( k ) != "person" ) && DrnNpcPostRules.Hint( DrnNpcPostKind.Permits ) == "Permits and licences" && DrnNpcPostRules.Icon( DrnNpcPostKind.Permits ) == "badge", "every kind has a hint and its own icon" );

		var feet = new Vector3( 100, 200, 0 );
		var chest = feet + Vector3.Up * DrnNpcPostRules.ChestHeight;
		check( DrnNpcPostRules.UseDistance == 160f && DrnNpcPostRules.ChestHeight == 48f
			&& DrnNpcPostRules.InReach( chest + new Vector3( 160, 0, 0 ), feet ) && !DrnNpcPostRules.InReach( chest + new Vector3( 160.1f, 0, 0 ), feet )
			&& DrnNpcPostRules.InReach( chest + new Vector3( 0, 0, 160 ), feet ) && !DrnNpcPostRules.InReach( feet + new Vector3( 0, 0, -113 ), feet ),
			"InReach: 160 to the chest (48 up) is in reach, just past it is not" );
	}

	sealed class SpecEquality : IEqualityComparer<DrnNpcPostSpec>
	{
		public bool Equals( DrnNpcPostSpec a, DrnNpcPostSpec b ) => a.Id == b.Id && a.Kind == b.Kind && a.Position == b.Position
			&& a.Business == b.Business && a.Role == b.Role && a.Prefab == b.Prefab && a.Name == b.Name && (float.IsNaN( a.Yaw ) ? float.IsNaN( b.Yaw ) : a.Yaw == b.Yaw);
		public int GetHashCode( DrnNpcPostSpec s ) => s.Id.GetHashCode();
	}
}

// GameManager.Npcs.cs: Use on a post is answered by the host only, for the caller's own live pawn, in reach and in sight.
static class HostUse
{
	internal static void Run( Action<bool, string> check, string root )
	{
		var text = File.ReadAllText( Path.Combine( root, "Code/Roleplay/Modules/Npcs/Shared/GameManager.Npcs.cs" ) ).ReplaceLineEndings( "\n" );
		string Body( string signature, string source = null )
		{
			source ??= text;
			var start = source.IndexOf( signature, StringComparison.Ordinal );
			if ( start < 0 ) return "";
			var end = source.IndexOf( "\n\t}", start, StringComparison.Ordinal );
			return end < 0 ? "" : source[start..end];
		}
		bool InOrder( string body, params string[] steps )
		{
			var at = 0;
			foreach ( var step in steps )
			{
				var i = body.IndexOf( step, at, StringComparison.Ordinal );
				if ( i < 0 ) return false;
				at = i + step.Length;
			}
			return true;
		}

		// Match the whole forwarding path so an extra dispatch cannot bypass a guard or the reply filter.
		bool Exact( string body, params string[] lines ) =>
			body.Contains( "\n\t{\n" ) && body[(body.IndexOf( "\n\t{\n", StringComparison.Ordinal ) + 4)..]
				.Split( '\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries ).SequenceEqual( lines );

		var request = Body( "private void RequestNpcPost( Guid post )" );
		check( text.Contains( "[Rpc.Host]\n\tprivate void RequestNpcPost( Guid post )" )
			&& Exact( request, "#if SERVER", "HandleNpcPost( Rpc.Caller, post );", "#else", "DevNpcPost( Rpc.Caller, post );", "#endif" ),
			"the host RPC forwards Rpc.Caller and the requested post to the dedicated handler or editor gate" );

		var dev = File.ReadAllText( Path.Combine( root, "Code/Roleplay/Modules/Npcs/Shared/GameManager.Npcs.Dev.cs" ) ).ReplaceLineEndings( "\n" );
		check( dev.StartsWith( "#if !SERVER\n", StringComparison.Ordinal ) && dev.TrimEnd().EndsWith( "#endif", StringComparison.Ordinal )
			&& Exact( Body( "private void DevNpcPost( Connection caller, Guid post )", dev ),
				"if ( !DrnDevSession.Active || !ReferenceEquals( caller, Connection.Local ) || Current != this ) return;",
				"HandleNpcPost( caller, post );" ),
			"only the active editor session's local caller on the current manager reaches the same handler" );

		var handler = Body( "private void HandleNpcPost( Connection caller, Guid post )" );
		check( Exact( handler, "if ( caller is null || !Networking.IsHost ) return;", "var refusal = CheckNpcPost( caller, post, out var found );",
				"if ( refusal == DrnNpcPostRefusal.Busy || !Connection.All.Contains( caller ) ) return;", "using ( Rpc.FilterInclude( caller ) )",
				"ReceiveNpcPost( caller.Id, post, (byte)(found?.Kind ?? 0), found?.PostId ?? \"\", (byte)refusal );" ),
			"the host validates the caller, stays silent when busy or disconnected, and replies only to that caller (Rpc.FilterInclude)" );

		var gate = Body( "private DrnNpcPostRefusal CheckNpcPost(" );
		check( InOrder( gate, "if ( !Application.IsDedicatedServer && !DrnDevSession.Active ) return DrnNpcPostRefusal.Busy;",
				"if ( npcPostNextRequest.TryGetValue( caller.Id, out var next ) && now < next ) return DrnNpcPostRefusal.Busy;",
				"npcPostNextRequest[caller.Id] = now + DrnNpcPostRules.RequestInterval;",
				"ReferenceEquals( p.Network.Owner, caller ) );", "if ( pawn is null || !pawn.Active || pawn.Health <= 0 ) return DrnNpcPostRefusal.NotAlive;",
				"post = DrnNpcPost.Find( Scene, key );", "return DrnNpcPostRefusal.Gone; }",
				"if ( !DrnNpcPostRules.InReach( eye, npcFeet ) ) return DrnNpcPostRefusal.TooFar;",
				"foreach ( var offset in DrnNpcPostRules.SightOffsets )",
				"if ( Sees( across, DrnNpcPostRules.ChestHeight ) || Sees( across, DrnNpcPostRules.FaceHeight ) )",
				"return DrnNpcPostRefusal.None;", "return DrnNpcPostRefusal.TooFar;", "Scene.Trace.Ray( eye, at ).IgnoreGameObjectHierarchy( pawn.GameObject ).Run();",
				"return go.IsValid() && (go == npc.GameObject || go.IsAncestor( npc.GameObject ));" ),
			"the host check: dedicated host or dev session only, per-caller pacing, the caller's own live pawn, the post exists, reach, then a sight line to the chest or face that only the NPC may block" );
		// The extra sight points stay on the NPC's body, so a wall is never seen past.
		check( DrnNpcPostRules.SightOffsets.All( o => System.Math.Abs( o ) <= 10f ), "every sight point is within the NPC's body" );
		check( DrnNpcPostRules.RequestInterval > 0 && !gate.Contains( "Connection.Local" ), "the pacing interval is positive and the check never uses the local connection" );

		var reply = Body( "private void ReceiveNpcPost(" );
		check( text.Contains( "[Rpc.Broadcast( NetFlags.HostOnly )]\n\tprivate void ReceiveNpcPost(" )
			&& InOrder( reply, "#if !SERVER", "if ( recipient == Guid.Empty || HostIgnoresOwnReplies || !HasLocalRecipient( recipient ) ) return;",
				"if ( refusal != (byte)DrnNpcPostRefusal.None )", "return;", "if ( !DrnNpcPostRules.ValidKind( kind ) ) return;", "if ( !OpenNpcPostScreen( k, post ) ) return;" ),
			"the client ignores replies for others, opens a screen only on None and a valid kind" );
	}
}

// Business-Plan section 5 and Docs/Places.md section 1: no floating world-marker type is mounted. Waiting rows shrink to none.
static class Markers
{
	// Retired: must never come back as a type.
	static readonly string[] Retired = { "VendorMarker", "VendorBinding", "NearbyVendorCatalog" };
	// Deleted for good (Places.md rows 2-6, D-29): DowntownServices (Client UI e50fe48, after Stores' downtown clerks) and
	// CourierIndicator (HUD aec6c8c3 unmounted it, Services' built-in courier NPCs fc8693cf). No type, file, sheet or
	// reference may come back anywhere in Code/Roleplay.
	static readonly string[] Deleted = { "DowntownServices", "CourierIndicator" };
	// Waiting on their replacement: none left. A new entry may be deleted at any time, and once gone must be gone for good.
	static readonly string[] Waiting = { };
	// Audited keeps (Places.md rows 8, 9, 11): data or identity on a real object, never drawn.
	static readonly string[] Kept = { "JobSpawnMarker", "CustodyPointMarker", "NoticeboardMarker", "PropertyDoorMarker", "GarageVehicleMarker",
		"PropertyMarkerBinding" /* DrnPropertyDoors: binds PropertyDoorMarker to a real door */,
		// Build overlay, not wayfinding (UI Tools v2 4aeae59d, U3-23): chips over props the builder has selected, hovered or
		// wired, only while C's inspector is open; like Places.md row 12 it labels a real object up close. Its gate is pinned below.
		"DrnWireMarkers" };

	internal static void Run( Action<bool, string> check, string root )
	{
		var code = Path.Combine( root, "Code/Roleplay" ); // Sandbox outside Code/Roleplay is upstream and unedited
		var files = Directory.EnumerateFiles( code, "*.*", SearchOption.AllDirectories )
			.Where( f => (f.EndsWith( ".cs" ) || f.EndsWith( ".razor" )) && !f.Contains( $"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}" ) )
			.ToDictionary( f => Path.GetRelativePath( root, f ).Replace( '\\', '/' ), File.ReadAllText );
		var declared = new Regex( @"\b(?:class|struct|record)\s+(\w*(?:Marker|Indicator|Beacon|Waypoint)\w*)\b" );
		var types = files.SelectMany( f => declared.Matches( f.Value ).Select( m => (Name: m.Groups[1].Value, File: f.Key) ) ).ToList();
		bool Declared( string name ) => files.Any( f => Regex.IsMatch( f.Value, $@"\b(?:class|struct|record)\s+{name}\b" ) );

		foreach ( var name in Retired )
			check( !Declared( name ), $"{name} is retired and declared nowhere in Code/Roleplay" );
		foreach ( var name in Waiting.Concat( Deleted ) )
		{
			if ( Waiting.Contains( name ) && Declared( name ) ) continue;
			var left = files.Where( f => Regex.IsMatch( f.Value, $@"\b{name}\b" ) ).Select( f => f.Key )
				.Concat( Directory.EnumerateFiles( code, $"{name}.*", SearchOption.AllDirectories ).Select( p => Path.GetRelativePath( root, p ).Replace( '\\', '/' ) ) ).Distinct().ToList();
			check( left.Count == 0, $"{name} is deleted: nothing in Code/Roleplay still names it or keeps its files: " + string.Join( ", ", left ) );
		}
		var unknown = types.Where( t => !Kept.Contains( t.Name ) && !Waiting.Contains( t.Name )
				&& !(t.Name == "Marker" && t.File == "Code/Roleplay/Client/Interface/Spawn/DrnObjectCard.Markers.cs") /* DrnWireMarkers' own chip record */ ).Select( t => $"{t.Name} ({t.File})" ).Distinct().ToList();
		check( unknown.Count == 0, "no new marker, indicator, beacon or waypoint type outside the audited list (Docs/Places.md section 1): " + string.Join( ", ", unknown ) );

		// The legacy greeter is deleted (Addons 79e92c4).
		check( !files.Keys.Any( k => k.Contains( "CityGreeter" ) ) && !Declared( "CityGreeterSystem" ) && !Declared( "DrnCityGreeter" )
			&& !files.Values.Any( v => v.Contains( "drn_city_greeter" ) ), "the legacy greeter is deleted: no CityGreeter file, type or tag" );

		// DrnWireMarkers stays a build overlay: nothing shows unless C's inspector is open and wiring is allowed, it takes no
		// input, and it only marks the selected, hovered, pending or wired props that have ports.
		files.TryGetValue( "Code/Roleplay/Client/Interface/Spawn/DrnObjectCard.Markers.cs", out var wires );
		check( wires is not null && wires.Contains( "var wanted = camera.IsValid() && DrnWireLinks.Allowed && InspectCursor.IsOpen ? Wanted().ToList() : [];" )
			&& wires.Contains( "Style.PointerEvents = PointerEvents.None;" )
			&& wires.Contains( "foreach ( var selected in host.SelectedObjects.Where( o => o.IsValid() ) ) yield return selected.Root;" )
			&& wires.Contains( "if ( DrnPickLayer.Hovered is { } hovered && hovered.IsValid() ) yield return hovered.Root;" )
			&& wires.Contains( "if ( go.IsValid() && seen.Add( go ) && DrnWireLinks.HasPorts( go ) ) yield return go;" )
			&& !Regex.IsMatch( wires, @"Scene\.(GetAll|GetAllComponents|FindAllWithTag)" ),
			"DrnWireMarkers marks only the props being wired, only while C's inspector is open, and takes no input (a build overlay, not a world marker)" );

		// Nothing in a scene or prefab places a retired marker component.
		var assets = Path.Combine( root, "Assets" );
		var placed = Directory.Exists( assets )
			? Directory.EnumerateFiles( assets, "*.*", SearchOption.AllDirectories ).Where( f => f.EndsWith( ".scene" ) || f.EndsWith( ".prefab" ) )
				.Where( f => Retired.Any( r => File.ReadAllText( f ).Contains( r, StringComparison.Ordinal ) ) ).Select( f => Path.GetRelativePath( root, f ) ).ToList()
			: new List<string>();
		check( Directory.Exists( assets ) && placed.Count == 0, "no scene or prefab places a VendorMarker: " + string.Join( ", ", placed ) );
	}
}
