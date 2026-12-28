#if !SERVER
namespace DarkRPNext.Api;

public static partial class CivicActions
{
	/// <summary>Request a retained advisory result, newest first. True means the index is in range.</summary>
	public static bool TryReadRecentPoll( int index, bool french )
	{
		if ( index is < 1 or > 5 ) return false;
		GameManager.ReadRecentPoll( index, french );
		return true;
	}
}
#endif
