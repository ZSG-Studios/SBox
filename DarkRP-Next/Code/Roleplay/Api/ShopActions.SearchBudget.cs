#if !SERVER
namespace DarkRPNext.Api;

public static partial class ShopActions
{
	/// <summary>Search by literal term with an inclusive price ceiling.
	/// True indicates local validation only. This request only reads listings.</summary>
	public static bool TryFindWithinBudget( string term, int maximum, int page, bool french )
	{
		if ( maximum < 1 || page is < 1 or > 9999 || !InventorySearch.IsValidPhrase( term ) ) return false;
		GameManager.SearchShopBudget( term, maximum, page, french );
		return true;
	}
}
#endif
