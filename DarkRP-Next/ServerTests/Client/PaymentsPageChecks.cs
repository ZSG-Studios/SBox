using DarkRPNext.Client;

// Offline checks for the Payments rail page logic (DrnPaymentsPage.razor.cs, compiled for real).
// The Razor markup is not rendered here; this covers presets, the recipient handoff, the wallet guard,
// reply and quote timeouts, confirm and result rows, cancellation, the reply events, and on banking servers
// the Bank transfer and Give cash tabs (UI Commerce 31600c6).
public sealed partial class GameManager
{
	internal void DeliverPaymentResult( Guid player, Guid code, bool completed, string message ) =>
		ReceivePaymentResult( player, code, completed, message );
	internal void DeliverPaymentRefusal( Guid player, Guid request, string message ) =>
		ReceivePaymentRefusal( player, request, message );
}

namespace DarkRPNext.Client
{
	public partial class DrnPaymentsPage
	{
		internal static void Run( Action<bool, string> check )
		{
			var saved = (Game.ActiveScene, GameManager.Current, Connection.Local, Connection.All, RealTime.NowDouble,
				GameManager.LocalHudEconomy);
			try
			{
				Game.ActiveScene = new();
				var manager = GameManager.Current = new();
				var local = Connection.Local = new( 76561198000000001 ) { DisplayName = "Local" };
				var bob = new Connection( 76561198000000022 ) { DisplayName = "Bob" };
				var alice = new Connection( 76561198000000033 ) { DisplayName = "alice" };
				Connection.All = [local, bob, alice];
				RealTime.NowDouble = 1000;
				GameManager.LocalHudEconomy = (2500, null, null);
				prefill = null;

				check( PresetTabs.Select( t => t.Id ).SequenceEqual( ["10", "50", "100", "500"] )
					&& PresetTabs.Select( t => t.Label ).SequenceEqual( ["$10", "$50", "$100", "$500"] ),
					"payment presets are $10, $50, $100 and $500 with the amount as the chip id" );

				var page = new DrnPaymentsPage();
				page.Refresh();
				check( page.recipients.Select( r => r.Name ).SequenceEqual( ["alice", "Bob"] ) && page.selected == null
					&& page.recipients.All( r => r.Account != (long)local.SteamId.Value ),
					"recipients are the other connected players, sorted by name, none selected" );
				page.filter = "BO";
				check( page.People.Single().Name == "Bob", "the recipient filter ignores case" );
				page.filter = "";

				PrefillRecipient( (long)bob.SteamId.Value );
				page.Tick();
				check( page.selected?.Name == "Bob" && prefill == null, "a handoff selects that connected player once" );
				page.selected = null;
				PrefillRecipient( (long)alice.SteamId.Value );
				RealTime.NowDouble += 11;
				page.Tick();
				check( page.selected == null && prefill == null, "a handoff older than 10 s is dropped" );
				PrefillRecipient( 76561198000000099 );
				page.Tick();
				check( page.selected == null, "a handoff for a player who is not connected selects nobody" );
				PrefillRecipient( 0 );
				check( prefill == null, "a zero account is not a handoff" );

				var reviews = GameManager.PaymentReviews.Count;
				page.Choose( page.recipients.Single( r => r.Name == "Bob" ) );
				foreach ( var bad in new[] { "", "0", "-5", "abc", "1.5", " 5" } )
				{
					page.amount = bad;
					page.RequestReview();
				}
				check( GameManager.PaymentReviews.Count == reviews && !page.waiting, "only a positive whole amount asks for a review" );
				page.amount = "3000";
				page.RequestReview();
				check( GameManager.PaymentReviews.Count == reviews && page.problem == "You have $2.5K." && !page.waiting,
					"an amount above the wallet is stopped locally with the balance" );

				page.amount = "50";
				page.RequestReview();
				var asked = GameManager.PaymentReviews.Last();
				check( GameManager.PaymentReviews.Count == reviews + 1 && asked.Recipient == "76561198000000022" && asked.Amount == "50"
					&& asked.Request == page.pendingRequest && page.waiting && page.problem == null,
					"Review sends the exact account, amount and a fresh request" );
				page.RequestReview();
				check( GameManager.PaymentReviews.Count == reviews + 1, "a second Review waits for the first reply" );

				RealTime.NowDouble += 7;
				page.Tick();
				check( !page.waiting && DrnNotify.Shown[^1].Title == "The server didn't quote this payment. Check the amount and your balance.",
					"no quote within 6 s ends the wait with a message" );

				page.RequestReview();
				var cancels = GameManager.PaymentCancellations.Count;
				var otherCode = Guid.NewGuid();
				page.ReceiveReview( Guid.NewGuid(), "76561198000000022", 50, otherCode );
				check( page.waiting && page.review == null, "a reply for another request is ignored" );
				page.ReceiveReview( page.pendingRequest, "76561198000000033", 50, otherCode );
				check( page.review == null && !page.waiting && GameManager.PaymentCancellations.Count == cancels + 1
					&& GameManager.PaymentCancellations.Last() == otherCode
					&& DrnNotify.Shown[^1].Title == "The server quoted a different player. Nothing was sent.",
					"a quote for a different account is cancelled and never shown" );

				page.RequestReview();
				var code = Guid.NewGuid();
				manager.DeliverPaymentReview( local.Id, page.pendingRequest, "76561198000000022", 50, code );
				check( page.review is { } shown && shown.Code == code && shown.Amount == 50 && shown.Name == "Bob"
					&& shown.Expires == RealTime.NowDouble + QuoteSeconds && !page.waiting,
					"the host's review reply reaches the page and starts a 30 s quote" );
				check( page.ReviewCountdown( page.review ) == "Expires in 30s", "the quote shows its countdown" );
				RealTime.NowDouble += 31;
				page.Tick();
				check( page.review == null && DrnNotify.Shown[^1].Title == "That quote expired. Review again.", "an expired quote is cleared" );

				page.RequestReview();
				var refusedRequest = page.pendingRequest;
				manager.DeliverPaymentRefusal( local.Id, refusedRequest, "Bob is not ready. Use rp_pay later." );
				check( !page.waiting && DrnNotify.Shown[^1].Title == "Bob is not ready.", "a refusal shows the host's reason without console text" );

				var confirmations = GameManager.PaymentConfirmations.Count;
				page.RequestReview();
				code = Guid.NewGuid();
				page.ReceiveReview( page.pendingRequest, "76561198000000022", 50, code );
				page.ConfirmReview();
				check( GameManager.PaymentConfirmations.Count == confirmations + 1 && GameManager.PaymentConfirmations.Last() == code.ToString( "N" )
					&& page.review == null && page.amount == "" && page.results[0].State == Outcome.Sent && page.results[0].Code == code,
					"Pay confirms that exact code once and records a Sent row first" );
				manager.DeliverPaymentResult( local.Id, code, true, "Paid Bob $50." );
				check( page.results[0].State == Outcome.Paid && ResultBadge( page.results[0] ) == "Paid", "the result reply marks the row Paid" );

				page.amount = "10";
				page.RequestReview();
				var refused = Guid.NewGuid();
				page.ReceiveReview( page.pendingRequest, "76561198000000022", 10, refused );
				page.ConfirmReview();
				page.ReceiveResult( refused, false, "Not enough money. Check rp status." );
				check( page.results[0].State == Outcome.Refused && page.results[0].Reason == "Not enough money."
					&& ResultDetail( page.results[0] ) == "$10 · Not enough money.", "a refused payment keeps the host's reason" );

				page.amount = "10";
				page.RequestReview();
				var silent = Guid.NewGuid();
				page.ReceiveReview( page.pendingRequest, "76561198000000022", 10, silent );
				page.ConfirmReview();
				RealTime.NowDouble += 7;
				page.Tick();
				check( page.results[0].State == Outcome.Unknown && ResultBadge( page.results[0] ) == "Unconfirmed"
					&& ResultTone( page.results[0] ) == DrnBadge.Tone.Warning, "no result within 6 s shows Unconfirmed" );

				page.amount = "10";
				page.RequestReview();
				var stale = Guid.NewGuid();
				page.ReceiveReview( page.pendingRequest, "76561198000000022", 10, stale );
				RealTime.NowDouble += QuoteSeconds + 1;
				confirmations = GameManager.PaymentConfirmations.Count;
				page.ConfirmReview();
				check( GameManager.PaymentConfirmations.Count == confirmations && DrnNotify.Shown[^1].Title == "That quote expired. Review again.",
					"Pay on an expired quote sends nothing" );

				for ( var i = 0; i < 6; i++ ) page.AddResult( new Result { Name = "Row" + i, Amount = i, State = Outcome.Paid } );
				check( page.results.Count == 5 && page.results[0].Name == "Row5", "the recent list keeps the newest five" );

				page.amount = "10";
				page.RequestReview();
				var cancelled = Guid.NewGuid();
				page.ReceiveReview( page.pendingRequest, "76561198000000022", 10, cancelled );
				page.CancelReview();
				check( page.review == null && GameManager.PaymentCancellations.Last() == cancelled, "Cancel cancels that exact quote" );

				page.RequestReview();
				var open = Guid.NewGuid();
				page.ReceiveReview( page.pendingRequest, "76561198000000022", 10, open );
				page.OnDeleted();
				var late = page.pendingRequest;
				page.waiting = true;
				manager.DeliverPaymentReview( local.Id, late, "76561198000000022", 10, Guid.NewGuid() );
				check( GameManager.PaymentCancellations.Last() == open && page.review == null,
					"closing the page cancels an open quote and stops listening for replies" );

				check( ResultBadge( new Result { State = Outcome.Refused } ) == "Refused"
					&& ResultTone( new Result { State = Outcome.Refused } ) == DrnBadge.Tone.Danger
					&& ResultIcon( new Result { State = Outcome.Refused } ) == "error", "a refused payment reads Refused, not Unconfirmed" );

				// Nothing is sent before the host has told this client what it has.
				Connection.All = [local, bob, alice];
				GameManager.LocalBankBalances = default;
				GameManager.LocalHudEconomy = default;
				var blind = new DrnPaymentsPage();
				blind.Refresh();
				blind.Choose( blind.recipients.Single( r => r.Name == "Bob" ) );
				blind.amount = "100";
				reviews = GameManager.PaymentReviews.Count;
				blind.RequestReview();
				check( !blind.CanReview && blind.AmountHint == "Waiting for your balance" && GameManager.PaymentReviews.Count == reviews,
					"Send is off, with a reason, while the balance is unknown" );
				GameManager.LocalHudEconomy = (2500, null, null);
				check( blind.CanReview, "Send comes on once the balance is known" );
				blind.OnDeleted();

				// Banking (UI Commerce 31600c6): payments spend the bank, Give cash spends carried cash with no quote.
				GameManager.LocalBankBalances = default;
				GameManager.GiveCandidates.Clear();
				GameManager.BankRequests.Clear();
				var plain = new DrnPaymentsPage();
				check( !CashOn && plain.kind == Kind.Bank && plain.WalletLine == "Wallet $2.5K" && plain.AmountHint == "Whole dollars, up to $2.5K",
					"with one balance the page has no tabs and reads the wallet as before" );
				GameManager.LocalBankBalances = (300, 2000);
				var money = new DrnPaymentsPage();
				money.Refresh();
				check( CashOn && KindTabs.Select( t => t.Label ).SequenceEqual( ["Bank transfer", "Give cash"] ) && money.kind == Kind.Bank
					&& money.WalletLine == "Cash $300 · Bank $2K" && money.AmountHint == "Whole dollars, up to $2K from your bank"
					&& money.SendText == "Review payment", "with banking the page shows cash and bank and starts on Bank transfer" );
				money.Choose( money.recipients.Single( r => r.Name == "Bob" ) );
				reviews = GameManager.PaymentReviews.Count;
				money.amount = "2100";
				money.RequestReview();
				check( GameManager.PaymentReviews.Count == reviews && money.problem == "You have $2K.",
					"a bank transfer is limited by the bank, not cash plus bank" );

				GameManager.GiveCandidates.Add( new Player { Owner = bob } );
				GameManager.GiveCandidates.Add( new Player { Owner = local } );
				money.ChooseKind( "Cash" );
				check( money.kind == Kind.Cash && money.selected == null && money.problem == null
					&& money.recipients.Select( r => (r.Account, r.Name, r.Detail) ).SequenceEqual( [((long)bob.SteamId.Value, "Bob", "Nearby")] )
					&& money.AmountHint == "Whole dollars, up to $300 in cash",
					"Give cash lists only nearby players from Banking, never yourself, and is limited by carried cash" );
				money.Choose( money.recipients.Single() );
				money.amount = "400";
				money.RequestReview();
				check( GameManager.BankRequests.Count == 0 && money.problem == "You carry $300 in cash.", "more than carried cash is stopped locally" );
				money.amount = "120";
				check( money.SendText == "Give $120 cash", "the button names the gift" );
				reviews = GameManager.PaymentReviews.Count;
				money.RequestReview();
				var give = GameManager.BankRequests.Single();
				check( give.Kind == "give" && give.Amount == "120" && give.Recipient == bob.SteamId.Value.ToString() && give.Request != Guid.Empty
					&& GameManager.PaymentReviews.Count == reviews && money.review == null && !money.waiting && money.amount == ""
					&& money.results[0] is { Cash: true, State: Outcome.Sent, Amount: 120, Name: "Bob" } && money.results[0].Code == give.Request,
					"Give cash sends one request straight to the host with no quote and records a Sent row" );
				GameManager.RaiseBankResult( give.Request, DrnBankAction.Deposit, DrnBankRefusal.None, 180, 2000 );
				GameManager.RaiseBankResult( Guid.NewGuid(), DrnBankAction.GiveCash, DrnBankRefusal.None, 180, 2000 );
				check( money.results[0].State == Outcome.Sent, "a result for another action or request leaves the row Sent" );
				GameManager.RaiseBankResult( give.Request, DrnBankAction.GiveCash, DrnBankRefusal.None, 180, 2000 );
				check( money.results[0].State == Outcome.Paid && ResultBadge( money.results[0] ) == "Given"
					&& ResultIcon( money.results[0] ) == "volunteer_activism", "the host's GiveCash result marks the row Given" );
				money.amount = "50";
				money.RequestReview();
				var second = GameManager.BankRequests.Last();
				GameManager.RaiseBankResult( second.Request, DrnBankAction.GiveCash, DrnBankRefusal.NotEnoughCash, 180, 2000 );
				check( money.results[0].State == Outcome.Refused && ResultBadge( money.results[0] ) == "Refused"
					&& money.results[0].Reason == "You don't carry that much cash", "a refused gift reads Refused with Banking's reason" );

				GameManager.LocalBankBalances = default;
				money.Tick();
				check( money.kind == Kind.Bank, "if banking goes away the page returns to bank transfers" );
				money.OnDeleted();
				plain.OnDeleted();
				GameManager.GiveCandidates.Clear();

				Connection.All = [local, alice];
				page.selected = page.recipients.Single( r => r.Name == "Bob" );
				page.Refresh();
				check( page.selected == null, "a recipient who leaves is deselected" );
			}
			finally
			{
				prefill = null;
				GameManager.LocalBankBalances = default;
				GameManager.GiveCandidates.Clear();
				(Game.ActiveScene, GameManager.Current, Connection.Local, Connection.All, RealTime.NowDouble,
					GameManager.LocalHudEconomy) = saved;
			}
		}
	}
}
