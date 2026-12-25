using System.Text.RegularExpressions;
using DarkRPNext;
using DarkRPNext.Api;

// Custody behaviour (arrest, release, expiry, recovery) on the real CustodyLedger, CustodyRecovery and CustodyTransitions
// with a scripted clock; the GameManager entry points that drive them (TryDetainPlayer, TryReleasePlayer,
// AdvanceCustodyHold, TryReleaseCustody) need the engine and are pinned as source.
static class CustodyChecks
{
	const long A = 76561198000000001, B = 76561198000000002;

	static string Source( string file ) =>
		File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "sources", file ) ).ReplaceLineEndings( "\n" );

	static string Body( string text, string signature )
	{
		var start = text.IndexOf( signature, StringComparison.Ordinal );
		if ( start < 0 ) return "";
		var end = text.IndexOf( "\n\t}", start, StringComparison.Ordinal );
		return end < 0 ? text[start..] : text[start..end];
	}

	static bool InOrder( string text, params string[] steps )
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

	static (Scene Scene, CustodyTransitions State) Fresh()
	{
		var scene = new Scene();
		Game.ActiveScene = scene;
		Game.IsOnMenu = false;
		Application.IsDedicatedServer = true;
		Networking.IsHost = true;
		CustodyEvents.Published.Clear();
		CustodyEvents.Observer = null;
		Log.Warnings.Clear();
		return (scene, new CustodyTransitions( scene ));
	}

	static bool Detain( CustodyTransitions s, long account, int seconds, double now, out CustodyTimer timer )
	{
		timer = default;
		return s.TryAdvance( now, out _ ) && s.TryCommitDetention( account, seconds, now, out timer );
	}

	internal static void Run( Action<bool, string> check )
	{
		Ledger( check );
		Transitions( check );
		Host( check );
	}

	static void Ledger( Action<bool, string> check )
	{
		var l = new CustodyLedger();
		check( l.TryDetain( A, 60, 100, out var t ) && t.ExpiresAt == 160 && t.Token != Guid.Empty && l.Count == 1, "ledger: a detention runs from now for its seconds" );
		check( !l.TryDetain( A, 60, 100, out _ ) && !l.TryDetain( B, 0, 100, out _ ) && !l.TryDetain( B, 901, 100, out _ ) && !l.TryDetain( 0, 60, 100, out _ )
			&& !l.TryDetain( -5, 60, 100, out _ ) && l.Count == 1, "ledger: one timer per account, 1-900 seconds, real accounts only" );
		check( !l.TryAdvance( 99 ) && !l.TryAdvance( double.NaN ) && !l.TryAdvance( double.PositiveInfinity ) && l.TryAdvance( 100 ),
			"ledger: the clock never goes back and must be finite" );
		check( l.TryRead( A, 159.9, out var r ) && r?.Token == t.Token && r?.ExpiresAt == 160, "ledger: a reconnect or respawn reads the same deadline and token" );
		check( l.TryAdvance( 160, out var expired ) && expired is [{ Account: A }] && expired[0].Token == t.Token && l.TryRead( A, 160, out var gone ) && gone is null,
			"ledger: the timer ends exactly at its deadline and is reported once" );
		check( l.TryDetain( B, 30, 200, out var tb ) && !l.TryRelease( B, Guid.NewGuid(), 201 ) && !l.TryRelease( B, Guid.Empty, 201 )
			&& l.TryRelease( B, tb.Token, 201 ) && !l.TryRelease( B, tb.Token, 201 ), "ledger: release needs the current token, once" );
		for ( var i = 1; i <= CustodyLedger.Capacity; i++ ) l.TryDetain( 1000 + i, 600, 300, out _ );
		check( l.Count == CustodyLedger.Capacity && !l.TryDetain( 5000, 60, 300, out _ ) && CustodyLedger.Capacity == 256, "ledger: at most 256 detained at once" );
		l.Dispose();
		check( !l.TryAdvance( 400 ) && !l.TryDetain( 6000, 60, 400, out _ ) && l.Count == 0, "ledger: nothing after Dispose" );

		var rec = new CustodyRecovery();
		check( rec.TryReserve( A, out var slot ) && !rec.TryReserve( A, out _ ) && rec.TryCancel( slot ) && !rec.TryCancel( slot ) && rec.Count == 0,
			"recovery: one reservation per account, cancelled once" );
		var token = Guid.NewGuid();
		rec.TryReserve( A, out slot );
		check( rec.TryBind( slot, token ) && !rec.TryCancel( slot ) && !rec.TryQueue( A, Guid.NewGuid() ) && rec.TryQueue( A, token ) && rec.TryQueue( A, token )
			&& rec.TryGetPending( A, out var pending ) && pending == token && rec.PendingCount == 1, "recovery: a bound slot queues only with its own token (queueing twice is harmless)" );
		check( !rec.TryReserve( A, out _ ) && !rec.TryComplete( A, Guid.NewGuid() ) && rec.TryComplete( A, token ) && !rec.TryComplete( A, token ) && rec.TryReserve( A, out _ ),
			"recovery: a pending exit blocks a new arrest until it completes with the same token" );
	}

	static void Transitions( Action<bool, string> check )
	{
		var (scene, s) = Fresh();
		check( Detain( s, A, 60, 10, out var t ) && CustodyEvents.Published is [{ Account: A, Outcome: CustodyOutcome.Detained, DurationSeconds: 60 }]
			&& s.TryRead( A, 10, out var read ) && read?.Token == t.Token, "arrest: committed, published as Detained with its term, readable" );
		check( !s.TryRead( A, 11, out _ ) && !s.TryCommitDetention( B, 60, 11, out _ ) && !s.TryCommitRelease( A, t.Token, 11 ),
			"nothing at a newer time until TryAdvance (no expiry can be skipped)" );
		check( s.TryAdvance( 11, out _ ) && !s.TryCommitDetention( A, 60, 11, out _ ) && CustodyEvents.Published.Count == 1, "an arrested player can't be arrested again" );
		CustodyTimer tb = default;
		check( !s.TryCommitDetention( B, 0, 11, out _ ) && !s.TryCommitDetention( B, 901, 11, out _ ) && s.TryCommitDetention( B, 900, 11, out tb )
			&& CustodyEvents.Published.Count == 2, "a refused term leaves no reservation behind: the same player can be held with a valid one" );

		check( !s.TryCommitRelease( A, Guid.NewGuid(), 11 ) && s.TryCommitRelease( A, t.Token, 11 )
			&& CustodyEvents.Published[^1] is { Account: A, Outcome: CustodyOutcome.Released, DurationSeconds: 0 }
			&& s.TryRead( A, 11, out var free ) && free is null && s.TryGetPendingRecovery( A, out var exit ) && exit == t.Token,
			"release: only with the current token; published as Released; the exit is queued with that token" );
		check( !s.TryCommitDetention( A, 60, 11, out _ ) && !s.TryCompleteRecovery( A, Guid.NewGuid() ) && s.TryCompleteRecovery( A, t.Token )
			&& !s.TryGetPendingRecovery( A, out _ ) && s.TryCommitDetention( A, 60, 11, out _ ), "no new arrest until the exit is done; then it works" );

		check( s.TryAdvance( 911, out var expired ) && expired.Any( e => e.Account == B && e.Token == tb.Token )
			&& CustodyEvents.Published.Any( c => c.Account == B && c.Outcome == CustodyOutcome.Expired ) && s.TryGetPendingRecovery( B, out var bExit ) && bExit == tb.Token,
			"expiry: reported once, published as Expired, exit queued with the timer's token" );
		check( !s.TryAdvance( 910, out _ ), "the clock never goes back" );

		// Re-entrancy: an observer that tries to arrest while a change is being published is refused.
		var (_, s2) = Fresh();
		var inner = true;
		CustodyEvents.Observer = change => inner = s2.TryCommitDetention( B, 60, 5, out _ );
		check( Detain( s2, A, 60, 5, out _ ) && !inner && CustodyEvents.Published.Count == 1,
			"a custody change made from inside a custody event is refused" );
		CustodyEvents.Observer = null;

		foreach ( var (why, flip, undo) in new (string, Action, Action)[] {
			("not a dedicated server", () => Application.IsDedicatedServer = false, () => Application.IsDedicatedServer = true),
			("not the host", () => Networking.IsHost = false, () => Networking.IsHost = true),
			("on the menu", () => Game.IsOnMenu = true, () => Game.IsOnMenu = false),
			("another scene active", () => Game.ActiveScene = new Scene(), null),
			("scene destroyed", null, null),
			("editor scene", null, null) } )
		{
			var (sc, st) = Fresh();
			check( Detain( st, A, 60, 1, out var held ), $"setup ({why})" );
			if ( why == "scene destroyed" ) sc.IsDestroyed = true;
			else if ( why == "editor scene" ) sc.IsEditor = true;
			else flip();
			check( !st.TryAdvance( 2, out _ ) && !st.TryCommitDetention( B, 60, 1, out _ ) && !st.TryCommitRelease( A, held.Token, 1 ) && !st.TryRead( A, 1, out _ )
				&& !st.TryGetPendingRecovery( A, out _ ) && CustodyEvents.Published.Count == 1, $"custody does nothing when {why}" );
			undo?.Invoke();
		}

		var (_, s3) = Fresh();
		s3.TryAdvance( 1, out _ );
		for ( var i = 1; i <= CustodyRecovery.Capacity; i++ ) s3.TryCommitDetention( 2000 + i, 900, 1, out _ );
		check( !s3.TryCommitDetention( 9000, 60, 1, out _ ) && s3.TryAdvance( 1000, out var all ) && all.Count == CustodyRecovery.Capacity
			&& Enumerable.Range( 1, CustodyRecovery.Capacity ).All( i => s3.TryGetPendingRecovery( 2000 + i, out _ ) ) && Log.Warnings.Count == 0,
			"a full jail refuses; a full expiry batch still queues every exit (moving a slot needs no spare room)" );
		s3.Dispose();
		check( !s3.TryAdvance( 1001, out _ ), "nothing after Dispose" );
		Game.ActiveScene = null;
	}

	static void Host( Action<bool, string> check )
	{
		var actions = Source( "GameManager.CustodyActions.Server.cs" );
		var detain = Body( actions, "private DrnGovernmentRefusal TryDetainPlayer(" );
		check( InOrder( detain, "if ( EnsureCustodyState() is not { } state ) return DrnGovernmentRefusal.Unavailable;",
				"!settings.Enabled( \"Custody\" ) || !settings.Enabled( \"Characters\" ) ) return DrnGovernmentRefusal.Disabled;",
				"if ( !ReadCustodyTimer( account, out var existing, out _ ) ) return DrnGovernmentRefusal.Unavailable;",
				"if ( existing is not null || state.TryGetPendingRecovery( account, out _ ) ) return DrnGovernmentRefusal.InCustody;",
				"var capacity = Math.Clamp( governmentConfig.Current.CellCapacity, 1, 4 );",
				"if ( cells.Length > 0 && custodyHeld.Count >= cells.Length * capacity ) return DrnGovernmentRefusal.NoJail;",
				"if ( !TryPrepareCustody( actor, target, out var cell, out seconds )", "&& !TrySharedCell( actor, target, cells, capacity, out cell, out seconds ) )",
				"!state.TryAdvance( now, out _ ) || !ReferenceEquals( state, custodyState )", "|| !state.TryCommitDetention( account, seconds, now, out var timer ) ) return DrnGovernmentRefusal.Unavailable;",
				"custodyHeld[account] = (DrnGovernmentWire.Clean( reason, 120 ), timer.Token, cell);", "MoveCustodyPawn( pawn, cell );", "PushGovernmentStatus( target );",
				"return DrnGovernmentRefusal.None;" ),
			"arrest: custody state, modules on, not held or leaving, a cell with room (1-4 per cell), authority and a cell, then one commit, then the reason (120), the move and the status" );
		check( detain.Contains( "return TryCustodyPlacements( out _ ) ? DrnGovernmentRefusal.NotAuthorized : DrnGovernmentRefusal.NoJail;" ),
			"no cell taken: NotAuthorized when the map has custody points, NoJail when it has none" );
		var release = Body( actions, "private DrnGovernmentRefusal TryReleasePlayer(" );
		check( InOrder( release, "if ( EnsureCustodyState() is null ) return DrnGovernmentRefusal.Unavailable;", "if ( timer is not { } t ) return DrnGovernmentRefusal.NotInCustody;",
				"if ( !TryReleaseCustody( actor, target, t.Token ) ) return DrnGovernmentRefusal.NotAuthorized;", "custodyHeld.Remove( account );", "PushGovernmentStatus( target );" ),
			"early release: only someone held, with the timer's own token and the actor's authority; the exit runs from the recovery queue" );
		var hold = Body( actions, "private void AdvanceCustodyHold()" );
		check( InOrder( hold, "if ( custodyState is null ) return;", "AdvanceCustody();", "if ( timer is not { } t || t.Token != held.Token )", "custodyHeld.Remove( account );",
				"ProfileReady( c ) );", "pawn.Health <= 0 ) continue;", "if ( pawn.WorldPosition.Distance( held.Cell.Position ) <= CustodyLeash ) continue;", "MoveCustodyPawn( pawn, cell );" )
			&& actions.Contains( "private const float CustodyLeash = 256f;" ),
			"each tick: timers first; an ended or replaced term frees the player; a live, ready prisoner beyond 256 units goes back to a cell" );
		var state = Body( actions, "private CustodyTransitions EnsureCustodyState()" );
		check( InOrder( state, "if ( custodyState is not null ) return custodyState;", "if ( !CustodyHostReady() ) return null;", "custodyState = new CustodyTransitions( Scene );",
				"CustodyDeputy ??= actor => IsPoliceOnDuty( actor );" ), "custody state is made once, only on a ready host; police on duty become deputies" );
		var lifecycle = Source( "GameManager.CustodyLifecycle.Server.cs" );
		var releaseCustody = Body( lifecycle, "private bool TryReleaseCustody(" );
		check( InOrder( releaseCustody, "if ( advancingCustody || custodyState is not { } state || expectedToken == Guid.Empty", "|| !CustodyHostReady() || actor is null || target is null",
				"!state.TryAdvance( now, out _ )", "!state.TryRead( account, now, out var timer ) || timer?.Token != expectedToken", "!CanReleaseCustody( actor, target )" ),
			"TryReleaseCustody: not re-entrant, ready host, both sessions, the same token after advancing, then release authority" );
		check( Regex.IsMatch( lifecycle, @"private bool CustodyHostReady\(\) => Application\.IsDedicatedServer && Networking\.IsHost && !Game\.IsOnMenu\s*&& Current == this && Scene == Game\.ActiveScene && Scene\.IsValid\(\) && !Scene\.IsDestroyed && !Scene\.IsEditor;" ),
			"custody runs only on the dedicated host's active, live, non-editor scene" );
		// R-72 and R-46: a detained player respawns in their cell and holds no weapons.
		var spawn = Body( lifecycle, "private bool TryCustodySpawn(" );
		check( InOrder( spawn, "if ( advancingCustody || custodyState is not { } state || !CustodyHostReady()", "!state.TryAdvance( now, out _ )",
				"!state.TryRead( account, now, out var timer )", "if ( timer is null )", "destination = exit;", "!TryCustodyPlacements( out var pose, target )",
				"checkedAt < timer.Value.ExpiresAt", "destination = pose;" ),
			"respawn: timers first; an ended term leaves only through the pending exit, a running one goes back to a cell" );
		var weapons = Source( "GameManager.CustodyHold.Server.cs" );
		check( InOrder( Body( weapons, "partial void CustodySpawnAt(" ), "!TryCustodySpawn( owner, out var destination )", "placed = true;", "location = destination;" )
			&& InOrder( Body( weapons, "partial void AdvanceCustodyWeapons()" ), "CustodySecondsLeft( owner.SteamId.Value ) > 0", "changed.SymmetricExceptWith( custodyHeldAccounts );",
				"DrnLoadoutGuard.Enforce( player, new HashSet<string>( StringComparer.Ordinal ) )" ),
			"custody places the respawn and takes every weapon once a second, with one more pass on release" );
	}
}
