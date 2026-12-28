// UI Commerce's ATM screen (DrnAtmScreen.razor.cs, compiled as it is): the amount field, the preset and "Most" chips,
// the fee line and the client checks that mirror the host's refusals (CLAUDE.md "Bank and ATMs"). The host still
// decides; these checks only make sure the screen never offers what the host would refuse and never sends a refused one.
namespace DarkRPNext.Client;

public partial class DrnAtmScreen
{
	internal static void CheckAtmScreen( Action<bool, string> check )
	{
		var atm = Guid.NewGuid();
		DrnAtmScreen Screen( long cash, long bank, int depositFee = 0, int withdrawFee = 0, int transferFee = 0, int maxPer = 0, int daily = 0, long spent = 0 )
		{
			var snapshot = new DrnAtmSnapshot( atm, "Main St ATM", cash, bank, depositFee, withdrawFee, transferFee, maxPer, daily, spent, 160 );
			return new DrnAtmScreen { Snapshot = snapshot, cash = cash, bank = bank, spentToday = spent };
		}

		var plain = Screen( 300, 1000 );
		check( plain.Title == "Main St ATM" && Screen( 0, 0 ) is var unnamed && (unnamed.Snapshot = unnamed.Snapshot with { Label = " " }) is { } && unnamed.Title == "ATM",
			"the ATM's label is its title, or just ATM" );
		foreach ( var (text, value) in new (string, int?)[] { ("250", 250), ("0", null), ("-5", null), ("1,000", null), ("1e3", null), (" 7", null), ("abc", null), ("99999999999", null) } )
		{
			plain.amount = text;
			check( plain.ParsedAmount == value, $"amount \"{text}\" reads as {value?.ToString() ?? "nothing"}" );
		}

		// Deposit: everything carried, capped by the per-transaction limit; no daily limit on deposits.
		check( plain.MostAllowed == 300 && Screen( 300, 0, maxPer: 120 ).MostAllowed == 120 && Screen( 300, 0, daily: 50, spent: 40 ).MostAllowed == 300,
			"deposit: All cash is what you carry, capped per transaction, never by the daily limit" );
		check( plain.AmountTabs.Select( t => t.Label ).SequenceEqual( ["$20", "$50", "$100", "$500", "All cash"] ) && plain.AmountTabs[^1].Id == "300"
			&& Screen( 0, 50 ).AmountTabs[^1].Disabled, "presets then All cash; nothing to deposit disables it" );

		// Withdraw and transfer: the most is the largest amount whose amount + fee fits the bank, the limits and today's room.
		var wrong = new List<string>();
		var short_ = new List<string>();
		foreach ( var mode in new[] { Mode.Withdraw, Mode.Transfer } )
			foreach ( var bank in new long[] { 0, 1, 99, 100, 101, 1000, 1234, 999_999 } )
				foreach ( var fee in new[] { 0, 1, 2, 5, 33 } )
					foreach ( var (maxPer, daily, spent) in new[] { (0, 0, 0L), (500, 0, 0L), (0, 800, 300L), (0, 800, 900L) } )
					{
						var screen = Screen( 0, bank, withdrawFee: fee, transferFee: fee, maxPer: maxPer, daily: daily, spent: spent );
						screen.mode = mode;
						var most = screen.MostAllowed;
						var fits = most == 0 || screen.LocalCheck( (int)most ) == DrnBankRefusal.None;
						var maximal = most + 1 > 999_999_999 || screen.LocalCheck( (int)(most + 1) ) != DrnBankRefusal.None;
						var label = $"{mode} bank {bank} fee {fee}% max {maxPer} daily {daily}/{spent}: {most}";
						if ( most < 0 || !fits ) wrong.Add( label );
						else if ( !maximal ) short_.Add( label );
					}
		check( wrong.Count == 0, "the Most chip never offers more than the client checks accept (" + string.Join( "; ", wrong.Take( 4 ) ) + ")" );
		// UI Commerce 6f52d44: when the fee rounds down the chip counts up from the rounded-down start (bank $99 at 1%: $99).
		check( short_.Count == 0, "the Most chip is the largest amount the client checks accept (" + string.Join( "; ", short_.Take( 4 ) ) + ")" );

		// The client checks, in the host's order: per-transaction limit, then funds (fee included), then today's limit.
		var limits = Screen( 100, 1000, withdrawFee: 10, maxPer: 600, daily: 700, spent: 200 );
		limits.mode = Mode.Withdraw;
		check( limits.LocalCheck( 601 ) == DrnBankRefusal.OverTransactionLimit, "over the per-transaction limit first" );
		check( limits.LocalCheck( 500 ) == DrnBankRefusal.None && limits.LocalCheck( 501 ) == DrnBankRefusal.OverDailyLimit, "then today's room (700 - 200)" );
		var poor = Screen( 100, 100, withdrawFee: 10 );
		poor.mode = Mode.Withdraw;
		check( poor.LocalCheck( 92 ) == DrnBankRefusal.NotEnoughBank && poor.LocalCheck( 91 ) == DrnBankRefusal.None, "the fee counts against the bank (91 + 9 fits in 100, 92 + 9 does not)" );
		var deposit = Screen( 100, 0, depositFee: 2, maxPer: 50 );
		check( deposit.LocalCheck( 100 ) == DrnBankRefusal.OverTransactionLimit && Screen( 100, 0 ).LocalCheck( 101 ) == DrnBankRefusal.NotEnoughCash
			&& Screen( 100, 0 ).LocalCheck( 100 ) == DrnBankRefusal.None, "a deposit needs the cash you carry, within the per-transaction limit" );

		// The line under the field says what will happen, with the fee.
		var fees = Screen( 300, 1000, depositFee: 2, withdrawFee: 5, transferFee: 1 );
		fees.amount = "100";
		check( fees.AmountHint == "$98 reaches your bank after the $2 fee", "deposit with a fee: what reaches the bank" );
		fees.mode = Mode.Withdraw;
		check( fees.AmountHint == "$105 leaves your bank, fee included" && fees.ActionText == "Withdraw $100", "withdraw with a fee: what leaves the bank" );
		fees.mode = Mode.Transfer;
		check( fees.AmountHint == "$101 leaves your bank, fee included" && fees.ActionText == "Review transfer" && !fees.CanSend,
			"a transfer is reviewed first and needs a recipient" );
		fees.amount = "";
		fees.mode = Mode.Deposit;
		check( fees.AmountHint == "You carry $300" && fees.ActionText == "Deposit", "no amount: the balance it draws on" );
		check( Screen( 0, 0 ).AmountHint == "You carry $0" && Screen( 0, 50 ) is var free && (free.mode = Mode.Withdraw) == Mode.Withdraw
			&& (free.amount = "20") == "20" && free.AmountHint == "$20 moves from bank to cash", "no fee: the plain move" );

		// Send: a refused amount shows the reason and sends nothing; an accepted one sends exactly one request and waits.
		var sent = GameManager.BankRequests.Count;
		var send = Screen( 100, 1000 );
		send.amount = "150";
		send.Send();
		check( GameManager.BankRequests.Count == sent && send.problem == DrnBanking.Reason( DrnBankRefusal.NotEnoughCash ) && send.pending == Guid.Empty,
			"a deposit above the cash carried is refused on the screen and never sent" );
		send.amount = "40";
		send.Send();
		check( GameManager.BankRequests.Count == sent + 1 && GameManager.BankRequests[^1] is ("deposit", var to, _, "40", var request)
			&& to == atm && request == send.pending && send.pending != Guid.Empty && send.problem == null && send.ActionText == "Waiting for the bank…",
			"an accepted deposit sends one request for this ATM and waits for the bank" );
		send.Send();
		check( GameManager.BankRequests.Count == sent + 1 && !send.CanSend, "nothing more is sent while waiting" );
	}
}
