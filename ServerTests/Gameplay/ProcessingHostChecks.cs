// P-11 processing host rules (Server v2 590b6623), Modules/Production/Server/GameManager.Processing.Server.cs.
// The host code needs the scene, pawns and sessions, so it is pinned as source. ProcessingChecks runs the journal row and
// the session adapter underneath it for real.
internal static class ProcessingHostChecks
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

	static int Count( string text, string part )
	{
		var n = 0;
		for ( var at = text.IndexOf( part, StringComparison.Ordinal ); at >= 0; at = text.IndexOf( part, at + part.Length, StringComparison.Ordinal ) ) n++;
		return n;
	}

	internal static void Run( Action<bool, string> check, Func<string, string> source )
	{
		var host = source( "GameManager.Processing.Server" );
		var hooks = source( "GameManager.SandboxHooks.Server" );

		check( host.Contains( "private const float ProcessReach = 150f, ProcessLeash = 250f;" ),
			"P-11: a start must be within 150 units of the station and the player may wander 250 while it runs" );

		check( InOrder( host, "private bool BeginProcessRequest(",
				"if ( !Application.IsDedicatedServer || !Networking.IsHost || !OwnsActiveScene() || caller is null || !ProfileReady( caller )",
				"if ( processNext.TryGetValue( caller.Id, out var next ) && now < next ) { refusal = DrnProcessRefusal.Busy; return false; }",
				"if ( !RpConfig.EnsureLoaded() || !ProcessingOn( RpConfig.Current ) ) { refusal = DrnProcessRefusal.Disabled; return false; }",
				"pawn = LivePawn( caller );" ),
			"P-11: processing requests run only on the dedicated host with a ready profile, paced, and refused when processing is off" );

		// Start: one process per player, the right station within reach, free (unequipped) units only, then one journal row.
		check( InOrder( host, "private void HandleProcessStart(",
				"if ( processJobs.ContainsKey( caller.Id ) || before.Processes.Count > 0 ) { Refuse( DrnProcessRefusal.Busy ); return; }",
				"var recipe = FindRecipe( recipeId );",
				"|| !(pawn.WorldPosition.Distance( station.WorldPosition ) <= ProcessReach) ) { Refuse( DrnProcessRefusal.WrongStation ); return; }",
				"if ( before.Inventory.GetValueOrDefault( product ) - EquippedUnits( caller, product ) < need ) { Refuse( DrnProcessRefusal.MissingInputs ); return; }",
				"if ( !DrnInventoryRoom.Fits( left, RpConfig.Current, recipe.Output, recipe.OutputQuantity ) ) { Refuse( DrnProcessRefusal.InventoryFull ); return; }",
				"var process = ProfileJournal.ProcessIdentity( $\"process/{before.Account:X16}/{request:N}\" );",
				"sequence = processing.TryStartProcess( caller.Id, before, inputs,",
				"ProfileJournal.ProcessIdentity( $\"process-start/{process:N}\" ), process );",
				"processJobs[caller.Id] = new(" ),
			"P-11: a start is refused while the player has any process open (running or not), off the station or out of reach, "
			+ "or without enough free units or room for the output; ids derive from the request so a retry never takes twice" );
		check( InOrder( host, "private void HandleProcessStart(", "catch ( Exception )", "Process start {process:N} interrupted. Profile recovery required.", "ProfileUnavailable( caller );", "return;",
				"if ( sequence <= 0 ) { Refuse( DrnProcessRefusal.MissingInputs ); return; }" ),
			"P-11: an interrupted start makes the profile unavailable (the next ready session refunds), and a refused row reports MissingInputs" );

		// The tick: gone owner leaves the process open; death, station gone or wandering off refunds; due and near finishes.
		check( InOrder( hooks, "AdvanceProcessing();" ) && hooks.Contains( "partial void AdvanceProcessing();" ),
			"P-11: the host tick advances processing" );
		check( InOrder( host, "partial void AdvanceProcessing()",
				"if ( !Application.IsDedicatedServer || !Networking.IsHost ) return;",
				"if ( owner is null || !owner.IsActive || !ProfileReady( owner ) || Accounts.Get( id )?.Account != job.Account )",
				"processJobs.Remove( id );", "continue;",
				"if ( pawn is null || !job.Station.IsValid() || !(pawn.WorldPosition.Distance( job.Station.WorldPosition ) <= ProcessLeash) )",
				"SettleProcess( owner, job, false, DrnProcessRefusal.Interrupted );",
				"else if ( now >= job.Due )", "SettleProcess( owner, job, true, DrnProcessRefusal.None );" ),
			"P-11: a player who left keeps the process open; death, the station gone or beyond 250 refunds; due and within 250 finishes" );
		check( InOrder( host, "// Recovery:", "processRecoveryNext = Time.NowDouble + 1;",
				"if ( owner is null || !owner.IsActive || !ProfileReady( owner ) ) continue;",
				"if ( processJobs.TryGetValue( id, out var running ) && running.Process == process ) continue;",
				"DrnProcessRefusal.Recovered );" ),
			"P-11: an open process with no running job (restart or rejoin) is refunded on the owner's next ready session" );

		// Settle: at most once. The job leaves first, an already-closed process is skipped, and finish and refund share one receipt.
		check( InOrder( host, "private void SettleProcess(",
				"if ( processJobs.TryGetValue( owner.Id, out var running ) && running.Process == job.Process ) processJobs.Remove( owner.Id );",
				"|| !before.Processes.ContainsKey( job.Process ) ) return;",
				"processing.TrySettleProcess( owner.Id, before, job.Process, finish, ProcessClock(),",
				"ProfileJournal.ProcessIdentity( $\"process-settle/{job.Process:N}\" ) );" )
			&& Count( host, "processing.TrySettleProcess(" ) == 1,
			"P-11: a process settles at most once (one settle path, a receipt from the process id, closed processes skipped)" );
		check( InOrder( host, "private void SettleProcess(", "if ( sequence <= 0 )", "retrying.", "return;" ),
			"P-11: a settle the storage refused stays open for recovery to retry" );

		// Opening a station (fcef4b0b, replacing the df33bd9d list request): read-only and paced on its own, so a start right after it is not Busy.
		check( InOrder( host, "private void HandleProcessStation(",
				"if ( !Application.IsDedicatedServer || !Networking.IsHost || !OwnsActiveScene() || !ProfileReady( caller ) )",
				"if ( processOpenNext.TryGetValue( caller.Id, out var next ) && now < next ) { Answer( DrnProcessRefusal.Busy,",
				"processOpenNext[caller.Id] = now + 0.25;",
				"if ( !RpConfig.EnsureLoaded() || !ProcessingOn( RpConfig.Current ) ) { Answer( DrnProcessRefusal.Disabled,",
				"if ( kind is null || pawn is null || !(pawn.WorldPosition.Distance( station.WorldPosition ) <= ProcessReach) )",
				"Answer( DrnProcessRefusal.WrongStation,",
				"x is not null && ValidRecipe( x ) && string.Equals( x.Station, kind.Kind, StringComparison.Ordinal )",
				"var running = processJobs.TryGetValue( caller.Id, out var job ) ? job : null;" )
			&& !host.Substring( host.IndexOf( "private void HandleProcessStation(", StringComparison.Ordinal ) ).Split( "private void HandleProcessCancel(" )[0].Contains( "processNext" ),
			"P-11: opening a station is host only, paced on its own slot (never the start slot), off when processing is off, within reach, "
			+ "and lists only valid recipes of that station's kind plus the running process" );
		var shared = source( "GameManager.Processing" );
		check( InOrder( shared, "internal const int ProcessRecipeListMax = 64;", "internal static string EncodeRecipes(",
				".Take( ProcessRecipeListMax )", "internal static IReadOnlyList<DrnRecipe> DecodeRecipes( string json )",
				"if ( string.IsNullOrEmpty( json ) || json.Length > 65536 ) return [];", ".Take( ProcessRecipeListMax )", "catch ( JsonException ) { return []; }" ),
			"P-11: a station's recipe list is JSON capped at 64 both ways; the client drops an oversized or broken list" );

		check( InOrder( host, "private void HandleProcessCancel(", "DrnProcessRefusal.NotRunning",
				"SettleProcess( caller, job, false, DrnProcessRefusal.Cancelled );" ),
			"P-11: cancel refunds the running process, and with none running it is refused as NotRunning" );
	}
}
