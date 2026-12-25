using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// M-menu Payments page. The host owns every check: the page asks for a quote
/// (GameManager.RequestPaymentReview), shows the PaymentReviewReply, and confirms or cancels
/// that exact code. The outcome comes from PaymentResultReply; no reply in time shows as unconfirmed.
/// </summary>
public partial class DrnPaymentsPage
{
	public sealed record Recipient( long Account, string Name, string Detail );
	private sealed record Review( Guid Request, Guid Code, long Account, string Name, int Amount, double Expires, int Fee = 0 )
	{
		/// <summary>What the sender pays: the amount plus the bank transfer fee.</summary>
		public long Total => (long)Amount + Fee;
	}

	// The bank transfer fee the host sends just before the quote (GameManager.PaymentReviewFee); none means no fee.
	private (Guid Request, Guid Code, int Fee) lastFee;

	private void ReceiveFee( Guid request, Guid code, int fee ) => lastFee = (request, code, Math.Max( 0, fee ));

	private int FeeFor( Guid request, Guid code ) => lastFee.Request == request && lastFee.Code == code ? lastFee.Fee : 0;
	private enum Outcome { Sent, Paid, Refused, Unknown, Cancelled }
	private sealed class Result
	{
		public string Name;
		public int Amount;
		public Guid Code;
		public string Reason;
		public double Sent;
		public Outcome State;
		public bool Cash;
	}

	private const int QuoteSeconds = 30;
	private const double ReplySeconds = 6;

	// Receipts view (DrnPaymentsPage.Receipts.cs, U4-07). Empty where that file isn't compiled (the offline Client suite).
	partial void TickReceipts( double now );
	partial void TickColumns();
	partial void HashReceipts( ref HashCode hash );
	partial void RefreshReceipts();
	partial void UnsubscribeReceipts();
	partial void UnsubscribeDonate();
	partial void HashDonate( ref HashCode hash );
#if !SERVER
	// The editor dev session's stand-in recipient (GameManager.DevPaymentRecipient); the session has one player.
	private const long DevRecipient = 1000000000000001;
#endif
	private static readonly int[] Presets = { 10, 50, 100, 500 };
	// Amount chips; the tab id is the amount itself, so typing a preset value selects its chip.
	private static readonly List<DrnTabs.Tab> PresetTabs =
		Presets.Select( v => new DrnTabs.Tab( v.ToString( CultureInfo.InvariantCulture ), DrnFormat.Money( v ) ) ).ToList();

	private readonly List<Recipient> recipients = new();
	// One list for the client session, so Recent survives closing and reopening the menu.
	private static readonly List<Result> sessionResults = new();
	private readonly List<Result> results = sessionResults;
	private Recipient selected;
	private string searchText = "";
	private string filter
	{
		get => searchText;
		set
		{
			searchText = value ?? "";
			if ( selected != null && !VisibleRecipients().Contains( selected ) ) selected = null;
		}
	}
	private long requestedAccount;
	private string amount = "";
	private string problem;
	private bool waiting;
	private Guid pendingRequest;
	private double pendingSince;
	private Review review;
	private double nextScan;

	public DrnPaymentsPage() => AddClass( "drn-payments-page" );

	// One-shot recipient handoff (CityGuide.TryOpenPaymentRecipient, a "Pay" action on a player).
	// Local selection only: the server still reviews the account and amount.
	private static (long Account, double Until)? prefill;

	/// <summary>Select this connected player's SteamID64 on the page's next scan. Unused handoffs expire after 10 s.</summary>
	public static void PrefillRecipient( long account ) =>
		prefill = account > 0 ? (account, RealTime.NowDouble + 10) : null;

#if !SERVER
	// Cash and bank when the server runs banking; payments come from the bank, gifts from cash.
	private static (long? Cash, long? Bank) Balances => GameManager.LocalBankBalances;
	private static long? Wallet => Balances.Bank ?? GameManager.LocalHudEconomy.Wallet;
#else
	private static (long? Cash, long? Bank) Balances => default;
	private static long? Wallet => null;
#endif

	/// <summary>Bank transfer, or cash handed to a nearby player (banking servers only).</summary>
	private enum Kind { Bank, Cash }
	private Kind kind = Kind.Bank;
	private static readonly IReadOnlyList<DrnTabs.Tab> KindTabs = new List<DrnTabs.Tab>
	{
		new( nameof( Kind.Bank ), "Bank transfer", "account_balance" ),
		new( nameof( Kind.Cash ), "Give cash", "volunteer_activism" ),
	};

	private static bool CashOn => Balances.Cash != null;

	// The balance the current kind spends.
	private long? Spendable => kind == Kind.Cash ? Balances.Cash : Wallet;

	private string WalletLine => Balances is { Cash: { } cash, Bank: { } bank }
		? $"Cash {DrnFormat.Money( cash )} · Bank {DrnFormat.Money( bank )}"
		: Wallet is { } wallet ? $"Wallet {DrnFormat.Money( wallet )}" : null;

	// Always present under the amount field, so an error replaces this line rather than pushing the chips down.
	private string AmountHint => Spendable is not { } most ? "Waiting for your balance"
		: kind == Kind.Cash ? $"Whole dollars, up to {DrnFormat.Money( most )} in cash"
		: CashOn ? $"Whole dollars, up to {DrnFormat.Money( most )} from your bank"
		: $"Whole dollars, up to {DrnFormat.Money( most )}";

	private string SendText => waiting ? "Waiting for the server…"
		: kind == Kind.Cash ? (ParsedAmount is { } value ? $"Give {DrnFormat.Money( value )} cash" : "Give cash")
		: "Review payment";

	private void ChooseKind( string id )
	{
		if ( !Enum.TryParse<Kind>( id, out var next ) || next == kind || waiting || review != null ) return;
		kind = next;
		selected = null;
		filter = "";
		problem = null;
		ScanRecipients();
	}

	// The error state is also forced in the dev session (R-24), so its words depend on the connection, not the state.
	private static bool Connected => Connection.Local is not null && GameManager.Current is not null;

	private DrnPage.Status PageState
	{
		get
		{
			var state = Connection.Local is null || GameManager.Current is null ? DrnPage.Status.Error : DrnPage.Status.Ready;
			ForcePageState( ref state );
			return state;
		}
	}

	// Editor dev session (R-24): DrnPaymentsPage.Forced.cs.
	partial void ForcePageState( ref DrnPage.Status state );

	private List<Recipient> People => VisibleRecipients().ToList();

	private IEnumerable<Recipient> VisibleRecipients()
	{
		var term = filter?.Trim() ?? "";
		return term.Length == 0 ? recipients
			: recipients.Where( r => r.Name.Contains( term, StringComparison.OrdinalIgnoreCase ) );
	}

	private int? ParsedAmount =>
		int.TryParse( amount, NumberStyles.None, CultureInfo.InvariantCulture, out var value ) && value > 0 ? value : null;

	private bool CanReview => !waiting && review == null && selected != null && ParsedAmount != null && Spendable != null
		&& VisibleRecipients().Contains( selected );

	private void Choose( Recipient person )
	{
		if ( review != null || person == null || !VisibleRecipients().Contains( person ) ) return;
		selected = person;
		problem = null;
	}

	private void Refresh()
	{
		ScanRecipients();
		problem = null;
		RefreshReceipts();
	}

	private void ScanRecipients()
	{
		recipients.Clear();
		var local = Connection.Local;
		if ( kind == Kind.Cash )
		{
#if !SERVER
			// Live players within give reach, nearest first (the host checks its own GiveCashDistance).
			foreach ( var near in GameManager.LocalGiveCandidates() )
			{
				if ( near?.Network.Owner is not { } owner || owner == local || owner.SteamId.Value == 0 ) continue;
				var job = PlayerData.For( owner )?.PublicJobLabel;
				recipients.Add( new( (long)owner.SteamId.Value, owner.DisplayName ?? "Player", string.IsNullOrWhiteSpace( job ) ? "Nearby" : job ) );
			}
#endif
		}
		else
		{
			foreach ( var player in Connection.All )
			{
				if ( player is null || player == local || player.SteamId.Value == 0 ) continue;
				var job = PlayerData.For( player )?.PublicJobLabel;
				recipients.Add( new( (long)player.SteamId.Value, player.DisplayName ?? "Player",
					string.IsNullOrWhiteSpace( job ) ? null : job ) );
			}
		}
#if !SERVER
		if ( DrnDevSession.Active )
			recipients.Add( new( DevRecipient, "Test recipient", "Editor dev session" ) );
#endif
		recipients.Sort( ( a, b ) => string.Compare( a.Name, b.Name, StringComparison.OrdinalIgnoreCase ) );
		if ( selected != null ) selected = VisibleRecipients().FirstOrDefault( r => r.Account == selected.Account );
		if ( prefill is { } handoff )
		{
			prefill = null;
			if ( RealTime.NowDouble <= handoff.Until && review is null && !waiting
				&& recipients.FirstOrDefault( r => r.Account == handoff.Account ) is { } match )
			{
				filter = "";
				selected = match;
				problem = null;
			}
		}
	}

	private void RequestReview()
	{
		if ( !CanReview || ParsedAmount is not { } value ) return;
		if ( Spendable is { } most && value > most )
		{
			problem = kind == Kind.Cash ? $"You carry {DrnFormat.Money( most )} in cash." : $"You have {DrnFormat.Money( most )}.";
			return;
		}
		if ( kind == Kind.Cash )
		{
			GiveCash( value );
			return;
		}
		problem = null;
		waiting = true;
		requestedAccount = selected.Account;
		pendingRequest = Guid.NewGuid();
		pendingSince = RealTime.NowDouble;
		Subscribe();
		GameManager.RequestPaymentReview( requestedAccount.ToString( CultureInfo.InvariantCulture ),
			value.ToString( CultureInfo.InvariantCulture ), pendingRequest );
	}

	// Cash goes straight to the host (no quote): GameManager.RequestGiveCash, answered by BankResultReply (GiveCash).
	private void GiveCash( int value )
	{
		problem = null;
		var request = Guid.NewGuid();
		Subscribe();
		// Record first: the editor dev host answers inside the send call.
		AddResult( new Result { Name = selected.Name, Amount = value, Code = request, Sent = RealTime.NowDouble, State = Outcome.Sent, Cash = true } );
		amount = "";
#if !SERVER
		GameManager.RequestGiveCash( value.ToString( CultureInfo.InvariantCulture ), request, selected.Account );
#endif
	}

	private void ReceiveBankResult( Guid request, DrnBankAction action, DrnBankRefusal refusal, long cash, long bank )
	{
		if ( action != DrnBankAction.GiveCash ) return;
		var row = results.FirstOrDefault( r => r.Cash && r.Code == request && r.State == Outcome.Sent );
		if ( row is null ) return;
		row.State = refusal == DrnBankRefusal.None ? Outcome.Paid : Outcome.Refused;
		if ( refusal != DrnBankRefusal.None ) row.Reason = DrnBanking.Reason( refusal ).TrimEnd( '.' );
	}

	private void ReceiveReview( Guid request, string account, int value, Guid code )
	{
		if ( !waiting || request != pendingRequest ) return;
		waiting = false;
		// A search or a new selection can supersede the request while the host is quoting it.
		if ( selected is not { } person || person.Account != requestedAccount )
		{
			GameManager.CancelPaymentReview( code );
			return;
		}
		// The host quotes the account it resolved; show it only when it is the player we asked about.
		if ( account != person.Account.ToString( CultureInfo.InvariantCulture ) )
		{
			GameManager.CancelPaymentReview( code );
			DrnNotify.Show( DrnNotifyKind.Error, "The server quoted a different player. Nothing was sent.", key: "payment" );
			return;
		}
		review = new( request, code, person.Account, person.Name, value, RealTime.NowDouble + QuoteSeconds, FeeFor( request, code ) );
	}

	// The host refused to quote (recipient not ready, balance, amount). Show its reason at once.
	private void ReceiveRefusal( Guid request, string message )
	{
		if ( !waiting || request != pendingRequest ) return;
		waiting = false;
		DrnNotify.Show( DrnNotifyKind.Warning, DrnCommerceText.Reason( message, "The server didn't quote this payment." ), key: "payment" );
	}

	private void ConfirmReview()
	{
		if ( review is not { } quote ) return;
		review = null;
		if ( RealTime.NowDouble > quote.Expires )
		{
			DrnNotify.Show( DrnNotifyKind.Warning, "That quote expired. Review again.", key: "payment" );
			return;
		}
		// Record first: the editor dev host answers inside the send call.
		AddResult( new Result
		{
			Name = quote.Name, Amount = quote.Amount, Code = quote.Code,
			Sent = RealTime.NowDouble, State = Outcome.Sent
		} );
		GameManager.ScreenConfirmPayment( quote.Code.ToString( "N" ) );
		amount = "";
	}

	private void ReceiveResult( Guid code, bool completed, string message )
	{
		var row = results.FirstOrDefault( r => r.Code == code && r.State == Outcome.Sent );
		if ( row is null ) return;
		row.State = completed ? Outcome.Paid : Outcome.Refused;
		if ( !completed ) row.Reason = DrnCommerceText.Reason( message, null );
	}

	private void CancelReview()
	{
		if ( review is not { } quote ) return;
		review = null;
		GameManager.CancelPaymentReview( quote.Code );
	}

	private void AddResult( Result row )
	{
		results.Insert( 0, row );
		if ( results.Count > 5 ) results.RemoveAt( 5 );
	}

	private string ReviewCountdown( Review quote )
	{
		var left = Math.Max( 0, (int)Math.Ceiling( quote.Expires - RealTime.NowDouble ) );
		return $"Expires in {left}s";
	}

	private static string ResultDetail( Result row ) =>
		string.IsNullOrEmpty( row.Reason ) ? DrnFormat.Money( row.Amount ) : $"{DrnFormat.Money( row.Amount )} · {row.Reason}";

	private static string ResultIcon( Result row ) => row.State switch
	{
		Outcome.Paid => row.Cash ? "volunteer_activism" : "check_circle",
		Outcome.Sent => "hourglass_empty",
		Outcome.Cancelled => "block",
		Outcome.Refused => "error",
		_ => "help",
	};

	private static string ResultBadge( Result row ) => row.State switch
	{
		Outcome.Paid => row.Cash ? "Given" : "Paid",
		Outcome.Sent => "Sent",
		Outcome.Cancelled => "Cancelled",
		Outcome.Refused => "Refused",
		_ => "Unconfirmed",
	};

	private static DrnBadge.Tone ResultTone( Result row ) => row.State switch
	{
		Outcome.Paid => DrnBadge.Tone.Success,
		Outcome.Sent => DrnBadge.Tone.Neutral,
		Outcome.Unknown => DrnBadge.Tone.Warning,
		Outcome.Refused => DrnBadge.Tone.Danger,
		_ => DrnBadge.Tone.Neutral,
	};

	public override void Tick()
	{
		base.Tick();
		TickColumns();
		if ( kind == Kind.Cash && !CashOn ) ChooseKind( nameof( Kind.Bank ) );
		var now = RealTime.NowDouble;
		TickReceipts( now );
		if ( now >= nextScan || prefill != null )
		{
			nextScan = now + 2;
			ScanRecipients();
		}
		if ( waiting && now - pendingSince > ReplySeconds )
		{
			waiting = false;
			DrnNotify.Show( DrnNotifyKind.Error, "The server didn't quote this payment. Check the amount and your balance.", key: "payment" );
		}
		if ( review is { } quote && now > quote.Expires )
		{
			review = null;
			DrnNotify.Show( DrnNotifyKind.Warning, "That quote expired. Review again.", key: "payment" );
		}
		foreach ( var row in results )
		{
			if ( row.State != Outcome.Sent ) continue;
			// The host can drop a confirmation silently (pacing, profile not ready).
			if ( now - row.Sent > ReplySeconds )
				row.State = Outcome.Unknown;
		}
	}

	protected override int BuildHash()
	{
		var hash = new HashCode();
		hash.Add( PageState );
		hash.Add( Wallet );
		hash.Add( Balances );
		hash.Add( kind );
		hash.Add( filter );
		hash.Add( amount );
		hash.Add( problem );
		hash.Add( waiting );
		hash.Add( selected );
		hash.Add( review );
		if ( review is { } quote ) hash.Add( (int)Math.Ceiling( quote.Expires - RealTime.NowDouble ) );
		foreach ( var r in recipients ) hash.Add( r );
		foreach ( var r in results ) { hash.Add( r.State ); hash.Add( r.Reason ); hash.Add( r ); }
		HashReceipts( ref hash );
		HashDonate( ref hash );
		return hash.ToHashCode();
	}

	public override void OnDeleted()
	{
		Unsubscribe();
		UnsubscribeReceipts();
		UnsubscribeDonate();
		if ( review is { } quote ) GameManager.CancelPaymentReview( quote.Code );
		review = null;
		base.OnDeleted();
	}

#if !SERVER
	private bool subscribed;
#endif

	private void Subscribe()
	{
#if !SERVER
		if ( subscribed ) return;
		subscribed = true;
		GameManager.PaymentReviewFee += ReceiveFee;
		GameManager.PaymentReviewReply += ReceiveReview;
		GameManager.PaymentReviewRefused += ReceiveRefusal;
		GameManager.PaymentResultReply += ReceiveResult;
		GameManager.BankResultReply += ReceiveBankResult;
#endif
	}

	private void Unsubscribe()
	{
#if !SERVER
		if ( !subscribed ) return;
		subscribed = false;
		GameManager.PaymentReviewFee -= ReceiveFee;
		GameManager.PaymentReviewReply -= ReceiveReview;
		GameManager.PaymentReviewRefused -= ReceiveRefusal;
		GameManager.PaymentResultReply -= ReceiveResult;
		GameManager.BankResultReply -= ReceiveBankResult;
#endif
	}
}
