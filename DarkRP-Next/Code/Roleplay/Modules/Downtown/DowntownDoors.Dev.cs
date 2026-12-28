#if !SERVER
namespace DarkRPNext;

// Editor dev session stand-ins for the door's host RPCs (see DrnDevSession). Never compiled with SERVER and inert
// unless the dev session is on, so the client build never runs host door logic on a real server.
internal sealed partial class DowntownDoor
{
	private void DevUse( int expectedRevision )
	{
		if ( DrnDevSession.Active ) HandleUse( expectedRevision );
	}

	private void DevKeys( int expectedRevision, bool primary )
	{
		if ( DrnDevSession.Active ) HandleKeys( expectedRevision, primary );
	}

	private void DevKnock( int expectedRevision )
	{
		if ( DrnDevSession.Active ) HandleKnock( expectedRevision );
	}
}
#endif
