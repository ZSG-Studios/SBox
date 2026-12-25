using System.Text.Json;
using DarkRPNext;

// P-19 vote demotion (Voting ae09141e). The settings (GovernmentPolicy Demote*) and the status wire run as they are; the
// vote itself lives on GameManager (engine-bound), so its rules are pinned as source in order: who may start one, who
// may vote, the quorum (at least 2), expiry, cooldowns, the off switch, and ReturnToCitizen only on a pass.
static class DemotionChecks
{
	static string Source( string file ) =>
		File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "sources", file ) ).ReplaceLineEndings( "\n" );

	static string Body( string source, string signature )
	{
		var start = source.IndexOf( signature, StringComparison.Ordinal );
		if ( start < 0 ) return "";
		var end = source.IndexOf( "\n\t}", start, StringComparison.Ordinal );
		return end < 0 ? source[start..] : source[start..end];
	}

	static bool InOrder( string text, params string[] parts )
	{
		var at = 0;
		foreach ( var part in parts )
		{
			var i = text.IndexOf( part, at, StringComparison.Ordinal );
			if ( i < 0 ) return false;
			at = i + part.Length;
		}
		return true;
	}

	static bool Refused( string json )
	{
		try { GovernmentPolicy.Parse( json ); return false; }
		catch ( JsonException ) { return true; }
	}

	internal static void Run( Action<bool, string> check )
	{
		// --- settings
		var d = GovernmentPolicy.Parse( "{}" );
		check( d.DemoteEnabled && d.DemoteMinPlayers == 4 && d.DemoteSeconds == 60 && d.DemoteQuorumPercent == 40 && d.DemoteCooldownSeconds == 300
			&& d.DemoteTargetCooldownSeconds == 600, "demotion defaults: on, 4 players, 60 s, 40% quorum, 300 s starter and 600 s target cooldowns" );
		check( !GovernmentPolicy.Parse( "{\"DemoteEnabled\":false}" ).DemoteEnabled && Refused( "{\"DemoteEnabled\":0}" ), "DemoteEnabled is the off switch, true or false" );
		foreach ( var (key, min, max) in new[] { ("DemoteMinPlayers", 2, 256), ("DemoteSeconds", 20, 600), ("DemoteQuorumPercent", 1, 100),
			("DemoteCooldownSeconds", 0, 86400), ("DemoteTargetCooldownSeconds", 0, 86400) } )
			check( !Refused( $"{{\"{key}\":{min}}}" ) && !Refused( $"{{\"{key}\":{max}}}" ) && Refused( $"{{\"{key}\":{min - 1}}}" ) && Refused( $"{{\"{key}\":{max + 1}}}" )
				&& Refused( $"{{\"{key}\":2.5}}" ), $"{key} takes whole numbers {min}..{max}" );

		// --- wire
		check( (byte)DrnGovernmentAction.Demote == 16 && (byte)DrnGovernmentAction.DemoteVote == 17, "action bytes: Demote 16, DemoteVote 17" );
		check( (byte)DrnGovernmentRefusal.AlreadyVoted == 22 && (byte)DrnGovernmentRefusal.NoJob == 23 && (byte)DrnGovernmentRefusal.Exempt == 24
			&& (byte)DrnGovernmentRefusal.TooFewPlayers == 25, "refusal bytes 22..25" );
		foreach ( var r in new[] { DrnGovernmentRefusal.AlreadyVoted, DrnGovernmentRefusal.NoJob, DrnGovernmentRefusal.Exempt, DrnGovernmentRefusal.TooFewPlayers } )
			check( DrnGovernmentText.Reason( r ) is { Length: > 0 } text && text != "Refused.", $"{r} has its own English reason" );
		var status = new DrnGovernmentStatus( 1, "Mayor", 0, DrnEmergencyKind.None, "", 0, 0, "", false, false, false, 10, 2000,
			Array.Empty<DrnPermitRow>(), Array.Empty<DrnCityAnnouncement>() );
		check( DrnGovernmentWire.UnpackStatus( DrnGovernmentWire.Pack( status ) ) is { Demotion: null }, "no vote running: Demotion is null" );
		foreach ( var mine in new[] { -1, 0, 1, 2 } )
		{
			var vote = new DrnDemotionVote( 76561198000000009, "Bob", "Police Officer", "abusing arrests", "Ann", 42, 3, 1, 4, mine );
			var back = DrnGovernmentWire.UnpackStatus( DrnGovernmentWire.Pack( status with { Demotion = vote } ) );
			check( back?.Demotion == vote, $"the running vote round-trips (MyVote {mine})" );
		}
		var dirty = DrnGovernmentWire.UnpackStatus( DrnGovernmentWire.Pack( status with { Demotion = new DrnDemotionVote( 9, "B\tob", "J\nob", "r\fx", "A\ra", 1, 0, 0, 2, -1 ) } ) );
		check( dirty?.Demotion is { TargetName: "Bob", Job: "Job", Reason: "rx", StartedBy: "Aa" }, "vote names and reason are cleaned on the wire" );
		check( DrnGovernmentWire.UnpackStatus( DrnGovernmentWire.Pack( status with { Demotion = new DrnDemotionVote( 9, "B", "J", "R", "A", 1, 0, 0, 2, 7 ) } ) )?.Demotion?.MyVote == 2
			&& DrnGovernmentWire.UnpackStatus( DrnGovernmentWire.Pack( status with { Demotion = new DrnDemotionVote( 9, "B", "J", "R", "A", 1, 0, 0, 2, -5 ) } ) )?.Demotion?.MyVote == -1,
			"MyVote is clamped to -1..2 on arrival" );
		var withVote = DrnGovernmentWire.Pack( status with { Demotion = new DrnDemotionVote( 9, "B", "J", "R", "A", 1, 0, 0, 2, 1 ) } );
		var cut = withVote.LastIndexOf( '\f' );
		check( DrnGovernmentWire.UnpackStatus( withVote[..cut] + "\f9\tB\tJ\tR\tA\t1\t0\t0\t2" ) is null
			&& DrnGovernmentWire.UnpackStatus( withVote[..cut] + "\f9\tB\tJ\tR\tA\t1\t0\t0\t2\t1\tx" ) is null, "a demotion row with other than 10 fields reads as null" );
		check( DrnGovernmentWire.UnpackStatus( withVote + "\f" ) is null && DrnGovernmentWire.UnpackStatus( withVote[..cut] ) is null, "four or six sections read as null" );
		check( new DrnGovernmentStatus( 1, "M", 0, DrnEmergencyKind.None, "", 0, 0, "", false, false, false, 1, 2, Array.Empty<DrnPermitRow>(), Array.Empty<DrnCityAnnouncement>(),
			Array.Empty<DrnWarrantRow>() ).Demotion is null, "older 15- and 16-argument callers still compile; no vote by default" );

		// --- host: dispatch and tick
		var gov = Source( "GameManager.Government.Server.cs" );
		check( gov.Contains( "case DrnGovernmentAction.Demote:\n\t\t\t\treturn StartDemotion( caller, target, text, now, out message );" )
			&& gov.Contains( "case DrnGovernmentAction.DemoteVote:\n\t\t\t\treturn CastDemotionBallot( caller, number, out message );" ),
			"dispatch: Demote and DemoteVote act for the caller (from the request), never a named voter" );
		check( InOrder( Body( gov, "private void HandleGovernmentAction(" ), "!ProfileReady( caller ) || !caller.IsActive ) return;",
			"if ( target is not null && !ProfileReady( target ) ) target = null;", "RunGovernmentAction( caller, kind, target," ),
			"dispatch: a ready caller; a target who isn't ready counts as offline" );
		check( Body( gov, "internal void AdvanceGovernment(" ).Contains( "AdvanceDemotion( now );" ), "government tick advances the vote" );
		check( Body( gov, "private DrnGovernmentStatus BuildGovernmentStatus( Connection caller )" )
			.Contains( "WarrantRows(), DemotionFor( caller ), e?.Id ?? Guid.Empty );" ), "status includes the reader's MyVote before EmergencyId" );
		check( InOrder( Body( gov, "private void SendGovernmentStatus(" ), "BuildGovernmentStatus( caller )", "Rpc.FilterInclude( caller )", "ReceiveGovernmentStatus( caller.Id," )
			&& InOrder( Body( gov, "private void PushGovernmentStatus(" ), "BuildGovernmentStatus( target )", "Rpc.FilterInclude( target )", "ReceiveGovernmentStatus( target.Id," )
			&& Body( gov, "private void PushGovernmentStatusToAll(" ).Contains( "foreach ( var citizen in CitizensOnline() ) PushGovernmentStatus( citizen );" ),
			"requested and pushed statuses are built and delivered separately for each reader" );

		var src = Source( "GameManager.Demotion.Server.cs" );
		check( src.StartsWith( "#if SERVER" ), "demotion host code is server-build only" );
		check( src.Contains( "Rp.Server.HasStaffCapability( target, \"drn.admin.view\" ) || Rp.CityOffice.IsMayor( target );" ), "exempt: staff and the Mayor" );
		check( src.Contains( "Math.Max( 2, (int)Math.Ceiling( eligible * governmentConfig.Current.DemoteQuorumPercent / 100.0 ) );" ),
			"quorum: DemoteQuorumPercent of eligible voters, rounded up, never fewer than 2" );

		var start = Body( src, "private DrnGovernmentRefusal StartDemotion(" );
		check( InOrder( start, "if ( !rules.DemoteEnabled ) return DrnGovernmentRefusal.Disabled;", "if ( target is null ) return DrnGovernmentRefusal.NotOnline;",
			"if ( target == caller ) return DrnGovernmentRefusal.Self;", "if ( !PolicyValidation.Plain( reason, 5, 120 ) ) return DrnGovernmentRefusal.InvalidInput;",
			"if ( demotion is not null ) return DrnGovernmentRefusal.Busy;", "if ( CustodySecondsLeft( caller.SteamId.Value ) > 0 ) return DrnGovernmentRefusal.InCustody;",
			"if ( people.Length < rules.DemoteMinPlayers ) return DrnGovernmentRefusal.TooFewPlayers;", "if ( DemotionExempt( target ) ) return DrnGovernmentRefusal.Exempt;",
			"if ( job is null or \"drn.citizen\" ) return DrnGovernmentRefusal.NoJob;",
			"now - last < rules.DemoteCooldownSeconds ) return DrnGovernmentRefusal.Cooldown;", "now - faced < rules.DemoteTargetCooldownSeconds ) return DrnGovernmentRefusal.Cooldown;",
			"demoteStartedBy[starter] = now;", "demoteTargetedAt[account] = now;", "demotion = new DemotionVote" ),
			"start: off switch, online target, not yourself, a 5-120 reason, one vote at a time, not in custody, enough players, not exempt, holds a job, both cooldowns; cooldowns set only when it starts" );
		check( InOrder( start, "EndsAt = now + rules.DemoteSeconds, Eligible = people.Count( p => p.SteamId.Value != account ),", "demotion.Ballots[starter] = true;",
			"AuditGovernment(", "PushGovernmentStatusToAll();" ), "start: expires after DemoteSeconds; everyone online but the target is eligible; the starter's yes counts; audited" );

		var ballot = Body( src, "private DrnGovernmentRefusal CastDemotionBallot(" );
		check( InOrder( ballot, "if ( demotion is not { } d ) return DrnGovernmentRefusal.NotActive;", "if ( choice is not (0 or 1) ) return DrnGovernmentRefusal.InvalidInput;",
			"if ( account == d.Target ) return DrnGovernmentRefusal.Self;", "if ( d.Ballots.ContainsKey( account ) ) return DrnGovernmentRefusal.AlreadyVoted;",
			"d.Ballots[account] = choice == 1;" ), "ballot: a running vote, yes or no only, never the target, one final ballot each" );
		check( !ballot.Contains( "Ballots.Remove" ) && !src.Contains( "Ballots.Remove" ), "ballot: a ballot is never taken back or changed" );

		var advance = Body( src, "private void AdvanceDemotion(" );
		check( InOrder( advance, "if ( target is null ) { EndDemotion( d, null, \"the player left the city\" ); return; }",
			"if ( CurrentJobId( target ) is null or \"drn.citizen\" ) { EndDemotion( d, null,",
			"if ( !governmentConfig.Current.DemoteEnabled ) { EndDemotion( d, null, \"demotion votes were turned off\" ); return; }",
			"if ( now < d.EndsAt && d.Ballots.Count < d.Eligible ) return;",
			"if ( d.Ballots.Count < needed ) { EndDemotion( d, null,", "if ( yes <= no ) { EndDemotion( d, null,",
			"if ( DemotionExempt( target ) ) { EndDemotion( d, null,", "var done = ReturnToCitizen( target,", "EndDemotion( d, done ? target : null," ),
			"close: target gone, already Citizen or switched off ends it; waits for expiry or every eligible ballot; quorum, then yes beats no, then still not exempt, then ReturnToCitizen" );
		check( System.Text.RegularExpressions.Regex.Matches( src, @"ReturnToCitizen\(" ).Count == 1, "ReturnToCitizen is called in exactly one place (a passed vote)" );
		var end = Body( src, "private void EndDemotion(" );
		check( InOrder( end, "if ( !ReferenceEquals( demotion, d ) ) return;", "demotion = null;", "AuditGovernment(", "CivicEvent(", "PushGovernmentStatusToAll();" ),
			"end: once per vote, cleared, audited, posted as a city event" );
		check( InOrder( Body( src, "private DrnDemotionVote? DemotionFor( Connection reader )" ), "var account = reader?.SteamId.Value ?? 0;", "var mine = account == d.Target ? 2 : d.Ballots.TryGetValue( account, out var yes ) ? (yes ? 1 : 0) : -1;", "DemotionNeeded( d.Eligible ), mine );" ),
			"status: the target sees 2 (can't vote), others their own ballot or -1" );
	}
}
