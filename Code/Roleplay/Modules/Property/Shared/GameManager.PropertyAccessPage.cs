using DarkRPNext;

// U4-11 property access page API: client side and wire (Server APIs). Requests carry only a group id, an account, a
// right, a request id and the list request being acted on; the host checks ownership for Rpc.Caller itself (GameManager.PropertyAccessPage.Requests.Server.cs).
// The editor dev session answers from GameManager.PropertyAccessPage.Dev.cs.
public sealed partial class GameManager
{
#if !SERVER
	/// <summary>Request id, status, and the caller's owned properties with their access holders (empty unless Ok).</summary>
	internal static event Action<Guid, DrnPropertyAccessStatus, IReadOnlyList<DrnPropertyAccess>> MyPropertyAccessReply;

	/// <summary>Request id, the property, the account, and the outcome. List again after Done to see the new state.</summary>
	internal static event Action<Guid, string, long, DrnPropertyAccessResult> PropertyAccessChangeReply;
#endif

	/// <summary>Ask for every property you own on this map and who has access. Answered by <c>MyPropertyAccessReply</c>.</summary>
	internal static void RequestMyPropertyAccess( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestPropertyAccessRead( request );
	}

	/// <summary>Change one right using the accepted list request ID retained for this review.</summary>
	internal static void RequestPropertyAccessChange( string property, long account, DrnAccessRight right, bool allow, Guid request, Guid review )
	{
		if ( request != Guid.Empty && property is { Length: > 0 and <= 65 } && account > 0 && Enum.IsDefined( typeof( DrnAccessRight ), right ) )
			Current?.RequestPropertyAccessWrite( property, account, (byte)right, allow, request, review );
	}

	[Rpc.Host]
	private void RequestPropertyAccessRead( Guid request )
	{
#if SERVER
		PropertyAccessListOnHost( Rpc.Caller, request );
#else
		DevPropertyAccessList( Rpc.Caller, request );
#endif
	}

	[Rpc.Host]
	private void RequestPropertyAccessWrite( string property, long account, byte right, bool allow, Guid request, Guid review )
	{
#if SERVER
		PropertyAccessChangeOnHost( Rpc.Caller, property, account, right, allow, request, review );
#else
		DevPropertyAccessChange( Rpc.Caller, property, account, right, allow, request );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveMyPropertyAccess( Guid recipient, Guid request, byte status, string rows )
	{
#if !SERVER
		if ( recipient == Guid.Empty || HostIgnoresOwnReplies || !HasLocalRecipient( recipient ) || request == Guid.Empty
			|| !Enum.IsDefined( typeof( DrnPropertyAccessStatus ), status ) ) return;
		var state = (DrnPropertyAccessStatus)status;
		MyPropertyAccessReply?.Invoke( request, state,
			state == DrnPropertyAccessStatus.Ok ? DrnPropertyAccessWire.Unpack( rows ) : Array.Empty<DrnPropertyAccess>() );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceivePropertyAccessChange( Guid recipient, Guid request, string property, long account, byte result )
	{
#if !SERVER
		if ( recipient == Guid.Empty || HostIgnoresOwnReplies || !HasLocalRecipient( recipient ) || request == Guid.Empty
			|| !Enum.IsDefined( typeof( DrnPropertyAccessResult ), result ) ) return;
		PropertyAccessChangeReply?.Invoke( request, property ?? "", account, (DrnPropertyAccessResult)result );
#endif
	}

#if !SERVER
	partial void DevPropertyAccessList( Connection caller, Guid request );
	partial void DevPropertyAccessChange( Connection caller, string property, long account, byte right, bool allow, Guid request );
#endif
}
