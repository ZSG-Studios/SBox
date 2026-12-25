using DarkRPNext;

// Banking client API and wire: cash and bank for the HUD, ATM requests and their private replies.
// The dedicated host answers from GameManager.Banking.Server.cs; the editor dev session answers from
// GameManager.Banking.Dev.cs. Every request carries only ids and amounts: the host resolves the actor
// from Rpc.Caller and validates range, life, limits and balances itself.
public sealed partial class GameManager
{
#if !SERVER
	private long lastBankNotice;
	private (Connection Owner, long? Cash, long? Bank) localBank;

	/// <summary>The local player's carried cash and bank balance from the host's private push. Both null until one
	/// arrives, and when the server runs with one balance (then the HUD economy wallet is that balance).
	/// Bank prefers the HUD economy wallet (the same journaled balance, pushed the moment any payment, salary or purchase
	/// commits) and falls back to Banking's own push, so Payments, Shop and HUD never disagree.</summary>
	internal static (long? Cash, long? Bank) LocalBankBalances =>
		Current is { } manager && Connection.Local is { } local && ReferenceEquals( manager.localBank.Owner, local )
			&& manager.localBank.Cash is { } cash
			? (cash, LocalHudEconomy.Wallet ?? manager.localBank.Bank) : default;

	/// <summary>Raised after <see cref="LocalBankBalances"/> changes.</summary>
	internal static event Action BankBalancesChanged;

	/// <summary>The host accepted Use on an ATM: open the ATM screen with these rules and balances.</summary>
	internal static event Action<DrnAtmSnapshot> AtmOpened;

	/// <summary>The outcome of one ATM or cash request: request id, action, refusal (None = done), cash and bank after.</summary>
	internal static event Action<Guid, DrnBankAction, DrnBankRefusal, long, long> BankResultReply;

	/// <summary>Recent activity for one request, newest first, at most <see cref="DrnBanking.ActivityRows"/>.</summary>
	internal static event Action<Guid, IReadOnlyList<DrnBankActivityRow>> BankActivityReply;
#endif

	/// <summary>Deposit carried cash at an ATM. Answered by <c>BankResultReply</c>.</summary>
	internal static void RequestAtmDeposit( Guid atm, int amount, Guid request )
	{
		if ( atm != Guid.Empty && request != Guid.Empty ) Current?.RequestAtmMove( atm, amount, request, true );
	}

	/// <summary>Withdraw bank money as cash at an ATM. Answered by <c>BankResultReply</c>.</summary>
	internal static void RequestAtmWithdraw( Guid atm, int amount, Guid request )
	{
		if ( atm != Guid.Empty && request != Guid.Empty ) Current?.RequestAtmMove( atm, amount, request, false );
	}

	/// <summary>The last ten money movements. Answered by <c>BankActivityReply</c>.</summary>
	internal static void RequestAtmActivity( Guid atm, Guid request )
	{
		if ( atm != Guid.Empty && request != Guid.Empty ) Current?.RequestAtmHistory( atm, request );
	}

	/// <summary>Quote a bank transfer at an ATM. Uses the payment review flow: the answer is
	/// <c>PaymentReviewReply</c> or <c>PaymentReviewRefused</c>; confirm with <c>ConfirmPayment(code)</c>.</summary>
	internal static void RequestAtmTransfer( Guid atm, string recipientSteamId, string amount, Guid request )
	{
		if ( atm != Guid.Empty && request != Guid.Empty ) Current?.RequestAtmPayment( atm, recipientSteamId, amount, request );
	}

	/// <summary>Ask the host to open this ATM for the local player (Use). Answered by <c>AtmOpened</c> or a refusal.</summary>
	internal static void RequestAtmOpen( Guid atm )
	{
		if ( atm != Guid.Empty ) Current?.RequestAtmSession( atm );
	}

	/// <summary>Give carried cash to the player you are looking at. Answered by <c>BankResultReply</c> (GiveCash).</summary>
	[ConCmd( "rp_givecash", Help = "Give carried cash to the player you are looking at: rp_givecash <whole amount>." )]
	public static void GiveCash( string amount = "" )
	{
		Current?.RequestCashGift( amount, Guid.NewGuid(), 0 );
	}

	/// <summary>Give carried cash. <paramref name="recipient"/> is a SteamID64 within give range, or 0 for the player you
	/// are looking at. Answered by <c>BankResultReply</c> (GiveCash) with this request id.</summary>
	internal static void RequestGiveCash( string amount, Guid request, long recipient = 0 )
	{
		if ( request != Guid.Empty && recipient >= 0 ) Current?.RequestCashGift( amount, request, recipient );
	}

	/// <summary>
	/// The player a gift would reach: <paramref name="recipient"/> (a SteamID64) if they are within
	/// <paramref name="distance"/> of <paramref name="from"/>, or with 0 the nearest one <paramref name="from"/> faces.
	/// The host uses the same rule with GiveCashDistance; clients preview it with <see cref="DrnBanking.DefaultGiveDistance"/>.
	/// </summary>
	internal static Player FindGiveTarget( Player from, int distance, long recipient, Func<Player, bool> eligible = null )
	{
		if ( !from.IsValid() || from.Scene is null || distance <= 0 ) return null;
		var eye = from.EyeTransform;
		Player best = null;
		var bestDistance = float.MaxValue;
		foreach ( var other in from.Scene.GetAll<Player>() )
		{
			if ( !other.IsValid() || ReferenceEquals( other, from ) || other.GameObject.IsDestroyed || other.Health <= 0
				|| other.Network.Owner is not { } owner || (recipient != 0 && owner.SteamId.Value != recipient)
				|| (eligible is not null && !eligible( other )) ) continue;
			var to = other.WorldPosition + Vector3.Up * 40f - eye.Position;
			var length = to.Length;
			if ( length > distance || length <= 0 ) continue;
			if ( recipient == 0 && Vector3.Dot( to / length, eye.Forward ) < 0.9f ) continue;
			if ( length < bestDistance ) (best, bestDistance) = (other, length);
		}
		return best;
	}

#if !SERVER
	/// <summary>Preview: the player <c>rp_givecash</c> would reach now (the one the local player faces), or null.</summary>
	internal static Player LocalGiveTarget() =>
		FindGiveTarget( Player.FindLocalPlayer(), DrnBanking.DefaultGiveDistance, 0 );

	/// <summary>Preview: other live players within the default give range, nearest first, for a recipient list.</summary>
	internal static IReadOnlyList<Player> LocalGiveCandidates()
	{
		var local = Player.FindLocalPlayer();
		if ( !local.IsValid() || local.Scene is null ) return Array.Empty<Player>();
		return local.Scene.GetAll<Player>()
			.Where( x => x.IsValid() && !ReferenceEquals( x, local ) && x.Health > 0 && x.Network.Owner is not null
				&& (x.WorldPosition - local.WorldPosition).Length <= DrnBanking.DefaultGiveDistance )
			.OrderBy( x => (x.WorldPosition - local.WorldPosition).Length ).ToArray();
	}
#endif

	/// <summary>Donate: rp_donate &lt;city|business id|player&gt; &lt;amount&gt; [cash|bank]. Cash first unless a source is named.</summary>
	[ConCmd( "rp_donate", Help = "Donate to the city, a business or the player you are looking at: rp_donate <city|business id|player> <whole amount> [cash|bank]. Takes carried cash first, else the bank; a player gets cash only." )]
	public static void Donate( string target = "", string amount = "", string source = "" )
	{
		Current?.RequestDonation( target ?? "", amount ?? "", (byte)DrnBanking.DonateSource( source ), Guid.NewGuid() );
	}

	/// <summary>Donate <paramref name="amount"/> to <paramref name="target"/>: "city" (or empty) for the treasury, a business id,
	/// or "player" for the player you are looking at (cash, as give cash). Answered by <c>BankResultReply</c> (Donate, or
	/// GiveCash for a player) with this request id.</summary>
	internal static void RequestDonate( string target, string amount, DrnDonateFrom from, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestDonation( target ?? "", amount ?? "", (byte)from, request );
	}

	internal static void RequestCashPickup( Guid drop )
	{
		if ( drop != Guid.Empty ) Current?.RequestPickup( drop );
	}

	[Rpc.Host]
	private void RequestAtmSession( Guid atm )
	{
#if SERVER
		OpenAtmOnHost( Rpc.Caller, atm );
#else
		DevAtmOpen( Rpc.Caller, atm );
#endif
	}

	[Rpc.Host]
	private void RequestAtmMove( Guid atm, int amount, Guid request, bool deposit )
	{
#if SERVER
		AtmMoveOnHost( Rpc.Caller, atm, amount, request, deposit );
#else
		DevAtmMove( Rpc.Caller, atm, amount, request, deposit );
#endif
	}

	[Rpc.Host]
	private void RequestAtmHistory( Guid atm, Guid request )
	{
#if SERVER
		AtmHistoryOnHost( Rpc.Caller, atm, request );
#else
		DevAtmHistory( Rpc.Caller, atm, request );
#endif
	}

	[Rpc.Host]
	private void RequestAtmPayment( Guid atm, string recipient, string amount, Guid request )
	{
#if SERVER
		using var screen = ScreenReplies();
		AtmPaymentOnHost( Rpc.Caller, atm, recipient, amount, request );
#else
		DevAtmPayment( Rpc.Caller, atm, recipient, amount, request );
#endif
	}

	[Rpc.Host]
	private void RequestCashGift( string amount, Guid request, long recipient )
	{
#if SERVER
		GiveCashOnHost( Rpc.Caller, amount, request, recipient );
#else
		DevGiveCash( Rpc.Caller, amount, request, recipient );
#endif
	}

	[Rpc.Host]
	private void RequestDonation( string target, string amount, byte from, Guid request )
	{
#if SERVER
		DonateOnHost( Rpc.Caller, target, amount, (DrnDonateFrom)from, request );
#else
		DevDonate( Rpc.Caller, target, amount, (DrnDonateFrom)from, request );
#endif
	}

	[Rpc.Host]
	private void RequestPickup( Guid drop )
	{
#if SERVER
		PickupOnHost( Rpc.Caller, drop );
#else
		DevPickup( Rpc.Caller, drop );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveBankBalances( Guid recipient, long account, long notice, long cash, long bank )
	{
#if !SERVER
		if ( !BankReplyFor( recipient ) || account <= 0 || Connection.Local is not { } local
			|| local.SteamId.Value != account || notice <= lastBankNotice ) return;
		lastBankNotice = notice;
		// Negative values withdraw the display (one-balance server, or no ready profile).
		localBank = (local, cash < 0 ? null : cash, bank < 0 ? null : bank);
		BankBalancesChanged?.Invoke();
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveAtmOpened( Guid recipient, Guid atm, string label, long cash, long bank,
		int depositFee, int withdrawFee, int transferFee, int maxPerTransaction, int dailyLimit, long spentToday, int useDistance )
	{
#if !SERVER
		if ( !BankReplyFor( recipient ) || atm == Guid.Empty || cash < 0 || bank < 0 ) return;
		AtmOpened?.Invoke( new DrnAtmSnapshot( atm, label is { Length: <= 32 } ? label : null, cash, bank,
			Math.Clamp( depositFee, 0, 100 ), Math.Clamp( withdrawFee, 0, 100 ), Math.Clamp( transferFee, 0, 100 ),
			Math.Max( 0, maxPerTransaction ), Math.Max( 0, dailyLimit ), Math.Max( 0, spentToday ),
			Math.Clamp( useDistance, 1, 1024 ) ) );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveBankResult( Guid recipient, Guid request, byte action, byte refusal, long cash, long bank )
	{
#if !SERVER
		if ( !BankReplyFor( recipient ) || request == Guid.Empty
			|| !Enum.IsDefined( typeof( DrnBankAction ), action ) || !Enum.IsDefined( typeof( DrnBankRefusal ), refusal ) ) return;
		BankResultReply?.Invoke( request, (DrnBankAction)action, (DrnBankRefusal)refusal, cash, bank );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveBankActivity( Guid recipient, Guid request, string rows )
	{
#if !SERVER
		if ( !BankReplyFor( recipient ) || request == Guid.Empty ) return;
		BankActivityReply?.Invoke( request, DrnBanking.Unpack( rows ) );
#endif
	}

#if !SERVER
	// Joined clients only, plus the editor host in a dev session (see HostIgnoresOwnReplies).
	private bool BankReplyFor( Guid recipient ) =>
		recipient != Guid.Empty && !HostIgnoresOwnReplies && HasLocalRecipient( recipient );

	// Editor dev session (GameManager.Banking.Dev.cs). Removed by the compiler where no implementation is built.
	partial void DevAtmOpen( Connection caller, Guid atm );
	partial void DevAtmMove( Connection caller, Guid atm, int amount, Guid request, bool deposit );
	partial void DevAtmHistory( Connection caller, Guid atm, Guid request );
	partial void DevAtmPayment( Connection caller, Guid atm, string recipient, string amount, Guid request );
	partial void DevGiveCash( Connection caller, string amount, Guid request, long recipient );
	partial void DevPickup( Connection caller, Guid id );
	partial void DevDonate( Connection caller, string target, string amount, DrnDonateFrom from, Guid request );
#endif
}
