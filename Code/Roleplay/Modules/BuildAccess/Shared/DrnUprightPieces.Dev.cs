namespace DarkRPNext;

// Editor dev session only: no server code runs there, so the walls are stood up from the client host.
internal sealed partial class DrnUprightPieces
{
#if !SERVER
	private static void DevAsk( string id )
	{
		if ( DrnDevSession.Active ) Remember( Connection.Local, id );
	}
#endif
}
