public sealed partial class GameManager
{
#if !SERVER
	private DarkRPNext.Client.CityOverlay.Audience guideOwner;
	private Guid guideTicket;
	private long guideRevision;
	private Vector3 guideDestination;

	internal static bool TryGetCourierDestination( out Vector3 destination )
	{
		destination = default;
		if ( Current is not { } manager || Connection.Local is not { } local
			|| !ReferenceEquals( manager.guideOwner?.Local, local ) || !manager.HasLocalRecipient( local.Id )
			|| manager.guideTicket == Guid.Empty || manager.CurrentLocalTicket( local ) != manager.guideTicket )
			return false;
		destination = manager.guideDestination;
		return true;
	}
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveCourierGuide( Guid recipient, Guid ticket, long revision, Vector3 destination )
	{
#if !SERVER
		if ( !HasLocalRecipient( recipient ) || revision <= guideRevision || !destination.IsFinite ) return;
		if ( ticket != Guid.Empty && CurrentLocalTicket( Connection.Local ) != ticket ) return;
		guideOwner = new( this, Connection.Local, recipient );
		guideRevision = revision;
		guideTicket = ticket;
		guideDestination = destination;
#endif
	}
}
