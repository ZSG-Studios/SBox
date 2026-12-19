#if !SERVER
namespace DarkRPNext.Api;

public static partial class PropertyActions
{
	/// <summary>Request one private four-recipient page for the targeted door.
	/// True means the page passed local checks. The host verifies ownership and policy.</summary>
	public static bool TryRequestAccessPage( int page )
	{
		if ( page is < 1 or > int.MaxValue / 4 ) return false;
		GameManager.BrowsePropertyAccess( page );
		return true;
	}
}
#endif
