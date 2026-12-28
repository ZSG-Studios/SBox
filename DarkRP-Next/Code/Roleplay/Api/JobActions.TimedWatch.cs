#if !SERVER
namespace DarkRPNext.Api;

public static partial class JobActions
{
	/// <summary>Request a timed alert in the selected language. True validates the optional ID
	/// and duration locally. The host can impose a shorter limit or disable alerts.</summary>
	public static bool TryWatchFor( string id, int seconds, bool french )
	{
		if ( seconds is < 1 or > 3600 || !ValidOptionalId( id ) ) return false;
		GameManager.RequestTimedJobWatch( id, seconds, french );
		return true;
	}
}
#endif
