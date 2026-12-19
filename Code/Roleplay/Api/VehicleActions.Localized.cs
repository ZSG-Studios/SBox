#if !SERVER
using System;
using DarkRPNext.Client;
using Sandbox;

namespace DarkRPNext.Api;

public static partial class VehicleActions
{
	private static bool CanReadVehicleListings() =>
		Networking.IsActive && !Game.IsOnMenu && Connection.Local is { } local && local.Id != Guid.Empty
		&& CityOverlay.HasLiveRecipient( GameManager.Current, local.Id );

	/// <summary>Request an unfiltered listing page in English or French. True means local dispatch only.</summary>
	public static bool TryRequestPage( int page, bool french )
	{
		if ( !ValidPage( page ) || !CanReadVehicleListings() ) return false;
		GameManager.BrowseLocalizedVehicles( page, french );
		return true;
	}

	/// <summary>Request a localized listing page with an inclusive ceiling. Zero is a price filter.</summary>
	public static bool TryRequestBudgetPage( int maximumPrice, int page, bool french )
	{
		if ( maximumPrice < 0 || !ValidPage( page ) || !CanReadVehicleListings() ) return false;
		GameManager.BrowseLocalizedVehicleBudget( maximumPrice, page, french );
		return true;
	}
}
#endif
