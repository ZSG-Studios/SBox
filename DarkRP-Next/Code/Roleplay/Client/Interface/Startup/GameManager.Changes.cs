using System;
using DarkRPNext.Client;
using Sandbox;

/// <summary>"What's changed" for returning players (U4-39): the client asks once after spawn; the host answers privately
/// with the server owner's notice from darkrp/changes.json (empty Id when there is none).</summary>
public sealed partial class GameManager
{
	/// <summary>Client: ask the host for the current changes notice. The answer arrives in DrnWhatsNew.Receive.</summary>
	internal static bool RequestChangesNotice()
	{
#if !SERVER
		if ( Current is not { } manager || Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return false;
		RequestChanges();
		return true;
#else
		return false;
#endif
	}

	[Rpc.Host]
	private static void RequestChanges()
	{
#if SERVER
		// Resolve the host's own scene system instead of routing through the client's system identity.
		if ( Current is not { } manager || manager.Scene != Game.ActiveScene
			|| !manager.Scene.IsValid() || manager.Scene.IsDestroyed || manager.Scene.IsEditor ) return;
		manager.ChangesOnHost( Rpc.Caller );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private static void ReceiveChanges( Guid recipient, string id, string date, string lines, string help )
	{
#if !SERVER
		if ( Current is not { } manager || !manager.HasLocalRecipient( recipient ) ) return;
		DrnWhatsNew.Receive( id, date, lines, help );
#endif
	}
}
