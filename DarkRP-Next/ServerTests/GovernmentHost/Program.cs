// Vote demotion (P-19) and the Mayor's announcements and emergencies (P-17). Request pacing, the real job change,
// bank and HUD, and a second machine are not covered.
return GuardedRunner.Run( () =>
{
	var count = 0;
	var row = "";
	void Check( bool pass, string label ) { if ( !pass ) throw new Exception( $"{row}: {label}" ); count++; }
	void Wait( double seconds ) => RealTime.NowDouble += seconds;
	const DrnGovernmentRefusal Ok = DrnGovernmentRefusal.None;

	GameManager City( out Connection[] people, int size = 6 )
	{
		var game = new GameManager();
		Connection.All = new();
		DarkRPNext.Api.Rp.CityOffice.Mayor = null;
		var names = new[] { "Ann", "Bo", "Cy", "Di", "Ed", "Flo", "Gus", "Hal" };
		people = names.Take( size ).Select( ( n, i ) => new Connection( 76561198000000001 + i, n ) ).ToArray();
		foreach ( var p in people ) game.Join( p );
		return game;
	}

	// ---- vote demotion ----
	row = "start";
	var city = City( out var p );
	Connection ann = p[0], bo = p[1], cy = p[2], di = p[3], ed = p[4], flo = p[5];
	bo.Job = "drn.police";
	Check( city.Start( ann, ann, "for testing" ) == DrnGovernmentRefusal.Self, "not yourself" );
	Check( city.Start( ann, null, "for testing" ) == DrnGovernmentRefusal.NotOnline && city.Start( ann, bo, "no" ) == DrnGovernmentRefusal.InvalidInput, "needs a player and a reason" );
	Check( city.Start( ann, cy, "for testing" ) == DrnGovernmentRefusal.NoJob, "a citizen has no job to lose" );
	bo.Staff = true;
	Check( city.Start( ann, bo, "for testing" ) == DrnGovernmentRefusal.Exempt, "staff are exempt" );
	bo.Staff = false;
	DarkRPNext.Api.Rp.CityOffice.Mayor = bo;
	Check( city.Start( ann, bo, "for testing" ) == DrnGovernmentRefusal.Exempt, "the Mayor is exempt" );
	DarkRPNext.Api.Rp.CityOffice.Mayor = null;
	ann.Custody = 30;
	Check( city.Start( ann, bo, "for testing" ) == DrnGovernmentRefusal.InCustody, "not from custody" );
	ann.Custody = 0;
	Check( city.Start( ann, bo, "shot a civilian" ) == Ok && city.Returned.Count == 0, "a vote starts, nobody is demoted yet" );
	Check( city.Ballot( cy ) is { Yes: 1, No: 0, Needed: 2 } && city.Ballot( bo ) is not null, "the starter's yes counts; 40% of five voters is two" );
	Check( city.Start( cy, bo, "another one" ) == DrnGovernmentRefusal.Busy, "one vote at a time" );

	row = "ballots";
	Check( city.Vote( bo, 0 ) == DrnGovernmentRefusal.Self, "the target may not vote" );
	Check( city.Vote( ann, 0 ) == DrnGovernmentRefusal.AlreadyVoted && city.Vote( cy, 2 ) == DrnGovernmentRefusal.InvalidInput, "one final ballot, yes or no" );
	Check( city.Vote( cy, 1 ) == Ok && city.Vote( di, 0 ) == Ok && city.Vote( cy, 0 ) == DrnGovernmentRefusal.AlreadyVoted, "votes are counted" );
	city.DemotionTick();
	Check( city.Ballot( ann ) is { Yes: 2, No: 1 } && city.Returned.Count == 0, "still open while time and voters remain" );
	Wait( 60 );
	city.DemotionTick();
	Check( city.Returned.Count == 1 && bo.Job == "drn.citizen" && city.Returned[0].Contains( "shot a civilian" ) && city.Ballot( ann ) is null, "more yes than no at the deadline: back to citizen" );
	Check( city.Events[^1].StartsWith( "Bo was voted out" ) && city.Events.Count == 1, "the whole city hears, once" );
	Check( city.Audit.Count == 2 && city.Vote( cy, 1 ) == DrnGovernmentRefusal.NotActive, "start and end audited; the vote is closed" );

	row = "cooldowns";
	bo.Job = "drn.police";
	Check( city.Start( cy, bo, "for testing" ) == DrnGovernmentRefusal.Cooldown, "the same target waits" );
	ed.Job = "drn.police";
	Check( city.Start( ann, ed, "for testing" ) == DrnGovernmentRefusal.Cooldown, "the same starter waits" );
	Wait( 600 );
	Check( city.Start( ann, bo, "for testing" ) == Ok, "both cooldowns end" );

	row = "outcomes";
	(GameManager Game, Connection Target, Connection[] People) Open( int size = 6 )
	{
		var g = City( out var all, size );
		all[1].Job = "drn.police";
		Check( g.Start( all[0], all[1], "for testing" ) == Ok, "open" );
		return (g, all[1], all);
	}
	var v = Open( 8 );
	Wait( 60 ); v.Game.DemotionTick();
	Check( v.Game.Returned.Count == 0 && v.Game.Events[^1].Contains( "too few votes (1 of 3 needed)" ), "below quorum fails" );
	v = Open();
	v.Game.Vote( v.People[2], 0 );
	Wait( 60 ); v.Game.DemotionTick();
	Check( v.Game.Returned.Count == 0 && v.Game.Events[^1].Contains( "voted no (1 yes, 1 no)" ), "a tie fails" );
	v = Open();
	foreach ( var voter in v.People.Skip( 2 ) ) v.Game.Vote( voter, 1 );
	v.Game.DemotionTick();
	Check( v.Game.Returned.Count == 1, "it closes early once every eligible player has voted" );
	v = Open();
	v.Target.IsActive = false;
	v.Game.DemotionTick();
	Check( v.Game.Returned.Count == 0 && v.Game.Events[^1].Contains( "left the city" ), "the target leaving ends it" );
	v = Open();
	v.Target.Job = "drn.citizen";
	v.Game.DemotionTick();
	Check( v.Game.Returned.Count == 0 && v.Game.Events[^1].Contains( "already left the job" ), "quitting the job ends it" );
	v = Open();
	v.Game.Vote( v.People[2], 1 );
	v.Target.Staff = true;
	Wait( 60 ); v.Game.DemotionTick();
	Check( v.Game.Returned.Count == 0 && v.Game.Events[^1].Contains( "exempt" ), "becoming exempt saves the job" );
	v = Open();
	v.Game.Vote( v.People[2], 1 );
	v.Game.RefuseJobChange = true;
	Wait( 60 ); v.Game.DemotionTick();
	Check( v.Game.Events[^1].Contains( "job change was refused" ) && v.Game.Events[^1].Contains( "failed" ), "a refused job change is not announced as a demotion" );
	v = Open();
	v.Game.Policy( "{\"DemoteEnabled\":false}" );
	v.Game.DemotionTick();
	Check( v.Game.Returned.Count == 0 && v.Game.Events[^1].Contains( "turned off" ), "the off switch ends a running vote" );
	Wait( 600 );
	Check( v.Game.Start( v.People[0], v.Target, "for testing" ) == DrnGovernmentRefusal.Disabled, "and stops new ones" );
	var few = City( out var three, 3 );
	three[1].Job = "drn.police";
	Check( few.Start( three[0], three[1], "for testing" ) == DrnGovernmentRefusal.TooFewPlayers, "too few players online" );

	// ---- announcements ----
	row = "announce";
	city = City( out p );
	ann = p[0]; bo = p[1];
	city.CityHead = ann.SteamId.Value;
	Check( city.Mayor( bo, DrnGovernmentAction.Announce, "hello all" ) == DrnGovernmentRefusal.NotMayor && city.Announcements.Length == 0, "only the Mayor" );
	Check( city.Mayor( ann, DrnGovernmentAction.Announce, "hi" ) == DrnGovernmentRefusal.InvalidInput, "too short" );
	Check( city.Mayor( ann, DrnGovernmentAction.Announce, "hello all" ) == Ok, "announced" );
	Check( city.Announcements is [{ Text: "hello all" }] && city.Events is ["Mayor Ann | hello all"] && city.Notices.Count == 0, "the page and one city event card get it" );
	Check( city.Mayor( ann, DrnGovernmentAction.Announce, "again" ) == DrnGovernmentRefusal.Cooldown && city.Announcements.Length == 1, "cooldown" );
	for ( var i = 0; i < 9; i++ ) { Wait( 3600 ); city.Mayor( ann, DrnGovernmentAction.Announce, "line " + i ); }
	Check( city.Announcements.Length == 8 && city.Announcements[0].Text == "line 8", "newest eight are kept" );

	// ---- emergencies ----
	row = "emergency";
	Wait( 3600 );
	Check( city.Mayor( bo, DrnGovernmentAction.DeclareEmergency, "riot", 2, 5 ) == DrnGovernmentRefusal.NotMayor, "only the Mayor" );
	Check( city.Mayor( ann, DrnGovernmentAction.DeclareEmergency, "riot", 4, 5 ) == DrnGovernmentRefusal.InvalidInput
		&& city.Mayor( ann, DrnGovernmentAction.DeclareEmergency, "riot", 2, 31 ) == DrnGovernmentRefusal.InvalidInput
		&& city.Mayor( ann, DrnGovernmentAction.DeclareEmergency, "riot", 2, 0 ) == DrnGovernmentRefusal.InvalidInput, "kind and length are bounded" );
	Check( city.Mayor( ann, DrnGovernmentAction.DeclareEmergency, "riot downtown", 2, 5 ) == Ok && city.EmergencyNow == (DrnEmergencyKind)2
		&& city.Events[^1].Contains( "declared | " ) && city.Events[^1].Contains( "declared by Mayor Ann for 5 min: riot downtown" ), "declared and announced" );
	Check( city.Mayor( ann, DrnGovernmentAction.DeclareEmergency, "more", 1, 5 ) == DrnGovernmentRefusal.AlreadyActive, "one at a time" );
	Check( city.Mayor( ann, DrnGovernmentAction.EndEmergency, target: Guid.NewGuid() ) == DrnGovernmentRefusal.InvalidInput && city.EmergencyNow != DrnEmergencyKind.None, "an old page cannot end a newer emergency" );
	Check( city.Mayor( bo, DrnGovernmentAction.EndEmergency, target: city.EmergencyId ) == DrnGovernmentRefusal.NotMayor, "only the Mayor ends it" );
	Check( city.Mayor( ann, DrnGovernmentAction.EndEmergency, target: city.EmergencyId ) == Ok && city.EmergencyNow == DrnEmergencyKind.None && city.Events[^1].StartsWith( "Emergency over | " ), "ended and announced" );
	Check( city.Mayor( ann, DrnGovernmentAction.DeclareEmergency, "again", 1, 5 ) == DrnGovernmentRefusal.Cooldown, "cooldown after an end" );
	Wait( 300 );
	Check( city.Mayor( ann, DrnGovernmentAction.DeclareEmergency, "again", 1, 5 ) == Ok, "cooldown over" );
	Wait( 299 ); city.Emergencies();
	Check( city.EmergencyNow != DrnEmergencyKind.None, "still in force one second before the end" );
	Wait( 1 ); city.Emergencies();
	Check( city.EmergencyNow == DrnEmergencyKind.None && city.Events[^1].Contains( "has ended" ), "expires" );
	Wait( 300 );
	city.Mayor( ann, DrnGovernmentAction.DeclareEmergency, "again", 1, 5 );
	city.CityHead = bo.SteamId.Value;
	city.Emergencies();
	Check( city.EmergencyNow == DrnEmergencyKind.None && city.Events[^1].Contains( "Mayor's term" ), "ends with the Mayor who declared it" );

	row = "lockdown rules";
	city = City( out p );
	ann = p[0];
	city.CityHead = ann.SteamId.Value;
	city.Policy( "{\"LockdownLocksCityDoors\":true,\"LockdownBlocksSpawning\":true}" );
	Check( !city.LockdownLocksCityDoors && !city.LockdownBlocksSpawning, "nothing without a lockdown" );
	Wait( 3600 );
	city.Mayor( ann, DrnGovernmentAction.DeclareEmergency, "lockdown now", (int)DrnEmergencyKind.Lockdown, 5 );
	Check( city.LockdownLocksCityDoors && city.LockdownBlocksSpawning, "both rules apply during it" );
	city.Policy( "{}" );
	Check( !city.LockdownLocksCityDoors && !city.LockdownBlocksSpawning, "both are off by default" );

	row = "curfew";
	city = City( out p );
	ann = p[0]; bo = p[1]; cy = p[2]; di = p[3]; ed = p[4]; flo = p[5];
	city.CityHead = ann.SteamId.Value;
	city.Policy( "{\"CurfewFine\":100,\"CurfewIntervalSeconds\":30}" );
	foreach ( var person in p ) city.Pawns[person] = new Player();
	city.Pawns[cy].Roofed = true;
	di.Police = true; ed.CityHall = true; flo.Custody = 60;
	Wait( 3600 );
	city.Mayor( ann, DrnGovernmentAction.DeclareEmergency, "curfew now", (int)DrnEmergencyKind.Curfew, 20 );
	city.Emergencies();
	Check( bo.Told is [var warning] && warning.Contains( "Get indoors within 30s" ) && bo.Bank == 1000, "outdoors: warned first, not charged" );
	Check( new[] { ann, cy, di, ed, flo }.All( c => c.Told.Count == 0 ), "Mayor, indoors, police, City Hall and detained are left alone" );
	Wait( 10 ); city.Emergencies();
	Check( bo.Bank == 1000, "no fine inside the interval" );
	Wait( 20 ); city.Emergencies();
	Check( bo.Bank == 900 && bo.Told[^1].Contains( "Curfew fine: $100" ), "fined once after the interval" );
	city.Pawns[bo].Roofed = true;
	Wait( 30 ); city.Emergencies();
	city.Pawns[bo].Roofed = false;
	Wait( 6 ); city.Emergencies();
	Check( bo.Bank == 900 && bo.Told[^1].Contains( "Get indoors within" ), "going indoors clears it: warned again before any fine" );
	city.Mayor( ann, DrnGovernmentAction.EndEmergency, target: city.EmergencyId );
	Wait( 60 ); city.Emergencies();
	Check( bo.Bank == 900, "no fines once the curfew ends" );

	Console.WriteLine( $"GovernmentHost passed {count} checks" );
} );
