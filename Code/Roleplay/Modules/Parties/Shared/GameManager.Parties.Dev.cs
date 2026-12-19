using DarkRPNext;

// Editor dev session for parties (see DrnDevSession). Runs the real PartyBook rules against an in-memory store with
// three test players, answered through the same replies and wire as the host. Nothing is written to disk.
// Never compiled with SERVER and inert unless DrnDevSession.Active.
//   rp_dev_party member 0|1   the local player starts in "Dev Crew" (with Test Mate online and Test Builder offline)
//   rp_dev_party leader 0|1   the local player leads Dev Crew (else Test Mate does)
//   rp_dev_party invite 0|1   Test Rival's party "Night Shift" has invited the local player
//   rp_dev_party full 0|1     parties hold at most 3 members
//   rp_dev_party off 0|1      parties are switched off on this server (the page shows its "Parties are off" state)
//   rp_dev_party reset        rebuild the dev parties from the toggles
public sealed partial class GameManager
{
#if !SERVER
	private const long DevPartyMate = 1000000000000011, DevPartyBuilder = 1000000000000012, DevPartyRival = 1000000000000013,
		DevPartyLocalFallback = 1000000000000010;

	private static bool devPartyMember = true, devPartyLeader = true, devPartyInvite = true, devPartyFull, devPartyOff;
	private PartyBook devPartyBook;
	private PartyPolicy devPartyPolicy;
	private long devPartyNotice;

	private static readonly (long Account, string Name)[] DevPartyOnline =
	{
		(DevPartyMate, "Test Mate"), (DevPartyRival, "Test Rival")
	};

	[ConCmd( "rp_dev_party", Help = "Editor dev session: rp_dev_party <member|leader|invite|full|off> <0|1>, rp_dev_party reset, or no arguments to list." )]
	public static void DevPartyToggle( string name = "", string value = "" )
	{
		if ( !DrnDevSession.Active ) { Log.Info( "rp_dev_party needs the editor dev session (rp_dev_session 1)." ); return; }
		var on = value is "1" or "on" or "true";
		switch ( name )
		{
			case "member": devPartyMember = on; break;
			case "leader": devPartyLeader = on; break;
			case "invite": devPartyInvite = on; break;
			case "full": devPartyFull = on; break;
			case "off": devPartyOff = on; break;
			case "reset": case "": break;
			default: Log.Info( "Toggles: member, leader, invite, full, off; or reset." ); return;
		}
		Log.Info( $"Dev party: member {devPartyMember}, leader {devPartyLeader}, invite {devPartyInvite}, full {devPartyFull}, off {devPartyOff}" );
		if ( Current is { } m && name != "" )
		{
			m.devPartyBook = null;
			m.DevPartyPush();
		}
	}

	private static long DevPartyLocal => Connection.Local is { } local && (long)local.SteamId > 0 ? (long)local.SteamId : DevPartyLocalFallback;

	private PartyBook DevParties()
	{
		if ( devPartyBook is not null ) return devPartyBook;
		var files = new Dictionary<string, byte[]>( StringComparer.Ordinal );
		IEnumerable<string> Children( string root, bool directories )
		{
			var prefix = root + "/";
			return files.Keys.Where( k => k.StartsWith( prefix, StringComparison.Ordinal ) )
				.Select( k => k[prefix.Length..] )
				.Where( rest => directories == rest.Contains( '/' ) )
				.Select( rest => directories ? rest[..rest.IndexOf( '/' )] : rest )
				.Distinct().ToArray();
		}
		var store = new PartyStore(
			root => Children( root, true ).Select( d => $"{root}/{d}" ),
			dir => Children( dir, false ),
			path => files.TryGetValue( path, out var bytes ) ? System.Text.Encoding.UTF8.GetString( bytes ) : null,
			( path, bytes ) =>
			{
				if ( !files.TryAdd( path, bytes ) ) throw new System.IO.IOException( "exists" );
			},
			path => files.Remove( path ) );
		devPartyPolicy = PartyPolicy.Parse( devPartyFull ? "{\"MaxMembers\":3}" : "{}" );
		if ( devPartyOff ) devPartyPolicy = PartyPolicy.Parse( devPartyFull ? "{\"MaxMembers\":3,\"Enabled\":false}" : "{\"Enabled\":false}" );
		var book = new PartyBook( store );
		book.Load();
		var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		var local = DevPartyLocal;
		var localName = Connection.Local?.DisplayName ?? "You";
		var policy = PartyPolicy.Parse( "{\"MaxMembers\":32}" );
		if ( devPartyMember )
		{
			var (leader, leaderName) = devPartyLeader ? (local, localName) : (DevPartyMate, "Test Mate");
			book.Create( leader, leaderName, "Dev Crew", policy, now - 3600 );
			foreach ( var (account, member) in new[] { (local, localName), (DevPartyMate, "Test Mate"), (DevPartyBuilder, "Test Builder") } )
			{
				if ( account == leader ) continue;
				book.Invite( leader, leaderName, account, policy, now );
				book.Accept( account, member, book.PartyOf( leader ).Id, policy, now - 1800 );
			}
		}
		if ( devPartyInvite )
		{
			book.Create( DevPartyRival, "Test Rival", "Night Shift", policy, now - 600 );
			book.Invite( DevPartyRival, "Test Rival", local, policy, now );
		}
		book.SetGrant( local, DevPartyBuilder, "Test Builder", DrnPartyPermission.Physgun | DrnPartyPermission.Doors, policy );
		book.AddFriend( local, DevPartyRival, "Test Rival", policy );
		book.SetFriendsGrant( local, DrnPartyPermission.Use );
		book.Changed += ( _, _ ) => DevPartyPush();
		return devPartyBook = book;
	}

	private IReadOnlyDictionary<long, string> DevPartyOnlineNames()
	{
		var online = DevPartyOnline.ToDictionary( p => p.Account, p => p.Name );
		online[DevPartyLocal] = Connection.Local?.DisplayName ?? "You";
		return online;
	}

	private void DevPartyPush()
	{
		var local = Connection.Local;
		if ( local is null || !DrnDevSession.Active ) return;
		var book = DevParties();
		var policy = devPartyPolicy;
		var account = DevPartyLocal;
		var unix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		book.Expire( unix );
		var online = DevPartyOnlineNames();
		var state = new DrnPartyState
		{
			Enabled = policy.Enabled, MaxMembers = policy.MaxMembers, FriendlyFire = policy.FriendlyFire, DefaultPermissions = policy.DefaultPartyPermissions
		};
		if ( book.PartyOf( account ) is { } party )
			state.Party = new DrnPartyView( party.Id, party.Name, party.Leader, party.Set, policy.MaxMembers,
				party.Members.OrderByDescending( m => m.Account == party.Leader ).ThenBy( m => m.Joined )
					.Select( m => new DrnPartyMember( m.Account, m.Name, online.ContainsKey( m.Account ), m.Account == party.Leader, m.Joined ) ).ToArray(),
				party.Leader == account
					? book.InvitesFrom( party.Id, unix ).Select( i => new DrnPartyOutgoingInvite( i.Target, online.GetValueOrDefault( i.Target, "Player" ), i.Expires ) ).ToArray()
					: Array.Empty<DrnPartyOutgoingInvite>() );
		state.Invites = book.InvitesFor( account, unix ).Select( i => book.Get( i.Party ) is { } p
			? new DrnPartyInvite( p.Id, p.Name, i.From, i.FromName, p.Members.Length, i.Expires ) : null ).Where( x => x is not null ).ToList();
		var grants = book.GrantsOf( account );
		state.ShareWithParty = grants.ShareWithParty;
		state.FriendsPermissions = (DrnPartyPermission)grants.FriendsPermissions;
		state.Grants = grants.Rows.Select( r => new DrnPartyGrantRow( DrnPartyGrantTarget.Player, r.Account, r.Name,
			(DrnPartyPermission)r.Permissions, online.ContainsKey( r.Account ) ) ).ToList();
		state.Friends = grants.Friends.Select( f => new DrnPartyFriend( f.Account, f.Name, online.ContainsKey( f.Account ) ) ).ToList();
		state.Players = online.Where( p => p.Key != account )
			.Select( p => new DrnPartyPlayer( p.Key, p.Value, book.PartyOf( p.Key ) is not null ) ).OrderBy( p => p.Name ).ToList();
		using ( Rpc.FilterInclude( local ) )
			ReceivePartyState( local.Id, ++devPartyNotice, state.Encode() );
	}

	// Test Mate stands a few metres ahead and to the right of the local player, so City map pins can be seen in the editor.
	partial void DevPartyPins( List<PartyPin> pins )
	{
		if ( !DrnDevSession.Active || LocalParty is not { } party || Player.FindLocalPlayer() is not { } me || !me.IsValid() ) return;
		if ( party.Members.FirstOrDefault( m => m.Account == DevPartyMate ) is not { } mate ) return;
		var at = me.WorldPosition + me.WorldRotation.Forward * 300f + me.WorldRotation.Right * 200f;
		pins.Add( new PartyPin( mate.Account, mate.Name, at, mate.Leader ) );
	}

	partial void DevPartyAct( Connection caller, byte raw, long player, int value, string text, Guid request )
	{
		if ( !DrnDevSession.Active || caller is null || caller != Connection.Local || !Enum.IsDefined( typeof( DrnPartyAction ), raw ) ) return;
		var action = (DrnPartyAction)raw;
		var book = DevParties();
		if ( action == DrnPartyAction.State ) { DevPartyPush(); return; }
		var policy = devPartyPolicy;
		var account = DevPartyLocal;
		var name = caller.DisplayName;
		var unix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
		var online = DevPartyOnlineNames();
		var refusal = !policy.Enabled ? DrnPartyRefusal.Disabled : action switch
		{
			DrnPartyAction.Create => book.Create( account, name, text, policy, unix ),
			DrnPartyAction.Invite => player == account ? DrnPartyRefusal.Self
				: !online.ContainsKey( player ) ? DrnPartyRefusal.PlayerOffline : book.Invite( account, name, player, policy, unix ),
			DrnPartyAction.CancelInvite => book.CancelInvite( account, player ),
			DrnPartyAction.Accept => book.Accept( account, name, text, policy, unix ),
			DrnPartyAction.Decline => book.Decline( account, text ),
			DrnPartyAction.Leave => book.Leave( account ),
			DrnPartyAction.Kick => book.Kick( account, player ),
			DrnPartyAction.Promote => book.Promote( account, player ),
			DrnPartyAction.Disband => book.Disband( account ),
			DrnPartyAction.Rename => book.Rename( account, text ),
			DrnPartyAction.PartyPermissions => book.SetPartyPermissions( account, (DrnPartyPermission)value ),
			DrnPartyAction.Grant => player == account ? DrnPartyRefusal.Self
				: book.SetGrant( account, player, online.GetValueOrDefault( player ), (DrnPartyPermission)value, policy ),
			DrnPartyAction.GrantFriends => book.SetFriendsGrant( account, (DrnPartyPermission)value ),
			DrnPartyAction.ShareWithParty => book.SetShareWithParty( account, value != 0 ),
			DrnPartyAction.AddFriend => player == account ? DrnPartyRefusal.Self
				: !online.TryGetValue( player, out var friend ) ? DrnPartyRefusal.PlayerOffline : book.AddFriend( account, player, friend, policy ),
			DrnPartyAction.RemoveFriend => book.RemoveFriend( account, player ),
			_ => DrnPartyRefusal.Unavailable
		};
		if ( request != Guid.Empty )
			using ( Rpc.FilterInclude( caller ) )
				ReceivePartyResult( caller.Id, request, raw, (byte)refusal );
		if ( refusal == DrnPartyRefusal.None ) DevPartyPush();
	}
#endif
}
