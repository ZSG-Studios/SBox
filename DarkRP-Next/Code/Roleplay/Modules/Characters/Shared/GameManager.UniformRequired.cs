using DarkRPNext;

// R-35 uniform lock (Server APIs): whether the local player's current job requires its uniform right now, so the
// Character page can show the colour rows locked up front instead of waiting for a DrnAppearanceRefusal.UniformRequired.
// The host reads RequiredUniform (GameManager.JobUniform.Server.cs: a city job on duty, or a job brief with
// UniformRequired); see GameManager.UniformRequired.Requests.Server.cs. The editor dev session answers from
// GameManager.UniformRequired.Dev.cs. Informational: the host still refuses any other tint itself.
public sealed partial class GameManager
{
	/// <summary>Seconds between two uniform-flag requests from one player.</summary>
	internal const double UniformRequiredInterval = 0.5;

#if !SERVER
	/// <summary>
	/// Request id, whether the current job requires its uniform, and that uniform's appearance preset (0 when not
	/// required). <c>known</c> is false when the host could not answer (busy, no ready profile): keep the last state.
	/// </summary>
	internal static event Action<Guid, bool, bool, int> CurrentUniformRequiredReply;
#endif

	/// <summary>Ask whether the current job locks the uniform. Answered by <c>CurrentUniformRequiredReply</c>.</summary>
	internal static void RequestCurrentUniformRequired( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestUniformRequiredRead( request );
	}

	[Rpc.Host]
	private void RequestUniformRequiredRead( Guid request )
	{
#if SERVER
		UniformRequiredOnHost( Rpc.Caller, request );
#else
		DevUniformRequired( Rpc.Caller, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveUniformRequired( Guid recipient, Guid request, bool known, bool required, int preset )
	{
#if !SERVER
		if ( recipient == Guid.Empty || HostIgnoresOwnReplies || !HasLocalRecipient( recipient ) || request == Guid.Empty ) return;
		if ( !known ) { CurrentUniformRequiredReply?.Invoke( request, false, false, 0 ); return; }
		if ( required && (preset <= 0 || !DarkRPNext.Appearance.Valid( preset )) ) return;
		CurrentUniformRequiredReply?.Invoke( request, true, required, required ? preset : 0 );
#endif
	}

#if !SERVER
	partial void DevUniformRequired( Connection caller, Guid request );
#endif
}
