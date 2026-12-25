using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace DarkRPNext;

// Parties: records, invites and per-account permission grants. Pure: the caller passes the clock
// (UTC Unix seconds) and the policy, and does every Sandbox-side check (actor, online, rate limit). Every
// mutation writes a new create-only revision through PartyStore before it becomes visible, so a failed write
// changes nothing. Design: Docs/Parties.md.

internal sealed record PartyMemberRecord( long Account, string Name, long Joined );

/// <summary>A party as stored: <c>drn_parties/party/&lt;id&gt;/&lt;revision&gt;.json</c>.</summary>
internal sealed record PartyRecord( int Version, string Id, string Name, long Leader, PartyMemberRecord[] Members, int Permissions,
	long Revision, long Created, bool Disbanded = false )
{
	internal const int CurrentVersion = 1;

	internal bool Valid => Version == CurrentVersion && PartyStore.ValidId( Id ) && Revision > 0 && Members is not null
		&& (Disbanded || (DrnPartyRules.CleanName( Name ) == Name && Members.Length >= 1
			&& Members.All( m => m is not null && m.Account > 0 ) && Members.Select( m => m.Account ).Distinct().Count() == Members.Length
			&& Members.Any( m => m.Account == Leader )));

	internal DrnPartyPermission Set => DrnPartyRules.Valid( (DrnPartyPermission)Permissions );
	internal bool Has( long account ) => Members.Any( m => m.Account == account );
}

internal sealed record PartyGrantRowRecord( long Account, string Name, int Permissions );

/// <summary>One account's permission list as stored: <c>drn_parties/grants/&lt;account&gt;/&lt;revision&gt;.json</c>.</summary>
internal sealed record PartyGrantRecord( int Version, long Account, bool ShareWithParty, int FriendsPermissions,
	PartyGrantRowRecord[] Rows, PartyGrantRowRecord[] Friends, long Revision )
{
	internal const int CurrentVersion = 1;

	internal bool Valid => Version == CurrentVersion && Account > 0 && Revision > 0 && Rows is not null && Friends is not null
		&& Rows.All( r => r is not null && r.Account > 0 && r.Account != Account ) && Rows.Select( r => r.Account ).Distinct().Count() == Rows.Length
		&& Friends.All( r => r is not null && r.Account > 0 && r.Account != Account ) && Friends.Select( r => r.Account ).Distinct().Count() == Friends.Length;

	internal static PartyGrantRecord Empty( long account ) =>
		new( CurrentVersion, account, true, 0, Array.Empty<PartyGrantRowRecord>(), Array.Empty<PartyGrantRowRecord>(), 0 );
}

internal sealed record PartyInviteRecord( string Party, long Target, long From, string FromName, long Expires );

/// <summary>Create-only revision files. A record loads from its highest revision; an unreadable newest file makes
/// that record unavailable (listed as broken) instead of rolling it back.</summary>
internal sealed class PartyStore(
	Func<string, IEnumerable<string>> directories,
	Func<string, IEnumerable<string>> files,
	Func<string, string> read,
	Action<string, byte[]> create,
	Action<string> delete = null )
{
	internal const string Root = "drn_parties";
	internal const string PartyRoot = Root + "/party";
	internal const string GrantRoot = Root + "/grants";
	/// <summary>Older revisions kept behind the newest one, for recovery by hand.</summary>
	internal const int KeepRevisions = 3;
	private static readonly JsonSerializerOptions Options = new() { RespectRequiredConstructorParameters = true, AllowDuplicateProperties = false };

	internal static bool ValidId( string id ) => id is { Length: 13 } && id[0] == 'p' && id.Skip( 1 ).All( c => c is >= '0' and <= '9' or >= 'a' and <= 'f' );

	internal static string NewId() => "p" + Guid.NewGuid().ToString( "N" )[..12];

	internal static string PartyPath( string id, long revision ) => $"{PartyRoot}/{id}/{revision}.json";
	internal static string GrantPath( long account, long revision ) => $"{GrantRoot}/{account}/{revision}.json";

	private static T Decode<T>( string json ) where T : class
	{
		if ( string.IsNullOrEmpty( json ) ) return null;
		try { return JsonSerializer.Deserialize<T>( json, Options ); }
		catch ( JsonException ) { return null; }
		catch ( NotSupportedException ) { return null; }
	}

	private IEnumerable<(string Name, long Newest)> Newest( string root )
	{
		foreach ( var directory in directories( root ) )
		{
			var name = directory.Replace( '\\', '/' ).Split( '/' ).Last();
			var newest = Revisions( $"{root}/{name}" ).DefaultIfEmpty( 0 ).Max();
			if ( newest > 0 ) yield return (name, newest);
		}
	}

	private IEnumerable<long> Revisions( string directory ) => files( directory )
		.Select( f => f.Replace( '\\', '/' ).Split( '/' ).Last() )
		.Select( f => f.EndsWith( ".json", StringComparison.Ordinal ) && long.TryParse( f[..^5], out var n ) && n > 0 ? n : 0 )
		.Where( n => n > 0 );

	internal IReadOnlyList<PartyRecord> LoadParties( List<string> broken )
	{
		var list = new List<PartyRecord>();
		foreach ( var (id, newest) in Newest( PartyRoot ) )
		{
			if ( !ValidId( id ) ) continue;
			var record = Decode<PartyRecord>( read( PartyPath( id, newest ) ) );
			if ( record?.Valid == true && record.Id == id && record.Revision == newest ) list.Add( record );
			else broken.Add( $"party {id}" );
		}
		return list;
	}

	internal IReadOnlyList<PartyGrantRecord> LoadGrants( List<string> broken )
	{
		var list = new List<PartyGrantRecord>();
		foreach ( var (name, newest) in Newest( GrantRoot ) )
		{
			if ( !long.TryParse( name, out var account ) || account <= 0 ) continue;
			var record = Decode<PartyGrantRecord>( read( GrantPath( account, newest ) ) );
			if ( record?.Valid == true && record.Account == account && record.Revision == newest ) list.Add( record );
			else broken.Add( $"grants {account}" );
		}
		return list;
	}

	internal bool TryWrite( PartyRecord record ) => record?.Valid == true
		&& Write( PartyPath( record.Id, record.Revision ), JsonSerializer.SerializeToUtf8Bytes( record, Options ), $"{PartyRoot}/{record.Id}", record.Revision );

	internal bool TryWrite( PartyGrantRecord record ) => record?.Valid == true
		&& Write( GrantPath( record.Account, record.Revision ), JsonSerializer.SerializeToUtf8Bytes( record, Options ), $"{GrantRoot}/{record.Account}", record.Revision );

	private bool Write( string path, byte[] bytes, string directory, long revision )
	{
		try { create( path, bytes ); }
		catch ( System.IO.IOException ) { return false; }
		if ( delete is not null && revision > KeepRevisions )
		{
			try
			{
				foreach ( var old in Revisions( directory ).Where( r => r <= revision - KeepRevisions ).ToArray() )
					delete( $"{directory}/{old}.json" );
			}
			catch ( Exception ) { /* pruning is best effort */ }
		}
		return true;
	}
}

/// <summary>The live parties, invites and grants. Not thread-safe: host game thread only.</summary>
internal sealed class PartyBook( PartyStore store )
{
	private readonly Dictionary<string, PartyRecord> parties = new( StringComparer.Ordinal );
	private readonly Dictionary<long, string> memberOf = new();
	private readonly Dictionary<long, PartyGrantRecord> grants = new();
	private readonly List<PartyInviteRecord> invites = new();

	internal bool Loaded { get; private set; }
	internal IReadOnlyList<string> Broken { get; private set; } = Array.Empty<string>();
	internal IEnumerable<PartyRecord> All => parties.Values;
	internal IReadOnlyList<PartyInviteRecord> Invites => invites;

	/// <summary>Raised after a party record changes (or is disbanded): party id and every account touched (old and new members).</summary>
	internal event Action<string, IReadOnlyCollection<long>> Changed;

	internal void Load()
	{
		var broken = new List<string>();
		parties.Clear();
		memberOf.Clear();
		grants.Clear();
		invites.Clear();
		foreach ( var party in store.LoadParties( broken ).Where( p => !p.Disbanded ).OrderBy( p => p.Created ) )
		{
			// An account in two parties can only come from a hand edit: the older party keeps it.
			var clash = party.Members.FirstOrDefault( m => memberOf.ContainsKey( m.Account ) );
			if ( clash is not null ) { broken.Add( $"party {party.Id} (member {clash.Account} already in a party)" ); continue; }
			parties[party.Id] = party;
			foreach ( var m in party.Members ) memberOf[m.Account] = party.Id;
		}
		foreach ( var record in store.LoadGrants( broken ) ) grants[record.Account] = record;
		Broken = broken;
		Loaded = true;
	}

	// ------------------------------------------------------------------ reads

	internal PartyRecord PartyOf( long account ) =>
		memberOf.TryGetValue( account, out var id ) && parties.TryGetValue( id, out var party ) ? party : null;

	internal PartyRecord Get( string id ) => id is not null && parties.TryGetValue( id, out var party ) ? party : null;

	internal bool SameParty( long a, long b ) => a > 0 && b > 0 && a != b
		&& memberOf.TryGetValue( a, out var x ) && memberOf.TryGetValue( b, out var y ) && x == y;

	internal PartyGrantRecord GrantsOf( long account ) => grants.TryGetValue( account, out var g ) ? g : PartyGrantRecord.Empty( account );

	internal IEnumerable<PartyInviteRecord> InvitesFor( long target, long unix ) => invites.Where( i => i.Target == target && i.Expires > unix );

	internal IEnumerable<PartyInviteRecord> InvitesFrom( string party, long unix ) => invites.Where( i => i.Party == party && i.Expires > unix );

	/// <summary>
	/// True when <paramref name="owner"/> gives <paramref name="actor"/> every flag in <paramref name="permission"/>:
	/// a direct row, the friends list, or (when <paramref name="membersGet"/>) the party set while both are in one party and the
	/// owner shares with the party. Never true for the owner themself (owners need no grant) or for None.
	/// </summary>
	internal bool Allows( long owner, long actor, DrnPartyPermission permission, bool membersGet )
	{
		permission = DrnPartyRules.Valid( permission );
		if ( permission == DrnPartyPermission.None || owner <= 0 || actor <= 0 || owner == actor ) return false;
		var given = Given( owner, actor, membersGet );
		return (given & permission) == permission;
	}

	/// <summary>Every flag <paramref name="owner"/> gives <paramref name="actor"/>, from all sources combined.</summary>
	internal DrnPartyPermission Given( long owner, long actor, bool membersGet )
	{
		if ( owner <= 0 || actor <= 0 || owner == actor ) return DrnPartyPermission.None;
		var result = DrnPartyPermission.None;
		if ( grants.TryGetValue( owner, out var g ) )
		{
			foreach ( var row in g.Rows ) if ( row.Account == actor ) result |= (DrnPartyPermission)row.Permissions;
			if ( g.Friends.Any( f => f.Account == actor ) ) result |= (DrnPartyPermission)g.FriendsPermissions;
		}
		var shares = g?.ShareWithParty ?? true;
		if ( membersGet && shares && SameParty( owner, actor ) && PartyOf( owner ) is { } party ) result |= party.Set;
		return DrnPartyRules.Valid( result );
	}

	/// <summary>False only when friendly fire is off and both are in one loaded party.</summary>
	internal static bool DamageAllowed( PartyBook book, PartyPolicy policy, long attacker, long victim ) =>
		policy.FriendlyFire || !policy.Enabled || book?.Loaded != true || !book.SameParty( attacker, victim );

	// ------------------------------------------------------------------ party actions

	internal DrnPartyRefusal Create( long account, string accountName, string name, PartyPolicy policy, long unix )
	{
		if ( account <= 0 ) return DrnPartyRefusal.Unavailable;
		if ( memberOf.ContainsKey( account ) ) return DrnPartyRefusal.AlreadyInParty;
		var clean = DrnPartyRules.CleanName( name );
		if ( clean is null ) return DrnPartyRefusal.BadName;
		string id;
		do id = PartyStore.NewId(); while ( parties.ContainsKey( id ) );
		var record = new PartyRecord( PartyRecord.CurrentVersion, id, clean, account,
			new[] { new PartyMemberRecord( account, DrnPartyRules.CleanPlayerName( accountName ), unix ) },
			(int)DrnPartyRules.Valid( policy.DefaultPartyPermissions ), 1, unix );
		if ( !Commit( record, Array.Empty<long>() ) ) return DrnPartyRefusal.Unavailable;
		invites.RemoveAll( i => i.Target == account );
		return DrnPartyRefusal.None;
	}

	internal DrnPartyRefusal Invite( long leader, string leaderName, long target, PartyPolicy policy, long unix )
	{
		if ( PartyOf( leader ) is not { } party ) return DrnPartyRefusal.NotInParty;
		if ( party.Leader != leader ) return DrnPartyRefusal.NotLeader;
		if ( target <= 0 ) return DrnPartyRefusal.BadTarget;
		if ( target == leader ) return DrnPartyRefusal.Self;
		if ( memberOf.ContainsKey( target ) ) return DrnPartyRefusal.PlayerInParty;
		Expire( unix );
		if ( party.Members.Length + InvitesFrom( party.Id, unix ).Count() >= policy.MaxMembers ) return DrnPartyRefusal.PartyFull;
		if ( invites.Any( i => i.Party == party.Id && i.Target == target ) ) return DrnPartyRefusal.AlreadyInvited;
		if ( InvitesFrom( party.Id, unix ).Count() >= policy.MaxOpenInvites ) return DrnPartyRefusal.InviteLimit;
		invites.Add( new PartyInviteRecord( party.Id, target, leader, DrnPartyRules.CleanPlayerName( leaderName ), unix + policy.InviteSeconds ) );
		return DrnPartyRefusal.None;
	}

	internal DrnPartyRefusal CancelInvite( long leader, long target )
	{
		if ( PartyOf( leader ) is not { } party ) return DrnPartyRefusal.NotInParty;
		if ( party.Leader != leader ) return DrnPartyRefusal.NotLeader;
		return invites.RemoveAll( i => i.Party == party.Id && i.Target == target ) > 0 ? DrnPartyRefusal.None : DrnPartyRefusal.NoInvite;
	}

	internal DrnPartyRefusal Accept( long account, string accountName, string partyId, PartyPolicy policy, long unix )
	{
		if ( memberOf.ContainsKey( account ) ) return DrnPartyRefusal.AlreadyInParty;
		var invite = invites.FirstOrDefault( i => i.Target == account && i.Party == partyId );
		if ( invite is null ) return DrnPartyRefusal.NoInvite;
		if ( invite.Expires <= unix ) { invites.Remove( invite ); return DrnPartyRefusal.InviteExpired; }
		if ( Get( partyId ) is not { } party ) { invites.Remove( invite ); return DrnPartyRefusal.NoInvite; }
		if ( party.Members.Length >= policy.MaxMembers ) return DrnPartyRefusal.PartyFull;
		var next = party with
		{
			Members = party.Members.Append( new PartyMemberRecord( account, DrnPartyRules.CleanPlayerName( accountName ), unix ) ).ToArray(),
			Revision = party.Revision + 1
		};
		if ( !Commit( next, Array.Empty<long>() ) ) return DrnPartyRefusal.Unavailable;
		invites.RemoveAll( i => i.Target == account );
		return DrnPartyRefusal.None;
	}

	internal DrnPartyRefusal Decline( long account, string partyId ) =>
		invites.RemoveAll( i => i.Target == account && i.Party == partyId ) > 0 ? DrnPartyRefusal.None : DrnPartyRefusal.NoInvite;

	/// <summary>Leave. A leaving leader hands over to the longest-standing member; the last member leaving disbands.</summary>
	internal DrnPartyRefusal Leave( long account ) => PartyOf( account ) is { } party ? Remove( party, account ) : DrnPartyRefusal.NotInParty;

	internal DrnPartyRefusal Kick( long leader, long target )
	{
		if ( PartyOf( leader ) is not { } party ) return DrnPartyRefusal.NotInParty;
		if ( party.Leader != leader ) return DrnPartyRefusal.NotLeader;
		if ( target == leader ) return DrnPartyRefusal.Self;
		if ( !party.Has( target ) ) return DrnPartyRefusal.NotMember;
		return Remove( party, target );
	}

	private DrnPartyRefusal Remove( PartyRecord party, long account )
	{
		var rest = party.Members.Where( m => m.Account != account ).ToArray();
		if ( rest.Length == 0 ) return Close( party );
		var leader = party.Leader == account ? rest.OrderBy( m => m.Joined ).ThenBy( m => m.Account ).First().Account : party.Leader;
		var next = party with { Members = rest, Leader = leader, Revision = party.Revision + 1 };
		return Commit( next, new[] { account } ) ? DrnPartyRefusal.None : DrnPartyRefusal.Unavailable;
	}

	internal DrnPartyRefusal Promote( long leader, long target )
	{
		if ( PartyOf( leader ) is not { } party ) return DrnPartyRefusal.NotInParty;
		if ( party.Leader != leader ) return DrnPartyRefusal.NotLeader;
		if ( target == leader ) return DrnPartyRefusal.Self;
		if ( !party.Has( target ) ) return DrnPartyRefusal.NotMember;
		return Commit( party with { Leader = target, Revision = party.Revision + 1 }, Array.Empty<long>() ) ? DrnPartyRefusal.None : DrnPartyRefusal.Unavailable;
	}

	internal DrnPartyRefusal Disband( long leader )
	{
		if ( PartyOf( leader ) is not { } party ) return DrnPartyRefusal.NotInParty;
		if ( party.Leader != leader ) return DrnPartyRefusal.NotLeader;
		return Close( party );
	}

	private DrnPartyRefusal Close( PartyRecord party )
	{
		var gone = party with { Disbanded = true, Revision = party.Revision + 1 };
		if ( !store.TryWrite( gone ) ) return DrnPartyRefusal.Unavailable;
		parties.Remove( party.Id );
		foreach ( var m in party.Members ) memberOf.Remove( m.Account );
		invites.RemoveAll( i => i.Party == party.Id );
		Raise( party.Id, party.Members.Select( m => m.Account ).ToArray() );
		return DrnPartyRefusal.None;
	}

	internal DrnPartyRefusal Rename( long leader, string name )
	{
		if ( PartyOf( leader ) is not { } party ) return DrnPartyRefusal.NotInParty;
		if ( party.Leader != leader ) return DrnPartyRefusal.NotLeader;
		var clean = DrnPartyRules.CleanName( name );
		if ( clean is null ) return DrnPartyRefusal.BadName;
		if ( clean == party.Name ) return DrnPartyRefusal.None;
		return Commit( party with { Name = clean, Revision = party.Revision + 1 }, Array.Empty<long>() ) ? DrnPartyRefusal.None : DrnPartyRefusal.Unavailable;
	}

	internal DrnPartyRefusal SetPartyPermissions( long leader, DrnPartyPermission permissions )
	{
		if ( PartyOf( leader ) is not { } party ) return DrnPartyRefusal.NotInParty;
		if ( party.Leader != leader ) return DrnPartyRefusal.NotLeader;
		var set = (int)DrnPartyRules.Valid( permissions );
		if ( set == party.Permissions ) return DrnPartyRefusal.None;
		return Commit( party with { Permissions = set, Revision = party.Revision + 1 }, Array.Empty<long>() ) ? DrnPartyRefusal.None : DrnPartyRefusal.Unavailable;
	}

	/// <summary>Refresh a member's stored name when it changed (on join). False only when the write failed.</summary>
	internal bool RefreshName( long account, string accountName )
	{
		if ( PartyOf( account ) is not { } party ) return true;
		var clean = DrnPartyRules.CleanPlayerName( accountName );
		var members = party.Members.Select( m => m.Account == account && m.Name != clean ? m with { Name = clean } : m ).ToArray();
		if ( members.SequenceEqual( party.Members ) ) return true;
		return Commit( party with { Members = members, Revision = party.Revision + 1 }, Array.Empty<long>() );
	}

	/// <summary>Drop invites past their expiry. True when any were dropped.</summary>
	internal bool Expire( long unix ) => invites.RemoveAll( i => i.Expires <= unix || !parties.ContainsKey( i.Party ) ) > 0;

	private bool Commit( PartyRecord next, IReadOnlyCollection<long> removed )
	{
		if ( !store.TryWrite( next ) ) return false;
		parties[next.Id] = next;
		foreach ( var account in removed ) memberOf.Remove( account );
		foreach ( var m in next.Members ) memberOf[m.Account] = next.Id;
		Raise( next.Id, next.Members.Select( m => m.Account ).Concat( removed ).Distinct().ToArray() );
		return true;
	}

	private void Raise( string id, IReadOnlyCollection<long> accounts )
	{
		try { Changed?.Invoke( id, accounts ); }
		catch ( Exception ) { /* listeners must not undo a committed write */ }
	}

	// ------------------------------------------------------------------ grants

	internal DrnPartyRefusal SetGrant( long owner, long target, string targetName, DrnPartyPermission permissions, PartyPolicy policy )
	{
		if ( owner <= 0 ) return DrnPartyRefusal.Unavailable;
		if ( target <= 0 ) return DrnPartyRefusal.BadTarget;
		if ( target == owner ) return DrnPartyRefusal.Self;
		var g = GrantsOf( owner );
		var set = (int)DrnPartyRules.Valid( permissions );
		var existing = g.Rows.FirstOrDefault( r => r.Account == target );
		PartyGrantRowRecord[] rows;
		if ( set == 0 ) rows = g.Rows.Where( r => r.Account != target ).ToArray();
		else if ( existing is not null )
			rows = g.Rows.Select( r => r.Account == target ? r with { Permissions = set, Name = Keep( targetName, r.Name ) } : r ).ToArray();
		else
		{
			if ( g.Rows.Length >= policy.MaxGrantRows ) return DrnPartyRefusal.GrantLimit;
			rows = g.Rows.Append( new PartyGrantRowRecord( target, DrnPartyRules.CleanPlayerName( targetName ), set ) ).ToArray();
		}
		if ( rows.SequenceEqual( g.Rows ) ) return DrnPartyRefusal.None;
		return Commit( g with { Rows = rows, Revision = g.Revision + 1 } );
	}

	internal DrnPartyRefusal SetFriendsGrant( long owner, DrnPartyPermission permissions )
	{
		var g = GrantsOf( owner );
		var set = (int)DrnPartyRules.Valid( permissions );
		return set == g.FriendsPermissions ? DrnPartyRefusal.None : Commit( g with { FriendsPermissions = set, Revision = g.Revision + 1 } );
	}

	internal DrnPartyRefusal SetShareWithParty( long owner, bool share )
	{
		var g = GrantsOf( owner );
		return share == g.ShareWithParty ? DrnPartyRefusal.None : Commit( g with { ShareWithParty = share, Revision = g.Revision + 1 } );
	}

	/// <summary>One write: no rows, no friends ticks, nothing shared with my party. The friends list itself stays.</summary>
	internal DrnPartyRefusal ClearGrants( long owner )
	{
		var g = GrantsOf( owner );
		return g.Rows.Length == 0 && g.FriendsPermissions == 0 && !g.ShareWithParty ? DrnPartyRefusal.None
			: Commit( g with { Rows = Array.Empty<PartyGrantRowRecord>(), FriendsPermissions = 0, ShareWithParty = false, Revision = g.Revision + 1 } );
	}

	internal DrnPartyRefusal AddFriend( long owner, long target, string targetName, PartyPolicy policy )
	{
		if ( target <= 0 ) return DrnPartyRefusal.BadTarget;
		if ( target == owner ) return DrnPartyRefusal.Self;
		var g = GrantsOf( owner );
		if ( g.Friends.Any( f => f.Account == target ) ) return DrnPartyRefusal.None;
		if ( g.Friends.Length >= policy.MaxFriends ) return DrnPartyRefusal.FriendLimit;
		var friends = g.Friends.Append( new PartyGrantRowRecord( target, DrnPartyRules.CleanPlayerName( targetName ), 0 ) ).ToArray();
		return Commit( g with { Friends = friends, Revision = g.Revision + 1 } );
	}

	internal DrnPartyRefusal RemoveFriend( long owner, long target )
	{
		var g = GrantsOf( owner );
		if ( !g.Friends.Any( f => f.Account == target ) ) return DrnPartyRefusal.BadTarget;
		return Commit( g with { Friends = g.Friends.Where( f => f.Account != target ).ToArray(), Revision = g.Revision + 1 } );
	}

	private static string Keep( string name, string old ) => string.IsNullOrWhiteSpace( name ) ? old : DrnPartyRules.CleanPlayerName( name );

	private DrnPartyRefusal Commit( PartyGrantRecord next )
	{
		if ( !store.TryWrite( next ) ) return DrnPartyRefusal.Unavailable;
		grants[next.Account] = next;
		return DrnPartyRefusal.None;
	}
}
