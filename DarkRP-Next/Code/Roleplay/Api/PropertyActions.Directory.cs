#if !SERVER
namespace DarkRPNext.Api;

public static partial class PropertyActions
{
	/// <summary>Ask for one directory page. True means the page passed local checks.</summary>
	public static bool TryBrowseProperties( int page, bool french )
	{
		if ( page is < 1 or > 8 ) return false;
		GameManager.BrowseProperties( page, french );
		return true;
	}
}
#endif
