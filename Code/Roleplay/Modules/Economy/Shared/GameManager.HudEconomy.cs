public sealed partial class GameManager
{
#if !SERVER
	private sealed record EconomyVisit( Connection Owner, Guid Recipient, long Account, Guid PawnId,
		long Title, long? Wallet, long? Gross, int? IntervalSeconds );

	private long lastEconomyNotice;
	private long lastTitleNotice;
	private long lastRoleChange;
	private Connection roleOwner;
	private long roleAccount;
	private object titledRevision;
	private EconomyVisit economyVisit;
	// Weak: whatever holds the manager after its scene must not keep the pawn, and through it that scene.
	private System.WeakReference<Player> economyPawnRef;
	private Player economyPawn
	{
		get => economyPawnRef is { } held && held.TryGetTarget( out var value ) ? value : null;
		set => economyPawnRef = value is null ? null : new( value );
	}

	internal static (long? Wallet, long? Gross, int? IntervalSeconds) LocalHudEconomy =>
		Current is { } manager ? manager.ReadHudEconomy() : default;

	private (long?, long?, int?) ReadHudEconomy()
	{
		if ( economyVisit is not { } visit ) return default;
		if ( !HostIgnoresOwnReplies && HasLocalRecipient( visit.Recipient )
			&& ReferenceEquals( Connection.Local, visit.Owner ) && visit.Owner.SteamId.Value == visit.Account )
		{
			var pawn = Player.FindLocalPlayer();
			if ( pawn.IsValid() && !pawn.GameObject.IsDestroyed && pawn.Scene == Scene
				&& pawn.GameObject.Id == visit.PawnId && ReferenceEquals( pawn.Network.Owner, visit.Owner )
				&& (economyPawn is null || ReferenceEquals( pawn, economyPawn )) )
			{
				economyPawn = pawn;
				var matched = visit.Title > 0 && visit.Title == lastTitleNotice && ReferenceEquals( titledRevision, LocalJobRevision )
					&& ReadLocalJobTitle() is not null && ReferenceEquals( jobTitlePawn, pawn );
				return matched
					? (visit.Wallet, visit.Gross, visit.IntervalSeconds) : (visit.Wallet, null, null);
			}
			// NetworkSpawn may precede the local pawn's OnStart.
			if ( economyPawn is null && (!pawn.IsValid() || pawn.GameObject.Id != visit.PawnId) ) return default;
			// The exact pawn arrived but failed ownership or scene checks. Never revive this notice.
		}
		economyVisit = null;
		economyPawn = null;
		return default;
	}
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveOrderedJobTitle( Guid recipient, long account, Guid pawnId, long notice, long roleChange,
		string english, string french )
	{
#if !SERVER
		if ( HostIgnoresOwnReplies || recipient == Guid.Empty || account <= 0 || !HasLocalRecipient( recipient )
			|| Connection.Local.SteamId.Value != account || notice <= lastTitleNotice
			|| roleChange < 0 || roleChange > notice ) return;
		// Notice numbers span connections. The role change counter starts at zero on each admission.
		var previous = ReferenceEquals( roleOwner, Connection.Local ) && roleAccount == account ? lastRoleChange : 0;
		if ( roleChange < previous ) return;
		roleOwner = Connection.Local;
		roleAccount = account;
		// A replacement spawn can overtake the actual change. Apply the change exactly once.
		var changed = roleChange != previous;
		lastTitleNotice = notice;
		lastRoleChange = roleChange;
		ApplyJobTitle( recipient, pawnId, english, french, changed );
		titledRevision = pawnId == Guid.Empty || string.IsNullOrWhiteSpace( english ) || string.IsNullOrWhiteSpace( french )
			? null : LocalJobRevision;
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveOrderedHudEconomy( Guid recipient, long account, Guid pawnId, long notice, long title, long wallet, long gross, int interval )
	{
#if !SERVER
		if ( HostIgnoresOwnReplies || recipient == Guid.Empty || account <= 0 || pawnId == Guid.Empty
			|| !HasLocalRecipient( recipient ) || Connection.Local.SteamId.Value != account
			|| notice <= lastEconomyNotice ) return;
		lastEconomyNotice = notice;
		economyPawn = null;
		var quoted = gross >= 0 && interval > 0;
		economyVisit = wallet < 0 ? null : new( Connection.Local, recipient, account, pawnId,
			title, wallet, quoted ? gross : null, quoted ? interval : null );
		ReadHudEconomy();
#endif
	}
}