using System;

namespace DarkRPNext;

/// <summary>
/// Staff log search link. One request RPC to the host and a private reply to the caller. The host checks the caller's
/// capability on every request and audits it. Nothing here writes, edits or clears the log.
/// </summary>
public sealed partial class DrnLogLink : GameObjectSystem<DrnLogLink>
{
	public DrnLogLink( Scene scene ) : base( scene ) { }

#if !SERVER
	/// <summary>Request id, accepted, short English message, JSON <see cref="DrnLogPage"/> (empty when refused).</summary>
	internal static event Action<Guid, bool, string, string> Replied;

	internal static bool Send( Guid request, string queryJson )
	{
		if ( request == Guid.Empty || Current is not { } link || !Networking.IsActive ) return false;
		link.Search( request, queryJson ?? "" );
		return true;
	}

	// The editor dev session has no host code; its stand-in replies through this.
	internal static void DevReply( Guid request, bool ok, string message, string json ) => Replied?.Invoke( request, ok, message, json );
#endif

	[Rpc.Host]
	private void Search( Guid request, string queryJson )
	{
#if SERVER
		Handle( Rpc.Caller, request, queryJson );
#endif
	}

#if SERVER
	partial void Handle( Connection caller, Guid request, string queryJson );
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void Reply( Guid recipient, Guid request, bool ok, string message, string json )
	{
#if !SERVER
		if ( recipient == Guid.Empty || request == Guid.Empty || Application.IsDedicatedServer
			|| Connection.Local is not { } local || local.Id != recipient ) return;
		Replied?.Invoke( request, ok, message ?? "", json ?? "" );
#endif
	}
}
