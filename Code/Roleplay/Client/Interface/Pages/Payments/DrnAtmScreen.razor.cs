using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// The ATM screen inside <see cref="DrnAtmOverlay"/>. Shows the host's cash and bank, sends Deposit and Withdraw as
/// <c>GameManager.RequestAtmDeposit/RequestAtmWithdraw</c> (answered by <c>BankResultReply</c>), Transfer through the
/// payment review (<c>RequestAtmTransfer</c>, then <c>ConfirmPayment</c> or <c>CancelPaymentReview</c>), and the last
/// ten movements (<c>RequestAtmActivity</c>). Client checks only spare a round trip; the host decides.
/// </summary>
public partial class DrnAtmScreen
{
	private enum Mode { Deposit, Withdraw, Transfer }
	private enum Load { Loading, Ready, Failed }
	private sealed record Person( long Account, string Name, string Detail );
	private sealed record Review( Guid Request, Guid Code, long Account, string Name, int Amount, double Expires, int Fee = 0 )
	{
		/// <summary>What the sender pays: the amount plus the bank transfer fee.</summary>
		public long Total => (long)Amount + Fee;
	}

	// The bank transfer fee the host sends just before the quote (GameManager.PaymentReviewFee); none means no fee.
	private (Guid Request, Guid Code, int Fee) lastFee;

	private void ReceiveFee( Guid request, Guid code, int fee ) => lastFee = (request, code, Math.Max( 0, fee ));

	private int FeeFor( Guid request, Guid code ) => lastFee.Request == request && lastFee.Code == code ? lastFee.Fee : 0;

	private const int QuoteSeconds = 30;
	private const double ReplySeconds = 6;
	private static readonly int[] Presets = { 20, 50, 100, 500 };
	private static readonly IReadOnlyList<DrnTabs.Tab> ModeTabs = new List<DrnTabs.Tab>
	{
		new( nameof( Mode.Deposit ), "Deposit", "south" ),
		new( nameof( Mode.Withdraw ), "Withdraw", "north" ),
		new( nameof( Mode.Transfer ), "Transfer", "swap_horiz" ),
	};
	private static readonly IReadOnlyList<DrnTabs.Tab> ScreenTabs = new List<DrnTabs.Tab>
	{
		new( "account", "Account", "account_balance_wallet" ),
		new( "activity", "Activity", "history" ),
	};
#if !SERVER
	// The editor dev session's stand-in recipient (GameManager.DevPaymentRecipient).
	private const long DevRecipient = 1000000000000001;
#endif

	/// <summary>Rules and balances the host opened the ATM with. A new snapshot resets the screen.</summary>
	[Parameter] public DrnAtmSnapshot Snapshot { get; set; }
	/// <summary>Close the overlay (Close button).</summary>
	[Parameter] public Action Closed { get; set; }

	[Parameter] public bool Terminal { get; set; }
	[Parameter] public Func<bool> CanTouch { get; set; }

	private enum View { Home, Amount, Recipient, History }
	private View view;
	private int page;
	private const int Rows = 4;
	private bool Waiting => pending != Guid.Empty || sentCode != Guid.Empty;
	private static readonly string[] Digits = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "Clear", "0", "Del" };

	// Ignore clicks queued for a previous session, page or transfer quote.
	private void Touch( View source, Action action, Review expected = null )
	{
		if ( source != view || Waiting || !ReferenceEquals( expected, review ) ||
			CanTouch?.Invoke() != true ) return;
		PlayTerminalCue( "tap" );
		action();
	}

	partial void PlayTerminalCue( string cue );

	private void Navigate( View next )
	{
		page = 0;
		problem = null;
		view = next;
	}

	// Recent activity has its own tab and shows nowhere else; opening it asks the host for fresh rows.
	private void ShowTab( string id )
	{
		if ( id != "activity" ) { Navigate( View.Home ); return; }
		Navigate( View.History );
		LoadActivity();
	}

	private void Begin( Mode next )
	{
		ChooseMode( next.ToString() );
		amount = "";
		selected = null;
		filter = "";
		Navigate( next == Mode.Transfer ? View.Recipient : View.Amount );
	}

	// A preset or "All" chip fills the amount; a disabled one does nothing.
	private void Preset( DrnTabs.Tab chip )
	{
		if ( chip.Disabled ) return;
		amount = chip.Id;
		problem = null;
	}

	// What one press deposits: all carried cash, or the owner's limit per deposit when that is lower.
	private long QuickAmount => Math.Clamp( Snapshot.MaxPerTransaction > 0 ? Math.Min( cash, Snapshot.MaxPerTransaction ) : cash, 0, 999_999_999 );

	private string QuickText => Waiting ? "Waiting for the bank…"
		: cash <= 0 ? "No cash to deposit"
		: QuickAmount < cash ? $"Deposit {DrnBanking.Money( QuickAmount )} · most per deposit"
		: $"Deposit all cash · {DrnBanking.Money( cash )}";

	// One press sends the deposit at once and stays on this screen; the bank's answer is a notification.
	private void QuickDeposit()
	{
		if ( cash <= 0 || Waiting ) return;
		ChooseMode( nameof( Mode.Deposit ) );
		amount = QuickAmount.ToString( CultureInfo.InvariantCulture );
		Send();
	}

	private void EnterDigit( string digit )
	{
		if ( digit == "Clear" ) amount = "";
		else if ( digit == "Del" ) amount = amount.Length == 0 ? "" : amount[..^1];
		else if ( amount.Length < 9 && (amount.Length > 0 || digit != "0") ) amount += digit;
		problem = null;
	}

	private void PickRecipient( Person candidate )
	{
		ScanRecipients();
		if ( !recipients.Contains( candidate ) ) return;
		Choose( candidate );
		Navigate( View.Amount );
	}

	private void SubmitAmount()
	{
		if ( mode == Mode.Transfer )
		{
			ScanRecipients();
			if ( selected == null ) { Navigate( View.Recipient ); return; }
		}
		if ( CanSend ) Send();
	}

	private DrnAtmSnapshot? applied;
	private long cash, bank, spentToday;
	private Mode mode = Mode.Deposit;
	private string amount = "";
	private string problem; // local amount check only; the bank's answers are notifications
	private Guid pending;
	private Mode pendingMode;
	private int pendingAmount;
	private double pendingSince;

	private readonly List<Person> recipients = new();
	private Person selected;
	private string filter = "";
	private Review review;
	private double nextScan;

	private readonly List<DrnBankActivityRow> activity = new();
	private Load activityState = Load.Loading;

	// Editor dev session (DrnAtmScreen.Dev.cs): forced loading or error for Recent activity. Empty in builds without it.
#if !SERVER
	partial void DevForceActivity( ref bool forced );
	partial void DevTick( double now );
#endif
	private Guid activityRequest;
	private double activitySince;

	public DrnAtmScreen() => AddClass( "drn-atm-screen" );

	private string Title => string.IsNullOrWhiteSpace( Snapshot.Label ) ? "ATM" : Snapshot.Label;

	private string ModeId => mode.ToString();

	private void ChooseMode( string id )
	{
		if ( !Enum.TryParse<Mode>( id, out var next ) || next == mode || pending != Guid.Empty || review != null ) return;
		mode = next;
		amount = "";
		problem = null;
		if ( mode == Mode.Transfer ) ScanRecipients();
	}

	// One line of rules: fees and limits, only those that apply.
	private string RulesLine
	{
		get
		{
			var parts = new List<string>();
			if ( Snapshot.DepositFeePercent > 0 ) parts.Add( $"Deposit fee {Snapshot.DepositFeePercent}%" );
			if ( Snapshot.WithdrawFeePercent > 0 ) parts.Add( $"Withdraw fee {Snapshot.WithdrawFeePercent}%" );
			if ( Snapshot.TransferFeePercent > 0 ) parts.Add( $"Transfer fee {Snapshot.TransferFeePercent}%" );
			if ( Snapshot.MaxPerTransaction > 0 ) parts.Add( $"Up to {DrnBanking.Money( Snapshot.MaxPerTransaction )} each" );
			if ( DailyLeft is { } left ) parts.Add( $"{DrnBanking.Money( left )} left today" );
			return parts.Count == 0 ? "Deposit, withdraw or transfer" : string.Join( " · ", parts );
		}
	}

	private long? DailyLeft => Snapshot.DailyLimit > 0 ? Math.Max( 0, Snapshot.DailyLimit - spentToday ) : null;

	private int FeePercent => mode switch
	{
		Mode.Deposit => Snapshot.DepositFeePercent,
		Mode.Withdraw => Snapshot.WithdrawFeePercent,
		_ => Snapshot.TransferFeePercent,
	};

	private int? ParsedAmount =>
		int.TryParse( amount, NumberStyles.None, CultureInfo.InvariantCulture, out var value ) && value > 0 ? value : null;

	// The largest amount the host would accept now, for the "All" chip.
	private long MostAllowed
	{
		get
		{
			long most = mode == Mode.Deposit ? cash
				: FeePercent > 0 ? bank * 100 / (100 + FeePercent) : bank;
			while ( mode != Mode.Deposit && most > 0 && most + DrnBanking.Fee( most, FeePercent ) > bank ) most--;
			// The start rounds down; a fee that rounds down too can leave room for a little more (bank 99 at 1%: 99 + 0 fits).
			while ( mode != Mode.Deposit && most < bank && most + 1 + DrnBanking.Fee( most + 1, FeePercent ) <= bank ) most++;
			if ( Snapshot.MaxPerTransaction > 0 ) most = Math.Min( most, Snapshot.MaxPerTransaction );
			if ( mode != Mode.Deposit && DailyLeft is { } left ) most = Math.Min( most, left );
			return Math.Clamp( most, 0, 999_999_999 );
		}
	}

	private IReadOnlyList<DrnTabs.Tab> AmountTabs
	{
		get
		{
			var tabs = Presets.Select( v => new DrnTabs.Tab( v.ToString( CultureInfo.InvariantCulture ), DrnBanking.Money( v ) ) ).ToList();
			var most = MostAllowed;
			tabs.Add( new DrnTabs.Tab( most.ToString( CultureInfo.InvariantCulture ), mode == Mode.Deposit ? "All cash" : "Most",
				Disabled: most <= 0 ) );
			return tabs;
		}
	}

	// Under the field: what the amount will do with fees. An error replaces it (one line, no shift).
	private string AmountHint
	{
		get
		{
			if ( ParsedAmount is not { } value )
				return mode == Mode.Deposit ? $"You carry {DrnBanking.Money( cash )}" : $"Bank {DrnBanking.Money( bank )}";
			var fee = DrnBanking.Fee( value, FeePercent );
			return mode switch
			{
				Mode.Deposit => fee > 0 ? $"{DrnBanking.Money( value - fee )} reaches your bank after the {DrnBanking.Money( fee )} fee" : $"{DrnBanking.Money( value )} moves from cash to bank",
				Mode.Withdraw => fee > 0 ? $"{DrnBanking.Money( value + fee )} leaves your bank, fee included" : $"{DrnBanking.Money( value )} moves from bank to cash",
				_ => fee > 0 ? $"{DrnBanking.Money( value + fee )} leaves your bank, fee included" : $"{DrnBanking.Money( value )} leaves your bank",
			};
		}
	}

	private string ActionText
	{
		get
		{
			if ( pending != Guid.Empty ) return "Waiting for the bank…";
			var shown = ParsedAmount is { } value ? $" {DrnBanking.Money( value )}" : "";
			return mode switch
			{
				Mode.Deposit => $"Deposit{shown}",
				Mode.Withdraw => $"Withdraw{shown}",
				_ => "Review transfer",
			};
		}
	}

	private string ActionIcon => mode switch { Mode.Deposit => "south", Mode.Withdraw => "north", _ => "receipt_long" };

	private bool CanSend => pending == Guid.Empty && ParsedAmount != null && (mode != Mode.Transfer || selected != null);

	private List<Person> People
	{
		get
		{
			var term = filter?.Trim() ?? "";
			return (term.Length == 0 ? recipients
				: recipients.Where( r => r.Name.Contains( term, StringComparison.OrdinalIgnoreCase ) )).ToList();
		}
	}

	private void Choose( Person person )
	{
		selected = person;
		problem = null;
	}

	private void Close() => Closed?.Invoke();

	private static void Notify( DrnNotifyKind kind, string text ) => DrnNotify.Show( kind, text, key: "atm" );

	protected override void OnParametersSet()
	{
		base.OnParametersSet();
		if ( applied is { } last && last == Snapshot ) return;
		var sameAtm = applied is { } previous && previous.Atm == Snapshot.Atm;
		applied = Snapshot;
		cash = Snapshot.Cash;
		bank = Snapshot.Bank;
#if !SERVER
		observedBank = GameManager.LocalBankBalances.Bank;
#endif
		spentToday = Snapshot.SpentToday;
		if ( sameAtm ) return;
		view = View.Home;
		page = 0;
		mode = Mode.Deposit;
		amount = "";
		problem = null;
		pending = Guid.Empty;
		CancelReview();
		Subscribe();
	}

	// Client checks that match the host's reasons; the host still decides.
	private DrnBankRefusal LocalCheck( int value )
	{
		var fee = DrnBanking.Fee( value, FeePercent );
		if ( Snapshot.MaxPerTransaction > 0 && value > Snapshot.MaxPerTransaction ) return DrnBankRefusal.OverTransactionLimit;
		if ( mode == Mode.Deposit ) return value > cash ? DrnBankRefusal.NotEnoughCash : DrnBankRefusal.None;
		if ( value + fee > bank ) return DrnBankRefusal.NotEnoughBank;
		if ( DailyLeft is { } left && value > left ) return DrnBankRefusal.OverDailyLimit;
		return DrnBankRefusal.None;
	}

	private void Send()
	{
		if ( !CanSend || ParsedAmount is not { } value ) return;
		var local = LocalCheck( value );
		if ( local != DrnBankRefusal.None )
		{
			PlayTerminalCue( "decline" );
			problem = DrnBanking.Reason( local );
			return;
		}
		problem = null;
		pending = Guid.NewGuid();
		pendingMode = mode;
		pendingAmount = value;
		pendingSince = RealTime.NowDouble;
		// Record first: the editor dev host answers inside the send call.
		switch ( mode )
		{
			case Mode.Deposit: GameManager.RequestAtmDeposit( Snapshot.Atm, value, pending ); break;
			case Mode.Withdraw: GameManager.RequestAtmWithdraw( Snapshot.Atm, value, pending ); break;
			default:
				GameManager.RequestAtmTransfer( Snapshot.Atm, selected.Account.ToString( CultureInfo.InvariantCulture ),
					value.ToString( CultureInfo.InvariantCulture ), pending );
				break;
		}
	}

	private void ReceiveResult( Guid request, DrnBankAction action, DrnBankRefusal refusal, long newCash, long newBank )
	{
		// A refused activity request (out of range, busy) answers here instead of BankActivityReply.
		if ( request == activityRequest && activityRequest != Guid.Empty )
		{
			activityRequest = Guid.Empty;
			activityState = Load.Failed;
			return;
		}
		if ( request != pending || pending == Guid.Empty ) return;
		pending = Guid.Empty;
		if ( refusal != DrnBankRefusal.None )
		{
			PlayTerminalCue( "decline" );
			Notify( DrnNotifyKind.Warning, DrnBanking.Reason( refusal ) );
			return;
		}
		if ( pendingMode == Mode.Deposit && action == DrnBankAction.Deposit ) PlayTerminalCue( "deposit" );
		if ( pendingMode == Mode.Withdraw && action == DrnBankAction.Withdraw ) PlayTerminalCue( "withdraw" );
		cash = Math.Max( 0, newCash );
		bank = Math.Max( 0, newBank );
		if ( pendingMode == Mode.Withdraw ) spentToday += pendingAmount;
		Notify( DrnNotifyKind.Money, pendingMode == Mode.Deposit ? $"Deposited {DrnBanking.Money( pendingAmount )}." : $"Withdrew {DrnBanking.Money( pendingAmount )}." );
		amount = "";
		LoadActivity();
	}

	private void ReceiveReview( Guid request, string account, int value, Guid code )
	{
		if ( request != pending || pending == Guid.Empty || selected is not { } person ) return;
		pending = Guid.Empty;
		// Show the quote only when the host resolved the player we asked about.
		if ( account != person.Account.ToString( CultureInfo.InvariantCulture ) )
		{
			GameManager.CancelPaymentReview( code );
			Notify( DrnNotifyKind.Error, "The bank quoted a different player. Nothing was sent." );
			return;
		}
		review = new( request, code, person.Account, person.Name, value, RealTime.NowDouble + QuoteSeconds, FeeFor( request, code ) );
	}

	private void ReceiveRefusal( Guid request, string message )
	{
		if ( request != pending || pending == Guid.Empty ) return;
		pending = Guid.Empty;
		PlayTerminalCue( "decline" );
		Notify( DrnNotifyKind.Warning, DrnCommerceText.Reason( message, "The bank didn't quote this transfer." ) );
	}

	private void ConfirmReview()
	{
		if ( review is not { } quote ) return;
		review = null;
		if ( RealTime.NowDouble > quote.Expires )
		{
			Notify( DrnNotifyKind.Warning, "That quote expired. Review again." );
			return;
		}
		sentCode = quote.Code;
		sentAmount = quote.Amount;
		sentName = quote.Name;
		sentAt = RealTime.NowDouble;
		GameManager.ScreenConfirmPayment( quote.Code.ToString( "N" ) );
		amount = "";
	}

	private Guid sentCode;
	private int sentAmount;
	private string sentName;
	private double sentAt;

	private void ReceivePayment( Guid code, bool completed, string message )
	{
		if ( code != sentCode || sentCode == Guid.Empty ) return;
		sentCode = Guid.Empty;
		PlayTerminalCue( completed ? "transfer" : "decline" );
		if ( completed )
		{
			spentToday += sentAmount;
			Notify( DrnNotifyKind.Money, $"Sent {DrnBanking.Money( sentAmount )} to {sentName}." );
			ReadBalances();
			LoadActivity();
		}
		else Notify( DrnNotifyKind.Warning, DrnCommerceText.Reason( message, "The bank refused this transfer." ) );
	}

	private void CancelReview()
	{
		if ( review is not { } quote ) return;
		review = null;
		GameManager.CancelPaymentReview( quote.Code );
	}

	private void LoadActivity()
	{
		activityRequest = Guid.NewGuid();
		activitySince = RealTime.NowDouble;
		activityState = Load.Loading;
		Subscribe();
#if !SERVER
		var forced = false;
		DevForceActivity( ref forced );
		if ( forced ) return;
#endif
		GameManager.RequestAtmActivity( Snapshot.Atm, activityRequest );
	}

	private void ReceiveActivity( Guid request, IReadOnlyList<DrnBankActivityRow> rows )
	{
		if ( request != activityRequest ) return;
		activityRequest = Guid.Empty;
		activity.Clear();
		if ( view == View.History ) page = 0;
		if ( rows != null ) activity.AddRange( rows.Take( DrnBanking.ActivityRows ) );
		activityState = Load.Ready;
	}

#if !SERVER
	private long? observedBank;
	private double nextBalanceRead;
#endif

	private void ReadBalances()
	{
#if !SERVER
		var (liveCash, liveBank) = GameManager.LocalBankBalances;
		if ( liveCash is { } c ) cash = c;
		// A cash push may precede the matching HUD update. Never overwrite a fresh
		// transaction result with the same old HUD value during that interval.
		if ( liveBank is { } b && b != observedBank ) bank = b;
		observedBank = liveBank;
#endif
	}

	private void ScanRecipients()
	{
		recipients.Clear();
		var local = Connection.Local;
		foreach ( var player in Connection.All )
		{
			if ( player is null || player == local || player.SteamId.Value == 0 ) continue;
			var job = PlayerData.For( player )?.PublicJobLabel;
			recipients.Add( new( (long)player.SteamId.Value, player.DisplayName ?? "Player",
				string.IsNullOrWhiteSpace( job ) ? null : job ) );
		}
#if !SERVER
		if ( DrnDevSession.Active ) recipients.Add( new( DevRecipient, "Test recipient", "Editor dev session" ) );
#endif
		recipients.Sort( ( a, b ) => string.Compare( a.Name, b.Name, StringComparison.OrdinalIgnoreCase ) );
		if ( selected != null && recipients.All( r => r.Account != selected.Account ) ) selected = null;
	}

	private string ReviewCountdown( Review quote ) =>
		$"Expires in {Math.Max( 0, (int)Math.Ceiling( quote.Expires - RealTime.NowDouble ) )}s";

	private string Counterparty( long account )
	{
		if ( account <= 0 ) return null;
#if !SERVER
		if ( account == DevRecipient ) return "Test recipient";
#endif
		var player = Connection.All.FirstOrDefault( c => c != null && (long)c.SteamId.Value == account );
		if ( player?.DisplayName is { Length: > 0 } name ) return name;
		var id = account.ToString( CultureInfo.InvariantCulture );
		return "…" + (id.Length > 5 ? id[^5..] : id);
	}

	private static string KindIcon( DrnBankActivityKind kind ) => kind switch
	{
		DrnBankActivityKind.Opening => "account_balance",
		DrnBankActivityKind.Salary => "work",
		DrnBankActivityKind.Purchase => "shopping_bag",
		DrnBankActivityKind.Property => "home",
		DrnBankActivityKind.PaymentSent => "call_made",
		DrnBankActivityKind.PaymentReceived => "call_received",
		DrnBankActivityKind.Deposit => "south",
		DrnBankActivityKind.Withdraw => "north",
		DrnBankActivityKind.CashDropped => "money_off",
		DrnBankActivityKind.CashPickedUp => "savings",
		DrnBankActivityKind.CashGiven => "volunteer_activism",
		DrnBankActivityKind.CashReceived => "redeem",
		DrnBankActivityKind.BusinessPayment => "storefront",
		_ => "receipt",
	};

	private string KindTitle( DrnBankActivityRow row )
	{
		var who = Counterparty( row.Counterparty );
		return row.Kind switch
		{
			DrnBankActivityKind.Opening => "Opening balance",
			DrnBankActivityKind.Salary => "Salary",
			DrnBankActivityKind.Purchase => "Purchase",
			DrnBankActivityKind.Property => "Property",
			DrnBankActivityKind.PaymentSent => who is null ? "Transfer sent" : $"Sent to {who}",
			DrnBankActivityKind.PaymentReceived => who is null ? "Transfer received" : $"From {who}",
			DrnBankActivityKind.Deposit => "Deposit",
			DrnBankActivityKind.Withdraw => "Withdrawal",
			DrnBankActivityKind.CashDropped => "Cash dropped",
			DrnBankActivityKind.CashPickedUp => "Cash picked up",
			DrnBankActivityKind.CashGiven => who is null ? "Cash given" : $"Cash to {who}",
			DrnBankActivityKind.CashReceived => who is null ? "Cash received" : $"Cash from {who}",
			DrnBankActivityKind.BusinessPayment => "Business payment",
			_ => "Other",
		};
	}

	private static string Signed( long delta ) => (delta > 0 ? "+" : "") + DrnBanking.Money( delta );

	// Where the money moved, and when.
	private static string RowDetail( DrnBankActivityRow row )
	{
		var parts = new List<string>();
		if ( row.CashDelta != 0 ) parts.Add( $"Cash {Signed( row.CashDelta )}" );
		if ( row.BankDelta != 0 ) parts.Add( $"Bank {Signed( row.BankDelta )}" );
		if ( row.UnixSeconds > 0 )
		{
			var at = DateTimeOffset.FromUnixTimeSeconds( row.UnixSeconds ).ToLocalTime();
			parts.Add( at.Date == DateTimeOffset.Now.Date
				? at.ToString( "HH:mm", CultureInfo.InvariantCulture )
				: at.ToString( "d MMM", CultureInfo.InvariantCulture ) );
		}
		return string.Join( " · ", parts );
	}

	// The badge shows the change to the player's total money (a deposit moves money but nets zero, less any fee).
	private static string RowAmount( DrnBankActivityRow row )
	{
		var net = row.CashDelta + row.BankDelta;
		return net == 0 ? DrnBanking.Money( Math.Max( Math.Abs( row.CashDelta ), Math.Abs( row.BankDelta ) ) ) : Signed( net );
	}

	private static DrnBadge.Tone RowTone( DrnBankActivityRow row ) =>
		row.CashDelta + row.BankDelta > 0 ? DrnBadge.Tone.Success : DrnBadge.Tone.Neutral;

	public override void Tick()
	{
		base.Tick();
		var now = RealTime.NowDouble;
		if ( mode == Mode.Transfer && now >= nextScan )
		{
			nextScan = now + 2;
			ScanRecipients();
			if ( page > 0 && view == View.Recipient )
				page = Math.Min( page, Math.Max( 0, recipients.Count - 1 ) / Rows );
		}
		if ( pending != Guid.Empty && now - pendingSince > ReplySeconds )
		{
			pending = Guid.Empty;
			Notify( DrnNotifyKind.Error, "The bank didn't answer. Check your balance before trying again." );
		}
		if ( review is { } quote && now > quote.Expires )
		{
			review = null;
			Notify( DrnNotifyKind.Warning, "That quote expired. Review again." );
		}
		if ( sentCode != Guid.Empty && now - sentAt > ReplySeconds )
		{
			sentCode = Guid.Empty;
			Notify( DrnNotifyKind.Error, "The transfer wasn't confirmed. Check Recent activity." );
			LoadActivity();
		}
#if !SERVER
		DevTick( now );
		if ( now >= nextBalanceRead )
		{
			nextBalanceRead = now + 0.25;
			ReadBalances();
		}
#endif
		if ( activityState == Load.Loading && now - activitySince > ReplySeconds )
		{
			activityRequest = Guid.Empty;
			activityState = Load.Failed;
		}
	}

	protected override int BuildHash()
	{
		var hash = new HashCode();
		hash.Add( Snapshot );
		hash.Add( Terminal );
		hash.Add( view );
		hash.Add( page );
		hash.Add( sentCode );
		hash.Add( cash );
		hash.Add( bank );
		hash.Add( spentToday );
		hash.Add( mode );
		hash.Add( amount );
		hash.Add( problem );
		hash.Add( pending );
		hash.Add( filter );
		hash.Add( selected );
		hash.Add( review );
		if ( review is { } quote ) hash.Add( (int)Math.Ceiling( quote.Expires - RealTime.NowDouble ) );
		foreach ( var r in recipients ) hash.Add( r );
		hash.Add( activityState );
		foreach ( var row in activity ) hash.Add( row );
		return hash.ToHashCode();
	}

	public override void OnDeleted()
	{
		Unsubscribe();
		CancelReview();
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
		GameManager.BankResultReply += ReceiveResult;
		GameManager.BankActivityReply += ReceiveActivity;
		GameManager.BankBalancesChanged += ReadBalances;
		GameManager.PaymentReviewFee += ReceiveFee;
		GameManager.PaymentReviewReply += ReceiveReview;
		GameManager.PaymentReviewRefused += ReceiveRefusal;
		GameManager.PaymentResultReply += ReceivePayment;
#endif
	}

	private void Unsubscribe()
	{
#if !SERVER
		if ( !subscribed ) return;
		subscribed = false;
		GameManager.BankResultReply -= ReceiveResult;
		GameManager.BankActivityReply -= ReceiveActivity;
		GameManager.BankBalancesChanged -= ReadBalances;
		GameManager.PaymentReviewFee -= ReceiveFee;
		GameManager.PaymentReviewReply -= ReceiveReview;
		GameManager.PaymentReviewRefused -= ReceiveRefusal;
		GameManager.PaymentResultReply -= ReceivePayment;
#endif
	}
}
