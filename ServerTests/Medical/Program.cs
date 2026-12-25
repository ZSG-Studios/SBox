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
	RuleChecks.Run( Check );
	WireChecks.Run( Check );
	BookChecks.Run( Check );
	PolicyChecks.Run( Check );
	DriverChecks.Run( Check );
	RowChecks.Run( Check );
	Console.WriteLine( $"Medical passed {checks} checks" );
}

static class RuleChecks
{
	internal static void Run( Action<bool, string> check )
	{
		check( DrnMedicalRules.HealthAfter( DrnMedicalService.Heal, 40, 100, 25 ) == 65 && DrnMedicalRules.HealthAfter( DrnMedicalService.Heal, 90, 100, 25 ) == 100,
			"Heal adds its points, capped at the maximum" );
		check( DrnMedicalRules.HealthAfter( DrnMedicalService.Treat, 1, 100, 0 ) == 100 && DrnMedicalRules.HealthAfter( DrnMedicalService.Heal, 40, 100, 0 ) is null,
			"Treat restores to the maximum; Heal with no points does nothing" );
		check( DrnMedicalRules.HealthAfter( DrnMedicalService.Heal, 0.5f, 100, 25 ) is null && DrnMedicalRules.HealthAfter( DrnMedicalService.Treat, 100, 100, 0 ) is null
			&& DrnMedicalRules.HealthAfter( DrnMedicalService.Treat, 120, 100, 0 ) is null && DrnMedicalRules.HealthAfter( DrnMedicalService.Treat, float.NaN, 100, 0 ) is null
			&& DrnMedicalRules.HealthAfter( DrnMedicalService.Treat, 50, float.PositiveInfinity, 0 ) is null && DrnMedicalRules.HealthAfter( DrnMedicalService.Treat, 50, 0, 0 ) is null,
			"no care for the dead (below 1), at or above full, or non-finite health" );
		check( DrnMedicalRules.HealthAfter( DrnMedicalService.Revive, 50, 100, 25 ) is null && DrnMedicalRules.HealthAfter( DrnMedicalService.Callout, 50, 100, 25 ) is null,
			"Revive and Callout never change a living player's health" );
		check( DrnMedicalRules.ReviveHealth( 50, 100 ) == 50 && DrnMedicalRules.ReviveHealth( 0, 100 ) == 1 && DrnMedicalRules.ReviveHealth( 500, 100 ) == 100
			&& DrnMedicalRules.ReviveHealth( -5, float.NaN ) == 1 && DrnMedicalRules.ReviveHealth( 30, float.NaN ) == 30, "revive health clamps to 1..maximum" );
		check( DrnMedicalRules.InRange( 0, 0, 0, 100, 0, 0, 100 ) && !DrnMedicalRules.InRange( 0, 0, 0, 100.01f, 0, 0, 100 ) && !DrnMedicalRules.InRange( 0, 0, 0, 0, 0, 0, 0 )
			&& !DrnMedicalRules.InRange( 0, 0, 0, 0, 0, 0, -1 ), "InRange: the boundary counts; a range of 0 or less never does" );

		var m = DrnMedicalRules.UnitsPerMetre;
		var compass = new (float X, float Y, string Name)[] { (1, 0, "north"), (1, -1, "north-east"), (0, -1, "east"), (-1, -1, "south-east"),
			(-1, 0, "south"), (-1, 1, "south-west"), (0, 1, "west"), (1, 1, "north-west") };
		check( compass.All( c => DrnMedicalRules.Bearing( 0, 0, c.X * 10 * m, c.Y * 10 * m ) == c.Name ), "Bearing: +X is north, -Y is east, 8 sectors" );
		check( DrnMedicalRules.Bearing( 0, 0, 0.9f * m, 0 ) is null && DrnMedicalRules.Bearing( 0, 0, float.NaN, 0 ) is null
			&& DrnMedicalRules.Bearing( 0, 0, m, 0 ) == "north", "no bearing under 1 m or for non-finite points" );
		check( DrnMedicalRules.Directions( 0, 0, 0, 0, 0, 0 ) == "here" && DrnMedicalRules.Directions( 0, 0, 0, 5 * m, 0, 0 ) == "5 m north"
			&& DrnMedicalRules.Directions( 0, 0, 0, 0, -99.4f * m, 0 ) == "99 m east" && DrnMedicalRules.Directions( 0, 0, 0, 0, -154 * m, 0 ) == "150 m east"
			&& DrnMedicalRules.Directions( 0, 0, 0, -1236 * m, 0, 0 ) == "1240 m south" && DrnMedicalRules.Directions( 0, 0, 0, float.NaN, 0, 0 ) == "",
			"Directions: here under 1 m, whole metres under 100, then rounded to 10 m" );
		check( DrnMedicalRules.SecondsLeft( 100, 90 ) == 0 && DrnMedicalRules.SecondsLeft( 100, 130 ) == 30 && DrnMedicalRules.SecondsLeft( 0, long.MaxValue ) == int.MaxValue,
			"SecondsLeft never goes negative or overflows" );

		foreach ( var s in Enum.GetValues<DrnMedicalService>() )
			check( DrnMedicalRules.ParseService( DrnMedicalRules.ServiceId( s ) ) == s && DrnMedicalRules.ParseService( " " + DrnMedicalRules.ServiceId( s ).ToUpperInvariant() + " " ) == s,
				$"service id {DrnMedicalRules.ServiceId( s )} round-trips, any case or spacing" );
		check( DrnMedicalRules.ParseService( "treatment" ) == DrnMedicalService.Treat && DrnMedicalRules.ParseService( "call-out" ) == DrnMedicalService.Callout
			&& DrnMedicalRules.ParseService( "surgery" ) is null && DrnMedicalRules.ParseService( null ) is null && DrnMedicalRules.ServiceId( (DrnMedicalService)9 ) is null,
			"aliases treatment and call-out; unknown services are null" );
		check( DrnMedicalRules.ForLiving( DrnMedicalService.Heal ) && DrnMedicalRules.ForLiving( DrnMedicalService.Treat )
			&& !DrnMedicalRules.ForLiving( DrnMedicalService.Revive ) && !DrnMedicalRules.ForLiving( DrnMedicalService.Callout ), "Heal and Treat are for the living" );
		check( Enum.GetValues<DrnMedicalRefusal>().All( r => DrnMedicalText.Reason( r ) != "That didn't work." )
			&& Enum.GetValues<DrnMedicalRefusal>().Select( DrnMedicalText.Reason ).Distinct().Count() == Enum.GetValues<DrnMedicalRefusal>().Length,
			"every refusal has its own sentence" );
		check( Enum.GetValues<DrnEmsCallState>().All( s => DrnMedicalText.CallState( s ) != "Call" ) && Enum.GetValues<DrnMedicalService>().All( s => DrnMedicalText.Service( s ) != "Care" ),
			"every call state and service has its own label" );
	}
}

static class WireChecks
{
	internal static void Run( Action<bool, string> check )
	{
		var options = new[] { new DrnTreatmentOption( DrnMedicalService.Heal, "Heal", 50 ), new DrnTreatmentOption( DrnMedicalService.Treat, "Treatment", 120 ) };
		check( DrnMedicalWire.UnpackOptions( DrnMedicalWire.Pack( options ) ).SequenceEqual( options ), "treatment options round-trip" );
		check( DrnMedicalWire.UnpackOptions( "9\tX\t5\n1\tHeal\tabc\n1\tHeal\n2\tTreat\t-5" ) is { Count: 1 } one && one[0].Fee == 0,
			"options: unknown services, bad numbers and short rows are dropped; a negative fee reads as 0" );

		var call = new DrnEmsCall( Guid.NewGuid(), 76561198000000001, "Ana", 1.5f, -2.25f, 3, 1_700_000_000, DrnEmsCallState.Accepted, 76561198000000002, "Bo", 300, 0 );
		var calls = DrnMedicalWire.UnpackCalls( DrnMedicalWire.Pack( new[] { call } ) );
		check( calls.Count == 1 && calls[0] == call, "an EMS call round-trips (12 fields)" );
		check( DrnMedicalWire.UnpackCalls( DrnMedicalWire.Pack( Enumerable.Range( 0, 40 ).Select( _ => call with { Id = Guid.NewGuid() } ) ) ).Count == DrnMedicalRules.MaxCalls,
			"at most 32 calls are sent" );
		var tampered = DrnMedicalWire.Pack( new[] { call } );
		check( DrnMedicalWire.UnpackCalls( tampered.Replace( "\t2\t", "\t9\t" ) ).Count == 0 && DrnMedicalWire.UnpackCalls( tampered + "\textra" ).Count == 0
			&& DrnMedicalWire.UnpackCalls( tampered.Replace( "\t1.5\t", "\tNaN\t" ) ).Count == 0 && DrnMedicalWire.UnpackCalls( null ).Count == 0,
			"calls: an unknown state, an extra field, a non-finite position or nothing at all reads as no call" );
		var named = DrnMedicalWire.UnpackCalls( DrnMedicalWire.Pack( new[] { call with { PatientName = "A\tn\na", ResponderName = new string( 'x', 80 ) } } ) );
		check( named.Count == 1 && named[0].PatientName == "Ana" && named[0].ResponderName.Length == 64, "names lose tabs and line breaks and are cut to 64" );

		var offer = new DrnMedicalOffer( Guid.NewGuid(), 7, "Doc", "City Hospital", DrnMedicalService.Revive, "Revive", 400, 1_700_000_100 );
		check( DrnMedicalWire.UnpackOffer( DrnMedicalWire.Pack( offer ) ) == offer, "an offer round-trips (8 fields)" );
		check( DrnMedicalWire.UnpackOffer( DrnMedicalWire.Pack( offer ) + "\n" + DrnMedicalWire.Pack( offer ) ) is null && DrnMedicalWire.UnpackOffer( "" ) is null
			&& DrnMedicalWire.UnpackOffer( DrnMedicalWire.Pack( offer with { Service = (DrnMedicalService)0 } ) ) is null,
			"an offer must be exactly one valid row" );

		var downed = new DrnDownedState( true, 1_700_000_010, 1_700_000_300, true, DrnEmsCallState.NpcDispatched, "", 1_700_000_015, 250, false );
		check( DrnMedicalWire.UnpackDowned( DrnMedicalWire.Pack( downed ) ) == downed, "the downed state round-trips (9 fields)" );
		var notCalled = downed with { Called = false, CallState = DrnEmsCallState.Accepted, NpcEtaUnix = 0, CanCall = true };
		check( DrnMedicalWire.UnpackDowned( DrnMedicalWire.Pack( notCalled ) ) == notCalled with { CallState = DrnEmsCallState.Waiting },
			"with no call the state is sent as Waiting" );
		check( DrnMedicalWire.UnpackDowned( DrnMedicalWire.Pack( downed ).Replace( "1\t1700000010", "2\t1700000010" ) ) is null && DrnMedicalWire.UnpackDowned( "1\t2" ) is null,
			"a downed state with a bad flag or too few fields is dropped" );
	}
}

static class BookChecks
{
	const long A = 101, B = 202, C = 303;

	internal static void Run( Action<bool, string> check )
	{
		var book = new MedicalBook();
		check( book.Died( 0, "x", 0, 0, 0, 0, 0, 10, 60 ) is null && book.Died( A, "x", float.NaN, 0, 0, 0, 0, 10, 60 ) is null, "no patient without an account or a finite position" );
		var p = book.Died( A, "Ana", 1, 2, 3, float.NaN, 100, 10, 60 );
		check( p is { HoldUntil: 110, WindowEnds: 160, Yaw: 0 } && book.Holds( A, 109.9 ) && !book.Holds( A, 110 ), "a death holds the body until HoldUntil" );
		var shortWindow = new MedicalBook().Died( A, "Ana", 1, 2, 3, 0, 100, 30, 10 );
		check( shortWindow.WindowEnds == 130, "the revive window never ends before the hold" );

		check( book.Call( B, 105, 0, true, true, 20, 15, out _ ) == DrnMedicalRefusal.NoPatient && book.Call( A, 105, 0, false, false, 20, 15, out _ ) == DrnMedicalRefusal.NoResponders,
			"a call needs a patient and someone to answer (staff or the NPC crew)" );
		check( book.Call( A, 105, 5_000, true, true, 20, 15, out var call ) == DrnMedicalRefusal.None && call is { State: DrnEmsCallState.Waiting, AcceptBy: 125, NpcAt: 0, PlacedUnix: 5_000 }
			&& call.Receipt != Guid.Empty, "with staff on duty a call waits for a paramedic until AcceptBy" );
		check( book.Call( A, 106, 0, true, true, 20, 15, out _ ) == DrnMedicalRefusal.AlreadyCalled, "one call per patient" );
		check( book.Holds( A, 150 ) && !book.Holds( A, 160 ), "an open call keeps the hold until the window ends" );

		var early = book.Tick( 120, true, true, 15 );
		check( early.Escalated.Count == 0 && call.State == DrnEmsCallState.Waiting, "before AcceptBy a waiting call stays with the staff" );
		var late = book.Tick( 125, true, true, 15 );
		check( late.Escalated.SequenceEqual( new[] { call } ) && call is { State: DrnEmsCallState.NpcDispatched, NpcAt: 140 } && late.NpcDue.Count == 0,
			"past AcceptBy the NPC crew is dispatched" );
		check( book.Tick( 140, true, true, 15 ).NpcDue.SequenceEqual( new[] { call } ), "the crew is due at NpcAt" );

		check( book.Accept( Guid.NewGuid(), B, "Bo" ) == DrnMedicalRefusal.NoCall && book.Accept( call.Id, A, "Ana" ) == DrnMedicalRefusal.Self, "no unknown call and no self-rescue" );
		check( book.Accept( call.Id, B, "Bo\tB" ) == DrnMedicalRefusal.None && call is { State: DrnEmsCallState.Accepted, Responder: B, ResponderName: "BoB", NpcAt: 0 },
			"a paramedic may take a call the crew was sent to; the crew is called off" );
		check( book.Accept( call.Id, B, "Bo" ) == DrnMedicalRefusal.None && book.Accept( call.Id, C, "Cy" ) == DrnMedicalRefusal.CallTaken,
			"the same paramedic may accept again; another gets CallTaken" );
		check( book.Tick( 145, true, true, 15 ) is { Escalated.Count: 0, NpcDue.Count: 0 }, "an accepted call is never escalated" );
		var reopened = book.ResponderGone( B, 150, 20 );
		check( reopened.SequenceEqual( new[] { call } ) && call is { State: DrnEmsCallState.Waiting, Responder: 0, ResponderName: "", AcceptBy: 170 }
			&& book.ResponderGone( B, 151, 20 ).Count == 0, "a responder who leaves reopens the call with a fresh AcceptBy" );
		var expired = book.Tick( 160, true, true, 15 );
		check( expired.Expired.Count == 1 && book.Get( A ) is null && book.FindCall( call.Id ) is null && book.Call( A, 161, 0, true, true, 20, 15, out _ ) == DrnMedicalRefusal.NoPatient,
			"at the end of the window the patient and the call are gone" );

		var noStaff = new MedicalBook();
		noStaff.Died( A, "Ana", 0, 0, 0, 0, 0, 10, 300 );
		check( noStaff.Call( A, 1, 0, false, true, 20, 15, out var npcCall ) == DrnMedicalRefusal.None && npcCall is { State: DrnEmsCallState.NpcDispatched, NpcAt: 16, AcceptBy: 1 },
			"with no staff the NPC crew is sent at once" );
		var waiting = new MedicalBook();
		waiting.Died( A, "Ana", 0, 0, 0, 0, 0, 10, 300 );
		waiting.Call( A, 1, 0, true, true, 60, 15, out var staffCall );
		check( waiting.Tick( 2, false, true, 15 ).Escalated.Count == 1 && staffCall.State == DrnEmsCallState.NpcDispatched,
			"when the last paramedic goes off duty a waiting call goes to the crew" );
		var noCrew = new MedicalBook();
		noCrew.Died( A, "Ana", 0, 0, 0, 0, 0, 10, 300 );
		noCrew.Call( A, 1, 0, true, false, 60, 15, out var unanswered );
		check( noCrew.Tick( 100, false, false, 15 ).Escalated.Count == 0 && unanswered.State == DrnEmsCallState.Waiting, "with the crew off a call keeps waiting" );
		check( noCrew.Call( A, 299, 0, true, true, 1, 1, out _ ) == DrnMedicalRefusal.AlreadyCalled && noCrew.CancelCall( A ) == unanswered && noCrew.Call( A, 300, 0, true, true, 1, 1, out _ ) == DrnMedicalRefusal.Expired, "a call after the window is refused" );

		var release = new MedicalBook();
		release.Died( A, "Ana", 0, 0, 0, 0, 0, 10, 300 );
		check( release.Tick( 9, true, true, 15 ).Released.Count == 0 && release.Tick( 10, true, true, 15 ).Released.Count == 1
			&& release.Tick( 11, true, true, 15 ).Released.Count == 0 && !release.Holds( A, 11 ), "the hold ends without a call: Released once" );
		release.Died( A, "Ana", 0, 0, 0, 0, 20, 10, 300 );
		check( release.Tick( 30, true, true, 15 ).Released.Count == 1, "a new death can be released again" );
		check( release.CancelCall( A ) is null, "cancel with no call does nothing" );

		var offers = new MedicalBook();
		check( offers.Offer( A, "Doc", A, "drn.hospital", "Hospital", DrnMedicalService.Heal, 50, 0, 0, 30 ) is null
			&& offers.Offer( A, "Doc", B, "", "", DrnMedicalService.Heal, -1, 0, 0, 30 ) is null && offers.Offer( A, "Doc", B, "", "", DrnMedicalService.Heal, 5, 0, 0, 0 ) is null,
			"no offer to yourself, with a negative fee or no time" );
		var first = offers.Offer( A, "Doc", B, "drn.hospital", "Hospital", DrnMedicalService.Heal, 50, 0, 1_000, 30 );
		var firstRequest = Guid.NewGuid();
		first.Request = firstRequest;
		check( offers.OfferFor( B, 0 )?.Request == firstRequest, "the initial offer retains the staff request ID" );
		var second = offers.Offer( C, "Nurse", B, "drn.hospital", "Hospital", DrnMedicalService.Treat, 80, 1, 1_001, 30.2 );
		var secondRequest = Guid.NewGuid();
		second.Request = secondRequest;
		check( first is not null && second is { ExpiresUnix: 1_032 } && offers.OfferFor( B, 2 ) == second && offers.TakeOffer( first.Id, B, 2 ) is null,
			"a new offer to the same patient replaces the earlier one" );
		check( offers.TakeOffer( second.Id, A, 2 ) is null && offers.OfferFor( B, 2 ) == second, "only the patient may take their offer" );
		var answered = offers.TakeOffer( second.Id, B, 2 );
		check( answered == second && offers.OfferFor( B, 2 ) is null, "taking an offer removes it" );
		check( answered?.Request == secondRequest && answered.Request != firstRequest && answered.Request != answered.Id,
			"the answer retains the replacement staff request ID separately from the patient-facing offer ID" );
		var stale = offers.Offer( A, "Doc", B, "", "", DrnMedicalService.Heal, 5, 10, 0, 5 );
		check( offers.OfferFor( B, 15 ) is null && offers.TakeOffer( stale.Id, B, 15 ) is null && offers.TakeOffer( stale.Id, B, 11 ) is null,
			"an expired offer can't be taken and is removed" );
		var dropped = offers.Offer( A, "Doc", B, "", "", DrnMedicalService.Revive, 5, 20, 0, 60 );
		offers.Died( B, "Bo", 0, 0, 0, 0, 21, 10, 60 );
		check( offers.OfferFor( B, 22 ) is null, "dying drops the patient's offers" );
		offers.Offer( A, "Doc", B, "", "", DrnMedicalService.Revive, 5, 22, 0, 60 );
		check( offers.GiveUp( B ) is null && offers.Get( B ) is null && offers.OfferFor( B, 23 ) is null && offers.GiveUp( B ) is null, "giving up removes the patient and their offers" );
		offers.Died( B, "Bo", 0, 0, 0, 0, 30, 10, 60 );
		offers.Offer( A, "Doc", B, "", "", DrnMedicalService.Revive, 5, 30, 0, 60 );
		check( offers.Respawned( B ) && offers.OfferFor( B, 31 ) is null && !offers.Respawned( B ), "respawning removes the patient and their offers" );

		var state = new MedicalBook();
		check( state.StateFor( A, 0, 100, true ) == default, "no state for someone who isn't down" );
		state.Died( A, "Ana", 0, 0, 0, 0, 100.2, 10, 60 );
		var s1 = state.StateFor( A, 101, 100, true );
		var s2 = state.StateFor( A, 101.7, 100, true );
		check( s1 == s2 && s1 is { Downed: true, HoldUntilUnix: 111, WindowEndsUnix: 161, Called: false, CanCall: true, CallFee: 100 }, "state times are stable between pushes" );
		state.Call( A, 102, 0, false, true, 20, 15, out _ );
		check( state.StateFor( A, 103, 100, true ) is { Called: true, CallState: DrnEmsCallState.NpcDispatched, NpcEtaUnix: 117, CanCall: false }, "with a call open it can't be called again" );
		check( state.StateFor( A, 200, 100, true ).HoldUntilUnix == 200, "past times read as now" );
	}
}
