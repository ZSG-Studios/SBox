/// <summary>The one network path for addon commands (H2-17, <c>DrnCommandRegistry</c>). An addon's own [ConCmd] calls
/// <see cref="SendAddonCommand"/>; the host validates and answers privately through the roleplay reply.</summary>
public sealed partial class GameManager
{
	/// <summary>Client: forward one addon command and its arguments to the host.</summary>
	public static void SendAddonCommand( string name, params string[] arguments )
	{
#if !SERVER
		if ( Current is not { } manager || Connection.Local is not { } local || !manager.HasLocalRecipient( local.Id ) ) return;
		manager.RequestAddonCommand( name ?? "", arguments ?? System.Array.Empty<string>(), manager.CurrentLocalTicket( local ) );
#endif
	}

	[Rpc.Host]
	private void RequestAddonCommand( string name, string[] arguments, System.Guid ticket )
	{
#if SERVER
		RunAddonCommand( Rpc.Caller, name, arguments, ticket );
#endif
	}
}
