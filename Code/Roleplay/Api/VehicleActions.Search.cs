#if !SERVER
using System;
using System.Collections.Generic;
using Sandbox;

namespace DarkRPNext.Api;

public static partial class VehicleActions
{
	/// <summary>Find the listed model with the most passenger seats. Empty term browses all,
	/// -1 removes the price ceiling and zero keeps it at zero. Empty ID, -1 price and -1 seats
	/// mean no match. Dispose on filter change, close or ten-second timeout. No reservation or purchase.</summary>
	public static bool TryRequestRoomiestVehicle( string term, int maximum, bool french,
		Action<string, int, int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !DrnFocus.Has || maximum < -1
			|| (term != "" && !InventorySearch.IsValidPhrase( term )) ) return false;
		return new RoomiestVehicleRequest( term, maximum, french,
			row => receive( row.Id, row.Price, row.Passengers ) ).TrySend( out request );
	}

	private sealed class RoomiestVehicleRequest( string term, int maximum, bool french,
		Action<(string Id, int Price, int Passengers)> receive ) : PriceRequest<(string, int, int)>( receive )
	{
		private readonly double deadline = RealTime.NowDouble + 10;

		protected override void Send( Guid token )
		{
			GameManager.RoomiestVehicleReply += Reply;
			GameManager.ReadRoomiestVehicle( term, maximum, french, token );
		}

		protected override void Unsubscribe() => GameManager.RoomiestVehicleReply -= Reply;

		private void Reply( Guid token, string id, int price, int passengers )
		{
			var valid = id == "" ? price == -1 && passengers == -1
				: AddonMetadata.ValidId( id ) && price > 0 && (maximum == -1 || price <= maximum) && passengers > 0;
			if ( CurrentPrice( token, valid && RealTime.NowDouble < deadline ) ) Complete( (id, price, passengers) );
		}
	}

	/// <summary>Read the least expensive matching listed model and its positive price.
	/// An empty search covers all priced models. An empty ID with -1 means no match.
	/// Dispose on search, language or visit change. This neither reserves nor buys a vehicle.</summary>
	public static bool TryRequestCheapestVehicle( string term, bool french, Action<string, int> receive,
		out IDisposable request ) => RequestCheapestVehicle( term, french, null, receive, out request );

	/// <summary>Find the cheapest matching model designed for at least the requested 1–8 passengers.
	/// An empty term searches all priced models with sufficient capacity. Empty ID and -1 mean
	/// no match. Dispose on filter or visit change. This never reserves or buys a vehicle.</summary>
	public static bool TryRequestCheapestVehicle( string term, bool french, int passengers, Action<string, int> receive,
		out IDisposable request ) => RequestCheapestVehicle( term, french, passengers, receive, out request );

	private static bool RequestCheapestVehicle( string term, bool french, int? passengers, Action<string, int> receive,
		out IDisposable request )
	{
		request = null;
		if ( receive is null || !DrnFocus.Has || passengers is < 1 or > 8
			|| (term != "" && !InventorySearch.IsValidPhrase( term )) ) return false;
		return new CheapestVehicleRequest( term, french, passengers, row => receive( row.Id, row.Price ) ).TrySend( out request );
	}

	private sealed class CheapestVehicleRequest( string term, bool french, int? passengers, Action<(string Id, int Price)> receive )
		: PriceRequest<(string, int)>( receive )
	{
		protected override void Send( Guid token )
		{
			GameManager.CheapestVehicleReply += Reply;
			if ( passengers is int minimum ) GameManager.ReadCheapestVehicle( term, french, minimum, token );
			else GameManager.ReadCheapestVehicle( term, french, token );
		}

		protected override void Unsubscribe() => GameManager.CheapestVehicleReply -= Reply;

		private void Reply( Guid token, string id, int price )
		{
			var valid = id == "" ? price == -1 : price > 0 && AddonMetadata.ValidId( id );
			if ( CurrentPrice( token, valid ) ) Complete( (id, price) );
		}
	}

	/// <summary>Check one model without buying. Returns price and shortfall, or (-1, -1)
	/// when unavailable. Dispose on selection change or close. Zero shortfall is no reservation.</summary>
	public static bool TryRequestVehicleAffordability( string id, Action<int, int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !DrnFocus.Has || !AddonMetadata.ValidId( id ) ) return false;
		return new AffordabilityRequest( id, row => receive( row.Price, row.Shortfall ) ).TrySend( out request );
	}

	private sealed class AffordabilityRequest( string id, Action<(int Price, int Shortfall)> receive )
		: PriceRequest<(int, int)>( receive )
	{
		private readonly Func<bool> current = GarageActions.CaptureGarageVisit();

		protected override void Send( Guid token )
		{
			GameManager.VehicleAffordabilityReply += Reply;
			GameManager.ReadVehicleAffordability( id, token );
		}

		protected override void Unsubscribe() => GameManager.VehicleAffordabilityReply -= Reply;

		private void Reply( Guid token, int price, int shortfall )
		{
			if ( CurrentPrice( token, ValidAffordability( price, shortfall ) && current() ) ) Complete( (price, shortfall) );
		}
	}

	private static bool ValidAffordability( int price, int shortfall ) =>
		price == -1 ? shortfall == -1 : price > 0 && shortfall >= 0 && shortfall <= price;

	/// <summary>Compare each model separately against the same wallet. Returns first price and
	/// shortfall, then second price and shortfall. Each unavailable model returns (-1, -1).
	/// Only the latest pair can deliver. Dispose on selection change or close. No funds are reserved.</summary>
	public static bool TryRequestAffordabilityPair( string first, string second, Action<int, int, int, int> receive,
		out IDisposable request )
	{
		request = null;
		if ( receive is null || !CanReadListingPair( first, second ) ) return false;
		return new AffordabilityPairRequest( first, second,
			row => receive( row.FirstPrice, row.FirstShortfall, row.SecondPrice, row.SecondShortfall ) ).TrySend( out request );
	}

	private sealed class AffordabilityPairRequest( string first, string second,
		Action<(int FirstPrice, int FirstShortfall, int SecondPrice, int SecondShortfall)> receive )
		: PriceRequest<(int, int, int, int)>( receive )
	{
		private static AffordabilityPairRequest pending;
		private readonly Func<bool> current = GarageActions.CaptureGarageVisit();

		protected override void Send( Guid token )
		{
			pending?.Dispose();
			pending = this;
			GameManager.VehicleAffordabilityPairReply += Reply;
			GameManager.ReadVehicleAffordabilityPair( first, second, token );
		}

		protected override void Unsubscribe()
		{
			GameManager.VehicleAffordabilityPairReply -= Reply;
			if ( ReferenceEquals( pending, this ) ) pending = null;
		}

		private void Reply( Guid token, int firstPrice, int firstShortfall, int secondPrice, int secondShortfall )
		{
			if ( CurrentPrice( token, ValidAffordability( firstPrice, firstShortfall )
				&& ValidAffordability( secondPrice, secondShortfall ) && current() ) )
				Complete( (firstPrice, firstShortfall, secondPrice, secondShortfall) );
		}
	}

	/// <summary>Count your vehicles of one exact model, including parked vehicles in the
	/// first total and reporting the parked subset second. Dispose on selection change or close.</summary>
	public static bool TryRequestOwnedModelCount( string id, Action<int, int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !DrnFocus.Has || !AddonMetadata.ValidId( id ) ) return false;
		return new OwnedModelRequest( id, row => receive( row.Owned, row.Parked ) ).TrySend( out request );
	}

	private sealed class OwnedModelRequest( string id, Action<(int Owned, int Parked)> receive )
		: PriceRequest<(int, int)>( receive )
	{
		private readonly Func<bool> current = GarageActions.CaptureGarageVisit();

		protected override void Send( Guid token )
		{
			GameManager.OwnedModelCountReply += Reply;
			GameManager.ReadOwnedModelCount( id, token );
		}

		protected override void Unsubscribe() => GameManager.OwnedModelCountReply -= Reply;

		private void Reply( Guid token, int owned, int parked )
		{
			if ( CurrentPrice( token, parked >= 0 && owned >= parked && current() ) ) Complete( (owned, parked) );
		}
	}

	/// <summary>Read an exact listing's authored passenger capacity, excluding the driver.
	/// Zero means driver only and -1 means unknown. Dispose on selection change or close.
	/// This neither reserves a vehicle nor reports current occupancy.</summary>
	public static bool TryRequestListingCapacity( string model, Action<int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !DrnFocus.Has || !AddonMetadata.ValidId( model ) ) return false;
		return new ListingCapacityRequest( model, receive ).TrySend( out request );
	}

	private sealed class ListingCapacityRequest( string model, Action<int> receive ) : PriceRequest<int>( receive )
	{
		protected override void Send( Guid token )
		{
			GameManager.VehicleListingCapacityReply += Reply;
			GameManager.ReadVehicleListingCapacity( model, token );
		}

		protected override void Unsubscribe() => GameManager.VehicleListingCapacityReply -= Reply;

		private void Reply( Guid token, int total )
		{
			if ( CurrentPrice( token, total >= -1 ) ) Complete( total );
		}
	}

	private static bool CanReadListingPair( string first, string second ) =>
		DrnFocus.Has && first != second && AddonMetadata.ValidId( first ) && AddonMetadata.ValidId( second );

	/// <summary>Read first price, first passenger seats, second price and second passenger seats
	/// from one catalog snapshot. An unlisted model returns (-1, -1). A listed model can have
	/// unknown capacity (-1) or driver-only capacity (0).
	/// Dispose on selection change or close. This never reserves or purchases a vehicle.</summary>
	public static bool TryRequestComparison( string first, string second, Action<int, int, int, int> receive,
		out IDisposable request )
	{
		request = null;
		if ( receive is null || !CanReadListingPair( first, second ) ) return false;
		return new ComparisonRequest( first, second,
			row => receive( row.FirstPrice, row.FirstSeats, row.SecondPrice, row.SecondSeats ) ).TrySend( out request );
	}

	private sealed class ComparisonRequest( string first, string second,
		Action<(int FirstPrice, int FirstSeats, int SecondPrice, int SecondSeats)> receive )
		: PriceRequest<(int, int, int, int)>( receive )
	{
		protected override void Send( Guid token )
		{
			GameManager.VehicleComparisonReply += Reply;
			GameManager.ReadVehicleComparison( first, second, token );
		}

		protected override void Unsubscribe() => GameManager.VehicleComparisonReply -= Reply;

		private void Reply( Guid token, int firstPrice, int firstSeats, int secondPrice, int secondSeats )
		{
			static bool Valid( int price, int seats ) => price == -1 ? seats == -1 : price > 0 && seats >= -1;
			if ( CurrentPrice( token, Valid( firstPrice, firstSeats ) && Valid( secondPrice, secondSeats ) ) )
				Complete( (firstPrice, firstSeats, secondPrice, secondSeats) );
		}
	}

	/// <summary>Compare two distinct listings' passenger capacities in input order.
	/// Each count excludes the driver. Zero means driver only and -1 means unknown.
	/// Dispose when either selection changes or the view closes.</summary>
	public static bool TryRequestCapacityPair( string first, string second, Action<int, int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !CanReadListingPair( first, second ) ) return false;
		return new CapacityPairRequest( first, second, row => receive( row.First, row.Second ) ).TrySend( out request );
	}

	private sealed class CapacityPairRequest( string first, string second, Action<(int First, int Second)> receive )
		: PriceRequest<(int, int)>( receive )
	{
		protected override void Send( Guid token )
		{
			GameManager.VehicleCapacityPairReply += Reply;
			GameManager.ReadVehicleCapacityPair( first, second, token );
		}

		protected override void Unsubscribe() => GameManager.VehicleCapacityPairReply -= Reply;

		private void Reply( Guid token, int a, int b )
		{
			if ( CurrentPrice( token, a >= -1 && b >= -1 ) ) Complete( (a, b) );
		}
	}

	/// <summary>Read one exact model's positive catalog price or -1 if unavailable.
	/// Dispose when leaving the view or changing selection. This never reserves a vehicle.</summary>
	public static bool TryRequestListingPrice( string id, Action<int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !DrnFocus.Has || !AddonMetadata.ValidId( id ) ) return false;
		return new ListingPriceRequest( id, receive ).TrySend( out request );
	}

	/// <summary>Compare two distinct models in one catalog snapshot. Each price is positive
	/// or -1 for unavailable, in input order. Dispose on changing either selection or leaving.</summary>
	public static bool TryRequestPricePair( string first, string second, Action<int, int> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !CanReadListingPair( first, second ) ) return false;
		return new PricePairRequest( first, second, row => receive( row.First, row.Second ) ).TrySend( out request );
	}

	private abstract class PriceRequest<T>( Action<T> receive ) : InventoryActions.InventoryLookup<T>( receive )
	{
		private readonly long account = Connection.Local?.SteamId.Value ?? 0;
		private readonly string language = Game.Language?.SelectedCode;

		protected bool CurrentPrice( Guid token, bool valid )
		{
			if ( !Matches( token ) ) return false;
			if ( valid && DrnFocus.Has && Connection.Local?.SteamId.Value == account
				&& Game.Language?.SelectedCode == language ) return true;
			Dispose();
			return false;
		}

		protected static bool ValidPrice( int price ) => price == -1 || price > 0;
	}

	private sealed class PricePairRequest( string first, string second, Action<(int First, int Second)> receive )
		: PriceRequest<(int, int)>( receive )
	{
		protected override void Send( Guid token )
		{
			GameManager.VehiclePricePairReply += Reply;
			GameManager.ReadVehiclePricePair( first, second, token );
		}

		protected override void Unsubscribe() => GameManager.VehiclePricePairReply -= Reply;

		private void Reply( Guid token, int a, int b )
		{
			if ( CurrentPrice( token, ValidPrice( a ) && ValidPrice( b ) ) ) Complete( (a, b) );
		}
	}

	private sealed class ListingPriceRequest( string id, Action<int> receive ) : PriceRequest<int>( receive )
	{
		protected override void Send( Guid token )
		{
			GameManager.VehicleListingPriceReply += Reply;
			GameManager.ReadVehicleListingPrice( id, token );
		}

		protected override void Unsubscribe() => GameManager.VehicleListingPriceReply -= Reply;

		private void Reply( Guid token, string model, int price )
		{
			if ( CurrentPrice( token, model == id && ValidPrice( price ) ) ) Complete( price );
		}
	}

	/// <summary>Read up to three approved model IDs in listing order. Use an empty term to browse
	/// and -1 for no budget. True means local dispatch only. Dispose on filter, page, language
	/// or view change. A listing does not imply ownership or reserve a vehicle.</summary>
	public static bool TryRequestListingChoices( string term, int maximum, int page, bool french,
		Action<IReadOnlyList<string>> receive, out IDisposable request ) =>
		RequestListingChoices( term, maximum, page, french, null, receive, out request );

	/// <summary>Read listings designed for at least the given 1–8 passengers. Dispose when
	/// the search, passenger count, page, language or view changes. No vehicle is reserved.</summary>
	public static bool TryRequestListingChoices( string term, int maximum, int page, bool french, int passengers,
		Action<IReadOnlyList<string>> receive, out IDisposable request ) =>
		RequestListingChoices( term, maximum, page, french, passengers, receive, out request );

	private static bool RequestListingChoices( string term, int maximum, int page, bool french, int? passengers,
		Action<IReadOnlyList<string>> receive, out IDisposable request )
	{
		request = null;
		if ( receive is null || !DrnFocus.Has || passengers is < 1 or > 8 || maximum < -1 || page is < 1 or > 9999
			|| (term != "" && !InventorySearch.IsValidPhrase( term )) ) return false;
		return new ListingChoicesRequest( term, maximum, page, french, passengers, receive ).TrySend( out request );
	}

	private sealed class ListingChoicesRequest( string term, int maximum, int page, bool french, int? passengers,
		Action<IReadOnlyList<string>> callback ) : InventoryActions.CatalogChoicesRequest( callback )
	{
		protected override void Send( Guid token )
		{
			GameManager.VehicleListingChoicesReply += ReceiveModels;
			if ( passengers is int minimum )
				GameManager.RequestVehicleListingChoices( term, maximum, page, french, minimum, token );
			else GameManager.RequestVehicleListingChoices( term, maximum, page, french, token );
		}

		protected override void Unsubscribe() => GameManager.VehicleListingChoicesReply -= ReceiveModels;

		private void ReceiveModels( Guid token, string first, string second, string third )
		{
			if ( !DrnFocus.Has )
			{
				if ( Matches( token ) ) Dispose();
				return;
			}
			Reply( token, first, second, third, "" );
		}
	}

	/// <summary>Request a vehicle search page. True means local dispatch only.</summary>
	public static bool TryFind( string term, int page, bool french )
	{
		if ( page is < 1 or > 9999 || !InventorySearch.IsValidPhrase( term ) || !CanReadVehicleListings() ) return false;
		GameManager.SearchVehicles( term, page, french );
		return true;
	}
}
#endif
