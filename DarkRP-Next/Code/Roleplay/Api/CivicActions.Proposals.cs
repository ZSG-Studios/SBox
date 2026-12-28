#if !SERVER
namespace DarkRPNext.Api;

public static partial class CivicActions
{
	/// <summary>Request an advisory proposal page. True means the page passed local checks.</summary>
	public static bool TryBrowseProposals( int page, bool french )
	{
		if ( page is < 1 or > 9999 ) return false;
		GameManager.BrowseProposals( page, french );
		return true;
	}
}
#endif
