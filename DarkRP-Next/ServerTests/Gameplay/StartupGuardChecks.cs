// Source pins for host-only pieces this suite cannot run (they need the scene, sessions or the property lookup).
internal static class StartupGuardChecks
{
	static bool InOrder( string text, params string[] parts )
	{
		var at = 0;
		foreach ( var part in parts )
		{
			var next = text.IndexOf( part, at, StringComparison.Ordinal );
			if ( next < 0 ) return false;
			at = next + part.Length;
		}
		return true;
	}

	internal static void Run( Action<bool,string> check, Func<string,string> source )
	{
		// H1-09 (Server 6de4af61): the save-format guard runs before the scene loads, once, on the dedicated host only.
		var startup = source( "DataFormatStartup.Server" );
		check( startup.Contains( "ISceneStartup" ) && InOrder( startup, "void ISceneStartup.OnHostPreInitialize( SceneFile scene )",
				"if ( !Application.IsDedicatedServer || checkedOnce ) return;", "checkedOnce = true;", "DataFormatGuard.EnsureCurrent(",
				"catch ( Exception e )", "ok = false;", "if ( ok ) return;", "DrnWriterLock.Block(", "Game.Close();" ),
			"H1-09: the format guard runs once before the scene on a dedicated host; a refusal or exception blocks writes, then closes" );

		// The activity log holds private messages: the pre-upgrade backup, which is never deleted, leaves it out.
		var guard = source( "DataFormatGuard.Server" );
		check( guard.Contains( "const string LogRoot = \"drn_logs\";" ) && guard.Contains( "path is BackupRoot or LogRoot ) continue;" ),
			"the pre-upgrade backup skips the activity log" );

		// H1-08 (a67121c0): every durable writer asks the lock; the verifier tick renews it.
		var revisions = source( "DrnRevisionStore.Server" );
		check( InOrder( revisions, "current != expected ) return false;", "if ( !DrnWriterLock.TryHold( out _ ) ) return false;", "var next = current + 1;" ),
			"H1-08: a revision commit asks the writer lock before it writes" );
		var verifier = source( "GameManager.JournalVerifier.Server" );
		check( InOrder( verifier, "partial void AdvanceJournalVerifier()", "if ( !Application.IsDedicatedServer || !Networking.IsHost || profiles is null ) return;",
				"DrnWriterLock.Advance();" ),
			"H1-08: the journal verifier tick renews the writer claim on the dedicated host" );

		// P-07 (657cab35, 9b07f472): job-gated doors. Configuration pins the file and JobDoorAllows; this is the door-side gate.
		var doors = source( "DrnJobDoors" );
		check( InOrder( doors, "internal static bool Allows( Scene scene, Connection caller, GameObject door, out string refusal )",
				"if ( !scene.IsValid() || scene.IsEditor || !Networking.IsHost || !door.IsValid() ) return true;", "#if SERVER",
				"if ( !Application.IsDedicatedServer || GameManager.Current is not { } manager ) return true;",
				"if ( manager.JobDoorAllows( caller, doorKey, groupId ) ) return true;", "refusal = Refusal;", "return false;", "#else", "return true;" ),
			"P-07: DrnJobDoors.Allows gates only on the dedicated host and refuses with its sentence when JobDoorAllows says no" );

		// U4-03 (dc088f89): job notice hooks fire after the committed change.
		var citizen = source( "GameManager.ReturnToCitizen.Server" );
		check( InOrder( citizen, "CommittedJobSwitch( profile.Account, previous, \"drn.citizen\" );", "JobReturnedToCitizen( owner, previous, reason );" )
				&& citizen.Contains( "partial void JobReturnedToCitizen( Connection owner, string previousJobId, string reason );" ),
			"U4-03: JobReturnedToCitizen fires after the committed switch to Citizen" );
		var agenda = source( "GameManager.Agenda.Server" );
		check( InOrder( agenda, "if ( !agendaApprovals.TryReload(", "Log.Warning( error );", "else", "Log.Info( \"Job agenda approvals loaded.\" );", "JobAgendasApproved( agendas );" ),
			"U4-03: JobAgendasApproved fires only after a successful agenda reload" );
	}
}
