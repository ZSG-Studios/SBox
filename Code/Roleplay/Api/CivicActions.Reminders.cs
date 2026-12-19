#if !SERVER
namespace DarkRPNext.Api;

public static partial class CivicActions
{
	/// <summary>Ask to enable or cancel a reminder for the current advisory poll.</summary>
	public static void SetPollReminder( bool enabled, bool french ) =>
		GameManager.SetPollReminder( enabled, french );

	/// <summary>Read the caller's reminder status without subscribing or voting.</summary>
	public static void RequestPollReminder( bool french ) => GameManager.ReadPollReminder( french );

	/// <summary>True means the focused local recipient dispatched the read.</summary>
	public static bool TryRequestPollReminder( bool french ) =>
		TryReadCivicInfo( () => RequestPollReminder( french ) );
}
#endif
