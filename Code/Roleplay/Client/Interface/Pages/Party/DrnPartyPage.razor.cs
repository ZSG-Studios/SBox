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
	private string status;
	private bool statusGood;
	private bool started;
	private double requestedAt;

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

	private static string Subtitle => Party is { } p ? $"{p.Name} · {MembersLine( p )}" : null;

	private static string MembersLine( DrnPartyView p )
	{
		var online = p.Members.Count( m => m.Online );
		return $"{p.Members.Count} of {p.MaxMembers} members · {online} online";
	}

	private static string InviteSubtitle => PartyFull ? "The party is full." : "Invites last about a minute.";

	private static string FriendsDetail => Friends.Count switch
	{
		0 => "No friends added",
		1 => "1 friend",
		var n => $"{n} friends"
	};

	private string ConfirmText => confirm == Confirm.Leave
		? IsLeader && Party?.Members.Count > 1 ? "Leave? The longest member becomes leader." : "Leave the party?"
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
		status = null;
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
		if ( next == DrnPartyPermission.None ) { status = "Use the × to remove a player. A row needs at least one permission."; statusGood = false; return; }
		Send( id => GameManager.RequestPartyGrant( row.Account, next, id ) );
	}

	private void RemoveGrant( DrnPartyGrantRow row ) => Send( id => GameManager.RequestPartyGrant( row.Account, DrnPartyPermission.None, id ) );

	private void AddGrant( DrnPartyPlayer player )
	{
		var start = State?.DefaultPermissions is { } d && d != DrnPartyPermission.None ? d : DrnPartyPermission.Physgun;
		Send( id => GameManager.RequestPartyGrant( player.Account, start, id ) );
	}

	private void SetShare( bool share ) => Send( id => GameManager.RequestPartyShare( share, id ) );
	private void AddFriend( DrnPartyPlayer player ) => Send( id => GameManager.RequestPartyFriend( player.Account, true, id ) );
	private void RemoveFriend( DrnPartyFriend friend ) => Send( id => GameManager.RequestPartyFriend( friend.Account, false, id ) );

	private void ReceiveResult( Guid request, DrnPartyAction action, DrnPartyRefusal refusal )
	{
		if ( request != pending ) return;
		pending = Guid.Empty;
		statusGood = refusal == DrnPartyRefusal.None;
		status = statusGood ? Done( action ) : DrnPartyText.Reason( refusal );
		if ( statusGood && action == DrnPartyAction.Create ) partyName = "";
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
			status = "No answer from the server. Refresh before trying again.";
			statusGood = false;
		}
		if ( Party is null && confirm != Confirm.None ) confirm = Confirm.None;
	}

	protected override int BuildHash()
	{
		var hash = new HashCode();
		hash.Add( PageState );
		hash.Add( partyName );
		hash.Add( confirm );
		hash.Add( pending );
		hash.Add( status );
		hash.Add( stateRevision );
		// Invite countdowns move every few seconds.
		hash.Add( Unix / 5 );
		return hash.ToHashCode();
	}

	private int stateRevision;

	private void ReceiveState() => stateRevision++;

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
