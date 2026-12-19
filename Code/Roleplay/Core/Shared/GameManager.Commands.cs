public sealed partial class GameManager
{
#if !SERVER
	private Guid localTicket;
#endif

	/// <summary>Requests a roleplay action for the local player. Defaults to command help.</summary>
	[ConCmd( "rp", Help = "Try rp help, status, citizen, courier, start, deliver or cancel." )]
	public static void RoleplayCommand( string action = "help" )
	{
#if !SERVER
		if ( Current is not { } manager || Connection.Local is not { } local
			|| !manager.HasLocalRecipient( local.Id ) ) return;
		manager.RequestRoleplay( action, manager.CurrentLocalTicket( local ) );
#endif
	}

	[Rpc.Host]
	private void RequestRoleplay( string action, Guid ticket )
	{
#if SERVER
		RunRoleplay( Rpc.Caller, action, ticket );
#else
		DevRoleplayRequest( action );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveRoleplay( Guid recipient, Guid ticket, string message )
	{
		if ( Connection.Local?.Id != recipient ) return;
#if !SERVER
		if ( !HasLocalRecipient( recipient ) ) return;
		AcceptLocalTicket( recipient, ticket );
		privateReplies = DarkRPNext.Client.PrivateReplies.Deliver( privateReplies, this, recipient, message, true );
#endif
	}

#if !SERVER
	// Editor dev session hook (GameManager.DevSession*.cs). Removed by the compiler where no implementation is built.
	partial void DevRoleplayRequest( string action );
#endif
}
