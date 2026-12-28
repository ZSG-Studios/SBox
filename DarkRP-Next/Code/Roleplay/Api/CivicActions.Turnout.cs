#if !SERVER
namespace DarkRPNext.Api;

public static partial class CivicActions
{
	/// <summary>Ask for aggregate turnout during the active advisory poll without voting.</summary>
	public static void RequestPollTurnout( bool french ) => GameManager.ReadPollTurnout( french );

	/// <summary>True means the focused local recipient dispatched the read.</summary>
	public static bool TryRequestPollTurnout( bool french ) =>
		TryReadCivicInfo( () => RequestPollTurnout( french ) );
}
#endif
