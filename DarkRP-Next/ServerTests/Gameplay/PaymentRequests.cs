using DarkRPNext;

static class PaymentRequests
{
	internal static void Run( Action<bool, string> check )
	{
		check( PaymentQuotes.Parse( "76561197960279927", "125", out var id, out var amount )
			&& id == 76561197960279927 && amount == 125, "exact payment arguments" );
		foreach ( var bad in new[] { null, "", "0", "-1", "01", " 1", "+1", "2.5", "2e3", "2147483648" } )
			check( !PaymentQuotes.Parse( "2", bad, out _, out _ ), "reject malformed amount " + bad );
		check( !PaymentQuotes.Parse( "9223372036854775808", "1", out _, out _ ), "recipient overflow" );
		var store = new TestJournal();
		var players = new Profiles( store );
		var a = Guid.NewGuid();
		var b = Guid.NewGuid();
		var quotes = new PaymentQuotes();
		var settings = RpSettings.Parse( "{}" );
		players.Open( 1, a, 500 );
		check( quotes.Issue( players, a, b, 75, 0, settings ) is null, "offline recipient" );
		players.Open( 2, b, 20 );
		check( quotes.Issue( players, a, a, 10, 0, settings ) is null && quotes.Issue( players, a, b, 501, 0, settings ) is null, "self or overdrawn" );
		var quote = quotes.Issue( players, a, b, 75, 0, settings );
		check( quote is not null && quote.Code != quote.Receipt && quote.Receipt != Guid.Empty
			&& store.Data.Count == 2 && players.Get( a ).Balance == 500, "quote creates no posting" );
		check( quotes.Take( players, a, quote.Receipt.ToString( "N" ), 1, settings ) is null, "receipt is not confirmation" );
		var accepted = quotes.Take( players, a, quote.Code.ToString( "N" ), 2, settings );
		check( accepted == quote && players.TryTransfer( a, accepted.Recipient, accepted.Amount, accepted.Receipt )
			&& players.Get( b ).Balance == 95 && players.Get( a ).Receipt == quote.Receipt, "quote settles one receipt" );
		string Issue( int value = 10 ) => quotes.Issue( players, a, b, value, 5, settings ).Code.ToString( "N" );
		PaymentQuote Take( string code, double now = 6 ) => quotes.Take( players, a, code, now, settings );
		var replaced = Issue();
		var active = Issue( 11 );
		check( Take( replaced ) is null && quotes.Take( players, b, active, 6, settings ) is null, "replaced code and foreign caller" );
		check( Take( active ) is { Amount: 11 } && Take( active ) is null, "consume once for quoted amount" );
		check( Take( Issue(), 35 ) is null && Take( Issue(), 34.999 ) is not null, "exclusive timeout" );
		check( Take( Issue(), 4 ) is null && Take( Issue(), double.NaN ) is null, "invalid clock" );
		var stale = Issue();
		players.Close( 2, b );
		players.Open( 2, b, 0 );
		check( Take( stale ) is null, "reconnected recipient with reused id" );
		stale = Issue();
		players.Close( 1, a );
		players.Open( 1, a, 0 );
		check( Take( stale ) is null, "reconnected sender with reused id" );
		stale = Issue();
		check( players.TryTransfer( b, a, 1, Guid.NewGuid() ) && Take( stale ) is null, "changed balance" );
		check( quotes.Take( players, a, Issue(), 6, RpSettings.Parse( "{}" ) ) is null, "config reload invalidates prior quote" );
	}
}
