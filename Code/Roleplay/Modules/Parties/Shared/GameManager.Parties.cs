using DarkRPNext;

// Parties: client API and wire. Every request carries an action, a SteamID64, one small number, one short text
// (a party id or a party name) and a request id only; the host resolves the actor from Rpc.Caller and checks
// everything itself (GameManager.Parties.Server.cs). The editor dev session answers from GameManager.Parties.Dev.cs.
// The Party page (Client/Interface/Pages/Party), HUD and Scoreboard read the state below. Design: Docs/Parties.md.
public sealed partial class GameManager
{
#if !SERVER
	private DrnPartyState localPartyState;
	private long lastPartyNotice;

	/// <summary>The local player's party, invites, grants and friends, or null until the host pushes them.</summary>
	internal static DrnPartyState LocalPartyState => Current?.localPartyState;

	/// <summary>The local player's party, or null when not in one.</summary>
	internal static DrnPartyView LocalParty => Current?.localPartyState?.Party;

	/// <summary>True when <paramref name="steamId"/> is another member of the local player's party (HUD and Scoreboard marks).</summary>
	internal static bool IsLocalPartyMember( long steamId ) =>
		steamId > 0 && LocalParty is { } party && party.Members.Any( m => m.Account == steamId )
		&& Connection.Local is { } local && (long)local.SteamId != steamId;

	/// <summary>Where one other party member is: a pin for the City map (UI City) or any other "find my party" view.</summary>
	internal readonly record struct PartyPin( long Account, string Name, Vector3 Position, bool Leader );

	/// <summary>
	/// Other members of my party whose pawn this client can see (online, alive, in this scene), with their position now.
	/// Offline members have no pin. Positions come from the networked pawns every client already has; call it each frame or
	/// on a timer, it is cheap. In the editor dev session, Test Mate gets a pin near the local player.
	/// </summary>
	internal static IReadOnlyList<PartyPin> LocalPartyPins()
	{
		var pins = new List<PartyPin>();
		if ( LocalParty is not { } party || Current?.Scene is not { } scene || !scene.IsValid() ) return pins;
		var me = Connection.Local is { } local ? (long)local.SteamId : 0;
		foreach ( var pawn in scene.GetAllComponents<Player>() )
		{
			if ( !pawn.IsValid() || pawn.Health <= 0 || pawn.Network.Owner is not { } owner ) continue;
			var account = (long)owner.SteamId;
			if ( account == me ) continue;
			var member = party.Members.FirstOrDefault( m => m.Account == account );
			if ( member is not null ) pins.Add( new PartyPin( account, member.Name, pawn.WorldPosition, member.Leader ) );
		}
		Current.DevPartyPins( pins );
		return pins;
	}

	/// <summary>Raised after <see cref="LocalPartyState"/> changes.</summary>
	internal static event Action LocalPartyChanged;

	/// <summary>Outcome of one request: request id, action, refusal (None = done). Show <see cref="DrnPartyText.Reason"/>.</summary>
	internal static event Action<Guid, DrnPartyAction, DrnPartyRefusal> PartyResultReply;
#endif

	/// <summary>
	/// Carried money (never the bank) of an online member of the local player's own party, the local player included. Null
	/// when not known, offline or not in my party, so only a real zero reads 0. The host alone decides what it sends.
	/// Always null in the server build. Cheap: read it on a timer.
	/// </summary>
	public static long? PartyCash( long account )
	{
#if SERVER
		return null;
#else
		return LocalParty?.Members.FirstOrDefault( m => m.Account == account && m.Online )?.Cash;
#endif
	}

	/// <summary>Ask for the local player's party state. Answered by <c>LocalPartyChanged</c>; the host also pushes on every change.</summary>
	internal static void RequestPartyState() => Current?.RequestPartyAct( (byte)DrnPartyAction.State, 0, 0, "", Guid.Empty );

	internal static void RequestPartyCreate( string name, Guid request ) => PartyAct( DrnPartyAction.Create, 0, 0, name, request );
	internal static void RequestPartyInvite( long player, Guid request ) => PartyAct( DrnPartyAction.Invite, player, 0, "", request );
	internal static void RequestPartyCancelInvite( long player, Guid request ) => PartyAct( DrnPartyAction.CancelInvite, player, 0, "", request );
	internal static void RequestPartyAnswer( string partyId, bool accept, Guid request ) =>
		PartyAct( accept ? DrnPartyAction.Accept : DrnPartyAction.Decline, 0, 0, partyId, request );
	internal static void RequestPartyLeave( Guid request ) => PartyAct( DrnPartyAction.Leave, 0, 0, "", request );
	internal static void RequestPartyKick( long player, Guid request ) => PartyAct( DrnPartyAction.Kick, player, 0, "", request );
	internal static void RequestPartyPromote( long player, Guid request ) => PartyAct( DrnPartyAction.Promote, player, 0, "", request );
	internal static void RequestPartyDisband( Guid request ) => PartyAct( DrnPartyAction.Disband, 0, 0, "", request );
	internal static void RequestPartyRename( string name, Guid request ) => PartyAct( DrnPartyAction.Rename, 0, 0, name, request );

	/// <summary>Leader: the permission set every member gives every other member.</summary>
	internal static void RequestPartyPermissions( DrnPartyPermission permissions, Guid request ) =>
		PartyAct( DrnPartyAction.PartyPermissions, 0, (int)permissions, "", request );

	/// <summary>My saved grant to one player; None removes the row.</summary>
	internal static void RequestPartyGrant( long player, DrnPartyPermission permissions, Guid request ) =>
		PartyAct( DrnPartyAction.Grant, player, (int)permissions, "", request );

	/// <summary>My saved grant to everyone on my friends list.</summary>
	internal static void RequestPartyGrantFriends( DrnPartyPermission permissions, Guid request ) =>
		PartyAct( DrnPartyAction.GrantFriends, 0, (int)permissions, "", request );

	/// <summary>Whether I give my party members the party set.</summary>
	internal static void RequestPartyShare( bool share, Guid request ) => PartyAct( DrnPartyAction.ShareWithParty, 0, share ? 1 : 0, "", request );

	/// <summary>Take back every saved grant in one request.</summary>
	internal static void RequestPartyClearGrants( Guid request ) => PartyAct( DrnPartyAction.ClearGrants, 0, 0, "", request );

	internal static void RequestPartyFriend( long player, bool add, Guid request ) =>
		PartyAct( add ? DrnPartyAction.AddFriend : DrnPartyAction.RemoveFriend, player, 0, "", request );

	private static void PartyAct( DrnPartyAction action, long player, int value, string text, Guid request )
	{
		if ( request == Guid.Empty ) return;
		Current?.RequestPartyAct( (byte)action, player, value, text ?? "", request );
	}

	// ------------------------------------------------------------------ console

	[ConCmd( "rp_party_create", Help = "Create a party: rp_party_create <name>." )]
	public static void PartyCreateCommand( string name = "" ) => RequestPartyCreate( name, Guid.NewGuid() );

	[ConCmd( "rp_party_invite", Help = "Invite a player to your party: rp_party_invite <SteamID64>." )]
	public static void PartyInviteCommand( string player = "" ) =>
		RequestPartyInvite( long.TryParse( player, out var id ) ? id : 0, Guid.NewGuid() );

	[ConCmd( "rp_party_accept", Help = "Accept your newest party invite." )]
	public static void PartyAcceptCommand()
	{
#if !SERVER
		if ( LocalPartyState?.Invites is { Count: > 0 } list ) RequestPartyAnswer( list[^1].PartyId, true, Guid.NewGuid() );
#endif
	}

	[ConCmd( "rp_party_leave", Help = "Leave your party." )]
	public static void PartyLeaveCommand() => RequestPartyLeave( Guid.NewGuid() );

	// ------------------------------------------------------------------ wire

	[Rpc.Host]
	private void RequestPartyAct( byte action, long player, int value, string text, Guid request )
	{
#if SERVER
		PartyActOnHost( Rpc.Caller, action, player, value, text, request );
#else
		DevPartyAct( Rpc.Caller, action, player, value, text, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceivePartyState( Guid recipient, long notice, string state )
	{
#if !SERVER
		if ( !PartyReplyFor( recipient ) || notice <= lastPartyNotice || DrnPartyState.Decode( state ) is not { } value ) return;
		lastPartyNotice = notice;
		localPartyState = value;
		LocalPartyChanged?.Invoke();
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceivePartyResult( Guid recipient, Guid request, byte action, byte refusal )
	{
#if !SERVER
		if ( !PartyReplyFor( recipient ) || request == Guid.Empty
			|| !Enum.IsDefined( typeof( DrnPartyAction ), action ) || !Enum.IsDefined( typeof( DrnPartyRefusal ), refusal ) ) return;
		PartyResultReply?.Invoke( request, (DrnPartyAction)action, (DrnPartyRefusal)refusal );
#endif
	}

#if !SERVER
	// Joined clients only, plus the editor host in a dev session (see HostIgnoresOwnReplies).
	private bool PartyReplyFor( Guid recipient ) =>
		recipient != Guid.Empty && !HostIgnoresOwnReplies && HasLocalRecipient( recipient );

	// Editor dev session (GameManager.Parties.Dev.cs).
	partial void DevPartyAct( Connection caller, byte raw, long player, int value, string text, Guid request );
	partial void DevPartyPins( List<PartyPin> pins );
#endif
}
