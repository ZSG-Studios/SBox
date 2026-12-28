using DarkRPNext;

return GuardedRunner.Run( () =>
{
	var checks = 0;
	void Check( bool ok, string what ) { if ( !ok ) throw new Exception( what ); checks++; }

	var caller = new Connection();
	(GameManager Host, Guid Request) Post( string target, string amount, DrnDonateFrom from = DrnDonateFrom.CashFirst,
		int cash = 100, int bank = 500, Action<GameManager> arrange = null )
	{
		Businesses.Posted.Clear(); Businesses.Answer = DrnBusinessRefusal.None; Businesses.Throws = false; Businesses.Treasury = new();
		var host = new GameManager();
		host.Purse.Carried = cash; host.Account.Balance = bank;
		arrange?.Invoke( host );
		var request = Guid.NewGuid();
		host.Send( caller, target, amount, from, request );
		return (host, request);
	}
	bool Refused( (GameManager Host, Guid Request) sent, DrnBankRefusal why ) => Businesses.Posted.Count == 0 && sent.Host.Pushes == 0 &&
		sent.Host.Results.SequenceEqual( new[] { (sent.Request, why) } );

	var city = Post( "city", "50" );
	var posted = Businesses.Posted.Single();
	Check( posted.Business == "" && posted.Amount == 50 && posted.FromCash, "a gift to the city comes from carried cash when it covers it" );
	Check( posted.Receipt == GameManager.DonationReceipt( caller.SteamId.Value, city.Request ), "the receipt comes from the donor and the request id" );
	Check( city.Host.Replies.SequenceEqual( new[] { "You donated $50 to the city." } ) && city.Host.Pushes == 1 &&
		city.Host.Results.SequenceEqual( new[] { (city.Request, DrnBankRefusal.None) } ), "the donor hears it once and gets new balances" );
	city.Host.Send( caller, "city", "50", DrnDonateFrom.CashFirst, city.Request );
	Check( Businesses.Posted.Count == 2 && Businesses.Posted[1].Receipt == posted.Receipt, "a resent request keeps its receipt" );
	Check( GameManager.DonationReceipt( caller.SteamId.Value + 1, city.Request ) != posted.Receipt, "another donor gets another receipt" );

	Post( " shop ", "300" );
	Check( Businesses.Posted.Single() is { Business: "shop", FromCash: false }, "short of cash, a business is paid from the bank" );
	Post( "", "10" );
	Check( Businesses.Posted.Single().Business == "", "a blank target means the city" );

	var none = Guid.Empty;
	var quiet = new GameManager();
	Businesses.Posted.Clear();
	quiet.Send( caller, "city", "50", DrnDonateFrom.CashFirst, none );
	Check( Businesses.Posted.Count == 0 && quiet.Results.Count == 0, "a request without an id does nothing" );

	Check( Refused( Post( "nowhere", "50" ), DrnBankRefusal.NoRecipient ), "an unknown business takes nothing" );
	foreach ( var bad in new[] { "0", "-5", "050", "1e3", "abc", "", "99999999999" } )
		Check( Refused( Post( "city", bad ), DrnBankRefusal.InvalidAmount ), $"amount '{bad}' takes nothing" );
	Check( Refused( Post( "city", "700" ), DrnBankRefusal.NotEnoughBank ), "more than either balance takes nothing" );
	Check( Refused( Post( "city", "200", DrnDonateFrom.Cash ), DrnBankRefusal.NotEnoughCash ), "cash only never falls back to the bank" );
	Check( Refused( Post( "city", "600", DrnDonateFrom.Bank, cash: 1000 ), DrnBankRefusal.NotEnoughBank ), "bank only never takes cash" );
	Check( Refused( Post( "city", "50", arrange: h => h.Settings.Cap = 40 ), DrnBankRefusal.OverTransactionLimit ), "the per-transaction cap holds" );
	Check( Refused( Post( "city", "50", arrange: h => h.Settings.BankEnabled = false ), DrnBankRefusal.Disabled ), "banking off takes nothing" );
	Check( Refused( Post( "city", "50", arrange: h => h.Actor = DrnBankRefusal.NotAlive ), DrnBankRefusal.NotAlive ), "the actor check comes first" );
	var busy = Post( "city", "50", arrange: h => h.Actor = DrnBankRefusal.Busy );
	Check( busy.Host.Replies.Count == 0 && Refused( busy, DrnBankRefusal.Busy ), "a busy account answers without a message" );
	Check( Refused( Post( "city", "50", arrange: _ => Businesses.Treasury = null ), DrnBankRefusal.Unavailable ), "no ledger refuses before writing" );

	// An entry that may have been written reloads the donor and sends no verdict.
	var lost = Post( "city", "50", arrange: _ => Businesses.Answer = DrnBusinessRefusal.Unavailable );
	Check( lost.Host.Reloads == 1 && lost.Host.Results.Count == 0 && lost.Host.Pushes == 0, "an unavailable write reloads the donor" );
	var thrown = Post( "city", "50", arrange: _ => Businesses.Throws = true );
	Check( thrown.Host.Reloads == 1 && thrown.Host.Results.Count == 0 && thrown.Host.Pushes == 0, "a failed write reloads the donor" );

	foreach ( var (answer, cash, refusal) in new[] {
		(DrnBusinessRefusal.NotEnoughMoney, 100, DrnBankRefusal.NotEnoughCash),
		(DrnBusinessRefusal.NotEnoughMoney, 0, DrnBankRefusal.NotEnoughBank),
		(DrnBusinessRefusal.Closed, 100, DrnBankRefusal.NoRecipient),
		(DrnBusinessRefusal.Disabled, 100, DrnBankRefusal.Disabled),
		(DrnBusinessRefusal.NotAllowed, 100, DrnBankRefusal.Unavailable) } )
	{
		var sent = Post( "shop", "50", cash: cash, arrange: _ => Businesses.Answer = answer );
		Check( sent.Host.Pushes == 0 && sent.Host.Results.SequenceEqual( new[] { (sent.Request, refusal) } ), $"a ledger {answer} reads as {refusal}" );
	}

	var gift = Post( "player", "25" );
	Check( Businesses.Posted.Count == 0 && gift.Host.Gifts.SequenceEqual( new[] { ("25", gift.Request) } ), "a gift to a player is give cash" );
	var wired = Post( "player", "25", DrnDonateFrom.Bank );
	Check( wired.Host.Gifts.Count == 0 && Refused( wired, DrnBankRefusal.NoRecipient ), "a player is never given bank money this way" );

	Console.WriteLine( $"DonationRows passed {checks} checks" );
} );
