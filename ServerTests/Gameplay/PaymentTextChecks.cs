using DarkRPNext;

// The confirmations a player agrees to show every digit, through the real payment and tip entry points.
public sealed partial class GameManager
{
	// Stand-ins: the bank's fee (GameManager.PaymentFees.Server.cs) and the aim trace (GameManager.TipTarget.Server.cs).
	private static int promptFee;
	private static Connection promptTipTarget;

	// Declared in GameManager.Roleplay.Server.cs, which this suite does not compile.
	partial void RequestTip( Connection owner, ref string message );
	partial void FindTipTarget( Connection owner, int range, ref Connection target );

	partial void PaymentBankCheck( Connection caller, int amount, ref string refusal, ref int fee, ref long time ) => fee = promptFee;
	partial void FindTipTarget( Connection owner, int range, ref Connection target ) => target = promptTipTarget;

	private static void CheckPromptAmounts( Action<bool, string> check )
	{
		var payer = new Connection( 105 );
		var payee = new Connection( 106 );
		Connection.All.AddRange( [payer, payee] );
		var store = new TestJournal();
		Current = new GameManager( store );
		foreach ( var c in new[] { payer, payee } )
		{
			if ( !Current.profiles.Open( c.SteamId.Value, c.Id, 5000 ) ) throw new Exception( "join failed" );
			Current.sessions.Add( c.Id, new() );
		}

		Time.NowDouble++;
		RealTime.NowDouble++;
		Rpc.Caller = payer;
		promptFee = 1250;
		QuotePayment( "106", "1299" );
		promptFee = 0;
		var pay = Current.replies.Single().Text;
		check( pay.StartsWith( "Pay $1,299 plus a $1,250 fee to Steam ID 106? No money has moved." ),
			"payment confirmation shows every digit of the amount and fee: " + pay );

		// The tip policy file stops at $100, so the larger amount is put in place directly.
		var snapshot = typeof( TipConfig ).GetNestedType( "Snapshot", System.Reflection.BindingFlags.NonPublic );
		typeof( TipConfig ).GetField( "current", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic )
			.SetValue( Current.tipPolicy, Activator.CreateInstance( snapshot, true, 1299, 160 ) );
		Current.tipPolicyLoaded = true;
		RealTime.NowDouble++;
		promptTipTarget = payee;
		var tip = "";
		Current.RequestTip( payer, ref tip );
		promptTipTarget = null;
		check( tip.StartsWith( "Tip $1,299 to Steam ID 106? No money has moved." ), "tip confirmation shows every digit: " + tip );
		check( Current.profiles.Get( payer.Id ).Balance == 5000 && Current.profiles.Get( payee.Id ).Balance == 5000,
			"a confirmation moves no money" );
		Connection.All.Remove( payer );
		Connection.All.Remove( payee );
	}
}
