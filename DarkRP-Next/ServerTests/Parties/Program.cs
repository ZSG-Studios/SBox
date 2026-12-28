using System.Text;
using System.Text.Json;
using DarkRPNext;

// Parties suite (rows D-50 to D-54, D-59, D-60, D-65). PartyBook runs on an in-memory PartyStore with the same
// create-only and delete semantics as the host's FileSystem.Data store; "reload" means a new book on the same files.
return GuardedRunner.Run( () =>
{
	var passed = 0;
	void Check( bool ok, string what )
	{
		if ( !ok ) throw new Exception( what );
		passed++;
	}
	bool Throws( Action a )
	{
		try { a(); return false; }
		catch ( JsonException ) { return true; }
	}

	PartyStore Store( Dictionary<string, byte[]> files )
	{
		IEnumerable<string> Children( string root, bool directories )
		{
			var prefix = root + "/";
			return files.Keys.Where( k => k.StartsWith( prefix, StringComparison.Ordinal ) ).Select( k => k[prefix.Length..] )
				.Where( rest => directories == rest.Contains( '/' ) ).Select( rest => directories ? rest[..rest.IndexOf( '/' )] : rest )
				.Distinct().ToArray();
		}
		return new PartyStore( r => Children( r, true ).Select( d => $"{r}/{d}" ), d => Children( d, false ),
			p => files.TryGetValue( p, out var b ) ? Encoding.UTF8.GetString( b ) : null,
			( p, b ) => { if ( !files.TryAdd( p, b ) ) throw new IOException( "exists" ); },
			p => files.Remove( p ) );
	}
	PartyBook Book( Dictionary<string, byte[]> files )
	{
		var book = new PartyBook( Store( files ) );
		book.Load();
		return book;
	}

	const long A = 76561198000000011, B = 76561198000000022, C = 76561198000000033, D = 76561198000000044, E = 76561198000000055;
	const long T = 1_800_000_000;
	var pol = PartyPolicy.Parse( "{\"MaxMembers\":3}" );
	var files = new Dictionary<string, byte[]>();
	var book = Book( files );

	// ------------------------------------------------------------------ D-51 actions and refusals
	Check( book.Loaded && !book.All.Any(), "an empty store loads as no parties" );
	Check( book.Create( A, "Alice", "  Night   Crew ", pol, T ) == DrnPartyRefusal.None, "create" );
	var id = book.PartyOf( A ).Id;
	Check( PartyStore.ValidId( id ) && book.PartyOf( A ).Name == "Night Crew" && book.PartyOf( A ).Leader == A, "create: clean name, creator leads, valid id" );
	Check( book.Create( A, "Alice", "Again", pol, T ) == DrnPartyRefusal.AlreadyInParty, "AlreadyInParty on a second create" );
	Check( book.Create( B, "Bob", "<bad>", pol, T ) == DrnPartyRefusal.BadName && book.Create( B, "Bob", "", pol, T ) == DrnPartyRefusal.BadName
		&& book.Create( B, "Bob", new string( 'x', 25 ), pol, T ) == DrnPartyRefusal.BadName, "BadName: symbols, empty, 25 characters" );
	Check( book.Invite( B, "Bob", A, pol, T ) == DrnPartyRefusal.NotInParty, "NotInParty: inviting without a party" );
	Check( book.Invite( A, "Alice", A, pol, T ) == DrnPartyRefusal.Self, "Self: inviting yourself" );
	Check( book.Invite( A, "Alice", 0, pol, T ) == DrnPartyRefusal.BadTarget, "BadTarget: account 0" );
	Check( book.Invite( A, "Alice", B, pol, T ) == DrnPartyRefusal.None, "invite B" );
	Check( book.Invite( A, "Alice", B, pol, T ) == DrnPartyRefusal.AlreadyInvited, "AlreadyInvited" );
	Check( book.InvitesFor( B, T ).Single().FromName == "Alice" && book.InvitesFrom( id, T ).Count() == 1, "the invite is visible to target and party" );

	// ------------------------------------------------------------------ D-52 invites, expiry and cap
	Check( book.Invite( A, "Alice", C, pol, T ) == DrnPartyRefusal.None, "invite C" );
	Check( book.Invite( A, "Alice", D, pol, T ) == DrnPartyRefusal.PartyFull, "PartyFull counts open invites (1 member + 2 invites = 3)" );
	Check( book.Accept( B, "Bob", id, pol, T + pol.InviteSeconds ) == DrnPartyRefusal.InviteExpired, "InviteExpired exactly at expiry" );
	Check( book.Accept( B, "Bob", id, pol, T ) == DrnPartyRefusal.NoInvite, "an expired invite is dropped" );
	Check( book.Expire( T + pol.InviteSeconds ) && !book.InvitesFrom( id, T ).Any(), "Expire drops the rest" );
	Check( book.Invite( A, "Alice", B, pol, T + 100 ) == DrnPartyRefusal.None, "re-invite after expiry" );
	Check( book.Decline( B, id ) == DrnPartyRefusal.None && book.Decline( B, id ) == DrnPartyRefusal.NoInvite, "Decline, then NoInvite" );
	Check( book.Invite( A, "Alice", B, pol, T + 100 ) == DrnPartyRefusal.None && book.CancelInvite( B, A ) == DrnPartyRefusal.NotInParty
		&& book.CancelInvite( A, B ) == DrnPartyRefusal.None && book.CancelInvite( A, B ) == DrnPartyRefusal.NoInvite, "CancelInvite: leader only, then NoInvite" );
	var many = PartyPolicy.Parse( "{\"MaxMembers\":32,\"MaxOpenInvites\":2}" );
	Check( book.Invite( A, "Alice", B, many, T + 100 ) == DrnPartyRefusal.None && book.Invite( A, "Alice", C, many, T + 100 ) == DrnPartyRefusal.None
		&& book.Invite( A, "Alice", D, many, T + 100 ) == DrnPartyRefusal.InviteLimit, "InviteLimit (MaxOpenInvites)" );
	IReadOnlyCollection<long> touched = null;
	book.Changed += ( _, accounts ) => touched = accounts;
	Check( book.Accept( B, "Bob", id, pol, T + 101 ) == DrnPartyRefusal.None && book.PartyOf( B )?.Id == id, "accept" );
	Check( touched is not null && touched.Contains( A ) && touched.Contains( B ), "Changed names every member" );
	Check( !book.InvitesFor( B, T + 101 ).Any(), "accepting clears the player's other invites" );
	Check( book.Accept( C, "Cat", id, PartyPolicy.Parse( "{\"MaxMembers\":2}" ), T + 101 ) == DrnPartyRefusal.PartyFull, "PartyFull on accept when the cap was lowered" );
	Check( book.Accept( D, "Dan", id, pol, T + 101 ) == DrnPartyRefusal.NoInvite, "NoInvite: accepting without an invite" );
	Check( book.Create( E, "Eve", "Other", pol, T ) == DrnPartyRefusal.None && book.Invite( E, "Eve", A, pol, T ) == DrnPartyRefusal.PlayerInParty,
		"PlayerInParty: inviting a member of another party" );
	Check( book.Invite( A, "Alice", E, pol, T + 101 ) == DrnPartyRefusal.PlayerInParty, "PlayerInParty both ways" );
	Check( book.Kick( B, A ) == DrnPartyRefusal.NotLeader && book.Promote( B, A ) == DrnPartyRefusal.NotLeader
		&& book.Disband( B ) == DrnPartyRefusal.NotLeader && book.Rename( B, "Mine" ) == DrnPartyRefusal.NotLeader
		&& book.SetPartyPermissions( B, DrnPartyPermission.All ) == DrnPartyRefusal.NotLeader, "NotLeader for every leader action" );
	Check( book.Kick( A, A ) == DrnPartyRefusal.Self && book.Promote( A, A ) == DrnPartyRefusal.Self, "Self: kick or promote yourself" );
	Check( book.Kick( A, D ) == DrnPartyRefusal.NotMember && book.Promote( A, D ) == DrnPartyRefusal.NotMember, "NotMember" );
	Check( book.Rename( A, "!!" ) == DrnPartyRefusal.BadName && book.Rename( A, "Day Crew" ) == DrnPartyRefusal.None && book.PartyOf( B ).Name == "Day Crew", "Rename" );
	Check( book.Leave( D ) == DrnPartyRefusal.NotInParty, "NotInParty on leave" );

	// ------------------------------------------------------------------ D-53, D-54 grants and the party set
	Check( !book.Allows( A, A, DrnPartyPermission.Physgun, true ) && !book.Allows( A, B, DrnPartyPermission.None, true ), "never for the owner or for None" );
	Check( book.Allows( A, B, DrnPartyPermission.Physgun, true ) && book.Allows( B, A, DrnPartyPermission.Tool | DrnPartyPermission.Use, true ),
		"the default party set (Physgun, Tool, Use) works both ways" );
	Check( !book.Allows( A, B, DrnPartyPermission.Doors, true ) && !book.Allows( A, B, DrnPartyPermission.Physgun | DrnPartyPermission.Doors, true ),
		"Doors not in the default set; a combined ask needs every flag" );
	Check( !book.Allows( A, B, DrnPartyPermission.Physgun, false ), "MembersGetPermissions off: no party set" );
	Check( !book.Allows( A, E, DrnPartyPermission.Physgun, true ), "no grant across parties" );
	Check( book.SetShareWithParty( A, false ) == DrnPartyRefusal.None && !book.Allows( A, B, DrnPartyPermission.Physgun, true )
		&& book.Allows( B, A, DrnPartyPermission.Physgun, true ), "ShareWithParty off is one-way" );
	Check( book.SetGrant( A, D, "Dan", DrnPartyPermission.Doors | DrnPartyPermission.Vehicles, pol ) == DrnPartyRefusal.None
		&& book.Allows( A, D, DrnPartyPermission.Doors, true ) && !book.Allows( A, D, DrnPartyPermission.Physgun, true ), "a direct grant" );
	Check( book.SetGrant( A, A, "Alice", DrnPartyPermission.All, pol ) == DrnPartyRefusal.Self && book.SetGrant( A, 0, "", DrnPartyPermission.All, pol ) == DrnPartyRefusal.BadTarget,
		"grant refusals: Self, BadTarget" );
	Check( book.SetGrant( A, D, "Dan", (DrnPartyPermission)(1 << 20) | DrnPartyPermission.Doors, pol ) == DrnPartyRefusal.None
		&& book.GrantsOf( A ).Rows.Single().Permissions == (int)DrnPartyPermission.Doors, "unknown flag bits are dropped" );
	Check( book.AddFriend( A, C, "Cat", pol ) == DrnPartyRefusal.None && book.SetFriendsGrant( A, DrnPartyPermission.Use ) == DrnPartyRefusal.None
		&& book.Allows( A, C, DrnPartyPermission.Use, true ) && !book.Allows( A, C, DrnPartyPermission.Tool, true ), "friends grant" );
	Check( book.AddFriend( A, A, "Alice", pol ) == DrnPartyRefusal.Self && book.RemoveFriend( A, E ) == DrnPartyRefusal.BadTarget, "friend refusals" );
	Check( book.Given( A, D, true ) == DrnPartyPermission.Doors && book.Given( B, A, true ) == (DrnPartyPermission.Physgun | DrnPartyPermission.Tool | DrnPartyPermission.Use),
		"Given combines every source" );
	var tight = PartyPolicy.Parse( "{\"MaxGrantRows\":1,\"MaxFriends\":1}" );
	Check( book.SetGrant( A, E, "Eve", DrnPartyPermission.Use, tight ) == DrnPartyRefusal.GrantLimit, "GrantLimit" );
	Check( book.SetGrant( A, D, "", DrnPartyPermission.Doors | DrnPartyPermission.Use, tight ) == DrnPartyRefusal.None && book.GrantsOf( A ).Rows.Single().Name == "Dan",
		"editing an existing row ignores the cap and keeps its name" );
	Check( book.AddFriend( A, E, "Eve", tight ) == DrnPartyRefusal.FriendLimit, "FriendLimit" );
	Check( book.SetPartyPermissions( A, DrnPartyPermission.All ) == DrnPartyRefusal.None && book.Allows( B, A, DrnPartyPermission.Doors, true ), "leader sets the party set" );

	// ------------------------------------------------------------------ D-50, D-53 persistence round trip
	var reload = Book( files );
	Check( reload.Broken.Count == 0, "reload: nothing broken" );
	Check( reload.PartyOf( B )?.Id == id && reload.PartyOf( A ).Leader == A && reload.PartyOf( A ).Name == "Day Crew"
		&& reload.PartyOf( A ).Members.Select( m => m.Account ).OrderBy( x => x ).SequenceEqual( new[] { A, B } ), "reload: party, leader, name and members" );
	Check( reload.PartyOf( A ).Set == DrnPartyPermission.All && reload.PartyOf( E ) is not null, "reload: the party set and the other party" );
	Check( reload.Allows( A, D, DrnPartyPermission.Doors | DrnPartyPermission.Use, true ) && reload.Allows( A, C, DrnPartyPermission.Use, true ),
		"reload: direct and friends grants restored (keyed by account, so they apply on join)" );
	Check( !reload.Allows( A, B, DrnPartyPermission.Physgun, true ) && reload.Allows( B, A, DrnPartyPermission.Doors, true ), "reload: ShareWithParty restored" );
	Check( !reload.Invites.Any(), "reload: invites are not saved" );

	// ------------------------------------------------------------------ succession and disband
	Check( reload.Invite( A, "Alice", C, pol, T + 200 ) == DrnPartyRefusal.None && reload.Accept( C, "Cat", id, pol, T + 230 ) == DrnPartyRefusal.None, "a third member" );
	Check( reload.Leave( A ) == DrnPartyRefusal.None && reload.PartyOf( B ).Leader == B && reload.PartyOf( A ) is null, "a leaving leader hands over to the longest member" );
	Check( reload.Promote( B, C ) == DrnPartyRefusal.None && reload.PartyOf( B ).Leader == C, "promote" );
	Check( reload.Kick( C, B ) == DrnPartyRefusal.None && reload.PartyOf( B ) is null, "kick" );
	Check( reload.Leave( C ) == DrnPartyRefusal.None && reload.Get( id ) is null, "the last member leaving disbands" );
	Check( reload.Disband( E ) == DrnPartyRefusal.None && !reload.All.Any(), "the leader disbands" );
	Check( !Book( files ).All.Any(), "disbanded parties stay gone after a reload" );

	// ------------------------------------------------------------------ storage safety
	var b3 = Book( files );
	b3.Create( C, "Cat", "Crew Two", pol, T );
	var cid = b3.PartyOf( C ).Id;
	files[PartyStore.PartyPath( cid, 99 )] = Encoding.UTF8.GetBytes( "{nope" );
	var b4 = Book( files );
	Check( b4.PartyOf( C ) is null && b4.Broken.Count == 1, "a broken newest revision leaves the party out (no rollback)" );
	Check( files.Keys.Count( k => k.StartsWith( $"{PartyStore.GrantRoot}/{A}/", StringComparison.Ordinal ) ) <= PartyStore.KeepRevisions, "old grant revisions are pruned" );
	var clash = new Dictionary<string, byte[]>();
	var c1 = Book( clash );
	c1.Create( A, "Alice", "First", pol, T );
	var second = new PartyRecord( PartyRecord.CurrentVersion, "p0123456789ab", "Second", A, new[] { new PartyMemberRecord( A, "Alice", T ) }, 0, 1, T + 5 );
	clash[PartyStore.PartyPath( second.Id, 1 )] = JsonSerializer.SerializeToUtf8Bytes( second );
	var c2 = Book( clash );
	Check( c2.PartyOf( A )?.Name == "First" && c2.Broken.Count == 1, "an account in two stored parties keeps the older one" );
	var failing = new PartyBook( new PartyStore( _ => Array.Empty<string>(), _ => Array.Empty<string>(), _ => null, ( _, _ ) => throw new IOException( "disk" ) ) );
	failing.Load();
	Check( failing.Create( A, "Alice", "Crew", pol, T ) == DrnPartyRefusal.Unavailable && failing.PartyOf( A ) is null, "a failed write changes nothing" );

	// ------------------------------------------------------------------ D-58 friendly fire
	var peace = PartyPolicy.Parse( "{\"FriendlyFire\":false}" );
	var squad = new PartyBook( Store( new Dictionary<string, byte[]>() ) );
	squad.Load();
	Check( squad.Create( A, "Alice", "Squad", pol, T ) == DrnPartyRefusal.None && squad.Invite( A, "Alice", B, pol, T ) == DrnPartyRefusal.None
		&& squad.Accept( B, "Bo", squad.PartyOf( A ).Id, pol, T ) == DrnPartyRefusal.None, "friendly fire: a two-member party" );
	Check( !PartyBook.DamageAllowed( squad, peace, A, B ) && !PartyBook.DamageAllowed( squad, peace, B, A ), "friendly fire off: members cannot hurt each other" );
	Check( PartyBook.DamageAllowed( squad, peace, A, E ) && PartyBook.DamageAllowed( squad, peace, A, A ), "friendly fire off: outsiders and yourself still take damage" );
	Check( PartyBook.DamageAllowed( squad, pol, A, B ) && PartyBook.DamageAllowed( squad, PartyPolicy.Parse( "{\"FriendlyFire\":false,\"Enabled\":false}" ), A, B )
		&& PartyBook.DamageAllowed( null, peace, A, B ), "friendly fire: on by default, and never blocked with parties off or unloaded" );

	// ------------------------------------------------------------------ D-59 text and rules
	foreach ( DrnPartyRefusal r in Enum.GetValues<DrnPartyRefusal>() )
		Check( DrnPartyText.Reason( r ) is { Length: > 0 } text && text != "Refused." && text.Length <= 64, $"refusal {r} has a short English reason" );
	Check( DrnPartyText.Columns.Aggregate( DrnPartyPermission.None, ( a, f ) => a | f ) == DrnPartyPermission.All, "the grid columns cover every flag" );
	Check( DrnPartyRules.CleanPlayerName( "\u0001Bob\n" ) == "Bob" && DrnPartyRules.CleanPlayerName( "" ) == "Player"
		&& DrnPartyRules.CleanPlayerName( new string( 'x', 40 ) ).Length == DrnPartyRules.MaxPlayerName, "player names cleaned and capped" );
	var state = new DrnPartyState { Party = new DrnPartyView( id, "N", A, DrnPartyPermission.Use, 6,
		new[] { new DrnPartyMember( A, "a", true, true, 5 ) }, Array.Empty<DrnPartyOutgoingInvite>() ) };
	var wire = DrnPartyState.Decode( state.Encode() );
	Check( wire?.Party?.Members[0].Name == "a" && wire.Party.Permissions == DrnPartyPermission.Use, "the state snapshot round-trips" );
	Check( DrnPartyState.Decode( "{nope" ) is null && DrnPartyState.Decode( new string( ' ', 300_000 ) ) is null, "a bad or oversized snapshot is refused" );

	// Saved grants from before Delete and Duplicate (all five old bits) never include them.
	var old = (DrnPartyPermission)31;
	Check( (int)DrnPartyPermission.Delete == 32 && (int)DrnPartyPermission.Duplicate == 64 && (int)DrnPartyPermission.All == 127
		&& (DrnPartyRules.Valid( old ) & (DrnPartyPermission.Delete | DrnPartyPermission.Duplicate)) == 0, "Delete and Duplicate are new bits; old rows gain neither" );
	Check( PartyPolicy.Parse( "{\"DefaultPartyPermissions\":[\"Delete\",\"Duplicate\"]}" ).DefaultPartyPermissions
		== (DrnPartyPermission.Delete | DrnPartyPermission.Duplicate), "policy accepts Delete and Duplicate" );

	// ------------------------------------------------------------------ D-60 policy
	var d = PartyPolicy.Parse( "{}" );
	Check( d.Enabled && d.MaxMembers == 6 && d.InviteSeconds == 60 && d.FriendlyFire && d.MembersGetPermissions
		&& d.DefaultPartyPermissions == (DrnPartyPermission.Physgun | DrnPartyPermission.Tool | DrnPartyPermission.Use), "policy defaults" );
	Check( Throws( () => PartyPolicy.Parse( "{\"X\":1}" ) ) && Throws( () => PartyPolicy.Parse( "{\"MaxMembers\":1}" ) )
		&& Throws( () => PartyPolicy.Parse( "{\"MaxMembers\":33}" ) ) && Throws( () => PartyPolicy.Parse( "{\"FriendlyFire\":1}" ) )
		&& Throws( () => PartyPolicy.Parse( "{\"DefaultPartyPermissions\":[\"Fly\"]}" ) ) && Throws( () => PartyPolicy.Parse( "{\"DefaultPartyPermissions\":[\"All\"]}" ) )
		&& Throws( () => PartyPolicy.Parse( "{\"MaxMembers\":4,\"MaxMembers\":5}" ) ) && Throws( () => PartyPolicy.Parse( "[]" ) ), "policy refusals" );
	var example = PartyPolicy.Parse( File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "docs", "parties.example.json" ) ) );
	Check( example.MaxMembers == 8 && !example.FriendlyFire && (example.DefaultPartyPermissions & DrnPartyPermission.Doors) != 0, "parties.example.json parses" );
	Sandbox.FileSystem.Data.Files.Clear();
	var config = new PartyConfig();
	Check( config.TryReload( out _ ) && config.Current == PartyPolicy.Defaults, "no file: defaults" );
	Sandbox.FileSystem.Data.Files[PartyConfig.Path] = "{\"MaxMembers\":4}";
	Check( config.TryReload( out _ ) && config.Current.MaxMembers == 4, "a valid file loads" );
	Sandbox.FileSystem.Data.Files[PartyConfig.Path] = "{\"MaxMembers\":99}";
	Check( !config.TryReload( out var error ) && config.Current.MaxMembers == 4 && error.Contains( "unchanged" ), "an invalid file keeps the old settings" );
	Sandbox.FileSystem.Data.Files.Clear();
	Check( !config.TryReload( out _ ) && config.Current.MaxMembers == 4, "deleting a loaded file is refused" );

	// ------------------------------------------------------------------ host path (read as source)
	string Source( string name ) => File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "sources", name ) ).ReplaceLineEndings( "\n" );
	var wireSource = Source( "GameManager.Parties.cs" );
	var host = Source( "GameManager.Parties.Server.cs" );
	var api = Source( "DrnParties.Server.cs" );
	Check( wireSource.Contains( "PartyActOnHost( Rpc.Caller, action, player, value, text, request );" ), "the actor is Rpc.Caller, never a client value" );
	Check( host.Contains( "|| !ProfileReady( caller ) ) return DrnPartyRefusal.Unavailable;" )
		&& host.Contains( "now < next ) return DrnPartyRefusal.Busy;" ) && host.Contains( "now + partyConfig.Current.RequestIntervalMs / 1000.0;" )
		&& host.Contains( "if ( !partyConfig.Current.Enabled ) return DrnPartyRefusal.Disabled;" ), "every action: ready profile, rate limit, off switch" );
	Check( host.Contains( "if ( PartyOnline( player ) is not { } target ) return DrnPartyRefusal.PlayerOffline;" ), "invites and friends need the target online" );
	var bridge = Source( "DrnSafeguardBridge.Server.cs" );
	var script = Source( "DrnBuildkit.server.csx" );
	Check( bridge.Contains( "DrnParties.Allows( owner.SteamId.Value, actor.SteamId.Value, DrnPartyPermission.Tool )" )
		&& script.Contains( "action == (int)SafeguardAction.AxisLocks || action == (int)SafeguardAction.Collisions" )
		&& script.Contains( "DrnSafeguardBridge.GroupAllows( ledger.Owner( target ), caller, target )" ),
		"Safeguard consults party Tool permission only for axis locks and collisions" );
	Check( api.Contains( "if ( manager.PartyDamageAllowed( (long)source.SteamId, (long)hurt.SteamId ) ) return;" ) && api.Contains( "e.Cancelled = true;" )
		&& host.Contains( "PartyBook.DamageAllowed( partyBook, partyConfig.Current, attacker, victim );" ), "friendly fire off cancels member-on-member damage" );
	Check( api.Contains( "m.PartySettings.Enabled ? m.LoadedPartyBook : null" ), "DrnParties answers nothing while parties are off" );


	// a605d51: the party Doors permission opens the owner's property and downtown doors (use and lock only).
	var doors = Source( "DrnPropertyDoors.cs" );
	var rights = doors[doors.IndexOf( "internal static bool TryGetDoorRights(", StringComparison.Ordinal )..];
	rights = rights[..rights.IndexOf( "\n\t}", StringComparison.Ordinal )];
	int At( string s ) => rights.IndexOf( s, StringComparison.Ordinal );
	var host0 = At( "!Networking.IsHost || caller is null" );
	var dedicated = At( "if ( !Application.IsDedicatedServer || scene != Game.ActiveScene" );
	var own = At( "canLock = DarkRPNext.Api.Rp.Property.CanLock( caller, doorObject );" );
	var party = At( "if ( (!canUse || !canLock) && title.Title?.Owner is long owner && owner > 0 && owner != caller.SteamId.Value\n\t\t\t&& DrnParties.Allows( owner, caller.SteamId.Value, DrnPartyPermission.Doors ) ) canUse = canLock = true;" );
	Check( host0 >= 0 && dedicated > host0 && own > dedicated && party > own && rights.IndexOf( "DrnParties.Allows", StringComparison.Ordinal ) == party + rights[party..].IndexOf( "DrnParties.Allows", StringComparison.Ordinal )
		&& System.Text.RegularExpressions.Regex.Matches( rights, "DrnParties\\.Allows" ).Count == 1,
		"doors: host and dedicated server only; after the title's own rights, a player the owner (a real, other account) gives Doors may use and lock" );
	Check( !rights.Contains( "Grant" ) && !rights.Contains( "Sell" ) && !rights.Contains( "Transfer" ), "doors: Doors gives use and lock only, never grant, sell or transfer" );
	var downtown = Source( "DowntownDoors.cs" );
	Check( downtown.Contains( "DrnPropertyDoors.TryGetDoorRights( Scene, caller, GameObject, out _, out var canLock )" )
		&& downtown.Contains( "DrnPropertyDoors.TryGetDoorRights( Scene, caller, GameObject, out var canUse, out _ ) && canUse;" ),
		"doors: downtown doors lock and open through the same rights" );
	Check( api.Contains( "internal static bool Allows( long owner, long actor, DrnPartyPermission permission ) =>\n\t\tBook is { } book && book.Allows( owner, actor, permission, Host.PartySettings.MembersGetPermissions );" ),
		"doors: DrnParties.Allows asks the book with the server's members-get-permissions setting" );

	// One press takes back every saved grant: rows, friends ticks and party sharing. The friends list stays.
	{
		var clearing = Book( new Dictionary<string, byte[]>() );
		clearing.AddFriend( A, B, "Bob", pol );
		clearing.SetGrant( A, C, "Cara", DrnPartyPermission.Doors, pol );
		clearing.SetFriendsGrant( A, DrnPartyPermission.Physgun );
		Check( clearing.ClearGrants( A ) == DrnPartyRefusal.None && clearing.GrantsOf( A ) is { ShareWithParty: false, FriendsPermissions: 0 } g
			&& g.Rows.Length == 0 && g.Friends.Length == 1, "clear grants: rows, friends ticks and party sharing go, friends stay" );
		var revision = clearing.GrantsOf( A ).Revision;
		Check( clearing.ClearGrants( A ) == DrnPartyRefusal.None && clearing.GrantsOf( A ).Revision == revision, "clear grants: nothing to clear writes nothing" );
	}

	// A member's wallet goes to that party only: not to a stranger, not to anyone who left or was kicked.
	{
		var w = Book( new Dictionary<string, byte[]>() );
		w.Create( A, "Alice", "Wallets", pol, T );
		w.Invite( A, "Alice", B, pol, T );
		w.Accept( B, "Bob", w.PartyOf( A ).Id, pol, T );
		Func<long, int?> cash = account => account == A ? 500 : account == B ? 70 : 999;
		var seen = PartyWallets.For( w, A, cash );
		Check( seen.Count == 2 && seen[A] == 500 && seen[B] == 70, "wallets: a member sees the members' carried money" );
		Check( PartyWallets.For( w, C, cash ).Count == 0, "wallets: a stranger sees none" );
		Check( w.Kick( A, B ) == DrnPartyRefusal.None && PartyWallets.For( w, B, cash ).Count == 0
			&& !PartyWallets.For( w, A, cash ).ContainsKey( B ), "wallets: a former member sees none and is no longer shown" );
		Check( Source( "GameManager.Parties.Server.cs" ).Contains( "PartyWallets.For( book, account, PartyCarried )" ),
			"wallets: the host fills each state from the viewer's own party" );
	}

	Console.WriteLine( $"Parties passed {passed} checks" );
} );
