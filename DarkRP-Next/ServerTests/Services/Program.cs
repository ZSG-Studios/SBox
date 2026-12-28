using DarkRPNext;

// Services offline checks (pure rules, wire, policy and posts file), adopted from Services d3097fa; host order pins in HostOrder.cs.
static partial class P
{
	static int failures;
	static void Check( bool ok, string what ) { if ( !ok ) { failures++; Console.WriteLine( "FAIL " + what ); } else Console.WriteLine( "ok   " + what ); }
	// DeskChecks.cs (the service NPC screen wire) compiles only once DrnServiceWire.UnpackDesk is on main; until then nothing.
	static partial void Desk( Action<bool, string> Check );
	static bool Throws( Action a ) { try { a(); return false; } catch ( System.Text.Json.JsonException ) { return true; } }

	static int Main()
	{
		// --- fare: base + ceil(units/1000*rate) + started minutes * perMinute, clamped
		Check( DrnServiceRules.Fare( 50, 20, 5, 10, 1000, 0, 0 ) == 50, "fare: base only at start" );
		Check( DrnServiceRules.Fare( 50, 20, 5, 10, 1000, 2400, 90 ) == 50 + 48 + 10, "fare: 2400 units, 90 s = 108" );
		Check( DrnServiceRules.Fare( 50, 20, 5, 10, 1000, 1, 1 ) == 50 + 1 + 5, "fare: rounds distance and minutes up" );
		Check( DrnServiceRules.Fare( 0, 0, 0, 10, 1000, 0, 0 ) == 10, "fare: min applies" );
		Check( DrnServiceRules.Fare( 300, 1000, 100, 10, 1000, 1_000_000, 36000 ) == 1000, "fare: max applies" );
		Check( DrnServiceRules.Fare( 50, 20, 5, 100, 10, 0, 0 ) is null, "fare: min above max refused" );
		Check( DrnServiceRules.Fare( 50, 20, 5, 10, 1000, double.NaN, 0 ) is null && DrnServiceRules.Fare( 50, 20, 5, 10, 1000, -1, 0 ) is null, "fare: bad distance refused" );
		Check( DrnServiceRules.Fare( -1, 20, 5, 10, 1000, 0, 0 ) is null, "fare: negative base refused" );
		// --- courier pay
		Check( DrnServiceRules.CourierPay( 40, 12, 20, 400, 5000 ) == 100, "courier: 5000 units = 40 + 60" );
		Check( DrnServiceRules.CourierPay( 40, 12, 20, 400, 0 ) == 40, "courier: zero distance = base" );
		Check( DrnServiceRules.CourierPay( 0, 0, 20, 400, 0 ) == 20, "courier: min" );
		Check( DrnServiceRules.CourierPay( 40, 12, 20, 400, 1e9 ) == 400, "courier: max" );
		Check( DrnServiceRules.CourierPay( 40, 12, 20, 400, double.PositiveInfinity ) is null, "courier: bad distance refused" );
		// --- top-up price (repair / refuel)
		Check( DrnServiceRules.TopUpPrice( 200, 100 ) == 0 && DrnServiceRules.TopUpPrice( 200, 99.6f ) == 0, "top-up: full needs nothing" );
		Check( DrnServiceRules.TopUpPrice( 200, 0 ) == 200, "top-up: empty = full fee" );
		Check( DrnServiceRules.TopUpPrice( 200, 50 ) == 100, "top-up: half" );
		Check( DrnServiceRules.TopUpPrice( 40, 99 ) == 1, "top-up: at least $1" );
		Check( DrnServiceRules.TopUpPrice( 200, -50 ) == 200 && DrnServiceRules.TopUpPrice( 200, 150 ) == 0, "top-up: gauge clamped" );
		Check( DrnServiceRules.TopUpPrice( -1, 50 ) is null && DrnServiceRules.TopUpPrice( 200, float.NaN ) is null, "top-up: bad input refused" );
		// --- wear and fuel
		Check( DrnServiceRules.ImpactDamage( 400, 400, 1400, 1 ) == 0, "impact: at safe speed no damage" );
		Check( Math.Abs( DrnServiceRules.ImpactDamage( 900, 400, 1400, 0.5f ) - 25 ) < 0.01f, "impact: half way at 50% = 25" );
		Check( DrnServiceRules.ImpactDamage( 99999, 400, 1400, 1 ) == 100, "impact: capped at 100" );
		Check( DrnServiceRules.ImpactDamage( 900, 400, 400, 1 ) == 0 && DrnServiceRules.ImpactDamage( float.NaN, 400, 1400, 1 ) == 0, "impact: bad config/speed no damage" );
		Check( Math.Abs( DrnServiceRules.FuelUsed( 1200, 120000 ) - 1 ) < 0.001f, "fuel: 1200 of 120000 = 1%" );
		Check( DrnServiceRules.FuelUsed( 1200, 0 ) == 0 && DrnServiceRules.FuelUsed( -5, 1000 ) == 0, "fuel: off or bad input uses none" );
		Check( DrnServiceRules.Limping( 15, 50, 15, true ) && DrnServiceRules.Limping( 80, 0, 15, true ) && !DrnServiceRules.Limping( 80, 0, 15, false )
			&& !DrnServiceRules.Limping( 16, 1, 15, true ), "limp: broken or empty (fuel on)" );
		Check( DrnServiceRules.MinTravelSeconds( 12000, 1200 ) == 10 && DrnServiceRules.MinTravelSeconds( 10, 1200 ) == 3
			&& DrnServiceRules.MinTravelSeconds( 1000, 0 ) == 3, "travel: distance / speed, at least 3" );
		Check( DrnServiceRules.Work( "repair" ) == "repair" && DrnServiceRules.Work( "refuel" ) == "refuel" && DrnServiceRules.Work( "fare" ) is null, "work ids" );
		// --- text
		foreach ( DrnServiceRefusal r in Enum.GetValues<DrnServiceRefusal>() )
			Check( DrnServiceText.Reason( r ) is { Length: > 0 } t && t != "Not possible right now.", $"reason text for {r}" );
		// --- wire round trip
		var call = new DrnTaxiCall( Guid.NewGuid(), "drn.taxi", 76561198000000001, "Ann\tTab\nLine", new Vector3( 1.5f, -2, 3 ), 76561198000000002, "Bo",
			DrnTaxiStage.Riding, 50, 2400, 108, 1_800_000_000 );
		var job = new DrnRepairJob( Guid.NewGuid(), "drn.mechanic", 1, "Cy", "refuel", "Buggy", new Vector3( 0, 0, 0 ), 24, 0, "", DrnRepairStage.Waiting, 5 );
		var parcel = new DrnCourierParcel( Guid.NewGuid(), "drn.courier", "Mrs. Alvarez", "14 Harbor Street", new Vector3( 10, 20, 30 ), 92, 100, 200 );
		var place = new DrnServicePlace( "drn.mechanic", DrnServiceKind.Mechanic, "Downtown Garage", new Vector3( 1, 2, 3 ), DrnBusinessStaffing.Npc, true );
		var state = new DrnServicesState( new[] { place }, call, null, new[] { call, call }, job, null, new[] { job }, parcel );
		var back = DrnServiceWire.Unpack( DrnServiceWire.Pack( state ) );
		Check( back.Places.Count == 1 && back.Places[0] == place, "wire: place" );
		Check( back.MyCall is { } c && c.Id == call.Id && c.CustomerName == "AnnTabLine" && c.Stage == DrnTaxiStage.Riding && c.Fare == 108 && c.Metered == 2400, "wire: call (control characters dropped)" );
		Check( back.Driving is null && back.Working is null, "wire: empty slots stay empty" );
		Check( back.OpenCalls.Count == 2 && back.OpenRepairs.Count == 1 && back.OpenRepairs[0] == job, "wire: lists" );
		Check( back.MyRepair == job && back.Parcel == parcel, "wire: job and parcel" );
		Check( DrnServiceWire.Unpack( "garbage" ) == DrnServicesState.Empty && DrnServiceWire.Unpack( null ) == DrnServicesState.Empty, "wire: malformed is empty" );
		Check( DrnServiceWire.UnpackRepair( DrnServiceWire.Pack( job with { Work = "fare" } ) ) is null, "wire: unknown work rejected" );
		Check( DrnServiceWire.UnpackCall( DrnServiceWire.Pack( call ).Replace( "\t2\t", "\t9\t" ) ) is null, "wire: unknown stage rejected" );
		var many = new DrnServicesState( Enumerable.Repeat( place, 50 ).ToArray(), null, null, Enumerable.Repeat( call, 40 ).ToArray(), null, null, Array.Empty<DrnRepairJob>(), null );
		var trimmed = DrnServiceWire.Unpack( DrnServiceWire.Pack( many ) );
		Check( trimmed.Places.Count == 32 && trimmed.OpenCalls.Count == 16, "wire: lists capped (32 places, 16 calls)" );
		// --- policy
		var d = ServicesPolicy.Parse( "{}" );
		Check( d.Enabled && d.TaxiEnabled && d.MinFare == 10 && d.MaxFare == 1000 && d.BasePay == 40 && d.UnitsPerTank == 120000, "policy: defaults" );
		Check( ServicesPolicy.Parse( "{\"MaxFare\":500,\"FuelEnabled\":false}" ) is { MaxFare: 500, FuelEnabled: false }, "policy: override" );
		Check( Throws( () => ServicesPolicy.Parse( "{\"Nope\":1}" ) ), "policy: unknown field refused" );
		Check( Throws( () => ServicesPolicy.Parse( "{\"MinFare\":600,\"MaxFare\":500}" ) ), "policy: min fare above max refused" );
		Check( Throws( () => ServicesPolicy.Parse( "{\"SafeImpactSpeed\":2000}" ) ), "policy: safe above fatal refused" );
		Check( Throws( () => ServicesPolicy.Parse( "{\"MinDistance\":30000}" ) ), "policy: min distance above max refused" );
		var parked = ServicesPolicy.Parse( "{}" );
		Check( parked.MechanicCarPrefab == "prefabs/drn/vehicles/service_van.prefab" && parked.TaxiCarPrefab == "prefabs/drn/vehicles/taxi.prefab"
			&& parked.CourierCarPrefab == "prefabs/drn/vehicles/box_truck.prefab", "policy: each company parks its own car" );
		foreach ( var car in new[] { "MechanicCarPrefab", "TaxiCarPrefab", "CourierCarPrefab" } )
			Check( ServicesPolicy.Parse( $"{{\"{car}\":\"\"}}" ) is not null && ServicesPolicy.Parse( $"{{\"{car}\":\"my/car_1.prefab\"}}" ) is not null
				&& Throws( () => ServicesPolicy.Parse( $"{{\"{car}\":\"my/Car.prefab\"}}" ) ) && Throws( () => ServicesPolicy.Parse( $"{{\"{car}\":\"my/../car.prefab\"}}" ) )
				&& Throws( () => ServicesPolicy.Parse( $"{{\"{car}\":\"my/car.vmdl\"}}" ) ) && Throws( () => ServicesPolicy.Parse( $"{{\"{car}\":null}}" ) ),
				$"policy: {car} is a lowercase prefab path, or empty for none" );
		Check( Throws( () => ServicesPolicy.Parse( "{\"LimpSpeed\":1}" ) ) && Throws( () => ServicesPolicy.Parse( "{\"TaxiEnabled\":1}" ) ), "policy: range and type" );
		Check( Throws( () => ServicesPolicy.Parse( "{\"MaxFare\":1,\"MaxFare\":2}" ) ), "policy: duplicate field refused" );
		Check( ServicesPolicy.Parse( "{\"DamagePercent\":200,\"ConditionEnabled\":false}" ) is { DamagePercent: 200, ConditionEnabled: false }, "policy: vehicle settings" );
		var cfg = new ServicesConfig();
		Sandbox.FileSystem.Data.Files[ServicesConfig.Path] = "{\"MaxPay\":10}";
		Check( !cfg.TryReload( out var err ) && err.Contains( "unchanged" ) && cfg.Current == ServicesPolicy.Defaults, "config: bad file keeps last good" );
		Sandbox.FileSystem.Data.Files[ServicesConfig.Path] = "{\"MaxPay\":300}";
		Check( cfg.TryReload( out _ ) && cfg.Current.MaxPay == 300, "config: good file applies" );
		Sandbox.FileSystem.Data.Files.Remove( ServicesConfig.Path );
		Check( cfg.TryReload( out _ ) && cfg.Current == ServicesPolicy.Defaults, "config: missing file is defaults" );
		// --- posts file
		var posts = new[]
		{
			new ServicePostSpec( "downtown.garage", DrnServicePostKind.Mechanic, "drn.mechanic", "Sal", "", new Vector3( 1, 2, 3 ), 90 ),
			new ServicePostSpec( "harbor.alvarez", DrnServicePostKind.Recipient, "drn.courier", "Mrs. Alvarez", "14 Harbor Street", new Vector3( 4, 5, 6 ), 180 ),
			new ServicePostSpec( "downtown.cabs", DrnServicePostKind.Office, "drn.taxi", "", "", new Vector3( 7, 8, 9 ), 0 ),
		};
		var parsed = ServicePosts.Parse( ServicePosts.Write( posts ), out var perr );
		Check( perr is null && parsed.Count == 3 && parsed.SequenceEqual( posts ), "posts: write/parse round trip" );
		Check( ServicePosts.Parse( "{}", out _ ).Count == 0, "posts: no Posts = none" );
		Check( ServicePosts.Parse( "{\"Posts\":[{\"Id\":\"a.b\",\"Kind\":\"bank\",\"Position\":[0,0,0]}]}", out perr ) is null && perr.Contains( "Kind" ), "posts: bad kind" );
		Check( ServicePosts.Parse( "{\"Posts\":[{\"Id\":\"A\",\"Kind\":\"mechanic\",\"Position\":[0,0,0]}]}", out _ ) is null, "posts: bad id" );
		Check( ServicePosts.Parse( "{\"Posts\":[{\"Id\":\"a.b\",\"Kind\":\"mechanic\",\"Position\":[0,0]}]}", out _ ) is null, "posts: bad position" );
		Check( ServicePosts.Parse( "{\"Posts\":[{\"Id\":\"a.b\",\"Kind\":\"mechanic\",\"Position\":[0,0,0]},{\"Id\":\"a.b\",\"Kind\":\"mechanic\",\"Position\":[0,0,0]}]}", out perr ) is null
			&& perr.Contains( "repeated" ), "posts: duplicate id" );
		Check( ServicePosts.Parse( "{\"Posts\":[{\"Id\":\"a.b\",\"Kind\":\"mechanic\",\"Title\":\"<b>\",\"Position\":[0,0,0]}]}", out _ ) is null, "posts: markup in title" );
		Check( ServicePosts.Parse( "{\"Posts\":[{\"Id\":\"a.b\",\"Kind\":\"recipient\",\"Position\":[0,0,0]}]}", out _ )[0].Business == "drn.courier", "posts: default business" );
		Check( ServicePosts.Parse( "not json", out perr ) is null && perr is not null, "posts: not json" );
		// --- c5f850f (R-55): posts live in drn_services/posts/<map>.json, copied once from darkrp/services, the old file kept
		var files = FileSystem.Data.Files;
		files.Clear();
		Check( ServicePosts.PathFor( "m" ) == "drn_services/posts/m.json" && ServicePosts.LegacyPathFor( "m" ) == "darkrp/services/m.json", "posts: new and old paths" );
		Check( ServicePosts.Load( "m", out var lerr ) is { Count: 0 } && lerr is null && files.Count == 0, "posts: neither file = none, nothing written" );
		// --- fc8693cf: built-in downtown courier posts (Downtown R1), used when the map has neither post file
		var builtIn = ServicePosts.BuiltIn( "thieves.rpdowntown3t" );
		var builtParsed = ServicePosts.Parse( ServicePosts.Write( builtIn ), out var berr );
		Check( builtIn.Count == 14 && berr is null && builtParsed is not null && builtParsed.SequenceEqual( builtIn ),
			"posts: downtown has 14 built-in posts, valid post-file rows that round-trip" );
		Check( builtIn.Select( p => p.Id ).Distinct().Count() == builtIn.Count && builtIn.All( p => p.Id.StartsWith( "downtown." ) )
			&& builtIn.Count( p => p.Kind == DrnServicePostKind.Dispatcher ) == 1 && builtIn.Count( p => p.Kind == DrnServicePostKind.Mechanic ) == 1
			&& builtIn.Count( p => p.Kind == DrnServicePostKind.Recipient ) == 7 && builtIn.Count( p => p.Kind == DrnServicePostKind.Van ) == 4 && builtIn.Count( p => p.Kind == DrnServicePostKind.Office ) == 1
			&& builtIn.Count( p => p.Kind == DrnServicePostKind.Van && p.Business == "drn.taxi" ) == 2 && builtIn.All( p => p.Kind == DrnServicePostKind.Van || p.Business == ServicePosts.DefaultBusiness( p.Kind ) )
			&& builtIn.All( p => p.Title.Length > 0 && p.Address.Length > 0 && p.Yaw >= -360 && p.Yaw <= 360 ),
			"posts: unique downtown ids, one dispatcher, one mechanic, one taxi office, four company cars (two of them taxis), seven named recipients, each with its kind's business" );
		var courierVan = builtIn.Single( p => p.Id == "downtown.svc_courier_van" );
		var otherVan = builtIn.Single( p => p.Id == "downtown.svc_van" );
		Check( courierVan is { Kind: DrnServicePostKind.Van, Business: "drn.courier" } && otherVan.Business == "drn.mechanic"
			&& (MathF.Abs( courierVan.Position.x - otherVan.Position.x ) > 260 || MathF.Abs( courierVan.Position.y - otherVan.Position.y ) > 140),
			"posts: the courier company has its own van, clear of the mechanics'" );
		Check( ServicePosts.BuiltIn( "facepunch.flatgrass" ).Count == 0 && ServicePosts.BuiltIn( "" ).Count == 0 && ServicePosts.BuiltIn( null ).Count == 0,
			"posts: other maps have no built-in posts" );
		Check( ServicePosts.Load( "thieves.rpdowntown3t", out lerr ) is { Count: 14 } && lerr is null && files.Count == 0,
			"posts: downtown with neither file serves the built-ins and writes nothing" );
		files["drn_services/posts/thieves.rpdowntown3t.json"] = "{\"Posts\":[]}";
		Check( ServicePosts.Load( "thieves.rpdowntown3t", out _ ) is { Count: 0 }, "posts: a post file replaces the built-ins (an empty one clears them)" );
		files.Clear();
		var legacyText = ServicePosts.Write( posts );
		files["darkrp/services/m.json"] = legacyText;
		var copied = ServicePosts.Load( "m", out lerr );
		Check( copied?.Count == posts.Length && lerr is null && files.TryGetValue( "drn_services/posts/m.json", out var moved ) && ServicePosts.Parse( moved, out _ )?.Count == posts.Length
			&& files["darkrp/services/m.json"] == legacyText && Log.Lines.Any( l => l.StartsWith( "info " ) && l.Contains( "copied from darkrp/services/m.json" ) ),
			"posts: the old file is read once, copied to drn_services and kept unchanged" );
		files["darkrp/services/m.json"] = "{}";
		Check( ServicePosts.Load( "m", out _ )?.Count == posts.Length, "posts: once copied, the new file wins over the old one" );
		files.Clear();
		files["darkrp/services/m.json"] = "not json";
		Check( ServicePosts.Load( "m", out lerr ) is null && lerr is not null && !files.ContainsKey( "drn_services/posts/m.json" ), "posts: a broken old file is reported and not copied" );
		files["darkrp/services/m.json"] = legacyText;
		FileSystem.Data.FailWrites = true;
		Check( ServicePosts.Load( "m", out lerr )?.Count == posts.Length && lerr is null && !files.ContainsKey( "drn_services/posts/m.json" )
			&& Log.Lines.Any( l => l.StartsWith( "warn " ) && l.Contains( "not copied" ) ), "posts: a failed copy still serves the old posts and warns" );
		FileSystem.Data.FailWrites = false;
		files.Clear();
		// --- business templates Services depends on
		var bp = BusinessPolicy.Parse( "{}" );
		Check( bp.Type( "service.mechanic" )?.Service( "repair" ) is not null && bp.Type( "service.mechanic" )?.Service( "refuel" ) is not null, "business: mechanic repair + refuel" );
		Check( bp.Type( "service.taxi" )?.Service( "fare" ) is not null && bp.Type( "service.taxi" ) is { NpcFallback: false }, "business: taxi fare, no NPC" );
		Check( bp.Type( "service.courier" ) is { NpcFallback: true } && bp.Type( "service.mechanic" ) is { NpcFallback: true }, "business: NPC fallback mechanic and courier" );
		Check( new[] { "drn.mechanic", "drn.taxi", "drn.courier" }.All( id => bp.Seeds.Any( s => s.Id == id ) ), "business: city service seeds" );
		Desk( Check );
		HostOrder.Run( Check );
		Console.WriteLine( failures == 0 ? "ALL PASSED" : $"{failures} FAILED" );
		return failures == 0 ? 0 : 1;
	}
}
