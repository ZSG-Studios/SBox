#if !SERVER
namespace DarkRPNext.Api;

public static partial class PropertyActions
{
	/// <summary>Request one property directory page with a positive, inclusive price ceiling.</summary>
	public static bool TryBrowseBudget( int maximum, int page, bool french )
	{
		if ( maximum < 1 || page is < 1 or > 8 ) return false;
		GameManager.BrowsePropertyBudget( maximum, page, french );
		return true;
	}
}
#endif
