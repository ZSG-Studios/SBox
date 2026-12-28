#if !SERVER
using DarkRPNext;

public sealed partial class GameManager
{
	private void DevNpcPost( Connection caller, Guid post )
	{
		if ( !DrnDevSession.Active || !ReferenceEquals( caller, Connection.Local ) || Current != this ) return;
		HandleNpcPost( caller, post );
	}
}
#endif
