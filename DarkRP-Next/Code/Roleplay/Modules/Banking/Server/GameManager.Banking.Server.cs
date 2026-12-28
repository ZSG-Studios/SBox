using DarkRPNext;

// Banking on the dedicated host. The actor is always Rpc.Caller's own ready session and live pawn; ranges are
// measured here from that pawn. Rules are BankRules (pure); money moves only through IBankLedger, which Server
// implements on Profiles. A ledger exception means the row may have committed: the profile is closed and reloaded,
// exactly as CompletePayment does.
public sealed partial class GameManager
{
	private static long bankNotice;
	private readonly Dictionary<Guid, double> bankNextRequest = new();
	private readonly HashSet<Guid> openingTried = new();

	/// <summary>The receipt of an account's one Opening cash row, the same on every retry and restart.</summary>
	internal static Guid OpeningReceipt( long account )
	{
		var hash = System.Security.Cryptography.SHA256.HashData( System.Text.Encoding.UTF8.GetBytes( $"drn.opening.cash/{account}" ) );
		return new Guid( hash.AsSpan( 0, 16 ) );
	}

	// A profile that has only its opening row (sequence 0) and no cash gets StartingCash once. The journal accepts an
	// Opening only as the account's first cash row, and the fixed receipt makes a retry Repeated, never a second grant.
	private void GrantStartingCash( Connection owner )
	{
		if ( owner is null || openingTried.Contains( owner.Id ) || !ProfileReady( owner ) ) return;
		var settings = RpConfig.Current;
		var ledger = BankLedger;
		var profile = profiles.Get( owner.Id );
		// Look once per admission, and only once the ledger and settings can answer.
		if ( ledger is null || profile is null || !BankRules.Enabled( settings ) ) return;
		openingTried.Add( owner.Id );
		if ( settings.StartingCash <= 0 || profile.Sequence != 0 || ledger.Cash( owner.Id ) != 0 ) return;
		var move = new CashMove( CashMoveKind.Opening, settings.StartingCash, 0, OpeningReceipt( owner.SteamId.Value ), Guid.Empty );
		if ( PostCash( owner, ledger, profile, move ) == DrnBankRefusal.None )
			Log.Info( $"[drn.bank] {owner.SteamId.Value} opened with ${move.Amount} cash" );
	}
	private readonly Dictionary<Guid, (Profile Profile, int? Cash, bool Enabled)> bankPushed = new();
	private readonly List<DrnAtm> spawnedAtms = new();
	private IReadOnlyList<AtmSite> spawnedSites = Array.Empty<AtmSite>();
	private RealTimeSince sinceBankTick;

	// Profiles implements IBankLedger once Server lands it; until then every money action is Unavailable.
	private IBankLedger BankLedger => (object)profiles as IBankLedger;

	private static long UnixNow => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

	/// <summary>Common checks for every banking request. On success the caller is ready, alive and paced.</summary>
	private DrnBankRefusal BankActor( Connection caller, out Player pawn, out Profile profile, out RpSettings settings,
		out IBankLedger ledger )
	{
		pawn = null;
		profile = null;
		ledger = null;
		settings = RpConfig.Current;
		if ( !Application.IsDedicatedServer || !Networking.IsHost || caller is null || !ProfileReady( caller ) )
			return DrnBankRefusal.Unavailable;
		var now = RealTime.NowDouble;
		if ( bankNextRequest.TryGetValue( caller.Id, out var next ) && now < next ) return DrnBankRefusal.Busy;
		bankNextRequest[caller.Id] = now + BankRules.RequestInterval;
		if ( !BankRules.Enabled( settings ) ) return DrnBankRefusal.Disabled;
		ledger = BankLedger;
		profile = profiles.Get( caller.Id );
		if ( ledger is null || profile is null || ledger.Cash( caller.Id ) is null ) return DrnBankRefusal.Unavailable;
		pawn = FindLivePlayer( caller );
		if ( !pawn.IsValid() || pawn.Scene != Scene || pawn.Health <= 0 || !ReferenceEquals( pawn.Network.Owner, caller ) )
			return DrnBankRefusal.NotAlive;
		return DrnBankRefusal.None;
	}

	private DrnAtm NearAtm( Player pawn, Guid atm, RpSettings settings ) =>
		DrnAtm.Find( Scene, atm ) is { } found && found.Scene == Scene
		&& BankRules.InRange( pawn.WorldPosition, found.WorldPosition, settings.AtmUseDistance )
		&& AtmInSight( pawn, found ) ? found : null;

	// Nothing solid between the caller's eye and the ATM's screen height, so no ATM is used through a wall. The ATM's own
	// root hierarchy never blocks (its collider, or the teller standing behind a desk ATM); neither do players, cash
	// drops or ghosted props, which are not walls.
	private bool AtmInSight( Player pawn, DrnAtm atm )
	{
		var eye = pawn.EyeTransform.Position;
		var target = atm.WorldPosition + Vector3.Up * BankRules.AtmSightHeight;
		var distance = eye.Distance( target );
		var hit = Scene.Trace.Ray( eye, target ).IgnoreGameObjectHierarchy( pawn.GameObject )
			.IgnoreGameObjectHierarchy( atm.GameObject.Root )
			.WithoutTags( "player", DrnWorldPickups.PickupTag, DrnWorldPickups.GhostTag ).Run();
		return !hit.Hit || hit.Distance >= distance - BankRules.AtmSightSlack;
	}

	private long BankSpentToday( Guid session, IBankLedger ledger ) =>
		BankRules.SpentToday( ledger.RecentActivity( session, BankRules.DailyWindowRows ), UnixNow );

	/// <summary>
	/// Host: bank rules for a bank transfer of <paramref name="amount"/> from <paramref name="caller"/>, for the payment
	/// flow (quote and confirm). Checks the per-transaction cap, the daily limit (withdrawals plus transfers sent today)
	/// and that the bank covers amount plus <paramref name="fee"/> (<c>BankTransferFeePercent</c>, charged to the sender
	/// on top). With banking off it answers None with no fee, so one-balance servers keep today's payments.
	/// </summary>
	internal DrnBankRefusal BankTransferCheck( Connection caller, int amount, out int fee )
	{
		fee = 0;
		var settings = RpConfig.Current;
		if ( !BankRules.Enabled( settings ) ) return DrnBankRefusal.None;
		var ledger = BankLedger;
		var profile = caller is null ? null : profiles.Get( caller.Id );
		if ( ledger is null || profile is null ) return DrnBankRefusal.Unavailable;
		return BankRules.Transfer( settings, profile.Balance, amount, BankSpentToday( caller.Id, ledger ), out fee );
	}

	/// <summary>
	/// Host, read-only, for addon APIs (Addons wraps it as <c>Rp.Banking.TryGetBalances</c>): the ready session's carried
	/// cash and bank. With separate balances off (Modules.Bank), cash is 0 and bank is the single balance. False, with both
	/// 0, when <paramref name="actor"/> has no ready profile or the ledger can't answer. Never writes or reserves money.
	/// </summary>
	internal bool TryReadBankBalances( Connection actor, out int cash, out int bank )
	{
		cash = bank = 0;
		if ( !Application.IsDedicatedServer || !Networking.IsHost || actor is null || !ProfileReady( actor ) ) return false;
		var profile = profiles.Get( actor.Id );
		if ( profile is null ) return false;
		if ( BankRules.Enabled( RpConfig.Current ) )
		{
			if ( BankLedger?.Cash( actor.Id ) is not { } carried ) return false;
			cash = carried;
		}
		bank = profile.Balance;
		return true;
	}

	partial void LogBankResult( Connection caller, DrnBankAction action, DrnBankRefusal refusal );
	private void SendBankResult( Connection caller, Guid request, DrnBankAction action, DrnBankRefusal refusal )
	{
		LogBankResult( caller, action, refusal );
		if ( request == Guid.Empty || caller is null || !Connection.All.Contains( caller ) ) return;
		var ledger = BankLedger;
		long cash = ledger?.Cash( caller.Id ) ?? -1;
		long bank = profiles.Get( caller.Id )?.Balance ?? -1;
		using ( Rpc.FilterInclude( caller ) )
			ReceiveBankResult( caller.Id, request, (byte)action, (byte)refusal, cash, bank );
		PushBankBalances( caller );
	}

	// One write. Applied, Repeated or a refusal; an exception closes the profile for a fresh load.
	private DrnBankRefusal PostCash( Connection caller, IBankLedger ledger, Profile before, CashMove move )
	{
		BankPostResult result;
		try { result = ledger.PostCash( caller.Id, before, move ); }
		catch ( Exception error )
		{
			Log.Error( error );
			ProfileUnavailable( caller );
			return DrnBankRefusal.Unavailable;
		}
		return result switch
		{
			BankPostResult.Applied or BankPostResult.Repeated => DrnBankRefusal.None,
			BankPostResult.Refused => DrnBankRefusal.Busy,
			_ => DrnBankRefusal.Unavailable
		};
	}

	private sealed partial class Session
	{
		internal double NextAtmBusyNotice;
	}

	private void OpenAtmOnHost( Connection caller, Guid atm )
	{
		var refusal = BankActor( caller, out var pawn, out var profile, out var settings, out var ledger );
		var found = refusal == DrnBankRefusal.None ? NearAtm( pawn, atm, settings ) : null;
		if ( refusal == DrnBankRefusal.None && found is null ) refusal = DrnBankRefusal.TooFar;
		if ( refusal != DrnBankRefusal.None )
		{
			if ( atm == Guid.Empty || caller is null ) return;
			// No ATM screen is listening yet. Explain a denied Use to its caller only.
			if ( refusal == DrnBankRefusal.Busy )
			{
				// Keep throttled requests off the ledger and bound repeat notices.
				var session = sessions[caller.Id];
				var now = RealTime.NowDouble;
				if ( now < session.NextAtmBusyNotice ) return;
				session.NextAtmBusyNotice = now + BankRules.RequestInterval;
			}
			else SendBankResult( caller, atm, DrnBankAction.Open, refusal );
			Reply( caller, DrnBanking.Reason( refusal ) );
			return;
		}
		using ( Rpc.FilterInclude( caller ) )
			ReceiveAtmOpened( caller.Id, atm, found.Label ?? "", ledger.Cash( caller.Id ) ?? 0, profile.Balance,
				settings.BankDepositFeePercent, settings.BankWithdrawFeePercent, settings.BankTransferFeePercent,
				settings.BankMaxPerTransaction, settings.BankDailyLimit, BankSpentToday( caller.Id, ledger ), settings.AtmUseDistance );
		PushBankBalances( caller );
	}

	private void AtmMoveOnHost( Connection caller, Guid atm, int amount, Guid request, bool deposit )
	{
		if ( request == Guid.Empty ) return;
		var action = deposit ? DrnBankAction.Deposit : DrnBankAction.Withdraw;
		var refusal = BankActor( caller, out var pawn, out var profile, out var settings, out var ledger );
		if ( refusal == DrnBankRefusal.None && NearAtm( pawn, atm, settings ) is null ) refusal = DrnBankRefusal.TooFar;
		var move = default( CashMove );
		if ( refusal == DrnBankRefusal.None )
		{
			var cash = ledger.Cash( caller.Id ) ?? 0;
			refusal = deposit
				? BankRules.Deposit( settings, cash, profile.Balance, amount, Guid.NewGuid(), out move )
				: BankRules.Withdraw( settings, cash, profile.Balance, amount, BankSpentToday( caller.Id, ledger ), Guid.NewGuid(), out move );
		}
		if ( refusal == DrnBankRefusal.None ) refusal = PostCash( caller, ledger, profile, move );
		if ( refusal == DrnBankRefusal.None )
		{
			Log.Info( $"[drn.bank] {caller.SteamId.Value} {(deposit ? "deposited" : "withdrew")} ${move.Amount} (fee ${move.Fee}) at ATM {atm:N}" );
			BankFeeTaken( caller.SteamId.Value, move.Fee, move.Receipt );
		}
		SendBankResult( caller, request, action, refusal );
	}

	private void AtmHistoryOnHost( Connection caller, Guid atm, Guid request )
	{
		if ( request == Guid.Empty ) return;
		var refusal = BankActor( caller, out var pawn, out _, out var settings, out var ledger );
		if ( refusal == DrnBankRefusal.None && NearAtm( pawn, atm, settings ) is null ) refusal = DrnBankRefusal.TooFar;
		if ( refusal != DrnBankRefusal.None )
		{
			SendBankResult( caller, request, DrnBankAction.Activity, refusal );
			return;
		}
		var rows = DrnBanking.Pack( BankRules.Rows( ledger.RecentActivity( caller.Id, DrnBanking.ActivityRows ) ) );
		using ( Rpc.FilterInclude( caller ) ) ReceiveBankActivity( caller.Id, request, rows );
	}

	// The transfer itself is the existing payment review: quote here, confirm with rp_pay_confirm / ConfirmPayment.
	private void AtmPaymentOnHost( Connection caller, Guid atm, string recipient, string amount, Guid request )
	{
		if ( request == Guid.Empty ) return;
		var refusal = BankActor( caller, out var pawn, out var profile, out var settings, out var ledger );
		if ( refusal == DrnBankRefusal.None && NearAtm( pawn, atm, settings ) is null ) refusal = DrnBankRefusal.TooFar;
		if ( refusal == DrnBankRefusal.None )
			refusal = BankRules.ParseAmount( amount, out var value )
				? BankRules.Transfer( settings, profile.Balance, value, BankSpentToday( caller.Id, ledger ) )
				: DrnBankRefusal.InvalidAmount;
		if ( refusal != DrnBankRefusal.None )
		{
			SendBankResult( caller, request, DrnBankAction.Transfer, refusal );
			using ( Rpc.FilterInclude( caller ) ) ReceivePaymentRefusal( caller.Id, request, DrnBanking.Reason( refusal ) );
			return;
		}
		// The payment flow has its own pacing; release ours so the review is not refused as too fast.
		bankNextRequest.Remove( caller.Id );
		IssuePaymentQuote( caller, recipient, amount, request );
	}

	private void GiveCashOnHost( Connection caller, string amount, Guid request, long recipient )
	{
		var refusal = BankActor( caller, out var pawn, out var profile, out var settings, out var ledger );
		var value = 0;
		if ( refusal == DrnBankRefusal.None && !BankRules.ParseAmount( amount, out value ) ) refusal = DrnBankRefusal.InvalidAmount;
		Connection target = null;
		Profile targetProfile = null;
		if ( refusal == DrnBankRefusal.None )
		{
			target = FindGiveTarget( pawn, settings.GiveCashDistance, recipient,
				x => ProfileReady( x.Network.Owner ) && ReferenceEquals( FindLivePlayer( x.Network.Owner ), x ) )?.Network.Owner;
			targetProfile = target is null ? null : profiles.Get( target.Id );
			refusal = targetProfile is null ? DrnBankRefusal.NoRecipient
				: BankRules.Give( settings, ledger.Cash( caller.Id ) ?? 0, ledger.Cash( target.Id ) ?? -1, value );
		}
		if ( refusal == DrnBankRefusal.None )
		{
			BankPostResult result;
			try { result = ledger.GiveCash( caller.Id, profile, target.Id, targetProfile, value, Guid.NewGuid() ); }
			catch ( Exception error )
			{
				Log.Error( error );
				ProfileUnavailable( caller );
				ProfileUnavailable( target );
				return;
			}
			refusal = result is BankPostResult.Applied or BankPostResult.Repeated ? DrnBankRefusal.None
				: result == BankPostResult.Refused ? DrnBankRefusal.Busy : DrnBankRefusal.Unavailable;
		}
		if ( refusal == DrnBankRefusal.None )
		{
			Log.Info( $"[drn.bank] {caller.SteamId.Value} gave ${value} cash to {target.SteamId.Value}" );
			Reply( caller, $"You gave {DrnBanking.Money( value )} cash to {target.DisplayName}." );
			Reply( target, $"{caller.DisplayName} gave you {DrnBanking.Money( value )} cash." );
			PushBankBalances( target );
		}
		else if ( refusal != DrnBankRefusal.Busy || request == Guid.Empty ) Reply( caller, DrnBanking.Reason( refusal ) );
		SendBankResult( caller, request, DrnBankAction.GiveCash, refusal );
	}


	partial void LogCashPickup( Connection caller, long from, int amount, Vector3 at );

	private void PickupOnHost( Connection caller, Guid id )
	{
		var refusal = BankActor( caller, out var pawn, out var profile, out _, out var ledger );
		if ( refusal == DrnBankRefusal.Busy ) return;
		var drop = refusal == DrnBankRefusal.None ? DrnCashDrop.Find( Scene, id ) : null;
		if ( refusal == DrnBankRefusal.None && (drop is null || !BankRules.InRange( pawn.WorldPosition, drop.WorldPosition, BankRules.PickupDistance )) )
			refusal = DrnBankRefusal.PickupGone;
		// Claim, then write, then destroy. A refused write gives the claim back; a write that may have committed keeps it.
		if ( refusal == DrnBankRefusal.None && !drop.Claim.TryClaim() ) refusal = DrnBankRefusal.PickupGone;
		if ( refusal == DrnBankRefusal.None )
		{
			var amount = drop.Claim.Amount;
			var move = new CashMove( CashMoveKind.Pickup, amount, 0, Guid.NewGuid(), drop.DropId );
			if ( !move.Fits( ledger.Cash( caller.Id ) ?? -1, profile.Balance ) )
			{
				drop.Claim.Release();
				refusal = DrnBankRefusal.RecipientFull;
			}
			else
			{
				BankPostResult result;
				try { result = ledger.PostCash( caller.Id, profile, move ); }
				catch ( Exception error )
				{
					// The credit may have committed. The claim stays taken, so nobody else can collect the drop, and the
					// same receipt is retried once the account is ready again (see ResolvePendingCash).
					Log.Error( error );
					KeepPending( new PendingCash( caller.SteamId.Value, move, drop, drop.WorldPosition ) );
					ProfileUnavailable( caller );
					return;
				}
				if ( result is BankPostResult.Applied or BankPostResult.Repeated )
				{
					Log.Info( $"[drn.bank] {caller.SteamId.Value} picked up ${amount} cash drop {drop.DropId:N} (from {drop.Source})" );
					LogCashPickup( caller, drop.Source, amount, drop.WorldPosition );
					drop.GameObject.Destroy();
					Reply( caller, $"You picked up {DrnBanking.Money( amount )}." );
				}
				else
				{
					drop.Claim.Release();
					refusal = result == BankPostResult.Refused ? DrnBankRefusal.Busy : DrnBankRefusal.Unavailable;
				}
			}
		}
		SendBankResult( caller, id, DrnBankAction.Pickup, refusal );
	}

	/// <summary>Host: a player was killed. Drop the configured share of their carried cash at the body.</summary>
	internal void BankingDied( Player player )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || !player.IsValid() || player.Scene != Scene
			|| player.Network.Owner is not { } owner || !ProfileReady( owner ) ) return;
		var settings = RpConfig.Current;
		var ledger = BankLedger;
		var profile = profiles.Get( owner.Id );
		if ( ledger is null || profile is null || ledger.Cash( owner.Id ) is not { } cash ) return;
		var share = BankRules.DeathDrop( settings, cash );
		if ( share <= 0 ) return;

		var drop = DrnCashDrop.Create( Scene, player.WorldPosition, share, owner.SteamId.Value );
		if ( drop is null ) return;
		var move = new CashMove( CashMoveKind.DeathDrop, share, 0, Guid.NewGuid(), drop.DropId );
		BankPostResult result;
		try { result = ledger.PostCash( owner.Id, profile, move ); }
		catch ( Exception error )
		{
			// The row may have committed. Keep the drop hidden and retry the same receipt once the account is ready
			// again: shown only if the row is in the journal, so the cash is neither lost nor doubled.
			Log.Error( error );
			KeepPending( new PendingCash( owner.SteamId.Value, move, drop, drop.WorldPosition ) );
			ProfileUnavailable( owner );
			return;
		}
		if ( result is not (BankPostResult.Applied or BankPostResult.Repeated) )
		{
			// Nothing left the account.
			drop.GameObject.Destroy();
			return;
		}
		drop.Publish();
		Log.Info( $"[drn.bank] {owner.SteamId.Value} dropped ${share} cash on death as {drop.DropId:N}" );
		PushBankBalances( owner );
	}

	/// <summary>Host, every frame: balance pushes, ATM sites and pacing cleanup.</summary>
	internal void AdvanceBanking()
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || !OwnsActiveScene() || sinceBankTick < 0.25f ) return;
		sinceBankTick = 0;
		foreach ( var session in sessions.Values.ToArray() )
		{
			GrantStartingCash( session.Owner );
			PushBankBalances( session.Owner );
		}
		ResolvePendingCash();
		RetryWaitingFees();
		openingTried.RemoveWhere( id => !sessions.ContainsKey( id ) );
		foreach ( var id in bankPushed.Keys.Where( id => !sessions.ContainsKey( id ) ).ToArray() )
		{
			bankPushed.Remove( id );
			bankNextRequest.Remove( id );
		}
		ReconcileAtms();
	}

	/// <summary>A death-drop or pickup row whose write threw, so it may or may not be in the journal. <paramref name="Drop"/>
	/// is the hidden death drop, or the claimed drop being picked up (null or destroyed if it is gone).</summary>
	private sealed record PendingCash( long Account, CashMove Move, DrnCashDrop Drop, Vector3 At );
	private readonly List<PendingCash> pendingCash = new();

	private PendingCashStore pendingStore;
	private bool pendingLoaded;

	// Uncertain writes on disk (drn_bank_pending), so they survive a restart. Host data folder only.
	private PendingCashStore PendingStore => pendingStore ??= new PendingCashStore(
		root => FileSystem.Data.DirectoryExists( root ) ? FileSystem.Data.FindFile( root, "*.json", false ) : Array.Empty<string>(),
		path => FileSystem.Data.FileExists( path ) ? FileSystem.Data.ReadAllText( path ) : null,
		( path, bytes ) =>
		{
			if ( !FileSystem.Data.DirectoryExists( PendingCashStore.Root ) ) FileSystem.Data.CreateDirectory( PendingCashStore.Root );
			using var stream = FileSystem.Data.OpenWrite( path, System.IO.FileMode.CreateNew );
			stream.Write( bytes, 0, bytes.Length );
			stream.Flush();
		} );

	// Once per host run: every saved write without a resolved marker waits again. Its drop died with the old run, so it
	// is resolved without one: a committed death drop is put back on the ground, an unwritten pickup's cash too.
	private void LoadPendingCashOnce()
	{
		if ( pendingLoaded ) return;
		pendingLoaded = true;
		try
		{
			var open = PendingStore.LoadOpen( out var broken );
			foreach ( var name in broken ) Log.Error( $"[drn.bank] unreadable pending cash file {PendingCashStore.Root}/{name} skipped" );
			foreach ( var record in open )
				if ( !pendingCash.Any( x => x.Move.Receipt == record.Receipt ) )
					pendingCash.Add( new PendingCash( record.Account, record.Move, null, new Vector3( record.X, record.Y, record.Z ) ) );
			if ( open.Count > 0 ) Log.Warning( $"[drn.bank] {open.Count} uncertain cash write(s) from an earlier run wait for their players" );
		}
		catch ( Exception error )
		{
			pendingLoaded = false;
			Log.Warning( $"[drn.bank] pending cash writes unreadable, retrying: {error.Message}" );
		}
	}

	private bool TryMarkPendingDone( Guid receipt )
	{
		try
		{
			PendingStore.MarkDone( receipt );
			return true;
		}
		catch ( Exception error )
		{
			Log.Warning( $"[drn.bank] could not mark uncertain write {receipt:N} resolved, retrying: {error.Message}" );
			return false;
		}
	}

	private void KeepPending( PendingCash pending )
	{
		pendingCash.Add( pending );
		try { PendingStore.Save( PendingCashRecord.From( pending.Account, pending.Move, pending.At ) ); }
		catch ( Exception error )
		{
			Log.Error( $"[drn.bank] uncertain write {pending.Move.Receipt:N} kept in memory only (not saved: {error.Message})" );
		}
		Log.Warning( $"[drn.bank] {pending.Move.Kind} of ${pending.Move.Amount} for {pending.Account} (receipt {pending.Move.Receipt:N}) "
			+ "is uncertain after a storage error; it is retried when the account is ready again" );
		while ( pendingCash.Count > BankRules.MaxPendingCash )
		{
			var oldest = pendingCash[0];
			pendingCash.RemoveAt( 0 );
			Log.Error( $"[drn.bank] gave up on uncertain {oldest.Move.Kind} of ${oldest.Move.Amount} for {oldest.Account} "
				+ $"(receipt {oldest.Move.Receipt:N}) in this run: too many waiting; it is retried after the next restart if it was saved" );
		}
	}

	// Each uncertain row is sent again with its own receipt once its account has a ready profile. The journal answers
	// Repeated when the first write had committed, so the action happens exactly once either way.
	private void ResolvePendingCash()
	{
		LoadPendingCashOnce();
		if ( pendingCash.Count == 0 ) return;
		var ledger = BankLedger;
		if ( ledger is null ) return;
		foreach ( var pending in pendingCash.ToArray() )
		{
			var owner = Connection.All.FirstOrDefault( x => x.SteamId.Value == pending.Account && ProfileReady( x ) );
			var profile = owner is null ? null : profiles.Get( owner.Id );
			if ( profile is null ) continue;
			BankPostResult? result;
			try { result = ledger.PostCash( owner.Id, profile, pending.Move ); }
			catch ( Exception error )
			{
				Log.Error( error );
				ProfileUnavailable( owner );
				continue;
			}
			var outcome = BankRules.Resolve( result );
			if ( outcome == BankRules.PendingOutcome.Wait ) continue;
			// Marked resolved on disk before acting, so a restart never acts on it twice. Not marked: try next tick.
			if ( !TryMarkPendingDone( pending.Move.Receipt ) ) continue;
			pendingCash.Remove( pending );
			var drop = pending.Drop.IsValid() ? pending.Drop : null;
			var complete = outcome == BankRules.PendingOutcome.Complete;
			if ( pending.Move.Kind == CashMoveKind.DeathDrop )
			{
				// Complete: the cash left the account, so it must be on the ground (again, if prop safety removed it).
				if ( complete ) (drop ?? DrnCashDrop.Create( Scene, pending.At, pending.Move.Amount, pending.Account ))?.Publish();
				else drop?.GameObject.Destroy();
			}
			else if ( complete ) drop?.GameObject.Destroy();
			else if ( drop is not null ) drop.Claim.Release();
			// The pickup never credited and its drop is gone: put the cash back where it was.
			else DrnCashDrop.Create( Scene, pending.At, pending.Move.Amount, 0 )?.Publish();
			Log.Info( $"[drn.bank] uncertain {pending.Move.Kind} of ${pending.Move.Amount} for {pending.Account} resolved: "
				+ (complete ? "in the journal" : "never written") );
			PushBankBalances( owner );
		}
	}

	// Private cash and bank for the owner's HUD, sent whenever the profile instance, cash or mode changes.
	private void PushBankBalances( Connection owner )
	{
		try
		{
			if ( owner is null || !ProfileReady( owner ) || !Connection.All.Contains( owner ) ) return;
			var profile = profiles.Get( owner.Id );
			var ledger = BankLedger;
			var enabled = ledger is not null && BankRules.Enabled( RpConfig.Current );
			var cash = enabled ? ledger.Cash( owner.Id ) : null;
			if ( bankPushed.TryGetValue( owner.Id, out var last ) && ReferenceEquals( last.Profile, profile )
				&& last.Cash == cash && last.Enabled == enabled ) return;
			bankPushed[owner.Id] = (profile, cash, enabled);
			var show = enabled && cash is not null;
			using ( Rpc.FilterInclude( owner ) )
				ReceiveBankBalances( owner.Id, owner.SteamId.Value, ++bankNotice, show ? cash.Value : -1, show ? profile.Balance : -1 );
		}
		catch ( Exception ) { Log.Warning( "Private bank update unavailable." ); }
	}

	// Keep one networked ATM per configured site for the selected map; respawn all when the list changes.
	private void ReconcileAtms()
	{
		var sites = RpConfig.AtmSites;
		spawnedAtms.RemoveAll( x => !x.IsValid() );
		if ( spawnedAtms.Count == spawnedSites.Count && sites.SequenceEqual( spawnedSites ) ) return;
		foreach ( var atm in spawnedAtms ) atm.GameObject.Destroy();
		spawnedAtms.Clear();
		spawnedSites = sites.ToArray();
		foreach ( var site in spawnedSites )
		{
			var go = Scene.CreateObject( false );
			go.Name = "drn_atm";
			go.Flags |= GameObjectFlags.NotSaved;
			DrnAtm.Mount( go, site.Position, site.Yaw );
			var model = Model.Load( DrnAtm.DefaultModel );
			go.Components.Create<ModelRenderer>().Model = model;
			go.Components.Create<ModelCollider>().Model = model;
			var atm = go.Components.Create<DrnAtm>();
			atm.Label = site.Label;
			atm.Spawned = true;
			go.Enabled = true;
			go.NetworkSpawn();
			spawnedAtms.Add( atm );
		}
		if ( spawnedSites.Count > 0 ) Log.Info( $"[drn.bank] {spawnedSites.Count} ATMs placed on this map" );
	}
}
