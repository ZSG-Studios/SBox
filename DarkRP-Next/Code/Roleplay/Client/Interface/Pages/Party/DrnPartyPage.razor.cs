using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// M-menu Party page (rail id <c>party</c>): invites, create, members with online state, invite, leave, kick and promote,
/// and the saved permissions grid (party set, friends, players). Reads <c>GameManager.LocalPartyState</c>, which the
/// host pushes on every change; every action goes through <c>GameManager.RequestParty*</c> and is answered by
/// <c>PartyResultReply</c>. Design: Docs/Parties.md.
/// </summary>
public partial class DrnPartyPage
{
	private enum Confirm { None, Leave, Disband }

	private const double ReplySeconds = 6;

	private string partyName = "";
	private Confirm confirm;
	private Guid pending;
	private double pendingSince;
	private bool started;
	private double requestedAt;

	private const string MembersTab = "members", SharingTab = "sharing", FriendsTab = "friends";
	private string tab = MembersTab;

	private readonly Dictionary<long, DrnPartyCard.MemberInfo> live = new();
	private int liveHash;
	private double readAt;

	public DrnPartyPage() => AddClass( "drn-party-page" );

	// ------------------------------------------------------------------ data

#if !SERVER
	private static DrnPartyState State => GameManager.LocalPartyState;
#else
	private static DrnPartyState State => null;
#endif

	private static DrnPartyView Party => State?.Party;

	private static long LocalAccount => Connection.Local is { } local ? (long)local.SteamId : 0;

	private static bool IsLeader => Party is { } p && p.Leader == LocalAccount;

	private bool Busy => pending != Guid.Empty;

	private static IReadOnlyList<DrnPartyGrantRow> Grants => State?.Grants ?? (IReadOnlyList<DrnPartyGrantRow>)Array.Empty<DrnPartyGrantRow>();
	private static IReadOnlyList<DrnPartyFriend> Friends => State?.Friends ?? (IReadOnlyList<DrnPartyFriend>)Array.Empty<DrnPartyFriend>();
	private static IReadOnlyList<DrnPartyPlayer> Players => State?.Players ?? (IReadOnlyList<DrnPartyPlayer>)Array.Empty<DrnPartyPlayer>();

	/// <summary>Online players not in my party and not already invited.</summary>
	private static IEnumerable<DrnPartyPlayer> Invitable => Party is { } party
		? Players.Where( p => !party.Members.Any( m => m.Account == p.Account ) && !party.Invites.Any( i => i.Account == p.Account ) )
		: Enumerable.Empty<DrnPartyPlayer>();

	private static IEnumerable<DrnPartyPlayer> Grantable => Players.Where( p => !Grants.Any( g => g.Account == p.Account ) );
	private static IEnumerable<DrnPartyPlayer> Befriendable => Players.Where( p => !Friends.Any( f => f.Account == p.Account ) );

	private static bool PartyFull => Party is { } p && p.Members.Count + p.Invites.Count >= p.MaxMembers;

	/// <summary>Editor dev session only (rp_dev_page_state party loading|error|off): invites come in the same snapshot, so one key.</summary>
	private static DrnDevPageState.Forced Forced => DrnDevPageState.For( "party" );

	private int devRevision = DrnDevPageState.Revision;

	private DrnPage.Status PageState =>
		Forced == DrnDevPageState.Forced.Loading ? DrnPage.Status.Loading
		: Forced == DrnDevPageState.Forced.Error ? DrnPage.Status.Error
		: Connection.Local is null || GameManager.Current is null ? DrnPage.Status.Error
		: State is null ? (RealTime.NowDouble - requestedAt < ReplySeconds ? DrnPage.Status.Loading : DrnPage.Status.Error)
		: !State.Enabled ? DrnPage.Status.Empty
		: DrnPage.Status.Ready;

	private string StateTitle => PageState switch
	{
		DrnPage.Status.Error => Connection.Local is null ? "Not connected" : "Party info didn't load",
		DrnPage.Status.Empty => "Parties are off",
		_ => null,
	};

	private string StateDetail => PageState switch
	{
		DrnPage.Status.Error => Connection.Local is null ? "Join a server to form a party." : "The server didn't answer. Try again.",
		DrnPage.Status.Empty => "This server has turned parties off.",
		_ => null,
	};

	private static string Subtitle => "Play together and share your things.";

	private IReadOnlyList<DrnTabs.Tab> Tabs => new DrnTabs.Tab[]
	{
		new( MembersTab, "Members", "group", Badge: State?.Invites is { Count: > 0 } open ? open.Count.ToString() : null ),
		new( SharingTab, "Sharing", "handshake" ),
		new( FriendsTab, "Friends", "diversity_3", Count: Friends.Count > 0 ? Friends.Count : null )
	};

	private void OpenTab( string id )
	{
		tab = id;
		confirm = Confirm.None;
	}

	private static string LeaderName( DrnPartyView p ) =>
		p.Members.FirstOrDefault( m => m.Leader ) is { } leader ? MemberName( leader ) : "—";

	private static string OnlineText( DrnPartyView p ) => p.Members.Count( m => m.Online ).ToString();

	/// <summary>"just now", "12 min", "3 h", "2 days": how long since a Unix time.</summary>
	private static string Since( long unix )
	{
		if ( unix <= 0 ) return "—";
		var seconds = Math.Max( 0, Unix - unix );
		if ( seconds < 60 ) return "just now";
		if ( seconds < 3600 ) return $"{seconds / 60} min";
		if ( seconds < 86400 ) return $"{seconds / 3600} h";
		return seconds < 172800 ? "1 day" : $"{seconds / 86400} days";
	}

	private static string JoinedLine( DrnPartyMember m )
	{
		var time = Since( m.JoinedUnix );
		return time == "just now" ? "Just joined" : $"In the party {time}";
	}

	// The same look at each member as the HUD card takes.
	private void ReadMembers()
	{
		live.Clear();
#if !SERVER
		if ( Party is { } party ) DrnPartyCard.Gather( party, live );
#endif
		var hash = new HashCode();
		foreach ( var one in live ) hash.Add( HashCode.Combine( one.Key, one.Value, one.Value.Cash.HasValue ) );
		liveHash = hash.ToHashCode();
	}

	private static string ColumnHint( DrnPartyPermission flag ) => flag switch
	{
		DrnPartyPermission.Physgun => "Move and freeze my props",
		DrnPartyPermission.Tool => "Use build actions on my props",
		DrnPartyPermission.Use => "Press my buttons, sit in my seats",
		DrnPartyPermission.Doors => "Open and lock my doors",
		DrnPartyPermission.Vehicles => "Drive my vehicles",
		DrnPartyPermission.Delete => "Remove my props",
		DrnPartyPermission.Duplicate => "Copy my builds",
		_ => ""
	};

	private static string ColumnIcon( DrnPartyPermission flag ) => flag switch
	{
		DrnPartyPermission.Physgun => "pan_tool",
		DrnPartyPermission.Tool => "construction",
		DrnPartyPermission.Use => "touch_app",
		DrnPartyPermission.Doors => "door_front",
		DrnPartyPermission.Vehicles => "directions_car",
		DrnPartyPermission.Delete => "delete",
		_ => "content_copy"
	};

	private static string InviteSubtitle => PartyFull ? "The party is full." : "Unanswered invites run out.";

	private static string FriendsDetail => Friends.Count switch
	{
		0 => "No friends added",
		1 => "1 friend",
		var n => $"{n} friends"
	};

	private string ConfirmText => confirm == Confirm.Leave
		? IsLeader && Party?.Members.Count > 1 ? "Leave? The longest-serving member becomes leader." : "Leave the party?"
		: "Disband for everyone?";

	private static string MemberName( DrnPartyMember m ) => m.Account == LocalAccount ? $"{m.Name} (you)" : m.Name;

	private static string ColumnName( DrnPartyPermission flag ) => flag switch
	{
		DrnPartyPermission.Doors => "Doors",
		_ => DrnPartyText.Name( flag )
	};

	private static string Mark( DrnPartyPermission set, DrnPartyPermission flag ) => (set & flag) != 0 ? "check_box" : "check_box_outline_blank";

	private static long Unix => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

	private static string Remaining( long expires )
	{
		var left = Math.Max( 0, expires - Unix );
		return left >= 60 ? $"{left / 60} min left" : $"{left} s left";
	}

	private static string InviteDetail( DrnPartyInvite i ) =>
		$"From {i.FromName} · {i.Members} {(i.Members == 1 ? "member" : "members")} · {Remaining( i.ExpiresUnix )}";

	// ------------------------------------------------------------------ actions

	private void Refresh()
	{
		requestedAt = RealTime.NowDouble;
		// A forced load sends nothing; a forced error shows at once (PageState).
		if ( Forced != DrnDevPageState.Forced.None ) return;
		GameManager.RequestPartyState();
	}

	private void Send( Action<Guid> request )
	{
		if ( Busy ) return;
		pending = Guid.NewGuid();
		pendingSince = RealTime.NowDouble;
		request( pending );
	}

	private void Create() => Send( id => GameManager.RequestPartyCreate( partyName, id ) );
	private void Answer( DrnPartyInvite invite, bool accept ) => Send( id => GameManager.RequestPartyAnswer( invite.PartyId, accept, id ) );
	private void Invite( DrnPartyPlayer player ) => Send( id => GameManager.RequestPartyInvite( player.Account, id ) );
	private void CancelInvite( DrnPartyOutgoingInvite invite ) => Send( id => GameManager.RequestPartyCancelInvite( invite.Account, id ) );
	private void Kick( DrnPartyMember member ) => Send( id => GameManager.RequestPartyKick( member.Account, id ) );
	private void Promote( DrnPartyMember member ) => Send( id => GameManager.RequestPartyPromote( member.Account, id ) );

	private void ConfirmPressed()
	{
		var which = confirm;
		confirm = Confirm.None;
		if ( which == Confirm.Leave ) Send( GameManager.RequestPartyLeave );
		else if ( which == Confirm.Disband ) Send( GameManager.RequestPartyDisband );
	}

	private void ToggleParty( DrnPartyPermission flag )
	{
		if ( Party is { } p ) Send( id => GameManager.RequestPartyPermissions( p.Permissions ^ flag, id ) );
	}

	private void ToggleFriends( DrnPartyPermission flag ) =>
		Send( id => GameManager.RequestPartyGrantFriends( (State?.FriendsPermissions ?? DrnPartyPermission.None) ^ flag, id ) );

	private void ToggleGrant( DrnPartyGrantRow row, DrnPartyPermission flag )
	{
		var next = row.Permissions ^ flag;
		// Clearing the last mark would delete the row; keep it until the player presses the remove button.
		if ( next == DrnPartyPermission.None ) { DrnNotify.Show( DrnNotifyKind.Warning, "Use the × to remove a player. A row needs at least one permission.", key: "party" ); return; }
		Send( id => GameManager.RequestPartyGrant( row.Account, next, id ) );
	}

	private void RemoveGrant( DrnPartyGrantRow row ) => Send( id => GameManager.RequestPartyGrant( row.Account, DrnPartyPermission.None, id ) );

	private void AddGrant( DrnPartyPlayer player )
	{
		var start = State?.DefaultPermissions is { } d && d != DrnPartyPermission.None ? d : DrnPartyPermission.Physgun;
		Send( id => GameManager.RequestPartyGrant( player.Account, start, id ) );
	}

	private void SetShare( bool share ) => Send( id => GameManager.RequestPartyShare( share, id ) );
	// The builder card below clears the build grants; this takes back what is saved above it. It must not be
	// dropped while another request waits, so it takes over the pending slot.
	private void ClearSavedGrants()
	{
		pending = Guid.Empty;
		Send( id => GameManager.RequestPartyClearGrants( id ) );
	}
	private void AddFriend( DrnPartyPlayer player ) => Send( id => GameManager.RequestPartyFriend( player.Account, true, id ) );
	private void RemoveFriend( DrnPartyFriend friend ) => Send( id => GameManager.RequestPartyFriend( friend.Account, false, id ) );

	private void ReceiveResult( Guid request, DrnPartyAction action, DrnPartyRefusal refusal )
	{
		if ( request != pending ) return;
		pending = Guid.Empty;
		var good = refusal == DrnPartyRefusal.None;
		// A permission tick shows on the row itself.
		if ( (good ? Done( action ) : DrnPartyText.Reason( refusal )) is { } text )
			DrnNotify.Show( good ? DrnNotifyKind.Success : DrnNotifyKind.Warning, text, key: "party" );
		if ( good && action == DrnPartyAction.Create ) partyName = "";
	}

	private static string Done( DrnPartyAction action ) => action switch
	{
		DrnPartyAction.Create => "Party created.",
		DrnPartyAction.Invite => "Invite sent.",
		DrnPartyAction.Accept => "You joined the party.",
		DrnPartyAction.Leave => "You left the party.",
		DrnPartyAction.Kick => "Player removed.",
		DrnPartyAction.Promote => "Leader changed.",
		DrnPartyAction.Disband => "Party disbanded.",
		DrnPartyAction.ClearGrants => "Saved sharing cleared.",
		_ => null
	};

	// ------------------------------------------------------------------ frame

	public override void Tick()
	{
		base.Tick();
		if ( !started && GameManager.Current is not null && Connection.Local is not null )
		{
			started = true;
			Subscribe();
			Refresh();
		}
		if ( started && devRevision != DrnDevPageState.Revision )
		{
			devRevision = DrnDevPageState.Revision;
			Refresh();
		}
		if ( Busy && RealTime.NowDouble - pendingSince > ReplySeconds )
		{
			pending = Guid.Empty;
			DrnNotify.Show( DrnNotifyKind.Error, "No answer from the server. Refresh before trying again.", key: "party" );
		}
		if ( Party is null && confirm != Confirm.None ) confirm = Confirm.None;
		if ( RealTime.NowDouble >= readAt )
		{
			readAt = RealTime.NowDouble + 0.5;
			ReadMembers();
		}
	}

	protected override int BuildHash()
	{
		var hash = new HashCode();
		hash.Add( PageState );
		hash.Add( partyName );
		hash.Add( confirm );
		hash.Add( pending );
		hash.Add( stateRevision );
		hash.Add( tab );
		hash.Add( liveHash );
		// Invite countdowns move every few seconds.
		hash.Add( Unix / 5 );
		return hash.ToHashCode();
	}

	private int stateRevision;

	private void ReceiveState()
	{
		stateRevision++;
		readAt = 0;
	}

	public override void OnDeleted()
	{
		Unsubscribe();
		base.OnDeleted();
	}

#if !SERVER
	private bool subscribed;
#endif

	private void Subscribe()
	{
#if !SERVER
		if ( subscribed ) return;
		subscribed = true;
		GameManager.PartyResultReply += ReceiveResult;
		GameManager.LocalPartyChanged += ReceiveState;
#endif
	}

	private void Unsubscribe()
	{
#if !SERVER
		if ( !subscribed ) return;
		subscribed = false;
		GameManager.PartyResultReply -= ReceiveResult;
		GameManager.LocalPartyChanged -= ReceiveState;
#endif
	}
}
