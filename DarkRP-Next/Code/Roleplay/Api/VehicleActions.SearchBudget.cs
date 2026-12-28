#if !SERVER
namespace DarkRPNext.Api;

public static partial class VehicleActions
{
	/// <summary>Search by literal term with an inclusive price ceiling.
	/// True means local dispatch only. This request only reads listings.</summary>
	public static bool TryFindWithinBudget( string term, int maximum, int page, bool french )
	{
		if ( maximum < 0 || page is < 1 or > 9999 || !InventorySearch.IsValidPhrase( term )
			|| !CanReadVehicleListings() ) return false;
		GameManager.SearchVehicleBudget( term, maximum, page, french );
		return true;
	}
}
#endif
