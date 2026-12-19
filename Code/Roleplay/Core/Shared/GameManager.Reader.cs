public sealed partial class GameManager
{
#if !SERVER
	private DarkRPNext.Client.CityOverlay.Audience ticketRecipient;
	private DarkRPNext.Client.PrivateReplies privateReplies;

	private void AcceptLocalTicket( Guid recipient, Guid ticket )
	{
		ticketRecipient = new( this, Connection.Local, recipient );
		localTicket = ticket;
	}

	private Guid CurrentLocalTicket( Connection local )
	{
		if ( ticketRecipient?.Id != local.Id || !ReferenceEquals( ticketRecipient.Local, local ) )
			AcceptLocalTicket( local.Id, Guid.Empty );
		return localTicket;
	}

	private bool HasLocalRecipient( Guid recipient ) =>
		!Application.IsDedicatedServer && Current == this && Scene == Game.ActiveScene
		&& Scene.IsValid() && !Scene.IsDestroyed && !Scene.IsEditor
		&& Connection.Local is { } local && local.Id == recipient && local.IsActive
		&& ReferenceEquals( Connection.Find( recipient ), local ) && Connection.All.Contains( local );
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveReader( Guid recipient, Guid ticket, string status, string heading, string body )
	{
#if !SERVER
		if ( !HasLocalRecipient( recipient ) ) return;
		AcceptLocalTicket( recipient, ticket );
		privateReplies = DarkRPNext.Client.PrivateReplies.Deliver( privateReplies, this, recipient, $"{status}{heading}\n{body}", false );
#endif
	}
}
