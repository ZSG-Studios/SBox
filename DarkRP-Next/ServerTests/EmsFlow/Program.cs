// B-23 on the host: calling EMS, a paramedic answering, the NPC crew, who pays whom, and what each player is told.
return GuardedRunner.Run( () =>
{
	var count = 0;
	void Check( bool pass, string label ) { if ( !pass ) throw new Exception( label ); count++; }
	const DrnMedicalRefusal Ok = DrnMedicalRefusal.None;
	var m = DrnMedicalRules.UnitsPerMetre;
	long account = 100;

	(GameManager, Ems, Connection) City()
	{
		Connection.All.Clear();
		var game = new GameManager();
		var ems = new Ems();
		var patient = game.Join( ++account, "Ann" );
		game.Die( patient, new Vector3( 20 * m, 0, 0 ), ems.Tuning );
		return (game, ems, patient);
	}
	MedicalCall Only( GameManager g ) => g.Book.Calls.Single();

	// ---- nobody on duty: the NPC crew
	var (game, ems, ann) = City();
	var (refusal, detail) = game.Call( ems, ann );
	Check( refusal == Ok && Only( game ).State == DrnEmsCallState.NpcDispatched && detail.Contains( $"about {ems.Tuning.NpcResponseSeconds} s" ) && detail.Contains( "$250" ) && ems.Paid.Count == 0,
		"a downed player calls; the NPC crew is sent with its time and fee, nothing charged yet" );
	var call = Only( game );
	Check( game.Book.Tick( call.NpcAt - 1, false, true, ems.Tuning.NpcResponseSeconds ).NpcDue.Count == 0, "the crew is not there before its time" );
	Check( game.Book.Tick( call.NpcAt, false, true, ems.Tuning.NpcResponseSeconds ).NpcDue.Single().Id == call.Id, "then it is" );
	game.NpcArrives( ems, call, call.NpcAt );
	Check( ems.Paid.Single() == (ems.Tuning.EmsBusiness, null, ann, 250) && game.Revived.Single() == ann && game.Crews == 1,
		"the crew revives; the patient pays EMS with no paramedic to take a cut" );
	game.NpcArrives( ems, call, call.NpcAt + 1 );
	Check( ems.Paid.Count == 1, "charged once" );

	(game, ems, ann) = City();
	game.Call( ems, ann );
	ems.PayResult = DrnMedicalRefusal.Unavailable;
	call = Only( game );
	var at = call.NpcAt;
	game.NpcArrives( ems, call, at );
	Check( call.NpcAt == at + 5 && game.Revived.Count == 0 && game.Book.Calls.Any(), "money unavailable: the crew tries again shortly" );
	ems.PayResult = DrnMedicalRefusal.NotEnoughMoney;
	game.NpcArrives( ems, call, call.NpcAt );
	Check( game.Revived.Count == 0 && ems.Paid.Count == 0 && !game.Book.Calls.Any() && game.Told( ann ).Any( t => t.Contains( "couldn't revive you" ) ),
		"no money: no revive, and the patient is told why" );

	// ---- a paramedic on duty
	(game, ems, ann) = City();
	var medic = game.Join( ++account, "Pat", new Vector3( 0, 0, 0 ) );
	var idle = game.Join( ++account, "Ivy", new Vector3( 0, 0, 0 ) );
	ems.Duty.Add( medic );
	(refusal, detail) = game.Call( ems, ann );
	call = Only( game );
	Check( refusal == Ok && call.State == DrnEmsCallState.Waiting && detail.Contains( "A paramedic will answer" ), "with staff on duty the call waits for one" );
	Check( game.Told( medic ).Any( t => t.Contains( "EMS call: Ann, 20 m" ) ) && !game.Told( idle ).Any(), "only paramedics are told, with distance and bearing" );
	Check( game.Accept( ems, idle, call.Id ).Item1 == DrnMedicalRefusal.NotStaff, "only staff accept" );
	(refusal, detail) = game.Accept( ems, medic, call.Id );
	Check( refusal == Ok && detail.Contains( "20 m" ) && game.Told( ann ).Any( t => t.Contains( "Pat is on the way" ) ), "accept gives directions and tells the patient" );
	Check( game.Revive( ems, medic, call.Id ).Item1 == DrnMedicalRefusal.TooFar && ems.Paid.Count == 0, "revive only at the body" );
	game.Stand( medic, new Vector3( 20 * m, 0, 0 ) );
	Check( game.Revive( ems, medic, call.Id ).Item1 == Ok && ems.Paid.Single() == (ems.Tuning.EmsBusiness, medic, ann, 250) && game.Revived.Single() == ann && game.Crews == 0,
		"the paramedic revives; the patient pays with the paramedic as performer (so takes the cut)" );
	game.Revive( ems, medic, call.Id );
	Check( ems.Paid.Count == 1, "not charged twice" );

	// ---- a bystander calls from the menu
	(game, ems, ann) = City();
	var bo = game.Join( ++account, "Bo", new Vector3( 20 * m + 10, 0, 0 ) );
	var far = game.Join( ++account, "Fay", new Vector3( 9000 * m, 0, 0 ) );
	Check( game.Call( ems, far ).Item1 == DrnMedicalRefusal.NoPatient, "too far to call for anyone" );
	(refusal, detail) = game.Call( ems, bo );
	Check( refusal == Ok && detail.Contains( "for Ann" ) && Only( game ).Patient == ann.SteamId.Value && game.Told( ann ).Any( t => t.Contains( "Bo called EMS for you" ) ),
		"a living player nearby calls for the downed one" );
	Check( game.Cancel( ann ).Item1 == Ok && !game.Book.Calls.Any() && game.Cancel( ann ).Item1 == DrnMedicalRefusal.NoCall, "the patient cancels" );

	// ---- refusals
	(game, ems, ann) = City();
	ems.Staff = DrnBusinessStaffing.Closed;
	Check( game.Call( ems, ann ).Item1 == DrnMedicalRefusal.Closed, "a closed EMS takes no call" );
	ems.Staff = DrnBusinessStaffing.Npc;
	ems.MoneyReady = false;
	Check( game.Call( ems, ann ).Item1 == DrnMedicalRefusal.Unavailable && !game.Book.Calls.Any(), "no money journal, no call" );

	Console.WriteLine( $"EmsFlow passed {count} checks" );
} );
