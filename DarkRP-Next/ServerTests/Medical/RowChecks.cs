using DarkRPNext;

// Status rows proved by the medical rules and, where the call needs the engine, by reading the host code.
static class RowChecks
{
	internal static void Run( Action<bool, string> check )
	{
		string Read( string name ) => File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "sources", name ) ).ReplaceLineEndings( "\n" );
		var policy = MedicalPolicy.Parse( "{}" );

		// B-23: paramedics get AcceptSeconds; unanswered, or with none on duty, the NPC crew takes NpcResponseSeconds.
		var book = new MedicalBook();
		book.Died( 1, "Ann", 0, 0, 0, 0, 100, policy.HoldSeconds, policy.ReviveWindowSeconds );
		var called = book.Call( 1, 100, 1000, true, true, policy.AcceptSeconds, policy.NpcResponseSeconds, out var call );
		var early = book.Tick( 100 + policy.AcceptSeconds - 1, true, true, policy.NpcResponseSeconds );
		var late = book.Tick( 100 + policy.AcceptSeconds, true, true, policy.NpcResponseSeconds );
		var due = book.Tick( 100 + policy.AcceptSeconds + policy.NpcResponseSeconds, true, true, policy.NpcResponseSeconds );
		check( called == DrnMedicalRefusal.None && early.Escalated.Count == 0 && early.NpcDue.Count == 0
			&& late.Escalated is [var escalated] && escalated.Id == call.Id && late.NpcDue.Count == 0 && due.NpcDue is [var arrived] && arrived.Id == call.Id,
			"B-23 an unanswered call waits for a paramedic, then the NPC crew arrives after its own delay" );
		book.Died( 2, "Bo", 0, 0, 0, 0, 500, policy.HoldSeconds, policy.ReviveWindowSeconds );
		book.Call( 2, 500, 1400, false, true, policy.AcceptSeconds, policy.NpcResponseSeconds, out var unstaffed );
		check( unstaffed.State == DrnEmsCallState.NpcDispatched && unstaffed.NpcAt == 500 + policy.NpcResponseSeconds && policy.NpcResponseSeconds > policy.AcceptSeconds,
			"B-23 with nobody on duty the crew is sent at once and is slower than a paramedic's answer window" );
		var m = DrnMedicalRules.UnitsPerMetre;
		check( DrnMedicalRules.Directions( 0, 0, 0, 20 * m, 0, 0 ) == "20 m north" && DrnMedicalRules.Directions( 0, 0, 0, 0, -250 * m, 0 ) == "250 m east",
			"B-23 directions give a distance and a bearing" );
		var flow = Read( "GameManager.Medical.Flow.cs" );
		check( flow.Contains( "// Alive: call for a downed player near you (the menu's Call EMS)." ) && flow.Contains( "tuning.WitnessCallRange <= 0" )
			&& flow.Contains( "DrnMedicalRules.Directions( rp.WorldPosition.x" ) && Read( "MedicalBackend.Server.cs" ).Contains( "Businesses.PayService( business, performer, patient, fee, receipt )" ),
			"B-23 a bystander can call, paramedics are told where, and the fee is paid through Business" );

		// P-23: medical switched off refuses before anything moves, and the module holds no profile of its own to lose.
		var off = flow[flow.IndexOf( "private void MedicalHandle(", StringComparison.Ordinal )..flow.IndexOf( "result = action switch", StringComparison.Ordinal )];
		var gate = off.IndexOf( "if ( !tuning.Enabled ) { MedicalReply( caller, request, action, DrnMedicalRefusal.Disabled ); return; }", StringComparison.Ordinal );
		check( !MedicalPolicy.Parse( "{\"Enabled\":false}" ).Enabled && gate > 0 && gate < off.IndexOf( "backend.PlayerReady( caller )", StringComparison.Ordinal )
			&& flow.Contains( "if ( MedicalHost is not { } backend || !backend.Tuning.Enabled ) return;" ),
			"P-23 with medical off every request is refused first and a death takes no patient" );
		var host = flow + Read( "MedicalBackend.Server.cs" );
		check( !new[] { "IProfileStore", "ProfileStore", "ProfileJournal", "profiles.", "TryDebit", "TryCredit" }.Any( host.Contains ),
			"P-23 medical never writes a profile itself; fees go through Business" );
	}
}
