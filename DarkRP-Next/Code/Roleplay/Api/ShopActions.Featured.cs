#if !SERVER
namespace DarkRPNext.Api;

public static partial class ShopActions
{
	/// <summary>Request one featured page. True means the page is in range, even if the shelf is disabled.</summary>
	public static bool TryBrowseFeatured( int page, bool french )
	{
		if ( page is < 1 or > 4 ) return false;
		GameManager.BrowseFeaturedShop( page, french );
		return true;
	}
}
#endif
