return GuardedRunner.Run( Checks );

static void Checks()
{
	var count = 0;
	void Check( bool ok, string what ) { count++; if ( !ok ) throw new Exception( "Failed: " + what ); }

	Connection Join( long account, string name ) { var c = new Connection { SteamId = new SteamId( account ), DisplayName = name }; Connection.All.Add( c ); return c; }
	var a = Join( 76561190000000001, "Alice" );
	var b = Join( 76561190000000002, "Bob" );

	new GameManager().Drive( a, b );
	var journal = new ProfileJournal.Instance();
	journal.Linked();
	journal.Row();
	var staff = new DrnStaffAdmin();
	for ( var i = 0; i < 4; i++ ) staff.Ask( a );
	DrnCommsHost.Current.visitors[a.Id] = new() { Account = a.SteamId.Value, Name = "Alice", Owner = a };
	DrnCommsHost.Current.visitors[b.Id] = new() { Account = b.SteamId.Value, Name = "Bob", Owner = b };
	Rpc.Caller = a;
	DrnCommsHost.Act( b.SteamId.Value );
	DrnCommsHost.DeliverLetter( a, b.SteamId.Value, "hi", "there" );
	DrnCommsHost.PostEvent( "", "Notice", "Body" );
	var grab = new IPhysgunEvent.GrabEvent { Grabber = a };
	((IPhysgunEvent)new DrnBuildLifetime()).OnPhysgunGrab( grab );
	new DowntownDoor().Lock( a );

	// Every copied method's calls, each at its own line.
	var expected = new Dictionary<string, int>
	{
		["LogLinked"] = 1, ["LogRow"] = 1, ["LogItemDrop"] = 1, ["LogServiceResult"] = 1, ["LogServicesEdit"] = 1,
		["LogBallot"] = 1, ["LogPetition"] = 2, ["LogCandidacy"] = 2, ["LogElectionPace"] = 1, ["LogBusinessResult"] = 1,
		["LogCommerceResult"] = 1, ["LogBankResult"] = 1, ["LogCashPickup"] = 1, ["LogReportBusy"] = 1, ["LogReportFiled"] = 1, ["LogReportAction"] = 3,
		["LogRateLimit"] = 1, ["LogAccessChange"] = 1, ["LogBuilder"] = 3, ["LogRoom"] = 2, ["LogParty"] = 1, ["LogJobRefused"] = 1,
		["LogStaffMessage"] = 1, ["LogGovernmentResult"] = 1, ["LogMedical"] = 2, ["LogDoorLock"] = 1, ["LogStoreEdit"] = 3, ["LogKeys"] = 1,
		["LogVehiclePass"] = 1, ["LogVehiclePassEnd"] = 1, ["LogStaffPace"] = 1, ["LogComms"] = 1, ["LogLetter"] = 1,
		["LogEvent"] = 1, ["LogGrab"] = 1
	};
	foreach ( var (hook, sites) in expected )
	{
		var lines = Seen.Hits.Where( h => h.Hook == hook ).Select( h => (h.File, h.Line) ).Distinct().ToArray();
		Check( lines.Length >= sites && lines.All( l => l.File.EndsWith( ".cs" ) && !l.File.EndsWith( ".g.cs" ) && l.File is not ("City.cs" or "Doubles.cs") && l.Line > 1 ),
			$"{hook}: {sites} call(s) run in the owner's file; got {string.Join( ", ", lines.Select( l => $"{l.File}:{l.Line}" ) )}" );
	}
	Console.WriteLine( $"AdminLogSites: {count} hooks run at {Seen.Hits.Select( h => (h.File, h.Line) ).Distinct().Count()} call lines." );
}
