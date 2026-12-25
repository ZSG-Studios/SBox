using System.Text.Json;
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
	PolicyChecks.Run( Check );
	PermitChecks.Run( Check );
	WireChecks.Run( Check );
	HostChecks.Run( Check );
	CustodyChecks.Run( Check );
	DemotionChecks.Run( Check );
	AlertChecks.Run( Check );
	Console.WriteLine( $"Government passed {checks} checks" );
}

static class PolicyChecks
{
	static bool Refused( string json )
	{
		try { GovernmentPolicy.Parse( json ); return false; }
		catch ( JsonException ) { return true; }
	}

	internal static void Run( Action<bool, string> check )
	{
		var d = GovernmentPolicy.Parse( "{}" );
		check( d.Enabled && d.PoliceType == "gov.police" && d.CityHallType == "gov.cityhall" && d.FineMin == 10 && d.FineMax == 2000 && !d.FineNeedsLaw
			&& d.FineCooldownSeconds == 10 && d.ArrestCooldownSeconds == 10 && d.ActionRange == 200 && d.EmergencyMaxMinutes == 30 && d.EmergencyCooldownSeconds == 300
			&& d.EmergencyEndsWithMayor && d.AnnounceCooldownSeconds == 30 && d.AnnounceMaxLength == 200 && d.MayorLawCooldownSeconds == 60 && d.AutoElection
			&& d.AutoElectionDelaySeconds == 180, "defaults as documented" );
		check( d.Permits.Select( p => p.Id ).SequenceEqual( new[] { "gun", "business", "event", "construction" } )
			&& d.Permit( "gun" ) is { Issuer: "police", Fee: 500, Minutes: 0, SelfService: true } && d.Permit( "event" ) is { Issuer: "cityhall", Minutes: 60 }
			&& d.Permit( "nope" ) is null, "default permits: gun (police, $500, no expiry), business, event (60 min), construction" );

		var ranges = new (string Key, int Min, int Max)[]
		{
			("FineMin", 1, 1_000_000), ("FineMax", 1, 1_000_000), ("FineCooldownSeconds", 0, 3600), ("ArrestCooldownSeconds", 0, 3600), ("ActionRange", 32, 2000),
			("EmergencyMaxMinutes", 1, 240), ("EmergencyCooldownSeconds", 0, 86400), ("AnnounceCooldownSeconds", 0, 3600), ("AnnounceMaxLength", 16, 240),
			("MayorLawCooldownSeconds", 0, 3600), ("AutoElectionDelaySeconds", 30, 86400),
			("WarrantMaxMinutes", 1, 1440), ("WarrantDefaultMinutes", 1, 1440), ("CellCapacity", 1, 4), ("BatonStunSeconds", 0, 10),
		};
		foreach ( var (key, min, max) in ranges )
		{
			// FineMin and FineMax must stay ordered, so each is tried with the other at its own limit.
			var partner = key == "FineMin" ? ",\"FineMax\":1000000" : key == "FineMax" ? ",\"FineMin\":1"
				: key == "WarrantMaxMinutes" ? ",\"WarrantDefaultMinutes\":1" : key == "WarrantDefaultMinutes" ? ",\"WarrantMaxMinutes\":1440" : "";
			check( !Refused( $"{{\"{key}\":{min}{partner}}}" ) && !Refused( $"{{\"{key}\":{max}{partner}}}" ) && Refused( $"{{\"{key}\":{min - 1}{partner}}}" )
				&& Refused( $"{{\"{key}\":{(long)max + 1}{partner}}}" ) && Refused( $"{{\"{key}\":1.5{partner}}}" ) && Refused( $"{{\"{key}\":\"5\"{partner}}}" ),
				$"{key} takes whole numbers {min}..{max}" );
		}
		foreach ( var key in new[] { "Enabled", "FineNeedsLaw", "EmergencyEndsWithMayor", "AutoElection" } )
			check( !GovernmentPolicy.Parse( $"{{\"{key}\":false}}" ).GetType().GetProperty( key, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance )!
				.GetValue( GovernmentPolicy.Parse( $"{{\"{key}\":false}}" ) )!.Equals( true ) && Refused( $"{{\"{key}\":1}}" ), $"{key} is true or false" );

		var defaults = GovernmentPolicy.Parse( "{}" );
		check( defaults.CellCapacity == 2 && defaults.WarrantDefaultMinutes == 30 && defaults.WarrantMaxMinutes == 60 && defaults.BatonStunSeconds == 3,
			"two to a cell, 30-minute warrants capped at 60, a 3-second baton stun by default" );
		const string bay = "{\"MapId\":\"my.map\",\"Position\":[1,2,3],\"Yaw\":90}";
		check( defaults.PoliceCarPrefab == "prefabs/drn/vehicles/police.prefab" && defaults.PoliceCarReturnSeconds == 180 && defaults.PoliceCarBays.Count == 2 && defaults.PoliceCarBays.All( b => b.MapId == "thieves.rpdowntown3t" ),
			"police cars: the built-in car, three minutes, two bays on the downtown map only" );
		check( GovernmentPolicy.Parse( "{\"PoliceCarPrefab\":\"\"}" ).PoliceCarPrefab == "" && Refused( "{\"PoliceCarPrefab\":\"my/Car.prefab\"}" ) && Refused( "{\"PoliceCarPrefab\":\"my/../a.prefab\"}" )
			&& Refused( "{\"PoliceCarPrefab\":\"my/car.vmdl\"}" ), "PoliceCarPrefab is a lowercase prefab path, or empty for none" );
		check( Refused( "{\"PoliceCarReturnSeconds\":9}" ) && Refused( "{\"PoliceCarReturnSeconds\":3601}" ) && !Refused( "{\"PoliceCarReturnSeconds\":10}" ), "PoliceCarReturnSeconds is 10 to 3600" );
		check( GovernmentPolicy.Parse( "{\"PoliceCarBays\":[" + bay + "]}" ).PoliceCarBays is [{ MapId: "my.map", X: 1, Y: 2, Z: 3, Yaw: 90 }]
			&& GovernmentPolicy.Parse( "{\"PoliceCarBays\":[]}" ).PoliceCarBays.Count == 0, "PoliceCarBays replaces the built-in bays; an empty list means none" );
		check( Refused( "{\"PoliceCarBays\":[{\"MapId\":\"my.map\"}]}" ) && Refused( "{\"PoliceCarBays\":[{\"Position\":[1,2,3]}]}" ) && Refused( "{\"PoliceCarBays\":[{\"MapId\":\"My.Map\",\"Position\":[1,2,3]}]}" )
			&& Refused( "{\"PoliceCarBays\":[{\"MapId\":\"my.map\",\"Position\":[1,2]}]}" ) && Refused( "{\"PoliceCarBays\":[" + string.Join( ",", Enumerable.Repeat( bay, 17 ) ) + "]}" ),
			"a police bay needs a lowercase map id and three numbers; at most 16 bays" );
		check( Refused( "{\"WarrantDefaultMinutes\":61}" ) && !Refused( "{\"WarrantDefaultMinutes\":60}" ), "a default warrant cannot outlast the longest one" );

		var refusals = new (string Json, string Why)[]
		{
			("[]", "a non-object root"), ("{\"Mayor\":1}", "an unknown key"), ("{\"FineMin\":5,\"FineMin\":6}", "a duplicate key"),
			("{\"FineMin\":500,\"FineMax\":400}", "FineMin above FineMax"), ("{\"PoliceType\":\"gov.cityhall\"}", "PoliceType equal to CityHallType"),
			("{\"PoliceType\":\"Gov.Police\"}", "an upper-case type id"), ("{\"PoliceType\":\" gov.police\"}", "a padded type id"), ("{\"CityHallType\":\"\"}", "an empty type id"),
			("{\"Permits\":{}}", "Permits that isn't a list"), ("{\"Permits\":[1]}", "a permit that isn't an object"),
			("{\"Permits\":[{\"Id\":\"gun\",\"Name\":\"Gun\",\"Issuer\":\"mayor\"}]}", "an Issuer other than cityhall or police"),
			("{\"Permits\":[{\"Id\":\"Gun\",\"Name\":\"Gun\"}]}", "an upper-case permit id"), ("{\"Permits\":[{\"Id\":\"g n\",\"Name\":\"Gun\"}]}", "a permit id with a space"),
			("{\"Permits\":[{\"Name\":\"Gun\"}]}", "a permit without an Id"), ("{\"Permits\":[{\"Id\":\"gun\"}]}", "a permit without a Name"),
			("{\"Permits\":[{\"Id\":\"gun\",\"Name\":\"Gun\",\"Colour\":1}]}", "an unknown permit field"),
			("{\"Permits\":[{\"Id\":\"gun\",\"Name\":\"Gun\",\"Fee\":-1}]}", "a negative fee"), ("{\"Permits\":[{\"Id\":\"gun\",\"Name\":\"Gun\",\"Minutes\":525601}]}", "over a year"),
			("{\"Permits\":[{\"Id\":\"gun\",\"Name\":\"Gun\"},{\"Id\":\"gun\",\"Name\":\"Gun 2\"}]}", "a duplicate permit id"),
			("{\"Permits\":[" + string.Join( ",", Enumerable.Range( 0, 17 ).Select( i => $"{{\"Id\":\"p{i}\",\"Name\":\"P{i}\"}}" ) ) + "]}", "17 permits"),
		};
		foreach ( var (json, why) in refusals ) check( Refused( json ), $"Parse refuses {why}" );
		var sixteen = GovernmentPolicy.Parse( "{\"Permits\":[" + string.Join( ",", Enumerable.Range( 0, 16 ).Select( i => $"{{\"Id\":\"p{i}\",\"Name\":\"P{i}\"}}" ) ) + "]}" );
		check( sixteen.Permits.Count == 16 && sixteen.Permits.All( p => p is { Issuer: "cityhall", Fee: 0, Minutes: 0, SelfService: true } ),
			"16 permits are allowed; a permit's Issuer defaults to cityhall, self-service on, no fee or expiry" );
		check( GovernmentPolicy.Parse( "{\"Permits\":[]}" ).Permits.Count == 0, "an empty Permits list means no permits" );

		// GovernmentConfig: a missing file means the defaults; a bad file keeps the last good settings.
		var config = new GovernmentConfig();
		FileSystem.Data.Files.Clear();
		check( config.TryReload( out var none ) && none is null && ReferenceEquals( config.Current, GovernmentPolicy.Defaults ), "no file: the defaults" );
		FileSystem.Data.Files[GovernmentConfig.Path] = "{\"FineMax\":900}";
		check( config.TryReload( out _ ) && config.Current.FineMax == 900, "a valid file is used" );
		FileSystem.Data.Files[GovernmentConfig.Path] = "{\"FineMax\":0}";
		check( !config.TryReload( out var bad ) && config.Current.FineMax == 900 && bad.Contains( "unchanged" ), "a bad file is refused and the settings stay" );
	}
}

static class PermitChecks
{
	internal static void Run( Action<bool, string> check )
	{
		string stored = null;
		var failWrites = false;
		var book = new PermitBook( () => stored, text => { if ( failWrites ) throw new IOException( "disk" ); stored = text; } );
		book.Load();
		const long A = 76561198000000001, B = 76561198000000002, Now = 1_700_000_000;
		check( !book.Has( A, "gun", Now ) && book.ExpiresAt( A, "gun", Now ) is null, "nothing held at first" );
		check( book.Grant( A, "gun", 0, B, Now ) && book.Has( A, "gun", long.MaxValue ) && book.ExpiresAt( A, "gun", Now ) == 0, "a permit with 0 minutes never expires" );
		check( !book.Grant( A, "gun", 0, B, Now ), "granting a held permit is refused" );
		check( book.Grant( A, "event", 60, B, Now ) && book.ExpiresAt( A, "event", Now ) == Now + 3600 && book.Has( A, "event", Now + 3599 ) && !book.Has( A, "event", Now + 3600 ),
			"a timed permit expires at unix + 60 * minutes; it is not held at that second" );
		check( book.Grant( A, "event", 60, B, Now + 3600 ), "an expired permit can be granted again" );
		check( !book.Grant( 0, "gun", 0, B, Now ) && !book.Grant( B, "", 0, A, Now ) && !book.Grant( B, null, 0, A, Now ) && !book.Grant( B, "gun", -1, A, Now ),
			"no grant without an account, a permit or with negative minutes" );
		check( !book.Revoke( B, "gun", Now ) && book.Revoke( A, "gun", Now ) && !book.Has( A, "gun", Now ) && !book.Revoke( A, "gun", Now ), "revoke needs a held permit" );

		var reloaded = new PermitBook( () => stored, _ => { } );
		reloaded.Load();
		check( !reloaded.Has( A, "gun", Now ) && reloaded.ExpiresAt( A, "event", Now + 3600 ) == Now + 7200, "the file restores what was saved" );

		failWrites = true;
		check( !book.Grant( B, "gun", 0, A, Now ) && !book.Has( B, "gun", Now ), "a failed write undoes the grant" );
		check( !book.Revoke( A, "event", Now + 3600 ) && book.Has( A, "event", Now + 3600 ), "a failed write undoes the revoke" );
		check( !book.Grant( A, "event", 60, B, Now + 7200 ) && book.ExpiresAt( A, "event", Now + 3600 ) == Now + 7200, "a failed re-grant keeps the old row" );
		failWrites = false;

		var file = new PermitBook( () => "[{\"Account\":0,\"Permit\":\"gun\",\"Expires\":0,\"Issuer\":0,\"Issued\":0},{\"Account\":5,\"Permit\":\"\",\"Expires\":0,\"Issuer\":0,\"Issued\":0},"
			+ "{\"Account\":5,\"Permit\":\"gun\",\"Expires\":0,\"Issuer\":0,\"Issued\":0},{\"Account\":6,\"Permit\":\"event\",\"Expires\":100,\"Issuer\":0,\"Issued\":0},null]", _ => { } );
		file.Load();
		check( !file.Has( 0, "gun", 1 ) && file.Has( 5, "gun", 1 ) && file.Has( 6, "event", 99 ), "Load skips rows with no account or permit" );
		check( file.Prune( 100 ) == 1 && !file.Has( 6, "event", 50 ) && file.Has( 5, "gun", 100 ) && file.Prune( 100 ) == 0, "Prune drops only expired rows" );
		var empty = new PermitBook( () => "", _ => { } );
		empty.Load();
		check( !empty.Has( A, "gun", Now ), "an empty file holds nothing" );
		StorageMigration( check );
	}

	private static void StorageMigration( Action<bool, string> check )
	{
		const string legacy = "darkrp/government/permits.json", current = "drn_government/permits.json";
		const long A = 76561198000000001, B = 76561198000000002, Now = 1_700_000_000;
		const string legacyJson = """[{"Account":76561198000000001,"Permit":"gun","Expires":0,"Issuer":76561198000000002,"Issued":1700000000}]""";
		var previous = FileSystem.Data;
		var data = new DataFiles();
		data.Files.Add( legacy, legacyJson );
		FileSystem.Data = data;
		try
		{
			var book = PermitStorage.Open();
			check( book.ExpiresAt( A, "gun", Now ) == 0 && data.Reads.SequenceEqual( new[] { legacy } )
				&& !data.FileExists( current ) && !data.DirectoryExists( "drn_government" ),
				"legacy-only permits load without creating the new file or directory" );

			check( book.Grant( B, "event", 60, A, Now ) && data.DirectoryExists( "drn_government" )
				&& data.Files.Count == 2 && data.FileExists( current ) && data.Files[legacy] == legacyJson,
				"first permit grant writes the new file and preserves the legacy bytes" );

			data.Reads.Clear();
			var reloaded = PermitStorage.Open();
			check( data.Reads.SequenceEqual( new[] { current } ) && reloaded.ExpiresAt( A, "gun", Now ) == 0
				&& reloaded.ExpiresAt( B, "event", Now ) == Now + 3600 && data.Files[legacy] == legacyJson,
				"restart reads only the new file and restores the migrated and newly granted permits" );

			data.Files[current] = "";
			data.Reads.Clear();
			var empty = PermitStorage.Open();
			check( data.Reads.SequenceEqual( new[] { current } ) && !empty.Has( A, "gun", Now ) && !empty.Has( B, "event", Now )
				&& data.Files[current] == "" && data.Files[legacy] == legacyJson,
				"an empty new file takes precedence over the legacy permits on restart" );
		}
		finally
		{
			FileSystem.Data = previous;
		}
	}
}

static class WireChecks
{
	internal static void Run( Action<bool, string> check )
	{
		var status = new DrnGovernmentStatus( 76561198000000001, "Mayor Ana", 600, DrnEmergencyKind.Curfew, "drill", 120, 30, "speeding", true, false, true, 10, 2000,
			new[] { new DrnPermitRow( "gun", "Gun licence", "police", 500, 0, true, 0, false ), new DrnPermitRow( "event", "Event permit", "cityhall", 100, 60, false, 1_700_000_000, true ) },
			new[] { new DrnCityAnnouncement( 1_700_000_000, "Mayor Ana", "Hello" ) } );
		var back = DrnGovernmentWire.UnpackStatus( DrnGovernmentWire.Pack( status ) );
		check( back is { } b && b with { Permits = null, Announcements = null } == status with { Permits = null, Announcements = null }
			&& b.Permits.SequenceEqual( status.Permits ) && b.Announcements.SequenceEqual( status.Announcements ), "the status round-trips" );
		var warrant = new DrnWarrantRow( 76561198000000002, "Sam", "robbery", "Mayor Ana", 1_700_000_900 );
		var wanted = DrnGovernmentWire.UnpackStatus( DrnGovernmentWire.Pack( status with { Warrants = new[] { warrant } } ) );
		check( wanted?.Warrants.SequenceEqual( new[] { warrant } ) == true && back?.Warrants.Count == 0, "the wanted list round-trips" );
		var empty = status with { Permits = Array.Empty<DrnPermitRow>(), Announcements = null };
		check( DrnGovernmentWire.UnpackStatus( DrnGovernmentWire.Pack( empty ) ) is { Permits.Count: 0, Announcements.Count: 0 }, "no permits and no announcements round-trip as empty" );
		check( DrnGovernmentWire.Clean( "a\tb\nc\rd\fe", 64 ) == "abcde" && DrnGovernmentWire.Clean( null, 5 ) == "" && DrnGovernmentWire.Clean( "abcdef", 3 ) == "abc",
			"Clean strips tab, line break, carriage return and form feed, and cuts to length" );
		var cleaned = DrnGovernmentWire.UnpackStatus( DrnGovernmentWire.Pack( status with { MayorName = "A\tn\fa", EmergencyReason = "x\ny" } ) );
		check( cleaned is { MayorName: "Ana", EmergencyReason: "xy" }, "names and reasons are cleaned before packing" );
		var packed = DrnGovernmentWire.Pack( status );
		check( DrnGovernmentWire.UnpackStatus( packed.Replace( "\t2\tdrill", "\t9\tdrill" ) ) is null, "an undefined emergency kind is dropped" );
		check( DrnGovernmentWire.UnpackStatus( "" ) is null && DrnGovernmentWire.UnpackStatus( null ) is null && DrnGovernmentWire.UnpackStatus( packed + "\fmore" ) is null
			&& DrnGovernmentWire.UnpackStatus( packed.Replace( "\tspeeding\t", "\tspeeding\tx\t" ) ) is null
			&& DrnGovernmentWire.UnpackStatus( packed.Replace( "\tGun licence\t", "\t" ) ) is null && DrnGovernmentWire.UnpackStatus( packed.Replace( "\t600\t", "\tabc\t" ) ) is null,
			"wrong section or field counts and bad numbers read as nothing" );
		check( Enum.GetValues<DrnGovernmentRefusal>().All( r => DrnGovernmentText.Reason( r ) != "Refused." )
			&& Enum.GetValues<DrnGovernmentRefusal>().Select( DrnGovernmentText.Reason ).Distinct().Count() == Enum.GetValues<DrnGovernmentRefusal>().Length
			&& DrnGovernmentText.Reason( DrnGovernmentRefusal.NotMayor ) == "Only the elected Mayor can do that.", "every refusal has its own sentence" );
		var choices = DrnMayorChoiceWire.Unpack( DrnMayorChoiceWire.Pack( new[] { new DrnMayorChoice( "law.a", "No\tspeeding" ) }, new[] { new DrnMayorChoice( "poll.b", "Park?" ) } ) );
		check( choices is { } c && c.Laws.Single() == new DrnMayorChoice( "law.a", "Nospeeding" ) && c.Polls.Single() == new DrnMayorChoice( "poll.b", "Park?" )
			&& DrnMayorChoiceWire.Unpack( "x" ) is null, "the Mayor's law and poll choices round-trip" );
	}
}

static class HostChecks
{
	internal static void Run( Action<bool, string> check )
	{
		string Source( string file ) => File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "sources", file ) ).ReplaceLineEndings( "\n" );
		var host = Source( "GameManager.Government.Server.cs" );
		string Body( string text, string signature )
		{
			var start = text.IndexOf( signature, StringComparison.Ordinal );
			if ( start < 0 ) return "";
			var end = text.IndexOf( "\n\t}", start, StringComparison.Ordinal );
			return end < 0 ? text[start..] : text[start..end];
		}
		bool InOrder( string text, params string[] steps )
		{
			var at = 0;
			foreach ( var step in steps )
			{
				var i = text.IndexOf( step, at, StringComparison.Ordinal );
				if ( i < 0 ) return false;
				at = i + step.Length;
			}
			return true;
		}

		var shared = Source( "GameManager.Government.cs" );
		check( InOrder( Body( shared, "private void SendGovernmentAction(" ), "#if SERVER", "HandleGovernmentAction( Rpc.Caller,", "#else", "DevGovernmentAction( Rpc.Caller," ),
			"the action RPC passes only Rpc.Caller as the actor" );
		check( InOrder( Body( host, "private void HandleGovernmentAction(" ), "!ProfileReady( caller ) || !caller.IsActive ) return;", "var session = sessions[caller.Id];",
				"if ( !double.IsFinite( time ) || time < session.NextRequest ) return;", "session.NextRequest = time + 0.25;",
				"if ( !Enum.IsDefined( typeof( DrnGovernmentAction ), action ) ) return;", "if ( !governmentConfig.Current.Enabled ) refusal = DrnGovernmentRefusal.Disabled;",
				"RunGovernmentAction( caller, kind, target,", "using ( Rpc.FilterInclude( caller ) )" ),
			"host: a ready caller, paced per session, a defined action, government on, then the action; the result goes only to the caller" );

		var run = Body( host, "private DrnGovernmentRefusal RunGovernmentAction(" );
		var cases = Regex.Matches( run, @"case DrnGovernmentAction\.(\w+):" ).Select( m => m.Groups[1].Value ).ToHashSet();
		var missing = Enum.GetNames<DrnGovernmentAction>().Where( n => !cases.Contains( n ) ).ToList();
		check( missing.Count == 0, "every DrnGovernmentAction is handled: " + string.Join( ", ", missing ) );
		string Case( string name )
		{
			var start = run.IndexOf( $"case DrnGovernmentAction.{name}:", StringComparison.Ordinal );
			var next = Regex.Match( run[(start + 1)..], @"\n\t\t\tcase DrnGovernmentAction\.(?!(IssuePermit|RevokePermit|EnactLaw|RepealLaw):)" );
			return start < 0 ? "" : next.Success ? run.Substring( start, next.Index + 1 ) : run[start..];
		}
		foreach ( var mayor in new[] { "Announce", "DeclareEmergency", "EndEmergency", "OpenPoll" } )
			check( Case( mayor ).Contains( "if ( !IsMayorNow( caller ) ) return DrnGovernmentRefusal.NotMayor;" ), $"{mayor} is the elected Mayor's alone" );
		check( host.Contains( "private bool IsMayorNow( Connection actor ) => Rp.CityOffice.IsMayor( actor );" ), "the Mayor is Rp.CityOffice.IsMayor" );
		check( InOrder( Body( host, "private DrnGovernmentRefusal MayorLawChange(" ), "if ( !IsMayorNow( caller ) ) return DrnGovernmentRefusal.NotMayor;" ),
			"enacting and repealing laws is the Mayor's alone" );
		check( InOrder( Case( "Fine" ), "if ( !IsPoliceOnDuty( caller ) ) return DrnGovernmentRefusal.NotAuthorized;", "if ( target is null ) return DrnGovernmentRefusal.NotOnline;",
				"if ( target == caller ) return DrnGovernmentRefusal.Self;", "if ( amount < rules.FineMin || amount > rules.FineMax ) return DrnGovernmentRefusal.InvalidInput;",
				"if ( !WithinActionRange( caller, target ) ) return DrnGovernmentRefusal.TooFar;", "return DrnGovernmentRefusal.Cooldown;",
				"var paid = ChargeCity( target, amount, caller.SteamId.Value, out message );", "if ( paid != DrnGovernmentRefusal.None ) return paid;", "lastFineBy[caller.SteamId.Value] = now;" ),
			"a fine: police on duty, a target, not yourself, within the limits, in range, past the cooldown, then paid to the city" );
		check( InOrder( Case( "Arrest" ), "var police = IsPoliceOnDuty( caller );", "!Rp.Server.HasStaffCapability( caller, \"drn.custody.detain\" ) ) return DrnGovernmentRefusal.NotAuthorized;",
				"if ( target == caller ) return DrnGovernmentRefusal.Self;", "if ( police && !WithinActionRange( caller, target ) ) return DrnGovernmentRefusal.TooFar;",
				"return DrnGovernmentRefusal.Cooldown;", "TryDetainPlayer( caller, target, text, out var seconds );" ),
			"an arrest: police on duty (in range) or staff with drn.custody.detain, never yourself, past the cooldown" );
		check( Case( "Release" ).Contains( "if ( !IsPoliceOnDuty( caller ) && !Rp.Server.HasStaffCapability( caller, \"drn.custody.release\" ) ) return DrnGovernmentRefusal.NotAuthorized;" ),
			"release: police on duty or staff with drn.custody.release" );
		check( InOrder( Case( "IssuePermit" ), "if ( !CanIssue( caller, permit ) ) return DrnGovernmentRefusal.NotAuthorized;", "return DrnGovernmentRefusal.AlreadyHeld;",
				"var paid = ChargeCity( target, permit.Fee,", "if ( paid != DrnGovernmentRefusal.None ) return paid;", "permitBook.Grant(" ),
			"issuing a permit: an authorised issuer, the holder pays the template fee before the grant" );
		check( InOrder( Case( "ApplyPermit" ), "if ( !permit.SelfService ) return DrnGovernmentRefusal.NotAuthorized;", "if ( !SelfServiceOpen( permit ) ) return DrnGovernmentRefusal.IssuerOnDuty;",
				"return DrnGovernmentRefusal.AlreadyHeld;", "var paid = ChargeCity( caller, permit.Fee, 0, out message );", "permitBook.Grant( caller.SteamId.Value," ),
			"applying: self-service only when no issuer is on duty, paid before the grant" );
		check( Body( host, "private DrnGovernmentRefusal ChargeCity(" ).Contains( "Businesses.PayFine( payer, amount, issuer, Guid.NewGuid() )" )
			&& Regex.Matches( host, @"Businesses\.Pay\w*\(" ).Count == 1, "money moves only through Businesses.PayFine (ChargeCity)" );

		// Custody (cf203bb): staff need Moderation and the capability; police on duty are custody deputies. The deputy rule is
		// set only by government, so without it custody stays staff-only (Contracts/Civic/Custody.cs keeps its meaning).
		var ready = Body( Source( "GameManager.CustodyAuthority.Server.cs" ), "private bool CustodyParticipantsReady(" );
		check( InOrder( ready, "!Application.IsDedicatedServer", "actor.SteamId.Value == target.SteamId.Value ) return false;",
				"settings.Enabled( \"Characters\" ) && settings.Enabled( \"Custody\" )",
				"&& ((settings.Enabled( \"Moderation\" ) && Rp.Server.HasStaffCapability( actor, capability ))", "|| CustodyDeputy?.Invoke( actor ) == true);" ),
			"custody needs Characters and Custody, then staff (Moderation + capability) or a government deputy; never on yourself" );
		var deputies = Regex.Matches( string.Join( "\n", Directory.EnumerateFiles( Path.Combine( AppContext.BaseDirectory, "sources" ) ).Select( File.ReadAllText ) ), @"CustodyDeputy\s*\?\?=\s*([^;]+);" );
		check( deputies.Count == 1 && deputies[0].Groups[1].Value.Trim() == "actor => IsPoliceOnDuty( actor )"
			&& Source( "GameManager.CustodyAuthority.Server.cs" ).Contains( "private Func<Connection, bool> CustodyDeputy { get; set; }" ),
			"the only deputy rule is police on duty, set once by government; the property starts null (staff only)" );

		var dev = Source( "GameManager.Government.Dev.cs" ).Trim();
		var classBody = Regex.Match( dev, @"public sealed partial class GameManager\s*\{(.*)\}\s*$", RegexOptions.Singleline ).Groups[1].Value.Trim();
		check( classBody.StartsWith( "#if !SERVER" ) && classBody.EndsWith( "#endif" )
			&& Regex.Matches( classBody, @"^\s*#if", RegexOptions.Multiline ).Count == Regex.Matches( classBody, @"^\s*#endif", RegexOptions.Multiline ).Count,
			"the government dev file's whole class body is under #if !SERVER" );
		var outside = Regex.Replace( dev, @"//[^\n]*", "" ).Split( "public sealed partial class GameManager" )[0];
		check( !Regex.IsMatch( outside, @"\b(class|static|void)\b" ), "nothing in the dev file sits outside the guarded class" );
	}
}
