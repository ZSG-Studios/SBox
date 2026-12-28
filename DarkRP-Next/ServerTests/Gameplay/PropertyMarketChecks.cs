using System.Security.Cryptography;
using System.Text;
using DarkRPNext;
using static DarkRPNext.PropertyDebitResult;

// Property purchase and release (01f6b77, Docs/Architecture.md "Property purchase and release").
// The host (GameManager.PropertyMarket.Server.cs) needs the scene, so these checks drive the real seams it
// composes: the profile journal (DebitProperty, CreditOnce, AllPropertyDebits) and the title journal
// (ReserveAcquisition, CommitAcquisition, Release, CaptureReleases, checkpoint). Buy and Repair below follow the
// host's steps line for line; the source checks at the end pin the host to the same order and conditions.
static class PropertyMarketChecks
{
	private sealed class Titles( Func<Guid, PropertyActor> resolve, Dictionary<string, byte[]> rows ) : PropertyJournal( resolve )
	{
		internal bool LoseReply;
		protected override IEnumerable<string> Files() => rows.Keys.Select( Path.GetFileName ).Reverse();
		protected override byte[] Read( string path ) => rows[path];
		protected override void Create( string path, byte[] bytes )
		{
			rows.Add( path, bytes );
			if ( LoseReply ) throw new IOException( "lost acknowledgement" );
		}
	}

	private sealed class Checkpoint( Dictionary<string, byte[]> files ) : PropertyCheckpoint
	{
		protected override IEnumerable<string> Files() => files.Keys.Select( Path.GetFileName );
		protected override byte[] Read( string path ) => files.GetValueOrDefault( path );
		protected override void Create( string path, byte[] bytes ) => files.Add( path, bytes );
	}

	// Same derivation as GameManager.PropertyRefundReceipt; pinned against the source below.
	private static Guid RefundReceipt( Guid transactionId ) =>
		new( SHA256.HashData( Encoding.UTF8.GetBytes( "drn.property.refund:" + transactionId.ToString( "N" ) ) ).AsSpan( 0, 16 ) );

	private enum Outcome { Bought, Stale, Funds, Pending }

	private sealed class World
	{
		internal readonly Dictionary<string, string> Profiles = new();
		internal readonly Dictionary<string, byte[]> Rows = new();
		internal readonly Dictionary<Guid, PropertyActor> Sessions = new();
		internal TestJournal Disk;
		internal Profiles Players;
		internal Titles Journal;

		internal World() => Restart();

		/// <summary>A host restart: fresh profile cache and title replay over the same stored rows.</summary>
		internal void Restart()
		{
			Disk = new TestJournal();
			foreach ( var row in Profiles ) Disk.Data.Add( row.Key, row.Value );
			var disk = Disk;
			disk.WriteOverride = ( path, text ) => { disk.Data.Add( path, text ); Profiles[path] = text; };
			disk.PropertyRoster = () => disk.Data.Keys.Where( p => p.StartsWith( "drn_profiles/" ) )
				.Select( p => p.Split( '/' )[1] ).Distinct();
			Players = new Profiles( Disk );
			Journal = new Titles( session => Sessions.GetValueOrDefault( session ), Rows );
			Journal.Recover();
		}

		internal Guid Join( long account, int balance )
		{
			var session = Guid.NewGuid();
			Sessions[session] = new( account, false );
			if ( !Players.Open( account, session, balance ) ) throw new Exception( "join " + account );
			return session;
		}

		internal int Balance( long account ) => Disk.Load( account ).Balance;

		/// <summary>Profile rows that carry this receipt (each credit or debit writes exactly one).</summary>
		internal int RowsWith( long account, Guid receipt ) =>
			Profiles.Count( row => row.Key.StartsWith( $"drn_profiles/{account}/" ) && row.Value.Contains( receipt.ToString() ) );

		/// <summary>BuyProperty after TakePropertyQuote: the claim, then money, then the title, then refund on no title.</summary>
		internal Outcome Buy( Guid session, PropertySnapshot quoted, Guid transactionId, int price, int limit = 3,
			bool crashAfterDebit = false, Func<int> authorized = null )
		{
			var account = Players.Get( session ).Account;
			using var claim = Journal.ReserveAcquisition( quoted, account, limit, session );
			if ( claim is null ) return Outcome.Stale;
			var buyer = Players.Get( session );
			if ( buyer.Balance < price ) return Outcome.Funds;
			var debit = Players.DebitProperty( session, buyer, transactionId, Guid.NewGuid(), price );
			if ( debit != Applied ) return debit == Rejected ? Outcome.Stale : Outcome.Pending;
			if ( crashAfterDebit ) return Outcome.Pending;
			var request = new PropertyAcquisition( transactionId, quoted.Key, quoted.Revision, account );
			var result = Journal.CommitAcquisition( request, claim, authorized ?? (() => limit) );
			if ( result is AcquisitionResult.Committed or AcquisitionResult.AlreadyCommitted ) return Outcome.Bought;
			if ( !Journal.HasAcquisition( transactionId ) && Players.CreditOnce( account, price, RefundReceipt( transactionId ), out _ ) )
				return Outcome.Stale;
			return Outcome.Pending;
		}

		/// <summary>RepairPropertyMarket: refund debits with no title, credit releases with a refund, each once.</summary>
		internal (bool Settled, int Credited) Repair()
		{
			var debits = Players.AllPropertyDebits();
			var releases = Journal.CaptureReleases();
			if ( debits is null || releases is null ) return (false, 0);
			var settled = true;
			var count = 0;
			foreach ( var debit in debits )
			{
				if ( Journal.HasAcquisition( debit.TransactionId ) ) continue;
				if ( !Players.CreditOnce( debit.Before.Account, debit.Price, RefundReceipt( debit.TransactionId ), out var credited ) )
					settled = false;
				else if ( credited ) count++;
			}
			foreach ( var release in releases.Where( release => release.Refund > 0 ) )
			{
				if ( !Players.CreditOnce( release.Seller, release.Refund, release.ReleaseId, out var credited ) ) settled = false;
				else if ( credited ) count++;
			}
			return (settled, count);
		}

		internal PropertySnapshot Vacant( string group )
		{
			var key = new PropertyKey( "drn.market", group );
			if ( Journal.Find( key ) is null )
			{
				// Initialize( key, null ) makes a world title; a sale leaves a vacant one.
				var builder = Guid.NewGuid();
				Sessions[builder] = new( 99, false );
				if ( !Journal.Initialize( key, 99 ) || !Journal.Sell( Journal.Find( key ), builder ) ) throw new Exception( "vacant " + group );
			}
			return Journal.Find( key );
		}
	}

	internal static void Run( Action<bool, string> check, Func<string, string> source )
	{
		DoubleConfirm( check );
		StaleQuote( check );
		Funds( check );
		PurchaseCrash( check );
		ReleaseCrash( check );
		Race( check );
		CheckpointRows( check );
		HostSource( check, source( "GameManager.PropertyMarket.Server" ), source( "GameManager.PropertyQuotes.Server" ) );
	}

	// 1. A double confirm charges once.
	private static void DoubleConfirm( Action<bool, string> check )
	{
		var world = new World();
		var a = world.Join( 1, 500 );
		var home = world.Vacant( "double.home" );
		var tx = Guid.NewGuid();
		check( world.Buy( a, home, tx, 200 ) == Outcome.Bought && world.Balance( 1 ) == 300
			&& world.Journal.Find( home.Key ) is { Owner: 1 }, "market: first confirm buys and charges once" );
		var rows = world.Profiles.Count;
		check( world.Buy( a, home, tx, 200 ) == Outcome.Stale && world.Balance( 1 ) == 300 && world.Profiles.Count == rows,
			"market: second confirm of the same quote finds no vacant title and charges nothing" );
		check( world.Players.DebitProperty( a, world.Players.Get( a ), tx, Guid.NewGuid(), 200 ) is not Applied
			&& world.Balance( 1 ) == 300 && world.Profiles.Count == rows && world.RowsWith( 1, tx ) == 1,
			"market: a repeated debit of the same transaction never writes a second charge" );
		check( world.Repair() == (true, 0) && world.Balance( 1 ) == 300, "market: repair leaves a titled purchase paid" );
	}

	// 2. A stale quote (expired, price changed or title changed) charges nothing.
	// Expiry, settings and price are host checks in TakePropertyQuote (pinned in HostSource); the title check is here.
	private static void StaleQuote( Action<bool, string> check )
	{
		var world = new World();
		var a = world.Join( 1, 500 );
		var quoted = world.Vacant( "stale.home" );
		var other = world.Join( 2, 500 );
		check( world.Buy( other, quoted, Guid.NewGuid(), 100 ) == Outcome.Bought
			&& world.Journal.Release( world.Journal.Find( quoted.Key ), other, Guid.NewGuid(), 0 ),
			"market: another buyer takes and releases the title after the quote" );
		var before = world.Profiles.Count;
		var tx = Guid.NewGuid();
		check( world.Journal.Find( quoted.Key ) is { Owner: null } now && now.Revision != quoted.Revision
			&& world.Buy( a, quoted, tx, 100 ) == Outcome.Stale && world.Balance( 1 ) == 500
			&& world.Profiles.Count == before && !world.Journal.HasAcquisition( tx ) && world.Repair() == (true, 0),
			"market: a quote for an older title revision is refused before any debit" );
	}

	// 3. Insufficient funds moves nothing.
	private static void Funds( Action<bool, string> check )
	{
		var world = new World();
		var a = world.Join( 1, 99 );
		var home = world.Vacant( "funds.home" );
		var rows = world.Profiles.Count;
		var titles = world.Rows.Count;
		var tx = Guid.NewGuid();
		check( world.Players.DebitProperty( a, world.Players.Get( a ), tx, Guid.NewGuid(), 100 ) == Rejected
			&& world.Profiles.Count == rows && world.Balance( 1 ) == 99 && !world.Players.IsPropertyBlocked( 1 ),
			"market: a debit above the balance is rejected with no row and no block left" );
		check( world.Buy( a, home, tx, 100 ) == Outcome.Funds && world.Profiles.Count == rows && world.Rows.Count == titles
			&& world.Journal.Find( home.Key ) is { Owner: null } && world.Repair() == (true, 0),
			"market: an unaffordable purchase writes neither money nor title" );
		check( world.Buy( a, home, tx, 99 ) == Outcome.Bought && world.Balance( 1 ) == 0,
			"market: the exact balance is enough" );
	}

	// 4. A crash between debit and title is refunded exactly once.
	private static void PurchaseCrash( Action<bool, string> check )
	{
		var world = new World();
		var a = world.Join( 1, 500 );
		var home = world.Vacant( "crash.home" );
		var tx = Guid.NewGuid();
		check( world.Buy( a, home, tx, 300, crashAfterDebit: true ) == Outcome.Pending && world.Balance( 1 ) == 200
			&& !world.Journal.HasAcquisition( tx ), "market: crash leaves a debit with no title" );
		world.Restart();
		var receipt = RefundReceipt( tx );
		check( world.Repair() == (true, 1) && world.Balance( 1 ) == 500 && world.RowsWith( 1, receipt ) == 1,
			"market: offline repair refunds the untitled debit" );
		check( world.Repair() == (true, 0) && world.Balance( 1 ) == 500 && world.RowsWith( 1, receipt ) == 1,
			"market: a second repair finds the refund receipt and credits nothing" );
		world.Restart();
		var back = world.Join( 1, 0 );
		check( world.Repair() == (true, 0) && world.Players.Get( back ).Balance == 500 && world.RowsWith( 1, receipt ) == 1,
			"market: repair after the buyer reconnects still credits nothing" );
		check( world.Journal.Find( home.Key ) is { Owner: null } && world.Buy( back, world.Journal.Find( home.Key ), tx, 300 ) is Outcome.Pending or Outcome.Stale
			&& world.Balance( 1 ) == 500, "market: the refunded transaction can never be charged again" );

		// The title row landed but the host died before replying: the money stays, nothing is refunded.
		var lost = Guid.NewGuid();
		world.Journal.LoseReply = true;
		try { world.Buy( back, world.Journal.Find( home.Key ), lost, 250 ); check( false, "market: lost title reply throws" ); }
		catch ( IOException ) { check( true, "market: lost title reply throws" ); }
		world.Restart();
		check( world.Journal.HasAcquisition( lost ) && world.Repair() == (true, 0) && world.Balance( 1 ) == 250
			&& world.RowsWith( 1, RefundReceipt( lost ) ) == 0, "market: a title that reached disk keeps its payment" );

		// The title commit refuses after the debit (the limit fell): refunded on the spot, then repair adds nothing.
		var next = world.Join( 2, 400 );
		var other = world.Vacant( "crash.other" );
		var refused = Guid.NewGuid();
		check( world.Buy( next, other, refused, 150, authorized: () => 0 ) == Outcome.Stale && world.Balance( 2 ) == 400
			&& world.RowsWith( 2, RefundReceipt( refused ) ) == 1 && world.Repair() == (true, 0)
			&& world.RowsWith( 2, RefundReceipt( refused ) ) == 1, "market: a refused title is refunded once at once" );
	}

	// 5. A crash between the release row and the credit is credited exactly once.
	private static void ReleaseCrash( Action<bool, string> check )
	{
		var world = new World();
		var a = world.Join( 1, 500 );
		var home = world.Vacant( "release.home" );
		check( world.Buy( a, home, Guid.NewGuid(), 400 ) == Outcome.Bought && world.Balance( 1 ) == 100, "market: release setup" );
		var owned = world.Journal.Find( home.Key );
		var releaseId = Guid.NewGuid();
		check( !world.Journal.Release( owned, a, Guid.Empty, 200 ) && !world.Journal.Release( owned, a, releaseId, -1 )
			&& !world.Journal.Release( owned, world.Join( 5, 0 ), releaseId, 200 ), "market: release needs an ID, a refund and the owner" );
		check( world.Journal.Release( owned, a, releaseId, 200 ) && world.Journal.Find( home.Key ) is { Owner: null }
			&& world.Balance( 1 ) == 100, "market: crash after the release row, before the credit" );
		check( !world.Journal.Release( world.Journal.Find( home.Key ), a, releaseId, 200 ), "market: a vacant title cannot be released again" );
		world.Restart();
		check( world.Journal.CaptureReleases() is [{ Seller: 1, Refund: 200 } release] && release.ReleaseId == releaseId,
			"market: the release row replays with seller and refund" );
		check( world.Repair() == (true, 1) && world.Balance( 1 ) == 300 && world.RowsWith( 1, releaseId ) == 1,
			"market: offline repair credits the release" );
		check( world.Repair() == (true, 0) && world.Balance( 1 ) == 300 && world.RowsWith( 1, releaseId ) == 1,
			"market: a second repair credits nothing" );

		// Online seller: the credit goes through the live session, still once.
		var b = world.Join( 4, 500 );
		var flat = world.Vacant( "release.flat" );
		check( world.Buy( b, flat, Guid.NewGuid(), 100 ) == Outcome.Bought, "market: online release setup" );
		var second = Guid.NewGuid();
		check( world.Journal.Release( world.Journal.Find( flat.Key ), b, second, 50 )
			&& world.Players.CreditOnce( 4, 50, second, out var paid ) && paid && world.Players.Get( b ).Balance == 450,
			"market: the host credits the seller right after the release row" );
		check( world.Repair() == (true, 0) && world.Repair() == (true, 0) && world.Players.Get( b ).Balance == 450
			&& world.RowsWith( 4, second ) == 1, "market: repairs after a paid release credit nothing" );
		check( world.Players.CreditOnce( 4, 50, second, out var again ) && !again && world.Players.Get( b ).Balance == 450,
			"market: a retried credit with the release ID reports it already on record" );

		// A refund of zero (a given title) writes a release row and no credit.
		var c = world.Join( 3, 0 );
		var gift = new PropertyKey( "drn.market", "release.gift" );
		var gone = Guid.NewGuid();
		check( world.Journal.Initialize( gift, 3 ) && world.Journal.Release( world.Journal.Find( gift ), c, gone, 0 )
			&& world.Repair() == (true, 0) && world.RowsWith( 3, gone ) == 0, "market: a zero-refund release credits nothing" );
	}

	// 6. Two players buying the same property at once: one title, one charge.
	private static void Race( Action<bool, string> check )
	{
		var world = new World();
		var a = world.Join( 1, 500 );
		var b = world.Join( 2, 500 );
		var home = world.Vacant( "race.home" );
		var ta = Guid.NewGuid();
		var tb = Guid.NewGuid();
		using ( var held = world.Journal.ReserveAcquisition( home, 1, 3, a ) )
		{
			check( held is not null && world.Buy( b, home, tb, 200 ) == Outcome.Stale && world.Balance( 2 ) == 500,
				"market: while one buyer holds the title the other is refused before any debit" );
		}
		Outcome first = default, second = default;
		var other = world.Journal.ReserveAcquisition( home, 2, 3, b );
		try
		{
			// B holds the claim and is mid-purchase; A's confirm arrives now.
			first = world.Buy( a, home, ta, 200 );
		}
		finally { other?.Dispose(); }
		second = world.Buy( b, home, tb, 200 );
		var debits = world.Players.AllPropertyDebits();
		check( first == Outcome.Stale && second == Outcome.Bought && world.Journal.Find( home.Key ) is { Owner: 2 }
			&& world.Balance( 1 ) == 500 && world.Balance( 2 ) == 300 && debits.Count == 1 && debits[0].TransactionId == tb,
			"market: two buyers of one title give one owner and one charge" );
		check( world.Buy( a, home, ta, 200 ) == Outcome.Stale && world.Balance( 1 ) == 500 && world.Repair() == (true, 0),
			"market: the loser's later confirm still charges nothing" );
	}

	// The host checkpoint: Extends, torn rows and the Appended event.
	private static void CheckpointRows( Action<bool, string> check )
	{
		var world = new World();
		var a = world.Join( 1, 500 );
		var files = new Dictionary<string, byte[]>();
		var checkpoint = new Checkpoint( files );
		check( checkpoint.Latest() is null, "checkpoint: none written" );
		var appended = new List<long>();
		world.Journal.Appended += ( sequence, tip ) => { appended.Add( sequence ); checkpoint.Write( sequence, tip, false ); };
		var home = world.Vacant( "checkpoint.home" );
		check( world.Buy( a, home, Guid.NewGuid(), 10 ) == Outcome.Bought && appended.Count == 3
			&& world.Journal.Tip is { } tip && checkpoint.Latest() is { } latest && latest.Sequence == tip.Sequence
			&& latest.Tip.AsSpan().SequenceEqual( tip.Tip ) && world.Journal.Extends( latest.Sequence, latest.Tip ),
			"checkpoint: each title append writes the tip" );
		var held = checkpoint.Latest();
		check( world.Journal.Release( world.Journal.Find( home.Key ), a, Guid.NewGuid(), 0 )
			&& world.Journal.Extends( held.Sequence, held.Tip ), "checkpoint: a longer journal still extends an older tip" );
		files.Add( "drn_property/checkpoint/" + (files.Count + 1).ToString( "D19" ) + ".json", "{\"Version\":1,"u8.ToArray() );
		check( checkpoint.Latest() is { } survived && survived.Sequence == world.Journal.Tip.Value.Sequence,
			"checkpoint: a torn last row is skipped" );
		var cut = world.Rows.Keys.Order().Last();
		var saved = world.Rows[cut];
		var newest = checkpoint.Latest();
		world.Rows.Remove( cut );
		try { world.Restart(); }
		catch ( InvalidOperationException ) { }
		check( !world.Journal.Extends( newest.Sequence, newest.Tip ), "checkpoint: a shortened journal no longer extends the tip" );
		world.Rows[cut] = saved;
		world.Restart();
		check( world.Journal.Extends( newest.Sequence, newest.Tip ) && !world.Journal.Extends( newest.Sequence, new byte[32] ),
			"checkpoint: the restored journal extends it again and a rewritten tip does not" );
	}

	private static void HostSource( Action<bool, string> check, string market, string quotes )
	{
		market = market.Replace( "\r\n", "\n" );
		quotes = quotes.Replace( "\r\n", "\n" );
		int At( string text, string needle )
		{
			var index = text.IndexOf( needle, StringComparison.Ordinal );
			check( index >= 0, "market source: " + needle );
			return index;
		}
		check( market.Contains( "new( SHA256.HashData( Encoding.UTF8.GetBytes( \"drn.property.refund:\" + transactionId.ToString( \"N\" ) ) ).AsSpan( 0, 16 ) );" ),
			"market source: the refund receipt derivation matches the suite's" );
		var buy = At( market, "private PropertyMarketReason BuyProperty(" );
		var take = At( market, "using var claim = TakePropertyQuote( caller, code, out var terms );" );
		var funds = At( market, "if ( buyer.Balance < terms.Price ) return PropertyMarketReason.Funds;" );
		var debit = At( market, "profiles.DebitProperty( caller.Id, buyer, terms.TransactionId, Guid.NewGuid(), terms.Price )" );
		var commit = At( market, "claim.CommitAcquisition( caller, door.Target, request, Authorized )" );
		var refund = At( market, "profiles.CreditOnce( terms.Buyer, terms.Price, PropertyRefundReceipt( terms.TransactionId ), out _ )" );
		check( buy < take && take < funds && funds < debit && debit < commit && commit < refund,
			"market source: quote claim, funds, debit, title, refund in that order" );
		check( market.IndexOf( "!journal.HasAcquisition( terms.TransactionId )", commit, StringComparison.Ordinal ) is var guard
			&& guard > commit && guard < refund, "market source: the immediate refund first checks for a title" );
		var repair = At( market, "private bool RepairPropertyMarket(" );
		var skip = At( market, "if ( journal.HasAcquisition( debit.TransactionId ) ) continue;" );
		var refundAll = At( market, "profiles.CreditOnce( debit.Before.Account, debit.Price, PropertyRefundReceipt( debit.TransactionId ), out var credited )" );
		var paid = At( market, "releases.Where( release => release.Refund > 0 )" );
		var credit = At( market, "profiles.CreditOnce( release.Seller, release.Refund, release.ReleaseId, out var credited )" );
		check( repair < skip && skip < refundAll && refundAll < paid && paid < credit, "market source: repair matches the suite's Repair" );
		var release = At( market, "private PropertyMarketReason ReleaseProperty(" );
		var single = At( market, "session.ReleaseOffer = null; // Single use." );
		var row = At( market, "journal.Release( offer.Title, caller.Id, releaseId, offer.Refund, StillAuthorized )" );
		var pay = At( market, "profiles.CreditOnce( seller, offer.Refund, releaseId, out _ )" );
		check( release < single && single < row && row < pay, "market source: release offer single use, row, then credit" );
		check( market.Contains( "now - offer.IssuedAt is >= 0 and < PropertyOfferSeconds" )
			&& market.Contains( "!ReferenceEquals( observed.Title, offer.Title )" ), "market source: release offers expire and bind the title" );
		var consume = At( quotes, "session.PropertyOffer = null;\n\t\tsession.CheckingProperty = true;\n\t\tPropertyTitleLookup.VacancyReservation hold" );
		check( quotes.IndexOf( "bool CurrentOffer()", StringComparison.Ordinal ) > consume,
			"quote source: the offer is consumed before it is checked, so a second confirm is Stale" );
		check( quotes.Contains( "RealTime.NowDouble - offer.IssuedAt is >= 0 and < 30" )
			&& quotes.Contains( "ReferenceEquals( offer.Settings, RpConfig.Current )" )
			&& quotes.Contains( "!ReferenceEquals( current.Title, offer.Door.Title )" )
			&& quotes.Contains( "current.Price != offer.Terms.Price ) return null;" ),
			"quote source: expired, settings-changed, title-changed and price-changed quotes return no claim" );
		// R-02: city department premises are refused before an owner or price is looked at.
		var quoting = At( market, "private PropertyMarketReason QuotePropertyReason(" );
		var government = At( market, "if ( CityDepartmentPremises( observed.Door.Group.GroupId ) ) return PropertyMarketReason.NotForSale;" );
		check( quoting < government && government < At( market, "if ( observed.Title.Owner is not null ) return PropertyMarketReason.Owned;" )
			&& market.Contains( "Businesses.TypeOf( business )?.Group == DrnBusinessGroup.Government;" ),
			"market source: government premises are never quoted for sale" );
	}
}

// LocalPropertyCheckpoint (#if SERVER) only needs these to compile; the checks use an in-memory checkpoint.
internal sealed partial class SamplerStorage
{
	public bool DirectoryExists( string path ) => throw new NotSupportedException();
	public ReadOnlySpan<byte> ReadAllBytes( string path ) => throw new NotSupportedException();
	internal bool AllowDirectories; // LayoutStoreChecks (U2-35)
	public void CreateDirectory( string path ) { if ( !AllowDirectories ) throw new NotSupportedException(); }
}
