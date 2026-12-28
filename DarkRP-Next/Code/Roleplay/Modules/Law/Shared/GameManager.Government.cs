using DarkRPNext;

// City government: client API, console commands and wire. Requests carry only ids, whole numbers, a short text and a
// request id; the host resolves the actor from Rpc.Caller and checks office, duty, range, money and policy itself
// (Modules/Law/Server/GameManager.Government.Server.cs). The editor dev session answers from GameManager.Government.Dev.cs.
// UI City (City page: Government, Laws, Permits) and Addons (civic UI) read the events below.
public sealed partial class GameManager
{
#if !SERVER
	/// <summary>The reader's view of city government for one request.</summary>
	internal static event Action<Guid, DrnGovernmentStatus> GovernmentStatusReply;

	/// <summary>
	/// Outcome of one government action: request id, action, refusal (None = applied) and a short English line for the
	/// player. A request stays "waiting" in the UI until this arrives; only None means it took effect.
	/// </summary>
	internal static event Action<Guid, DrnGovernmentAction, DrnGovernmentRefusal, string> GovernmentResultReply;

	/// <summary>
	/// The Mayor's pick lists: approved law templates not yet active (Id, text) and approved poll proposals (Id, question).
	/// Both lists are empty for anyone who is not the Mayor, or when laws or voting are off.
	/// </summary>
	internal static event Action<Guid, IReadOnlyList<DrnMayorChoice>, IReadOnlyList<DrnMayorChoice>> MayorChoicesReply;
#endif

	/// <summary>Ask for the government status with a fresh nonempty request id. Answered by <c>GovernmentStatusReply</c>.</summary>
	internal static void RequestGovernmentStatus( Guid request )
	{
		if ( request != Guid.Empty ) Current?.FetchGovernmentStatus( request );
	}

	/// <summary>
	/// Send one government action. <paramref name="target"/> is the reviewed EmergencyId for EndEmergency or the target player's connection id (Guid.Empty when the
	/// action has none); <paramref name="number"/> and <paramref name="amount"/> are per action (see
	/// <see cref="DrnGovernmentAction"/>). Answered by <c>GovernmentResultReply</c> with the same request id.
	/// </summary>
	internal static void RequestGovernmentAction( DrnGovernmentAction action, Guid target, string text, int number, int amount, Guid request )
	{
		if ( request == Guid.Empty || !Enum.IsDefined( typeof( DrnGovernmentAction ), action ) ) return;
		Current?.SendGovernmentAction( (byte)action, target, DrnGovernmentWire.Clean( text, 256 ), number, amount, request );
	}

	/// <summary>Ask for the Mayor's pick lists (laws to enact, polls to open). Answered by <c>MayorChoicesReply</c>.</summary>
	internal static void RequestMayorChoices( Guid request )
	{
		if ( request != Guid.Empty ) Current?.FetchMayorChoices( request );
	}

	[Rpc.Host]
	private void FetchMayorChoices( Guid request )
	{
#if SERVER
		SendMayorChoices( Rpc.Caller, request );
#else
		DevMayorChoices( Rpc.Caller, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveMayorChoices( Guid recipient, Guid request, string choices )
	{
#if !SERVER
		if ( request == Guid.Empty || !GovernmentReplyFor( recipient ) || DrnMayorChoiceWire.Unpack( choices ) is not { } value ) return;
		MayorChoicesReply?.Invoke( request, value.Laws, value.Polls );
#endif
	}

	[Rpc.Host]
	private void FetchGovernmentStatus( Guid request )
	{
#if SERVER
		SendGovernmentStatus( Rpc.Caller, request );
#else
		DevGovernmentStatus( Rpc.Caller, request );
#endif
	}

	[Rpc.Host]
	private void SendGovernmentAction( byte action, Guid target, string text, int number, int amount, Guid request )
	{
#if SERVER
		using var screen = ScreenReplies();
		HandleGovernmentAction( Rpc.Caller, action, target, text, number, amount, request );
#else
		DevGovernmentAction( Rpc.Caller, action, target, text, number, amount, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveGovernmentStatus( Guid recipient, Guid request, string status )
	{
#if !SERVER
		if ( request == Guid.Empty || !GovernmentReplyFor( recipient ) || DrnGovernmentWire.UnpackStatus( status ) is not { } value ) return;
		DrnWanted.Update( value.Warrants );
		GovernmentStatusReply?.Invoke( request, value );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveGovernmentResult( Guid recipient, Guid request, byte action, byte refusal, string message )
	{
#if !SERVER
		if ( request == Guid.Empty || !GovernmentReplyFor( recipient )
			|| !Enum.IsDefined( typeof( DrnGovernmentAction ), action ) || !Enum.IsDefined( typeof( DrnGovernmentRefusal ), refusal ) ) return;
		var text = message is { Length: > 0 and <= 256 } ? message : DrnGovernmentText.Reason( (DrnGovernmentRefusal)refusal );
		// Console commands have no screen: print their outcome.
		if ( govConsoleRequests.Remove( request ) ) Sandbox.Platform.Chat.AddText( text );
		GovernmentResultReply?.Invoke( request, (DrnGovernmentAction)action, (DrnGovernmentRefusal)refusal, text );
#endif
	}

	// ------------------------------------------------------------------ console commands (chat-free fallbacks)

	/// <summary>Your view of city government: Mayor, emergency, your custody time and permits.</summary>
	[ConCmd( "rp_gov", Help = "Show the Mayor, any emergency, your custody time and your permits." )]
	public static void GovShowGovernment() => Current?.SendGovernmentAction( 0, Guid.Empty, "", 0, 0, Guid.NewGuid() );

	[ConCmd( "rp_announce", Help = "Mayor: make a City Hall announcement. rp_announce \"text\"" )]
	public static void GovAnnounce( string text ) => GovCommand( DrnGovernmentAction.Announce, "", text );

	[ConCmd( "rp_emergency", Help = "Mayor: declare an emergency. rp_emergency <lockdown|curfew|disaster> <minutes> \"reason\"" )]
	public static void GovDeclareEmergency( string kind, int minutes, string reason = "" )
	{
		var value = kind?.ToLowerInvariant() switch { "lockdown" => 1, "curfew" => 2, "disaster" => 3, _ => 0 };
		Current?.SendGovernmentAction( (byte)DrnGovernmentAction.DeclareEmergency, Guid.Empty, DrnGovernmentWire.Clean( reason, 256 ), value, minutes, ConsoleRequest() );
	}

	[ConCmd( "rp_emergency_end", Help = "Mayor: rp_emergency_end <id from rp_gov>." )]
	public static void GovEndEmergency( string id = "" ) =>
		Current?.SendGovernmentAction( (byte)DrnGovernmentAction.EndEmergency, Guid.TryParse( id, out var reviewed ) ? reviewed : Guid.Empty,
			"", 0, 0, ConsoleRequest() );

	[ConCmd( "rp_permit", Help = "Grant a permit. rp_permit <player> <permit id> <fee> <minutes>. See rp_gov. Mayor, City Hall staff on duty, or police for police permits." )]
	public static void GovIssuePermit( string player, string permit, int fee = -1, int minutes = -1 ) => GovCommand( DrnGovernmentAction.IssuePermit, player, permit, fee, minutes );

	[ConCmd( "rp_permit_revoke", Help = "Revoke a permit. rp_permit_revoke <player> <permit id>." )]
	public static void GovRevokePermit( string player, string permit ) => GovCommand( DrnGovernmentAction.RevokePermit, player, permit );

	[ConCmd( "rp_permit_apply", Help = "Buy a permit at the City Hall desk while no issuer is on duty. rp_permit_apply <permit id> <fee> <minutes>. See rp_gov." )]
	public static void GovApplyPermit( string permit, int fee = -1, int minutes = -1 ) => GovCommand( DrnGovernmentAction.ApplyPermit, "", permit, fee, minutes );

	[ConCmd( "rp_fine", Help = "Police on duty: fine a nearby player. rp_fine <player> <amount> \"reason or law id\"" )]
	public static void GovFine( string player, int amount, string reason = "" ) => GovCommand( DrnGovernmentAction.Fine, player, reason, amount );

	[ConCmd( "rp_arrest", Help = "Police on duty: take a nearby player into custody. rp_arrest <player> \"reason\"" )]
	public static void GovArrest( string player, string reason = "" ) => GovCommand( DrnGovernmentAction.Arrest, player, reason );

	[ConCmd( "rp_release", Help = "Police on duty: release a player from custody. rp_release <player>" )]
	public static void GovRelease( string player ) => GovCommand( DrnGovernmentAction.Release, player, "" );

	[ConCmd( "rp_warrant", Help = "Police on duty or Mayor: put out a warrant. rp_warrant <player> \"reason\" [minutes]" )]
	public static void GovWarrant( string player, string reason = "", int minutes = 0 ) => GovCommand( DrnGovernmentAction.IssueWarrant, player, reason, minutes );

	[ConCmd( "rp_warrant_revoke", Help = "Police on duty or Mayor: revoke a warrant. rp_warrant_revoke <player>" )]
	public static void GovWarrantRevoke( string player ) => GovCommand( DrnGovernmentAction.RevokeWarrant, player, "" );

	[ConCmd( "rp_demote", Help = "Start a vote to return a player to Citizen. rp_demote <player> \"reason\"" )]
	public static void GovDemote( string player, string reason = "" ) => GovCommand( DrnGovernmentAction.Demote, player, reason );

	[ConCmd( "rp_demote_vote", Help = "Vote on the running demotion. rp_demote_vote yes|no" )]
	public static void GovDemoteVote( string choice ) =>
		Current?.SendGovernmentAction( (byte)DrnGovernmentAction.DemoteVote, Guid.Empty, "",
			choice?.Trim().ToLowerInvariant() is "yes" or "y" or "1" ? 1 : choice?.Trim().ToLowerInvariant() is "no" or "n" or "0" ? 0 : -1, 0, ConsoleRequest() );

	[ConCmd( "rp_mayor_law", Help = "Mayor: enact an approved law by exact id. rp_mayor_law <id>" )]
	public static void GovMayorEnactLaw( string id ) => GovCommand( DrnGovernmentAction.EnactLaw, "", id );

	[ConCmd( "rp_mayor_repeal", Help = "Mayor: repeal an active law by exact id. rp_mayor_repeal <id>" )]
	public static void GovMayorRepealLaw( string id ) => GovCommand( DrnGovernmentAction.RepealLaw, "", id );

	[ConCmd( "rp_mayor_poll", Help = "Mayor: open an approved advisory poll by exact proposal id. rp_mayor_poll <id>" )]
	public static void GovMayorOpenPoll( string id ) => GovCommand( DrnGovernmentAction.OpenPoll, "", id );

	// Console form: the target travels as a name in text, "name\u001ftext"; the host resolves it to one online player.
	private static void GovCommand( DrnGovernmentAction action, string player, string text, int amount = 0, int number = 0 ) =>
		Current?.SendGovernmentAction( (byte)action, Guid.Empty,
			DrnGovernmentWire.Clean( string.IsNullOrEmpty( player ) ? text : $"{player}{GovernmentNameSeparator}{text}", 256 ), number, amount, ConsoleRequest() );

	/// <summary>Splits a console target name from the text when no target id is sent.</summary>
	internal const char GovernmentNameSeparator = '\u001f';

#if !SERVER
	private static readonly HashSet<Guid> govConsoleRequests = new();
#endif

	private static Guid ConsoleRequest()
	{
		var request = Guid.NewGuid();
#if !SERVER
		if ( govConsoleRequests.Count > 32 ) govConsoleRequests.Clear();
		govConsoleRequests.Add( request );
#endif
		return request;
	}

#if !SERVER
	private bool GovernmentReplyFor( Guid recipient ) =>
		recipient != Guid.Empty && !HostIgnoresOwnReplies && HasLocalRecipient( recipient );

	// Editor dev session (GameManager.Government.Dev.cs).
	partial void DevGovernmentStatus( Connection caller, Guid request );
	partial void DevMayorChoices( Connection caller, Guid request );
	partial void DevGovernmentAction( Connection caller, byte action, Guid target, string text, int number, int amount, Guid request );
#endif
}
