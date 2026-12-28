#if !SERVER
namespace DarkRPNext.Api;

public static partial class ShopActions
{
	/// <summary>Request a shop search page. True means the term and page passed local checks.</summary>
	public static bool TryFind( string term, int page, bool french )
	{
		if ( page is < 1 or > 9999 || !InventorySearch.IsValidPhrase( term ) ) return false;
		GameManager.SearchShop( term, page, french );
		return true;
	}
}
#endif
