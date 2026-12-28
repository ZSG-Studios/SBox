#if !SERVER
namespace DarkRPNext.Api;

/// <summary>Read-only client requests. True means local validation passed, even if the page is empty.</summary>
public static partial class ShopActions
{
	/// <summary>Request one three-item page from the full shop.</summary>
	public static bool TryBrowse( int page )
	{
		if ( page is < 1 or > int.MaxValue / 3 ) return false;
		GameManager.BrowseShop( page );
		return true;
	}

	/// <summary>Request listings at or below a positive maximum unit price.</summary>
	public static bool TryBrowseBudget( int maximum, int page, bool french )
	{
		if ( maximum < 1 || page is < 1 or > int.MaxValue / 3 ) return false;
		GameManager.BrowseShopBudget( maximum, page, french );
		return true;
	}

	/// <summary>Request one page by exact vendor ID without requesting a purchase quote.</summary>
	public static bool TryBrowseVendor( string vendorId, int page )
	{
		if ( page is < 1 or > 8 || !AddonMetadata.ValidId( vendorId ) ) return false;
		GameManager.BrowseVendor( vendorId, page );
		return true;
	}
}
#endif
