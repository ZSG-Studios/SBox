// P-13 live sales and door access, two online players, on the real host code. "Restart" is a new host over the same
// profile rows, title rows, checkpoint and party files.
using System.Text;

return GuardedRunner.Run( () =>
{
	var passed = 0;
	void Check( bool ok, string what )
	{
		if ( !ok ) throw new Exception( what + Environment.NewLine + string.Join( Environment.NewLine, Log.Warnings.TakeLast( 4 ) ) );
		passed++;
	}
	const long A = 76561198000000011, B = 76561198000000022;
	const PropertyMarketReason Ok = PropertyMarketReason.None;

	// ---- sales ----
	{
		var w = new World();
		var (a, b) = (w.Join( A, 5000 ), w.Join( B, 5000 ));
		var house = w.Door( "pack.house", 1000 );
		var city = w.Door( "pack.city", 1000 );
		var free = w.Door( "pack.free", null );
		var police = w.Door( "pack.police", 1000 );
		var shed = w.Door( "pack.shed", 100 );
		var barn = w.Door( "pack.barn", 100 );
		var pricey = w.Door( "pack.pricey", 9000 );
		Businesses.Department.Add( "pack.police" );
		w.Provision( "pack.house", "pack.free", "pack.police", "pack.shed", "pack.barn", "pack.pricey" );
		w.ProvisionWorld( "pack.city" );

		w.Aim( a, null ); Check( w.Quote( a ).Reason == PropertyMarketReason.NotForSale, "nothing aimed: not for sale" );
		w.Aim( a, city ); Check( w.Quote( a ).Reason == PropertyMarketReason.NotForSale, "a city title is not for sale" );
		w.Aim( a, police ); Check( w.Quote( a ).Reason == PropertyMarketReason.NotForSale, "department premises are not for sale" );
		w.Aim( a, free ); Check( w.Quote( a ).Reason == PropertyMarketReason.NoPrice, "no price" );
		w.Aim( a, pricey ); var poor = w.Quote( a );
		Check( poor.Reason == PropertyMarketReason.Funds && poor.Code == Guid.Empty && poor.Price == 9000, "too expensive: Funds, no code, price shown" );

		w.Aim( a, house );
		var q = w.Quote( a );
		Check( q.Reason == Ok && q.Code != Guid.Empty && q.Price == 1000 && w.Balance( A ) == 5000, "quote prices the door and moves no money" );
		Check( w.Buy( a, Guid.NewGuid() ).Reason == PropertyMarketReason.Stale && w.Balance( A ) == 5000, "a made-up code buys nothing" );
		var bought = w.Buy( a, q.Code );
		Check( bought.Done && bought.Reason == Ok && w.Balance( A ) == 4000 && w.Owner( "pack.house" ) == A, "buy: one debit, title to the buyer" );
		Check( w.Buy( a, q.Code ).Reason == PropertyMarketReason.Stale && w.Balance( A ) == 4000, "replayed code: Stale, no second charge" );
		w.Aim( b, house ); Check( w.Quote( b ).Reason == PropertyMarketReason.Owned, "owned property is not quoted" );

		// Two players quote the same vacant door: the second confirm loses and pays nothing.
		w.Aim( a, shed ); w.Aim( b, shed );
		var qa = w.Quote( a ); var qb = w.Quote( b );
		Check( qa.Reason == Ok && qb.Reason == Ok, "a quote holds nothing: both players get one" );
		Check( w.Buy( b, qb.Code ).Done, "first confirm wins" );
		var lost = w.Buy( a, qa.Code );
		Check( !lost.Done && lost.Reason == PropertyMarketReason.Stale && w.Balance( A ) == 4000 && w.Owner( "pack.shed" ) == B, "second confirm: Stale, not charged" );

		// Expiry, settings reload and looking away.
		w.Aim( a, barn );
		q = w.Quote( a ); RealTime.NowDouble += 31;
		Check( w.Buy( a, q.Code ).Reason == PropertyMarketReason.Stale && w.Balance( A ) == 4000, "a 31 second old quote is Stale" );
		q = w.Quote( a ); w.Aim( a, house );
		Check( !w.Buy( a, q.Code ).Done && w.Balance( A ) == 4000, "confirming while aiming elsewhere buys nothing" );
		w.Aim( a, barn ); q = w.Quote( a ); RpConfig.Current = RpSettings.Parse( "{}" );
		Check( w.Buy( a, q.Code ).Reason == PropertyMarketReason.Stale && w.Balance( A ) == 4000 && w.Owner( "pack.barn" ) == 0, "a settings reload ends the quote" );

		// Limit and off switch.
		var settings = RpConfig.Current;
		var max = settings.MaxProperties;
		for ( var i = 0; i < max; i++ ) w.Door( $"pack.extra{i}", 1 );
		w.Provision( Enumerable.Range( 0, max ).Select( i => $"pack.extra{i}" ).ToArray() );
		for ( var i = 0; i < max - 1; i++ ) { var d = w.ByGroup( $"pack.extra{i}" ); w.Aim( a, d ); Check( w.Buy( a, w.Quote( a ).Code ).Done, "fill the limit " + i ); }
		w.Aim( a, barn ); Check( w.Quote( a ).Reason == PropertyMarketReason.Limit, "at MaxProperties: Limit" );
		RpConfig.Current = RpSettings.Parse( "{\"MaxProperties\":0}" );
		Check( w.Quote( a ).Reason == PropertyMarketReason.Disabled, "MaxProperties 0: Disabled" );
		RpConfig.Current = RpSettings.Parse( "{}" );
	}

	// ---- release, refunds and recovery ----
	{
		var w = new World();
		var (a, b) = (w.Join( A, 5000 ), w.Join( B, 5000 ));
		var house = w.Door( "pack.house", 1000 );
		w.Provision( "pack.house" );
		w.Aim( a, house ); w.Aim( b, house );
		Check( w.Buy( a, w.Quote( a ).Code ).Done, "A buys" );
		var percent = RpConfig.Current.PropertyRefundPercent;
		var refund = 1000 * percent / 100;
		Check( w.Release( b ).Reason == PropertyMarketReason.NotOwner, "B cannot quote A's release" );
		var r = w.Release( a );
		Check( r.Reason == Ok && r.Refund == refund && w.Owner( "pack.house" ) == A, $"release quote shows the {percent}% refund and changes nothing" );
		Check( w.Confirm( b, r.Code ).Reason == PropertyMarketReason.Stale && w.Owner( "pack.house" ) == A, "another player cannot use the release code" );
		var done = w.Confirm( a, r.Code );
		Check( done.Done && done.Reason == Ok && done.Refund == refund && w.Owner( "pack.house" ) == 0 && w.Balance( A ) == 4000 + refund, "release: title vacant, refund credited once" );
		Check( w.Confirm( a, r.Code ).Reason == PropertyMarketReason.Stale && w.Balance( A ) == 4000 + refund, "replayed release: Stale" );
		w = w.Restart(); a = w.Join( A, 0 ); w.Door( "pack.house", 1000 );
		w.Market.TickPropertyMarket();
		Check( w.Balance( A ) == 4000 + refund && w.Owner( "pack.house" ) == 0, "restart does not pay the release twice" );
	}
	{
		// The title write fails after the money moved: Pending, then exactly one refund.
		var w = new World();
		var a = w.Join( A, 5000 );
		var house = w.Door( "pack.house", 1000 );
		w.Provision( "pack.house" ); w.Aim( a, house );
		var q = w.Quote( a );
		FileSystem.Data.FailUnder = "drn_property/titles";
		var r = w.Buy( a, q.Code );
		Check( !r.Done && r.Reason == PropertyMarketReason.Pending && w.Balance( A ) == 4000, "failed title write: Pending, money taken" );
		FileSystem.Data.FailUnder = null;
		// The first tick replays the closed title journal; the next one, 5 s later, repairs.
		for ( var i = 0; i < 2; i++ ) { RealTime.NowDouble += 6; w.Market.TickPropertyMarket(); }
		Check( w.Balance( A ) == 5000 && w.Owner( "pack.house" ) == 0, "repair refunds the debit with no title" );
		// The first tick replays the closed title journal; the next one, 5 s later, repairs.
		for ( var i = 0; i < 2; i++ ) { RealTime.NowDouble += 6; w.Market.TickPropertyMarket(); }
		w = w.Restart(); a = w.Join( A, 0 ); w.Market.TickPropertyMarket();
		Check( w.Balance( A ) == 5000, "no second refund, also after a restart" );
		w.Aim( a, w.Door( "pack.house", 1000 ) );
		Check( w.Buy( a, w.Quote( a ).Code ).Done && w.Balance( A ) == 4000, "the door sells again" );
	}
	{
		// Titles rolled back under the checkpoint: sales pause until an admin attests.
		var w = new World();
		var a = w.Join( A, 5000 );
		var house = w.Door( "pack.house", 1000 );
		w.Provision( "pack.house" ); w.Aim( a, house );
		Check( w.Buy( a, w.Quote( a ).Code ).Done, "buy before rollback" );
		var lastTitle = FileSystem.Data.Files.Keys.Where( k => k.StartsWith( "drn_property/titles/" ) ).OrderBy( k => k, StringComparer.Ordinal ).Last();
		FileSystem.Data.Files.Remove( lastTitle );
		w = w.Restart( keepFiles: true ); a = w.Join( A, 0 );
		w.Aim( a, w.Door( "pack.house", 1000 ) );
		Check( w.Quote( a ).Reason == PropertyMarketReason.Unavailable, "rolled-back titles: no sales" );
		GameManager.AttestPropertyCommand( new Connection( 1 ) { IsHost = false } );
		RealTime.NowDouble += 6;
		Check( w.Quote( a ).Reason == PropertyMarketReason.Unavailable, "a non-host cannot attest" );
		GameManager.AttestPropertyCommand( new Connection( 1 ) { IsHost = true } );
		Check( w.Quote( a ).Reason == Ok && w.Balance( A ) == 5000, "after attest sales reopen and the orphan debit is refunded" );
	}

	// ---- shared access and party grants, revoked while both are online ----
	{
		var w = new World();
		var (a, b) = (w.Join( A, 5000 ), w.Join( B, 5000 ));
		var house = w.Door( "pack.house", 1000 );
		w.Provision( "pack.house" ); w.Aim( a, house ); w.Aim( b, house );
		Check( w.Buy( a, w.Quote( a ).Code ).Done, "A buys" );
		(bool Use, bool Lock) Rights( Connection c )
		{
			Check( DrnPropertyDoors.TryGetDoorRights( w.Scene, c, house, out var use, out var locks ), "the door is bound and titled" );
			return (use, locks);
		}
		Check( Rights( a ) == (true, true) && Rights( b ) == (false, false), "owner has both, the other player neither" );

		var lookup = PropertyTitleLookup.Get( w.Scene );
		bool Grant( PropertyAction action, bool allow )
		{
			if ( lookup.Lookup( house, out var title ) != PropertyLookupStatus.Found ) return false;
			return lookup.SetCoOwner( a, house, title, B, action, allow );
		}
		Check( Grant( PropertyAction.Use, true ) && Rights( b ) == (true, false), "use grant: B uses, cannot lock" );
		Check( Grant( PropertyAction.Lock, true ) && Rights( b ) == (true, true), "lock grant added" );
		Check( Grant( PropertyAction.Use, false ) && Rights( b ) == (false, true), "use revoked while both online" );
		Check( Grant( PropertyAction.Lock, false ) && Rights( b ) == (false, false), "lock revoked while both online" );

		var book = w.Parties;
		var policy = w.Market.PartySettings;
		Check( book.SetGrant( A, B, "Bea", DrnPartyPermission.Doors, policy ) == DrnPartyRefusal.None && Rights( b ) == (true, true), "Doors grant: B uses and locks" );
		Check( book.SetGrant( A, B, "Bea", 0, policy ) == DrnPartyRefusal.None && Rights( b ) == (false, false), "Doors grant revoked while both online" );

		Check( book.Create( A, "Ann", "Crew", policy, 1000 ) == DrnPartyRefusal.None
			&& book.Invite( A, "Ann", B, policy, 1000 ) == DrnPartyRefusal.None
			&& book.Accept( B, "Bea", book.PartyOf( A ).Id, policy, 1001 ) == DrnPartyRefusal.None, "party formed" );
		void SetDoors( bool on ) => Check( book.SetPartyPermissions( A, on ? DrnPartyPermission.Doors : 0 ) == DrnPartyRefusal.None, "set party permissions" );
		SetDoors( true ); Check( Rights( b ) == (true, true), "party Doors permission reaches the member" );
		SetDoors( false ); Check( Rights( b ) == (false, false), "party permission switched off while both online" );
		SetDoors( true );
		Check( book.SetShareWithParty( A, false ) == DrnPartyRefusal.None && Rights( b ) == (false, false), "owner stops sharing with the party" );
		Check( book.SetShareWithParty( A, true ) == DrnPartyRefusal.None && Rights( b ) == (true, true), "shares again" );
		Check( book.Kick( A, B ) == DrnPartyRefusal.None && Rights( b ) == (false, false), "kicked member loses the doors at once" );
		Check( book.Invite( A, "Ann", B, policy, 2000 ) == DrnPartyRefusal.None
			&& book.Accept( B, "Bea", book.PartyOf( A ).Id, policy, 2001 ) == DrnPartyRefusal.None && Rights( b ) == (true, true), "rejoins" );
		w.Market.PartySettings = PartyPolicy.Parse( "{\"MembersGetPermissions\":false}" );
		Check( Rights( b ) == (false, false), "server switches member permissions off" );
		w.Market.PartySettings = PartyPolicy.Parse( "{\"Enabled\":false}" );
		Check( Rights( b ) == (false, false), "Parties off: no party access" );
		w.Market.PartySettings = PartyPolicy.Parse( "{}" );
		Check( Rights( b ) == (true, true) && book.Leave( B ) == DrnPartyRefusal.None && Rights( b ) == (false, false), "a member who leaves loses the doors" );

		// Releasing the property ends every grant on it.
		book.SetGrant( A, B, "Bea", DrnPartyPermission.Doors, policy );
		Check( Grant( PropertyAction.Use, true ) && Rights( b ) == (true, true), "both kinds of share in place" );
		Check( w.Confirm( a, w.Release( a ).Code ).Done && Rights( b ) == (false, false) && Rights( a ) == (false, false), "after release neither player has rights" );
	}

	Console.WriteLine( $"PropertyLive: {passed} checks passed" );
} );

/// <summary>One dedicated host: a scene, its bindings and title lookup, the market and two files stores.</summary>
sealed class World
{
	internal Scene Scene;
	internal GameManager Market;
	internal PartyBook Parties;
	private Dictionary<string, string> rows;
	private Dictionary<string, byte[]> partyFiles;

	internal World( Dictionary<string, string> rows = null, Dictionary<string, byte[]> partyFiles = null, bool keepFiles = false )
	{
		if ( rows is null && !keepFiles ) { FileSystem.Data = new(); Businesses.Department.Clear(); }
		this.rows = rows ?? new();
		this.partyFiles = partyFiles ?? new();
		Connection.All.Clear();
		RpConfig.Current = RpSettings.Parse( "{}" );
		Game.ActiveScene = Scene = new Scene();
		var bindings = new PropertyBindings( Scene );
		Scene.Systems.Add( bindings );
		var lookup = new PropertyTitleLookup( Scene );
		Scene.Systems.Add( lookup );
		((ISceneStartup)lookup).OnHostInitialize();
		var disk = new TestJournal();
		foreach ( var row in this.rows ) disk.Data.Add( row.Key, row.Value );
		var store = this.rows;
		disk.WriteOverride = ( path, text ) => { disk.Data.Add( path, text ); store[path] = text; };
		disk.PropertyRoster = () => disk.Data.Keys.Where( p => p.StartsWith( "drn_profiles/" ) ).Select( p => p.Split( '/' )[1] ).Distinct();
		var files = this.partyFiles;
		IEnumerable<string> Children( string root, bool directories ) => files.Keys.Where( k => k.StartsWith( root + "/" ) ).Select( k => k[(root.Length + 1)..] )
			.Where( rest => directories == rest.Contains( '/' ) ).Select( rest => directories ? rest[..rest.IndexOf( '/' )] : rest ).Distinct().ToArray();
		Parties = new PartyBook( new PartyStore( r => Children( r, true ).Select( d => $"{r}/{d}" ), d => Children( d, false ),
			p => files.TryGetValue( p, out var bytes ) ? Encoding.UTF8.GetString( bytes ) : null,
			( p, bytes ) => { if ( !files.TryAdd( p, bytes ) ) throw new IOException( "exists" ); }, p => files.Remove( p ) ) );
		Parties.Load();
		GameManager.Current = Market = new GameManager( Scene, disk ) { LoadedPartyBook = Parties };
	}

	internal World Restart( bool keepFiles = true ) => new( rows, partyFiles, keepFiles );
	internal Connection Join( long account, int balance ) => Market.Join( account, balance );
	internal GameObject Door( string group, int? price ) => Market.Door( group, price );
	internal GameObject ByGroup( string group ) => PropertyBindings.Get( Scene ).Doors.First( d => d.Value.Door.Group.GroupId == group ).Key;
	internal void Aim( Connection c, GameObject door ) => Market.Aim( c, door );
	internal int Balance( long account ) => Market.Balance( account );
	internal long Owner( string group ) => PropertyTitleLookup.Get( Scene ).TryGetOwner( "test.map", group, out var owner ) ? owner : -1;
	internal void Provision( params string[] groups )
	{
		var journal = PropertyTitleLookup.Get( Scene ).RecoveryJournal;
		foreach ( var group in groups )
			if ( !journal.ProvisionVacant( journal.ObserveMissing( new( "test.map", group ) ) ) ) throw new Exception( "provision " + group );
	}
	internal void ProvisionWorld( string group )
	{
		var journal = PropertyTitleLookup.Get( Scene ).RecoveryJournal;
		var create = typeof( PropertyJournal ).GetMethod( "CreateTitle", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic );
		if ( !(bool)create.Invoke( journal, new object[] { new PropertyKey( "test.map", group ), null, true } ) ) throw new Exception( "world title " + group );
	}
	internal (PropertyMarketReason Reason, Guid Code, int Price) Quote( Connection c ) => Market.Quote( c );
	internal (bool Done, PropertyMarketReason Reason) Buy( Connection c, Guid code ) => Market.Buy( c, code );
	internal (PropertyMarketReason Reason, Guid Code, int Refund) Release( Connection c ) => Market.ReleaseQuote( c );
	internal (bool Done, PropertyMarketReason Reason, int Refund) Confirm( Connection c, Guid code ) => Market.ReleaseConfirm( c, code );
}

public sealed partial class GameManager
{
	internal GameManager( Scene scene, TestJournal disk ) { Scene = scene; profiles = new( disk ); this.disk = disk; }
	private readonly TestJournal disk;
	private (PropertyMarketReason, Guid, int) quoted;
	private (bool, PropertyMarketReason) purchased;
	private (PropertyMarketReason, Guid, int) releaseQuoted;
	private (bool, PropertyMarketReason, int) released;

	// The broadcast replies, captured (the source bodies are client code).
	private void ReceivePropertyQuote( Guid to, Guid token, Guid code, int price, string title, int reason ) => quoted = ((PropertyMarketReason)reason, code, price);
	private void ReceivePropertyPurchase( Guid to, Guid code, bool completed, int reason ) => purchased = (completed, (PropertyMarketReason)reason);
	private void ReceivePropertyRelease( Guid to, Guid token, Guid code, int refund, string title, int reason ) => releaseQuoted = ((PropertyMarketReason)reason, code, refund);
	private void ReceivePropertyReleaseResult( Guid to, Guid code, bool completed, int refund, int reason ) => released = (completed, (PropertyMarketReason)reason, refund);

	// Every request is a fresh second, past the pacing window. No reply leaves the default.
	private static void Next() { Time.NowDouble += 1; RealTime.NowDouble += 1; }
	internal (PropertyMarketReason, Guid, int) Quote( Connection c ) { Next(); quoted = default; SendPropertyQuote( c, Guid.NewGuid() ); return quoted; }
	internal (bool, PropertyMarketReason) Buy( Connection c, Guid code ) { Next(); purchased = default; CompletePropertyPurchase( c, code ); return purchased; }
	internal (PropertyMarketReason, Guid, int) ReleaseQuote( Connection c ) { Next(); releaseQuoted = default; SendPropertyRelease( c, Guid.NewGuid() ); return releaseQuoted; }
	internal (bool, PropertyMarketReason, int) ReleaseConfirm( Connection c, Guid code ) { Next(); released = default; CompletePropertyRelease( c, code ); return released; }

	internal Connection Join( long account, int balance )
	{
		var c = new Connection( account );
		Connection.All.Add( c );
		sessions[c.Id] = new();
		if ( !profiles.Open( account, c.Id, balance ) ) throw new Exception( "join " + account );
		pawns[c] = new Player { GameObject = new GameObject { Scene = Scene } };
		return c;
	}
	internal GameObject Door( string group, int? price )
	{
		var door = new GameObject { Scene = Scene };
		PropertyBindings.Get( Scene ).Doors[door] = (new( "front", new PropertyGroupDefinition( group, "test.map", group, new[] { "front" } ) ), price);
		return door;
	}
	internal void Aim( Connection c, GameObject door ) => pawns[c].GameObject.Aimed = door;
	internal int Balance( long account ) => disk.Load( account ).Balance;
}
