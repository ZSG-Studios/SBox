#if !SERVER
namespace DarkRPNext;

/// <summary>
/// Client builds: the editor dev session answers player requests itself (the editor is the host there). Outside the dev
/// session these do nothing; the dedicated build never compiles them and runs the …OnHost handlers directly.
/// </summary>
public sealed partial class DrnActivitiesHost
{
	private static void DevRequestEmote( Connection caller, string id )
	{
		if ( DrnDevSession.Active ) RequestEmoteOnHost( caller, id );
	}

	private static void DevStopEmote( Connection caller )
	{
		if ( DrnDevSession.Active ) StopEmoteOnHost( caller );
	}

	private static void DevEnterDraw( Connection caller, string id )
	{
		if ( DrnDevSession.Active ) EnterDrawOnHost( caller, id );
	}

	private static void DevRegisterEvent( Connection caller, string id, long start )
	{
		if ( DrnDevSession.Active ) RegisterEventOnHost( caller, id, start );
	}

	private static void DevCancelEvent( Connection caller, string id, long start )
	{
		if ( DrnDevSession.Active ) CancelEventOnHost( caller, id, start );
	}

	private static void DevRequestSnapshot( Connection caller )
	{
		if ( DrnDevSession.Active ) RequestSnapshotOnHost( caller );
	}
}
#endif
