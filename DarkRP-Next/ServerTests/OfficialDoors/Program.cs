using System.Reflection;
using DarkRPNext;

return GuardedRunner.Run( () =>
{
	var checks = 0;
	void Check( bool ok, string what ) { if ( !ok ) throw new Exception( what ); checks++; }

	const string Root = "models/props/trim_sheets/doors/";
	string Leaf( string name ) => $"{Root}{(name.StartsWith( "metal" ) ? "metal" : "wooden")}_doors/{name}.vmdl";
	// The map package mounts these two leaves itself. Nothing else is guaranteed to be on disk.
	void ForgetDownloads()
	{
		((System.Collections.IDictionary)typeof( DowntownDoorModels ).GetField( "fetched", BindingFlags.NonPublic | BindingFlags.Static ).GetValue( null )).Clear();
		Cloud.Asked.Clear();
	}
	void MountMap()
	{
		FileSystem.Mounted.Files.Add( Leaf( "wooden_door_01d" ) + "_c" );
		FileSystem.Mounted.Files.Add( Leaf( "metal_door_04b" ) + "_c" );
	}

	var scene = Game.ActiveScene = new Scene { TestGround = true };
	var rows = DowntownFit.SceneRows( scene, out _ ).Where( r => r.Kind == DowntownOpeningKind.Door ).ToArray();
	Check( rows.Length == 290, $"290 surveyed doors, got {rows.Length}" );
	var doors = new Dictionary<string, DowntownDoorPresentation>();
	foreach ( var row in rows )
	{
		Check( DowntownDoors.TryCreate( scene, row, out var root ), $"{row.Id} is built" );
		doors[row.Id] = root.GetComponent<DowntownDoorPresentation>( true );
		Check( doors[row.Id] is not null, $"{row.Id} has a presentation" );
	}

	// These are not ordinary doors: roll-up garage shutters, the custody grilles and the street hatches.
	bool Special( DowntownOpening r ) => r.SlideOffset != Vector3.Zero || DowntownCustody.CellDoors.Contains( r.Id );
	Check( rows.Count( Special ) == 24, "only the 13 rollers, 9 cells and 2 manholes are not swinging doors" );
	var swinging = rows.Where( r => !Special( r ) ).ToArray();

	GameObject Visual( string id ) => doors[id].GameObject.Children.LastOrDefault( c => c.Name == "Door presentation" && !c.IsDestroyed );
	Model Shown( string id ) => Visual( id )?.GetAll().OfType<ModelRenderer>().Single().Model;
	void Frame( float seconds ) { RealTime.NowDouble += seconds; TimeSince.Now += seconds; foreach ( var door in doors.Values ) door.Update(); }
	Dictionary<string, int> Count() => swinging.GroupBy( r => Path.GetFileNameWithoutExtension( Shown( r.Id )?.Name ?? "nothing" ) ).ToDictionary( g => g.Key, g => g.Count() );
	string Said( Dictionary<string, int> c ) => string.Join( ", ", c.OrderBy( x => x.Key ).Select( x => $"{x.Key} {x.Value}" ) );
	void Official( string when )
	{
		var custom = swinging.Where( r => Shown( r.Id ) is not { Built: false } m || !m.Name.StartsWith( Root ) ).Select( r => $"{r.Id}={Shown( r.Id )?.Name ?? "nothing"}" ).ToArray();
		Check( custom.Length == 0, $"{when}: {custom.Length} custom doors remain: {string.Join( ", ", custom.Take( 6 ) )}" );
	}

	string Folder = AppContext.GetData( "Downtown" ) as string ?? throw new Exception( "the project names the Downtown folder" );
	const string Shutter = "models/sbox/shop/security_shutter/security_shutter";
	bool Hatch( DowntownOpening r ) => r.Id.StartsWith( "downtown.manhole" );
	var shutters = rows.Where( r => r.SlideOffset != Vector3.Zero && !Hatch( r ) ).ToArray();
	Check( shutters.Length == 13, $"13 roll-up shutters, got {shutters.Length}" );

	// ---- Nothing loads at all: a solid door is still seen, as the engine's plain box filling the opening ----
	Cloud.Online = false;
	Material.Online = false;
	Frame( 1 );
	foreach ( var row in swinging )
	{
		var model = Shown( row.Id );
		Check( model is not null, $"{row.Id} is solid but invisible when no official model loads" );
		Check( !model.Built && model.Name == "models/dev/box.vmdl", $"{row.Id} falls back to the engine box, not a mesh of ours: {model.Name}" );
		var size = model.Bounds.Size * Visual( row.Id ).LocalTransform.Scale;
		Check( size.Distance( row.Size + new Vector3( 0, 2.85f, .9f ) ) < .01f, $"{row.Id} fallback fills its opening: {size.x:0.##} x {size.y:0.##} x {size.z:0.##}" );
	}

	foreach ( var row in shutters )
	{
		Check( Shown( row.Id ) is { Built: false, Name: "models/dev/box.vmdl" }, $"{row.Id} falls back to the engine box without the engine's shutter" );
		Check( (Shown( row.Id ).Bounds.Size * Visual( row.Id ).LocalTransform.Scale).Distance( row.Size ) < .01f, $"{row.Id} fallback fills its opening" );
	}
	Material.Online = true;
	foreach ( var row in shutters ) Visual( row.Id )?.Destroy();
	// ---- Offline, or before the packages arrive: the map's own two leaves replace the box and stand in ----
	MountMap();
	ForgetDownloads();
	Frame( 1 );
	Check( swinging.All( r => doors[r.Id].GameObject.Children.Count( c => !c.IsDestroyed ) == 1 ), "the box is removed when the official leaf arrives" );
	Official( "offline" );
	var offline = Count();
	Check( offline.Count == 2 && offline["metal_door_04b"] == 101 && offline["wooden_door_01d"] == 165, $"offline, steel is 04b and wood is 01d: {Said( offline )}" );
	Check( Cloud.Asked.Contains( "facepunch.wooden_door_01c" ) && !Cloud.Asked.Contains( "facepunch.metal_door_04b" ) && !Cloud.Asked.Contains( "facepunch.wooden_door_01d" ), "the map's own leaves are never downloaded" );

	// ---- Online: every leaf changes to its own family ----
	Cloud.Online = true;
	ForgetDownloads();
	Frame( 1 );
	Frame( 1 );
	Official( "online" );
	var online = Count();
	Check( Said( online ) == "metal_door_01a 51, metal_door_04b 50, wooden_door_01a 7, wooden_door_01b 6, wooden_door_01c 133, wooden_door_01d 19", $"door families: {Said( online )}" );

	// ---- Same opening, hinge side and material as before ----
	foreach ( var row in swinging )
	{
		var door = doors[row.Id];
		var box = door.GameObject.GetComponent<BoxCollider>( true );
		Check( door.LeafSize == row.Size && box.Scale.x == row.Size.x && box.Scale.y == row.Size.y && door.RightHinged == (row.Hinge == DowntownHinge.Right), $"{row.Id} keeps its size and hinge side" );
		var visual = Visual( row.Id );
		var model = Shown( row.Id );
		var size = model.Bounds.Size * visual.LocalTransform.Scale;
		Check( size.Distance( row.Size + new Vector3( 0, 2.85f, .9f ) ) < .01f, $"{row.Id} leaf fills its opening: {size.x:0.##} x {size.y:0.##} x {size.z:0.##}" );
		var name = Path.GetFileNameWithoutExtension( model.Name );
		Check( name.StartsWith( "metal" ) == door.Steel, $"{row.Id} looks and sounds like the same material ({name})" );
		// A right-hung leaf is the same model turned round, so its hinge edge meets the other jamb.
		Check( MathF.Abs( visual.LocalTransform.Rotation.Forward.x - (door.RightHinged ? -1 : 1) ) < .01f, $"{row.Id} leaf hangs from its own hinge side" );
	}

	// ---- Garage shutters: real slats that keep their texture after the lighting pass ----
	bool Near( float a, float b, float by = .01f ) => MathF.Abs( a - b ) < by;
	void Solid( Model model, string what, bool slatted )
	{
		foreach ( var mesh in model.Meshes )
		for ( var i = 0; i < mesh.Indices.Length; i += 3 )
		{
			var (a, b, c) = (mesh.Vertices[mesh.Indices[i]], mesh.Vertices[mesh.Indices[i + 1]], mesh.Vertices[mesh.Indices[i + 2]]);
			var face = Vector3.Cross( b.Position - a.Position, c.Position - a.Position );
			Check( face.Length > 0 && face.Dot( a.Normal ) > 0 && face.Dot( c.Normal ) > 0, $"{what} faces outwards" );
			var (u1, v1, u2, v2) = (b.TexCoord0.x - a.TexCoord0.x, b.TexCoord0.y - a.TexCoord0.y, c.TexCoord0.x - a.TexCoord0.x, c.TexCoord0.y - a.TexCoord0.y);
			var area = MathF.Abs( u1 * v2 - u2 * v1 );
			Check( area > 0, $"{what} keeps its texture coordinates when the lighting reads it back" );
			Check( MathF.Sqrt( face.Length / area ) is > 100 and < 165, $"{what} texture keeps its scale ({MathF.Sqrt( face.Length / area ):0.#})" );
			if ( slatted && mesh.Finish == Shutter + "_painted.vmat" )
			{
				var n = face.Normal;
				Check( MathF.Max( MathF.Abs( n.x ), MathF.Abs( n.y ) ) > .72f, $"{what} slats are lit as the front or back" );
			}
		}
	}
	GameObject[] Parts( string id ) => scene.Created.Where( o => !o.IsDestroyed && o.Name.StartsWith( "Shutter " ) && o.GetComponent<DowntownDoorRenderer>( true )?.Door == "Downtown door " + id ).ToArray();
	GameObject Part( string id, string name ) => Parts( id ).Single( o => o.Name == "Shutter " + name );
	Model Drawn( GameObject part ) => part.GetComponent<DowntownDoorRenderer>( true ).Model;
	(float Low, float High) Reach( GameObject part )
	{
		var all = Drawn( part ).Meshes.SelectMany( m => m.Vertices ).Select( v => part.WorldTransform.PointToWorld( v.Position ).z ).ToArray();
		return (all.Min(), all.Max());
	}

	var rollUps = shutters.Where( r => r.SlideOffset.z > 0 ).ToArray();
	Check( rollUps.Length == 9, "nine shutters roll up" );
	var move = typeof( DowntownDoor ).GetMethod( "Move", BindingFlags.NonPublic | BindingFlags.Instance );
	foreach ( var row in rollUps )
	{
		var door = doors[row.Id].GameObject.GetComponent<DowntownDoor>( true );
		bool Flag( string name ) => (bool)typeof( DowntownDoor ).GetProperty( name, BindingFlags.NonPublic | BindingFlags.Instance ).GetValue( door );
		var box = doors[row.Id].GameObject.GetComponent<BoxCollider>( true );
		Check( Visual( row.Id ) is null && Parts( row.Id ).Length == 3, $"{row.Id} is a curtain, a bar and a fixed surround, with no slab" );
		var (curtain, bar, frame) = (Part( row.Id, "curtain" ), Part( row.Id, "bar" ), Part( row.Id, "frame" ));
		Check( Parts( row.Id ).All( p => p.NetworkMode == NetworkMode.Never && p.Flags.HasFlag( GameObjectFlags.NotSaved ) ), $"{row.Id} parts are each client's own" );
		foreach ( var part in Parts( row.Id ) ) Solid( Drawn( part ), $"{row.Id} {part.Name}", true );
		var (floor, lintel) = Reach( frame );
		var closedBar = Reach( bar ).Low;
		Check( Near( closedBar, floor ) && MathF.Abs( floor - (row.Center.z - row.Size.z / 2) ) < 2.5f, $"{row.Id} bar meets the floor" );
		Check( Drawn( curtain ).Meshes[0].Vertices.Max( v => v.Position.x ) > .4f && Drawn( curtain ).Meshes[0].Vertices.Min( v => v.Position.x ) < -.4f, $"{row.Id} slats stand out on both sides" );
		var barModel = Drawn( bar );
		var fixedAt = frame.WorldTransform;
		var counts = new HashSet<Model>();

		void Travel( bool open )
		{
			move.Invoke( door, new object[] { null, false } );
			var last = Reach( bar ).Low;
			for ( var i = 0; i < 400 && Flag( "IsMoving" ); ++i )
			{
				TimeSince.Now += .02f; RealTime.NowDouble += .02;
				door.Tick(); doors[row.Id].Update();
				var low = Reach( bar ).Low;
				var top = Reach( curtain );
				Check( open ? low >= last - .001f : low <= last + .001f, $"{row.Id} never runs backwards" );
				Check( MathF.Abs( low - last ) < .9f, $"{row.Id} never jumps ({low - last:0.##})" );
				last = low;
				Check( Near( top.Low, Reach( bar ).High ), $"{row.Id} curtain hangs on the bar" );
				Check( top.High >= lintel - DowntownShutter.Header + .5f && top.High <= lintel + .01f, $"{row.Id} curtain ends inside the header box ({lintel - top.High:0.##} below the lintel)" );
				Check( ReferenceEquals( Drawn( bar ), barModel ) && bar.WorldScale == Vector3.One && curtain.WorldScale == Vector3.One, $"{row.Id} bar and slats are never squashed" );
				Check( frame.WorldTransform == fixedAt, $"{row.Id} surround never moves" );
				var root = doors[row.Id].GameObject.WorldTransform;
				var (under, over) = (root.Position.z - box.Scale.z * root.Scale.z / 2, root.Position.z + box.Scale.z * root.Scale.z / 2);
				Check( MathF.Abs( under - low ) < 2.5f && MathF.Abs( over - (row.Center.z + row.Size.z / 2) ) < .01f, $"{row.Id} collision ends at the bar ({under - low:0.##})" );
				counts.Add( Drawn( curtain ) );
			}
			Check( !Flag( "IsMoving" ) && Flag( "IsOpen" ) == open, $"{row.Id} finishes its travel" );
		}
		Travel( true );
		Check( Near( Reach( bar ).Low - closedBar, row.SlideOffset.z ) && Reach( bar ).High < lintel - DowntownShutter.Header + 2.1f, $"{row.Id} bar stops in view under the header" );
		Check( counts.Count >= 8, $"{row.Id} curtain shortens as it rises ({counts.Count} lengths)" );
		Travel( false );
		Check( Near( Reach( bar ).Low, closedBar ), $"{row.Id} closes on the floor" );
	}

	// ---- Storefront sliders: slats in a steel frame, two panels lapping, one shared track ----
	foreach ( var row in shutters.Except( rollUps ) )
	{
		var model = Shown( row.Id );
		Check( model is not null && model.Meshes.Select( m => m.Finish ).SequenceEqual( new[] { Shutter + "_painted.vmat", Shutter + "_frame_painted.vmat" } ), $"{row.Id} is slats in a steel frame" );
		Solid( model, row.Id, true );
		var all = model.Meshes.SelectMany( m => m.Vertices ).Select( v => v.Position ).ToArray();
		Check( all.All( p => MathF.Abs( p.y ) <= 1.27f ), $"{row.Id} clears the panel it passes" );
		var up = all.Select( p => row.Rotation.Apply( p ).z ).ToArray();
		// The map's collision gives each pair a clear opening 132 wide and 108 high (Z 18 to 126). A panel is 1.5 over
		// the height, and its 68.5 of width lets the pair lap the jambs and each other.
		Check( Near( up.Max() - up.Min(), 109.5f ) && Near( all.Max( p => p.z ) - all.Min( p => p.z ), 68.5f ), $"{row.Id} fills its opening" );
		Check( Near( row.Center.z - (up.Max() - up.Min()) / 2, 17.25f ) && Near( row.Center.z + (up.Max() - up.Min()) / 2, 126.75f ), $"{row.Id} laps the floor and the lintel" );
		Check( Parts( row.Id ).Length == (row.Id is "downtown.roller004" or "downtown.roller006" ? 1 : 0), $"{row.Id} shares one track per pair" );
	}
	// The panels pass each other, so both open would leave no gap at all. Opening one shuts the other.
	{
		var moveLeaf = typeof( DowntownDoor ).GetMethod( "Move", BindingFlags.NonPublic | BindingFlags.Instance );
		DowntownDoor Leaf2( string id ) => doors[id].GameObject.GetComponent<DowntownDoor>( true );
		bool State( DowntownDoor leaf, string name ) => (bool)typeof( DowntownDoor ).GetProperty( name, BindingFlags.NonPublic | BindingFlags.Instance ).GetValue( leaf );
		foreach ( var (a, b) in new[] { ("downtown.roller004", "downtown.roller005"), ("downtown.roller006", "downtown.roller007") } )
		{
			var (first, second) = (Leaf2( a ), Leaf2( b ));
			void Start( DowntownDoor leaf ) => moveLeaf.Invoke( leaf, new object[] { null, false } );
			void Run( float seconds ) { for ( var t = 0f; t < seconds; t += .02f ) { TimeSince.Now += .02f; RealTime.NowDouble += .02; first.Tick(); second.Tick(); } }
			// How much of the opening nobody stands in, taken across both closed panels.
			float Gap()
			{
				var rowA = rows.Single( r => r.Id == a ); var rowB = rows.Single( r => r.Id == b );
				var (left, right) = (rowA.Center.x - rowA.Size.z / 2, rowB.Center.x + rowB.Size.z / 2);
				var spans = new[] { (first, rowA), (second, rowB) }.Select( p => (Low: p.Item1.GameObject.WorldTransform.Position.x - p.Item2.Size.z / 2, High: p.Item1.GameObject.WorldTransform.Position.x + p.Item2.Size.z / 2) ).OrderBy( s => s.Low ).ToArray();
				return MathF.Max( spans[0].Low - left, MathF.Max( spans[1].Low - spans[0].High, right - MathF.Max( spans[0].High, spans[1].High ) ) );
			}
			Check( Gap() < 2, $"{a} and {b} start shut" );
			Start( first ); Run( 3 );
			Check( State( first, "IsOpen" ) && !State( second, "IsOpen" ) && Gap() > 60, $"{a} opens a way through ({Gap():0})" );
			Start( second ); Run( 3 );
			Check( State( second, "IsOpen" ) && !State( first, "IsOpen" ) && Gap() > 60, $"{b} opens and {a} shuts ({Gap():0})" );
			Start( second ); Run( 3 );
			Check( !State( second, "IsOpen" ) && !State( first, "IsOpen" ) && Gap() < 2, $"{b} shuts and nothing else opens" );
			Start( first ); Run( .5f ); Start( second ); Run( 6 );
			Check( State( second, "IsOpen" ) && !State( first, "IsOpen" ) && Gap() > 60, $"both started together: the later one stays open ({Gap():0})" );
			Start( second ); Run( 3 );
		}
	}

	Check( File.ReadAllText( Path.Combine( Folder, "DowntownGunAirlock.cs" ) ).Contains( "DowntownShutter.Curtain( Size.x, Size.z, slats )" ), "the gun shop hatch uses the same slats" );

	// Render export for a person to look at. Never part of a normal run.
	if ( Environment.GetEnvironmentVariable( "DRN_SHUTTER_OUT" ) is { Length: > 0 } output )
	{
		var pieces = new List<object>();
		void Write( string pose, string name, Model model, float lift ) => pieces.Add( new { pose, name, lift, meshes = model.Meshes.Select( m => new { m.Finish,
			p = m.Vertices.SelectMany( v => new[] { v.Position.x, v.Position.y, v.Position.z } ), n = m.Vertices.SelectMany( v => new[] { v.Normal.x, v.Normal.y, v.Normal.z } ),
			t = m.Vertices.SelectMany( v => new[] { v.Tangent.x, v.Tangent.y, v.Tangent.z, v.Tangent.w } ), uv = m.Vertices.SelectMany( v => new[] { v.TexCoord0.x, v.TexCoord0.y } ), i = m.Indices } ) } );
		foreach ( var (pose, rise) in new[] { ("closed", 0f), ("half", 55f), ("open", 110f) } )
		{
			Write( pose, "frame", DowntownShutter.Surround( 152, 124 ), 0 );
			Write( pose, "curtain", DowntownShutter.Curtain( 150.6f, 124, DowntownShutter.Slats( 124, rise ) ), rise + DowntownShutter.Bar );
			Write( pose, "bar", DowntownShutter.BottomBar( 145.2f, 124 ), rise );
		}
		Write( "panel", "track", DowntownShutter.Track( 132, 108 ), 0 );
		Write( "panel", "panel", DowntownShutter.Panel( new( 109.5f, 2.5f, 66.5f ) ), 54 );
		File.WriteAllText( output, System.Text.Json.JsonSerializer.Serialize( pieces ) );
	}

	// No official cell door exists, and hatches have their own art (built or a model file).
	Check( rows.Where( r => DowntownCustody.CellDoors.Contains( r.Id ) ).All( r => Shown( r.Id ) is { Built: true } ), "cells keep their own grille" );
	Check( rows.Count( Hatch ) == 2 && rows.Where( Hatch ).All( r => Shown( r.Id ) is not null ), "both street hatches are seen" );
	Console.WriteLine( $"Official doors: {checks} checks passed. {Said( online )}, shutters {shutters.Length}" );
} );
