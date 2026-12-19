using DarkRPNext;

/// <summary>
/// The player's current objective, for the Home page and HUD (UI-Plan: "Current objective"). Feature modules set it on the
/// host (<c>GameManager.SetObjective</c>, for example Services for a parcel run or Medical for an EMS call); the owner alone
/// receives it. City announcements are not here: read <c>DrnGovernmentStatus.Announcements</c> (RequestGovernmentStatus).
/// </summary>
public sealed partial class GameManager
{
	/// <summary>Longest objective line.</summary>
	public const int ObjectiveMaxLength = 140;

#if !SERVER
	/// <summary>The local player's current objective ("" when none) and the module that set it ("" when none).</summary>
	internal static (string Text, string Source) CurrentObjective { get; private set; } = ("", "");

	/// <summary>Raised when the objective changes, and as the answer to <see cref="RequestObjective"/> (request id, or Guid.Empty
	/// for a push): request, text ("" = none), source.</summary>
	internal static event Action<Guid, string, string> ObjectiveReply;
#endif

	/// <summary>Ask for the current objective. Answered by <c>ObjectiveReply</c> with the same request id. False when nothing was sent.</summary>
	internal static bool RequestObjective( Guid request )
	{
		if ( request == Guid.Empty || Current is not { } manager ) return false;
		manager.ObjectiveRequest( request );
		return true;
	}

	[Rpc.Host]
	private void ObjectiveRequest( Guid request )
	{
#if SERVER
		SendObjective( Rpc.Caller, request );
#else
		DevObjectiveRequest( Rpc.Caller, request );
#endif
	}

#if !SERVER
	partial void DevObjectiveRequest( Connection caller, Guid request );
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveObjective( Guid recipient, Guid request, string text, string source )
	{
#if !SERVER
		if ( !HasLocalRecipient( recipient ) || !ReferenceEquals( Current, this ) || (text?.Length ?? 0) > ObjectiveMaxLength
			|| (source?.Length ?? 0) > 32 ) return;
		CurrentObjective = (text ?? "", source ?? "");
		ObjectiveReply?.Invoke( request, text ?? "", source ?? "" );
#endif
	}
}
