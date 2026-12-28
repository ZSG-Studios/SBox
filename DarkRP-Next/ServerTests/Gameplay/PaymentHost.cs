using DarkRPNext;

// Exercise the real payment entry points with a simulated engine and captured
// Reply destinations. Program.cs checks the existing network filter separately.
internal sealed class ConCmdAttribute : Attribute
{
	public string Help { get; set; }
	public ConCmdAttribute( string name ) { }
}

internal sealed class Connection( long account )
{
	internal static readonly List<Connection> All = new();
	internal bool IsActive { get; set; } = true;
	internal static Connection Find( Guid id ) => All.FirstOrDefault( c => c.Id == id );
	internal Guid Id { get; } = Guid.NewGuid();
	internal long? SteamId { get; } = account;
}

internal enum NetFlags { HostOnly }

internal static class Rpc
{
	internal sealed class BroadcastAttribute : Attribute
	{
		public BroadcastAttribute( NetFlags flags ) { }
	}
	internal static Connection Recipient { get; private set; }
	private sealed class Scope( Connection previous ) : IDisposable
	{
		public void Dispose() => Recipient = previous;
	}
	internal static IDisposable FilterInclude( Connection owner )
	{
		var scope = new Scope( Recipient );
		Recipient = owner;
		return scope;
	}
	internal sealed class HostAttribute : Attribute { }
	internal static Connection Caller;
}

internal static class Networking { internal static bool IsHost = true; }
internal static class Time { internal static double NowDouble; }
internal static class RealTime { internal static double NowDouble; }
internal static class Log
{
	internal static Exception Last;
	internal static readonly List<string> Warnings = new(), Errors = new(), Infos = new();
	internal static void Error( Exception e ) => Last = e;
	internal static void Error( string text ) => Errors.Add( text );
	internal static void Warning( string text ) => Warnings.Add( text );
	internal static void Info( string text ) => Infos.Add( text );
}

internal static class RpConfig
{
	internal static RpSettings Current = RpSettings.Parse( "{}" );
	internal static bool EnsureLoaded() => Current is not null;
}

public sealed partial class GameManager
{
	private sealed class Session { internal double NextRequest; }
	private readonly Dictionary<Guid, Session> sessions = new();
	private readonly List<(Connection Target, string Text)> replies = new();
	private readonly List<(Connection Filter, Guid Recipient, Guid Request, string Account, int Amount, Guid Code)> reviews = new();
	[System.Runtime.CompilerServices.OverloadResolutionPriority( 1 )]
	private void ReceivePaymentReview( Guid recipient, Guid request, string account, int amount, Guid code, bool capture = true ) =>
		reviews.Add( (Rpc.Recipient, recipient, request, account, amount, code) );

	private readonly Profiles profiles;
	private static GameManager Current;

	private GameManager( TestJournal store ) => profiles = new( store );
	private bool ProfileReady( Connection c ) => sessions.ContainsKey( c.Id ) && profiles.Get( c.Id )?.Account == c.SteamId.Value;
	private void Reply( Connection c, string text ) => replies.Add( (c, text) );
	private void ProfileUnavailable( Connection c )
	{
		sessions.Remove( c.Id );
		profiles.Close( c.SteamId.Value, c.Id );
	}

	private void Join( Connection c )
	{
		if ( !profiles.Open( c.SteamId.Value, c.Id, 500 ) ) throw new Exception( "join failed" );
		sessions.Add( c.Id, new() );
	}

	internal static void CheckPayments( Action<bool, string> check )
	{
		var a = new Connection( 101 );
		var b = new Connection( 102 );
		var observer = new Connection( 103 );
		var loading = new Connection( 104 );
		Connection.All.AddRange( [a, b, observer, loading] );
		var store = new TestJournal();
		void Start()
		{
			Current = new GameManager( store );
			foreach ( var c in new[] { a, b, observer } ) Current.Join( c );
		}
		void Call( Connection caller, Action command )
		{
			Time.NowDouble++;
			RealTime.NowDouble++;
			Rpc.Caller = caller;
			Current.replies.Clear();
			command();
		}
		string Quote()
		{
			Call( a, () => QuotePayment( "102", "75" ) );
			var reply = Current.replies.Single();
			if ( reply.Target != a || !reply.Text.Contains( "Pay $75 to Steam ID 102?" ) ) throw new Exception( reply.Text );
			return reply.Text.Split( "rp_pay_confirm " ).Last();
		}
		bool Only( Connection owner, string text ) => Current.replies.Count == 1 && Current.replies[0].Target == owner
			&& Current.replies[0].Text.Contains( text );
		bool Balances( int from, int to ) => Current.profiles.Get( a.Id )?.Balance == from
			&& Current.profiles.Get( b.Id )?.Balance == to && Current.profiles.Get( observer.Id )?.Balance == 500;

		Guid Review()
		{
			var request = Guid.NewGuid();
			Current.reviews.Clear();
			Call( a, () => RequestPaymentReview( "102", "75", request ) );
			var review = Current.reviews.Single();
			check( review == (a, a.Id, request, "102", 75, review.Code) && review.Code != Guid.Empty
				&& Rpc.Recipient == null && Current.replies.Count == 0 && Balances( 500, 500 ) && store.Data.Count == 3,
				"one private typed payment review without console code or posting" );
			return review.Code;
		}

		Start();
		var cancelled = Review();
		CancelPaymentReview( cancelled );
		check( Only( a, "Payment review cancelled." ), "cancel exact review during issue interval" );
		Call( a, () => ConfirmPayment( cancelled.ToString( "N" ) ) );
		check( Only( a, "unavailable" ) && Balances( 500, 500 ), "cancelled review cannot transfer" );
		var departed = Review();
		Current.sessions[b.Id] = new Session();
		ConfirmPayment( departed.ToString( "N" ) );
		check( Current.replies.Count == 0, "replacement recipient cannot inherit immediate confirmation" );
		Call( a, () => ConfirmPayment( departed.ToString( "N" ) ) );
		check( Only( a, "unavailable" ), "replacement recipient refused after throttle" );
		var superseded = Review();
		var current = Review();
		var deadline = Current.sessions[a.Id].NextRequest;
		CancelPaymentReview( superseded );
		ConfirmPayment( superseded.ToString( "N" ) );
		Rpc.Caller = observer;
		CancelPaymentReview( current );
		Rpc.Caller = a;
		check( Current.replies.Count == 0 && Balances( 500, 500 ) && store.Data.Count == 3,
			"stale and foreign controls leave the replacement untouched" );
		ConfirmPayment( current.ToString( "N" ) );
		ConfirmPayment( current.ToString( "N" ) );
		check( Current.replies.SequenceEqual( new[] { (a, "Paid $75 to Steam ID 102."), (b, "Received $75 from Steam ID 101.") } )
			&& Current.sessions[a.Id].NextRequest == deadline && Balances( 425, 575 ) && store.Data.Count == 4,
			"immediate exact review transfers once without extending the issue interval" );
		Call( a, () => ConfirmPayment( current.ToString( "N" ) ) );
		check( Only( a, "unavailable" ) && Balances( 425, 575 ) && store.Data.Count == 4, "typed replay after throttle cannot transfer again" );

		store = new TestJournal();
		Start();
		Networking.IsHost = false;
		Call( a, () => QuotePayment( "102", "75" ) );
		check( Current.replies.Count == 0 && Balances( 500, 500 ), "nonhost dispatch ignored" );
		Networking.IsHost = true;
		Call( loading, () => QuotePayment( "102", "75" ) );
		check( Current.replies.Count == 0, "unready sender" );
		Call( a, () => QuotePayment( "104", "75" ) );
		check( Only( a, "ready profile" ), "unready recipient" );
		Call( a, () => QuotePayment() );
		check( Only( a, "Steam ID is 101" ), "private usage hint" );
		var code = Quote();
		check( Guid.TryParseExact( code, "N", out _ ) && Balances( 500, 500 ) && store.Data.Count == 3, "private preview only" );
		CancelPaymentReview( Guid.ParseExact( code, "N" ) );
		ConfirmPayment( code );
		check( Only( a, "Pay $75" ) && Balances( 500, 500 ), "console quote keeps its throttle and ignores typed cancellation" );
		Call( observer, () => ConfirmPayment( code ) );
		check( Only( observer, "unavailable" ) && Balances( 500, 500 ), "wrong caller cannot spend" );
		Call( a, () => ConfirmPayment( code ) );
		check( Current.replies.SequenceEqual( new[] { (a, "Paid $75 to Steam ID 102."), (b, "Received $75 from Steam ID 101.") } )
			&& Balances( 425, 575 ) && Current.profiles.Get( a.Id ).Receipt.ToString( "N" ) != code, "two private receipts only" );
		Call( a, () => ConfirmPayment( code ) );
		check( Only( a, "unavailable" ) && Balances( 425, 575 ) && store.Data.Count == 4, "duplicate confirmation" );

		code = Quote();
		var disabled = RpSettings.Parse( """{"Modules":{"Economy":false}}""" );
		var original = RpConfig.Current;
		RpConfig.Current = disabled;
		Call( a, () => ConfirmPayment( code ) );
		check( Only( a, "Payments are unavailable" ) && Balances( 425, 575 ), "disabled during confirmation" );
		Call( a, () => QuotePayment( "102", "75" ) );
		check( Only( a, "Payments are unavailable" ), "disabled during quote" );
		RpConfig.Current = original;
		Call( a, () => ConfirmPayment( code ) );
		check( Only( a, "Quote unavailable" ) && Balances( 425, 575 ), "disable consumes pending quote" );
		RpConfig.Current = null;
		Call( a, () => QuotePayment( "102", "75" ) );
		check( Only( a, "Payments are unavailable" ), "unloaded settings" );
		RpConfig.Current = original;

		code = Quote();
		Connection.All.Remove( b );
		Call( a, () => ConfirmPayment( code ) );
		check( Only( a, "unavailable" ) && Balances( 425, 575 ), "disconnected destination" );
		Connection.All.Add( b );
		code = Quote();
		RealTime.NowDouble += 30;
		Call( a, () => ConfirmPayment( code ) );
		check( Only( a, "unavailable" ) && Balances( 425, 575 ), "expired request" );

		code = Quote();
		var restarted = new TestJournal();
		foreach ( var row in store.Data ) restarted.Data.Add( row.Key, row.Value );
		store = restarted;
		Start();
		Call( a, () => ConfirmPayment( code ) );
		check( Only( a, "unavailable" ) && Balances( 425, 575 ) && store.Data.Count == 4, "restart preserves funds and forgets quote" );

		code = Quote();
		store.WriteOverride = ( path, text ) => { store.Data.Add( path, text ); throw new IOException(); };
		Call( a, () => ConfirmPayment( code ) );
		check( Log.Last is IOException && Current.replies.Count == 0 && !Current.ProfileReady( a ) && !Current.ProfileReady( b )
			&& Current.ProfileReady( observer ), "uncertain commit has no success reply" );
		store.WriteOverride = null;
		Start();
		Call( a, () => ConfirmPayment( code ) );
		check( Only( a, "unavailable" ) && Balances( 350, 650 ) && store.Data.Count == 5, "reconcile lost acknowledgement once" );

		code = Quote();
		store.WriteOverride = ( path, text ) => { store.Data.Add( path, text ); Connection.All.Remove( b ); };
		Call( a, () => ConfirmPayment( code ) );
		check( Only( a, "Paid $75" ) && store.Load( 102 ).Balance == 725, "no reply to departed recipient" );

		CheckPromptAmounts( check );
	}
}
