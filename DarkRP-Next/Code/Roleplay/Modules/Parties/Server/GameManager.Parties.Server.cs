using DarkRPNext;

// Parties on the dedicated host. The actor is always Rpc.Caller's own ready session. Records and grants live in
// PartyBook (create-only revisions under drn_parties/); invites live in memory with an expiry. Each change pushes
// the whole small state to every online account it touches. Design: Docs/Parties.md.
public sealed partial class GameManager
{
	private readonly PartyConfig partyConfig = new();
	private PartyBook partyBook;
	private bool partyConfigTried;
	private long partyNotice;
	private readonly Dictionary<Guid, double> partyNextRequest = new();
	private readonly Dictionary<Guid, string> partyPushed = new();
	private HashSet<long> partyOnlineSeen = new();
	private HashSet<(long Account, int? Cash)> partyWalletsSeen = new();
	private RealTimeSince sincePartyTick;

	internal PartyPolicy PartySettings => partyConfig.Current;
	internal PartyBook LoadedPartyBook => EnsureParties() ? partyBook : null;

	private static long PartyUnix => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

	private bool EnsureParties()
	{
		if ( partyBook?.Loaded == true ) return true;
		if ( !Application.IsDedicatedServer || !Networking.IsHost || !OwnsActiveScene() ) return false;
		if ( !partyConfigTried )
		{
			partyConfigTried = true;
			if ( !partyConfig.TryReload( out var error ) ) Log.Warning( error );
		}
		try
		{
			var data = FileSystem.Data;
			var store = new PartyStore(
				root => data.DirectoryExists( root ) ? data.FindDirectory( root, "*", false ).Select( d => $"{root}/{d}" ) : Array.Empty<string>(),
				dir => data.DirectoryExists( dir ) ? data.FindFile( dir, "*.json", false ) : Array.Empty<string>(),
				path => data.FileExists( path ) ? data.ReadAllText( path ) : null,
				( path, bytes ) =>
				{
					var dir = path[..path.LastIndexOf( '/' )];
					if ( !data.DirectoryExists( dir ) ) data.CreateDirectory( dir );
					using var stream = data.OpenWrite( path, System.IO.FileMode.CreateNew );
					stream.Write( bytes, 0, bytes.Length );
					stream.Flush();
				},
				path => { if ( data.FileExists( path ) ) data.DeleteFile( path ); } );
			var book = new PartyBook( store );
			book.Load();
			foreach ( var broken in book.Broken ) Log.Warning( $"[drn.parties] {broken} is unreadable and was left out." );
			book.Changed += ( _, accounts ) => PushPartyAccounts( accounts );
			partyBook = book;
			Log.Info( $"[drn.parties] {book.All.Count()} parties loaded" );
			return true;
		}
		catch ( Exception e )
		{
			Log.Warning( $"Parties unavailable: {e.Message}" );
			return false;
		}
	}

	[ConCmd( "rp_parties_reload", ConVarFlags.Server | ConVarFlags.Admin, Help = "Reload darkrp/parties.json." )]
	public static void ReloadPartyPolicy( Connection caller )
	{
		if ( !Application.IsDedicatedServer || caller?.IsHost != true || Current is not { } manager ) return;
		if ( !manager.partyConfig.TryReload( out var error ) ) { Log.Warning( error ); return; }
		Log.Info( "[drn.parties] Party settings loaded." );
		manager.partyPushed.Clear();
		manager.PushPartyAll();
	}

	// ------------------------------------------------------------------ requests

	private void PartyActOnHost( Connection caller, byte raw, long player, int value, string text, Guid request )
	{
		var action = Enum.IsDefined( typeof( DrnPartyAction ), raw ) ? (DrnPartyAction)raw : (DrnPartyAction?)null;
		if ( action is null || caller is null ) return;
		if ( action == DrnPartyAction.State )
		{
			if ( ProfileReady( caller ) && EnsureParties() )
			{
				partyPushed.Remove( caller.Id );
				PushPartyState( caller );
			}
			return;
		}
		var refusal = PartyActor( caller, out var account );
		if ( refusal == DrnPartyRefusal.None )
		{
			try { refusal = PartyApply( caller, account, action.Value, player, value, text ?? "" ); }
			catch ( Exception e )
			{
				Log.Warning( $"[drn.parties] {action} failed: {e.Message}" );
				refusal = DrnPartyRefusal.Unavailable;
			}
		}
		if ( action is { } logged ) LogParty( caller, logged, player, value, text, refusal );
		if ( request != Guid.Empty && Connection.All.Contains( caller ) )
			using ( Rpc.FilterInclude( caller ) )
				ReceivePartyResult( caller.Id, request, (byte)action.Value, (byte)refusal );
		if ( refusal == DrnPartyRefusal.None ) PushPartyState( caller );
	}

	partial void LogParty( Connection caller, DrnPartyAction action, long player, int value, string text, DrnPartyRefusal refusal );
	private DrnPartyRefusal PartyActor( Connection caller, out long account )
	{
		account = 0;
		if ( !Application.IsDedicatedServer || !Networking.IsHost || !ProfileReady( caller ) ) return DrnPartyRefusal.Unavailable;
		var now = RealTime.NowDouble;
		if ( partyNextRequest.TryGetValue( caller.Id, out var next ) && now < next ) return DrnPartyRefusal.Busy;
		partyNextRequest[caller.Id] = now + partyConfig.Current.RequestIntervalMs / 1000.0;
		if ( !EnsureParties() ) return DrnPartyRefusal.Unavailable;
		if ( !partyConfig.Current.Enabled ) return DrnPartyRefusal.Disabled;
		account = caller.SteamId.Value;
		return account > 0 ? DrnPartyRefusal.None : DrnPartyRefusal.Unavailable;
	}

	private DrnPartyRefusal PartyApply( Connection caller, long account, DrnPartyAction action, long player, int value, string text )
	{
		var book = partyBook;
		var policy = partyConfig.Current;
		var unix = PartyUnix;
		var name = DrnPartyRules.CleanPlayerName( caller.DisplayName );
		switch ( action )
		{
			case DrnPartyAction.Create: return book.Create( account, name, text, policy, unix );
			case DrnPartyAction.Invite:
			{
				if ( player == account ) return DrnPartyRefusal.Self;
				if ( PartyOnline( player ) is not { } target ) return DrnPartyRefusal.PlayerOffline;
				var refusal = book.Invite( account, name, player, policy, unix );
				if ( refusal == DrnPartyRefusal.None ) PushPartyState( target );
				return refusal;
			}
			case DrnPartyAction.CancelInvite:
			{
				var refusal = book.CancelInvite( account, player );
				if ( refusal == DrnPartyRefusal.None && PartyOnline( player ) is { } target ) PushPartyState( target );
				return refusal;
			}
			case DrnPartyAction.Accept: return book.Accept( account, name, text, policy, unix );
			case DrnPartyAction.Decline: return book.Decline( account, text );
			case DrnPartyAction.Leave: return book.Leave( account );
			case DrnPartyAction.Kick: return book.Kick( account, player );
			case DrnPartyAction.Promote: return book.Promote( account, player );
			case DrnPartyAction.Disband: return book.Disband( account );
			case DrnPartyAction.Rename: return book.Rename( account, text );
			case DrnPartyAction.PartyPermissions: return book.SetPartyPermissions( account, (DrnPartyPermission)value );
			case DrnPartyAction.Grant:
			{
				if ( player == account ) return DrnPartyRefusal.Self;
				var known = PartyKnownName( account, player );
				// A new row needs a name to show: the player must be online, a friend or a party member.
				if ( known is null && value != 0 ) return DrnPartyRefusal.PlayerOffline;
				return book.SetGrant( account, player, known, (DrnPartyPermission)value, policy );
			}
			case DrnPartyAction.GrantFriends: return book.SetFriendsGrant( account, (DrnPartyPermission)value );
			case DrnPartyAction.ShareWithParty: return book.SetShareWithParty( account, value != 0 );
			case DrnPartyAction.ClearGrants: return book.ClearGrants( account );
			case DrnPartyAction.AddFriend:
			{
				if ( player == account ) return DrnPartyRefusal.Self;
				if ( PartyOnline( player ) is not { } target ) return DrnPartyRefusal.PlayerOffline;
				return book.AddFriend( account, player, target.DisplayName, policy );
			}
			case DrnPartyAction.RemoveFriend: return book.RemoveFriend( account, player );
			default: return DrnPartyRefusal.Unavailable;
		}
	}

	private Connection PartyOnline( long account ) =>
		account <= 0 ? null : Connection.All.FirstOrDefault( c => c.SteamId.Value == account && ProfileReady( c ) );

	private string PartyKnownName( long owner, long account )
	{
		if ( PartyOnline( account ) is { } online ) return online.DisplayName;
		var grants = partyBook.GrantsOf( owner );
		return grants.Rows.FirstOrDefault( r => r.Account == account )?.Name
			?? grants.Friends.FirstOrDefault( r => r.Account == account )?.Name
			?? partyBook.PartyOf( owner )?.Members.FirstOrDefault( m => m.Account == account )?.Name;
	}

	// ------------------------------------------------------------------ pushes

	private void PushPartyAccounts( IEnumerable<long> accounts )
	{
		foreach ( var account in accounts.Distinct().ToArray() )
			if ( PartyOnline( account ) is { } connection ) PushPartyState( connection );
	}

	private void PushPartyAll()
	{
		foreach ( var connection in Connection.All.ToArray() )
			if ( ProfileReady( connection ) ) PushPartyState( connection );
	}

	private void PushPartyState( Connection owner )
	{
		try
		{
			if ( owner is null || partyBook?.Loaded != true || !ProfileReady( owner ) || !Connection.All.Contains( owner ) ) return;
			var state = BuildPartyState( owner.SteamId.Value, PartyUnix );
			state.ServerUnix = 0;
			var encoded = state.Encode();
			if ( partyPushed.TryGetValue( owner.Id, out var last ) && last == encoded ) return;
			partyPushed[owner.Id] = encoded;
			using ( Rpc.FilterInclude( owner ) )
				ReceivePartyState( owner.Id, ++partyNotice, encoded );
		}
		catch ( Exception e ) { Log.Warning( $"[drn.parties] Push skipped: {e.Message}" ); }
	}

	private DrnPartyState BuildPartyState( long account, long unix )
	{
		var book = partyBook;
		var policy = partyConfig.Current;
		var online = Connection.All.Where( ProfileReady ).ToDictionary( c => c.SteamId.Value, c => c.DisplayName );
		var state = new DrnPartyState
		{
			Enabled = policy.Enabled,
			MaxMembers = policy.MaxMembers,
			FriendlyFire = policy.FriendlyFire,
			DefaultPermissions = policy.DefaultPartyPermissions,
		};
		var wallets = PartyWallets.For( book, account, PartyCarried );
		if ( book.PartyOf( account ) is { } party )
		{
			state.Party = new DrnPartyView( party.Id, party.Name, party.Leader, party.Set, policy.MaxMembers,
				party.Members.OrderByDescending( m => m.Account == party.Leader ).ThenBy( m => m.Joined )
					.Select( m => new DrnPartyMember( m.Account, online.TryGetValue( m.Account, out var n ) ? DrnPartyRules.CleanPlayerName( n ) : m.Name,
						online.ContainsKey( m.Account ), m.Account == party.Leader, m.Joined,
						wallets.TryGetValue( m.Account, out var carried ) ? carried : null ) ).ToArray(),
				party.Leader == account
					? book.InvitesFrom( party.Id, unix ).Select( i => new DrnPartyOutgoingInvite( i.Target,
						online.TryGetValue( i.Target, out var n ) ? DrnPartyRules.CleanPlayerName( n ) : "Player", i.Expires ) ).ToArray()
					: Array.Empty<DrnPartyOutgoingInvite>(), party.Created );
		}
		state.Invites = book.InvitesFor( account, unix ).Select( i => book.Get( i.Party ) is { } p
			? new DrnPartyInvite( p.Id, p.Name, i.From, i.FromName, p.Members.Length, i.Expires ) : null ).Where( x => x is not null ).ToList();
		var grants = book.GrantsOf( account );
		state.ShareWithParty = grants.ShareWithParty;
		state.FriendsPermissions = DrnPartyRules.Valid( (DrnPartyPermission)grants.FriendsPermissions );
		state.Grants = grants.Rows.Select( r => new DrnPartyGrantRow( DrnPartyGrantTarget.Player, r.Account,
			online.TryGetValue( r.Account, out var n ) ? DrnPartyRules.CleanPlayerName( n ) : r.Name,
			DrnPartyRules.Valid( (DrnPartyPermission)r.Permissions ), online.ContainsKey( r.Account ) ) ).ToList();
		state.Friends = grants.Friends.Select( f => new DrnPartyFriend( f.Account,
			online.TryGetValue( f.Account, out var n ) ? DrnPartyRules.CleanPlayerName( n ) : f.Name, online.ContainsKey( f.Account ) ) ).ToList();
		state.Players = online.Where( p => p.Key != account )
			.Select( p => new DrnPartyPlayer( p.Key, DrnPartyRules.CleanPlayerName( p.Value ), book.PartyOf( p.Key ) is not null ) )
			.OrderBy( p => p.Name, StringComparer.OrdinalIgnoreCase ).ToList();
		return state;
	}

	// ------------------------------------------------------------------ upkeep (DrnPartySystem, once per frame)

	internal void AdvanceParties()
	{
		if ( sincePartyTick < 1 || !EnsureParties() ) return;
		sincePartyTick = 0;
		var unix = PartyUnix;
		var expired = partyBook.Invites.Where( i => i.Expires <= unix ).SelectMany( i => new[] { i.Target, i.From } ).ToArray();
		if ( partyBook.Expire( unix ) ) PushPartyAccounts( expired.Concat( expired.SelectMany( a => partyBook.PartyOf( a )?.Members.Select( m => m.Account ) ?? Array.Empty<long>() ) ) );

		PushPartyWallets();

		// Joins and leaves change online dots, the invite picker and stored names: push everyone once.
		var online = Connection.All.Where( ProfileReady ).Select( c => c.SteamId.Value ).ToHashSet();
		if ( online.SetEquals( partyOnlineSeen ) ) return;
		foreach ( var joined in online.Except( partyOnlineSeen ) )
			if ( PartyOnline( joined ) is { } c ) partyBook.RefreshName( joined, c.DisplayName );
		partyOnlineSeen = online;
		foreach ( var gone in partyPushed.Keys.Where( id => Connection.Find( id ) is null ).ToArray() )
		{
			partyPushed.Remove( gone );
			partyNextRequest.Remove( gone );
		}
		PushPartyAll();
	}

	// Carried money of an online player; null when parties or banking are off. Never the bank balance.
	private int? PartyCarried( long account ) =>
		partyConfig.Current.Enabled && BankRules.Enabled( RpConfig.Current ) && PartyOnline( account ) is { } c ? BankLedger?.Cash( c.Id ) : null;

	// Money spent, earned or dropped changes no party record: look once a tick and tell only the parties it touches.
	private void PushPartyWallets()
	{
		var now = Connection.All.Where( c => ProfileReady( c ) && partyBook.PartyOf( c.SteamId.Value ) is not null )
			.Select( c => (c.SteamId.Value, PartyCarried( c.SteamId.Value )) ).ToHashSet();
		if ( now.SetEquals( partyWalletsSeen ) ) return;
		var changed = now.Except( partyWalletsSeen ).Select( x => x.Item1 ).ToArray();
		partyWalletsSeen = now;
		PushPartyAccounts( changed.SelectMany( a => partyBook.PartyOf( a )?.Members.Select( m => m.Account ) ?? Array.Empty<long>() ) );
	}

	/// <summary>False when party members may not hurt each other and these two accounts are in one party.</summary>
	internal bool PartyDamageAllowed( long attacker, long victim ) =>
		PartyBook.DamageAllowed( partyBook, partyConfig.Current, attacker, victim );
}
