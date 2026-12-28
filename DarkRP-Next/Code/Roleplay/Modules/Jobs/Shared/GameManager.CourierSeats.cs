public sealed partial class GameManager
{
	/// <summary>Read current Courier occupancy without joining or reserving a seat.</summary>
	[ConCmd( "rp_courier_seats", Help = "Check current Courier occupancy and the server limit." )]
	public static void BrowseCourierSeats() => Current?.RequestCourierSeats();

	[Rpc.Host]
	private void RequestCourierSeats()
	{
#if SERVER
		ShowCourierSeats( Rpc.Caller );
#endif
	}

	/// <summary>Read the pickup minimum or the active parcel's remaining wait privately.</summary>
	public static void ReadCourierTiming( bool french ) => Current?.RequestCourierTiming( french );

	[Rpc.Host]
	private void RequestCourierTiming( bool french )
	{
#if SERVER
		ShowCourierTiming( Rpc.Caller, french );
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveCourierTiming( Guid recipient, string message )
	{
#if !SERVER
		if ( !HasLocalRecipient( recipient ) ) return;
		privateReplies = DarkRPNext.Client.PrivateReplies.Deliver( privateReplies, this, recipient, message, false );
#endif
	}
}
