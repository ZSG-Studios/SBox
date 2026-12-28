#if !SERVER
namespace DarkRPNext.Api;

public static partial class ShopActions
{
	/// <summary>Request a vendor directory page without opening a vendor or requesting a quote.</summary>
	public static bool TryBrowseVendors( int page, bool french )
	{
		if ( page is < 1 or > 9999 ) return false;
		GameManager.BrowseVendors( page, french );
		return true;
	}
}
#endif
