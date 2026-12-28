#if !SERVER
using System;
using System.Linq;
using DarkRPNext.Client;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Api;

/// <summary>Explicit client actions for the personal garage and private vehicle listings.</summary>
public static partial class VehicleActions
{
	/// <summary>Open the garage page in the city menu. True means the menu began opening from idle;
	/// false when another menu or a text entry is open, or there is no live session.
	/// The host decides vehicle access.</summary>
	public static bool TryOpenGarage() => CanOpenGarage() && DrnGaragePage.TryOpen();

	/// <summary>Open the garage's Find tab with this exact lowercase N vehicle ID picked once the list arrives.
	/// True only indicates local opening. The host checks ownership.</summary>
	public static bool TryOpenGarageLookup( string vehicleId ) =>
		ValidGarageId( vehicleId ) && CanOpenGarage() && DrnGaragePage.TryOpenVehicle( vehicleId );

	/// <summary>Open the garage's Find tab searching for one canonical model ID. True reports
	/// local opening only. The player chooses whether to look up owned vehicles.</summary>
	public static bool TryOpenGarageModel( string modelId ) =>
		AddonMetadata.ValidId( modelId ) && CanOpenGarage() && DrnGaragePage.TryOpenModel( modelId );

	/// <summary>Open the garage's Borrowed passes tab. The reference must be a valid private pass reference,
	/// but the page has no single-pass field, so it is not prefilled. Opening does not verify, review or
	/// return a pass.</summary>
	public static bool TryOpenPassReturn( string reference ) =>
		ValidGarageId( reference ) && CanOpenGarage() && DrnGaragePage.TryOpenBorrowed();

	private static bool CanOpenGarage() => Networking.IsActive && !Game.IsOnMenu;

	/// <summary>Request up to three active owned cars with an empty driver seat and at least
	/// the requested number of free passenger seats. True means local dispatch only.</summary>
	public static bool TryFindGarageSeats( int passengers, int page, bool french )
	{
		if ( passengers is < 1 or > 8 || !ValidPage( page ) || !CanReadVehicleListings() ) return false;
		GameManager.FindGarageSeats( passengers, page, french );
		return true;
	}

	/// <summary>Search parked vehicles by authored passenger capacity only. True means local
	/// dispatch only. This neither retrieves a vehicle nor checks current vacancies.</summary>
	public static bool TryFindParkedGarageSeats( int passengers, int page, bool french )
	{
		if ( passengers is < 1 or > 8 || !ValidPage( page ) || !CanReadVehicleListings() ) return false;
		GameManager.FindParkedGarageSeats( passengers, page, french );
		return true;
	}

	/// <summary>Request private driver occupancy and passenger availability for an active owned car.
	/// True means local dispatch only. The read reserves no seat.</summary>
	public static bool TryRequestGarageSeats( string id, bool french )
	{
		if ( !ValidGarageId( id ) || !CanReadVehicleListings() ) return false;
		GameManager.ReadGarageSeats( id, french );
		return true;
	}

	/// <summary>Read one active owned vehicle by exact lowercase root ID. The callback reports
	/// driver availability, free passenger seats and total passenger seats. Unavailable is
	/// (false, -1, -1). Dispose on selection change or close. No seat is reserved.</summary>
	public static bool TryRequestOwnedSeats( string id, Action<bool, int, int> receive, out IDisposable request )
	{
		request = null;
		if ( !ValidGarageId( id ) || receive is null || !DrnFocus.Has ) return false;
		var sameGarage = GarageActions.CaptureGarageVisit();
		if ( !sameGarage() ) return false;
		return new OwnedSeatsRequest( id, sameGarage, row => receive( row.DriverFree, row.Free, row.Total ) )
			.TrySend( out request );
	}

	private sealed class OwnedSeatsRequest( string id, Func<bool> sameGarage,
		Action<(bool DriverFree, int Free, int Total)> receive ) : InventoryActions.InventoryLookup<(bool, int, int)>( receive )
	{
		protected override void Send( Guid token )
		{
			GameManager.OwnedSeatsReply += Reply;
			GameManager.ReadOwnedSeats( id, token );
		}

		protected override void Unsubscribe() => GameManager.OwnedSeatsReply -= Reply;

		private void Reply( Guid token, bool driverFree, int free, int total )
		{
			if ( !Matches( token ) ) return;
			if ( !DrnFocus.Has || !sameGarage() ) { Dispose(); return; }
			var valid = total == -1 ? !driverFree && free == -1 : free >= 0 && free <= total;
			if ( !valid ) { Dispose(); return; }
			Complete( (driverFree, free, total) );
		}
	}

	/// <summary>Find the nearest owned ride with a free driver seat and room for 1–8 passengers.
	/// Returns the exact root ID, free passenger seats and total passenger seats from one snapshot.
	/// Empty ID and two zeroes mean no match. Dispose on filter change or close. No seats are reserved.</summary>
	public static bool TryRequestNearestOwnedRide( int passengers, Action<string, int, int> receive, out IDisposable request ) =>
		RequestNearestRide( null, passengers, receive, out request );

	/// <summary>Limit the nearest ride search to one exact model and 1–8 requested passenger seats.
	/// A miss returns an empty root and zero counts. Dispose on model or party change.</summary>
	public static bool TryRequestNearestOwnedRide( string model, int passengers, Action<string, int, int> receive,
		out IDisposable request )
	{
		request = null;
		return AddonMetadata.ValidId( model ) && RequestNearestRide( model, passengers, receive, out request );
	}

	private static bool RequestNearestRide( string model, int passengers, Action<string, int, int> receive, out IDisposable request )
	{
		request = null;
		if ( passengers is < 1 or > 8 || receive is null || !DrnFocus.Has ) return false;
		var sameGarage = GarageActions.CaptureGarageVisit();
		if ( !sameGarage() ) return false;
		return new NearestOwnedRideRequest( model, passengers, sameGarage, row => receive( row.Id, row.Free, row.Total ) )
			.TrySend( out request );
	}

	private sealed class NearestOwnedRideRequest( string model, int passengers, Func<bool> sameGarage,
		Action<(string Id, int Free, int Total)> receive ) : InventoryActions.InventoryLookup<(string, int, int)>( receive )
	{
		protected override void Send( Guid token )
		{
			GameManager.NearestOwnedRideReply += Reply;
			if ( model is null ) GameManager.ReadNearestOwnedRide( passengers, token );
			else GameManager.ReadNearestOwnedModelRide( model, passengers, token );
		}

		protected override void Unsubscribe() => GameManager.NearestOwnedRideReply -= Reply;

		private void Reply( Guid token, string id, int free, int total )
		{
			if ( !Matches( token ) ) return;
			if ( !DrnFocus.Has || !sameGarage() ) { Dispose(); return; }
			var valid = id == "" ? free == 0 && total == 0
				: ValidGarageId( id ) && free >= passengers && free <= total;
			if ( !valid ) { Dispose(); return; }
			Complete( (id, free, total) );
		}
	}

	/// <summary>Request a direction and rounded distance in native units for one owned vehicle.
	/// Empty direction with -1 means unavailable. Dispose on selection change or close.</summary>
	public static bool TryRequestOwnedLocation( string id, Action<string, int> receive, out IDisposable request ) =>
		RequestLocation( id, GameManager.ReadOwnedLocation, receive, out request );

	/// <summary>Read the direction and rounded distance to one exact parked vehicle.
	/// Empty direction with -1 means unavailable. No active lookup or retrieval follows.
	/// Dispose on selection change or close.</summary>
	public static bool TryRequestOwnedParkedLocation( string id, Action<string, int> receive, out IDisposable request ) =>
		RequestLocation( id, GameManager.ReadOwnedParkedLocation, receive, out request );

	private static bool RequestLocation( string id, Action<string, Guid> read, Action<string, int> receive,
		out IDisposable request )
	{
		request = null;
		if ( !ValidGarageId( id ) || receive is null || !DrnFocus.Has ) return false;
		var sameGarage = GarageActions.CaptureGarageVisit();
		if ( !sameGarage() ) return false;
		return new OwnedLocationRequest( id, read, sameGarage, row => receive( row.Direction, row.Distance ) )
			.TrySend( out request );
	}

	// Active and parked reads share a reply event but each observer owns its own nonce.
	private sealed class OwnedLocationRequest( string id, Action<string, Guid> read, Func<bool> sameGarage,
		Action<(string Direction, int Distance)> receive ) : InventoryActions.InventoryLookup<(string, int)>( receive )
	{
		protected override void Send( Guid token )
		{
			GameManager.OwnedLocationReply += Reply;
			read( id, token );
		}

		protected override void Unsubscribe() => GameManager.OwnedLocationReply -= Reply;

		private void Reply( Guid token, string direction, int distance )
		{
			if ( !sameGarage() ) { Dispose(); return; }
			if ( !Matches( token ) ) return;
			var valid = direction == "" ? distance == -1 : distance >= 0
				&& direction is "near" or "north" or "south" or "east" or "west" or "above" or "below";
			if ( !valid || !DrnFocus.Has ) { Dispose(); return; }
			Complete( (direction, distance) );
		}
	}

	/// <summary>Read the designed passenger capacity of one parked vehicle by exact root ID.
	/// Zero means driver only. A value of -1 means unavailable. This says nothing about
	/// occupancy or retrieval. Dispose on selection change or close.</summary>
	public static bool TryRequestOwnedParkedCapacity( string id, Action<int> receive, out IDisposable request )
	{
		request = null;
		if ( !ValidGarageId( id ) || receive is null || !DrnFocus.Has ) return false;
		var sameGarage = GarageActions.CaptureGarageVisit();
		return sameGarage() && new ParkedCapacityRequest( id, sameGarage, receive ).TrySend( out request );
	}

	private sealed class ParkedCapacityRequest( string id, Func<bool> sameGarage, Action<int> receive )
		: InventoryActions.InventoryLookup<int>( receive )
	{
		protected override void Send( Guid token )
		{
			GameManager.OwnedParkedCapacityReply += Reply;
			GameManager.ReadOwnedParkedCapacity( id, token );
		}

		protected override void Unsubscribe() => GameManager.OwnedParkedCapacityReply -= Reply;

		private void Reply( Guid token, int passengers )
		{
			if ( !Matches( token ) ) return;
			if ( !DrnFocus.Has || !sameGarage() ) { Dispose(); return; }
			if ( passengers < -1 ) { Dispose(); return; }
			Complete( passengers );
		}
	}

	/// <summary>Find your nearest parked vehicle designed for at least the requested 1–8 passengers.
	/// Returns its exact root ID and designed passenger count, or an empty ID and -1 if unavailable.
	/// Dispose on filter change or close. This neither retrieves a vehicle nor checks occupancy.</summary>
	public static bool TryRequestNearestParkedRide( int passengers, Action<string, int> receive, out IDisposable request ) =>
		RequestNearestParkedRide( null, passengers, receive, out request );

	/// <summary>Search only the exact model for a parked vehicle designed for the requested 1–8 passengers.
	/// An empty root and -1 mean unavailable. Dispose on model or party change. No retrieval follows.</summary>
	public static bool TryRequestNearestParkedRide( string model, int passengers, Action<string, int> receive,
		out IDisposable request )
	{
		request = null;
		return AddonMetadata.ValidId( model ) && RequestNearestParkedRide( model, passengers, receive, out request );
	}

	private static bool RequestNearestParkedRide( string model, int passengers, Action<string, int> receive,
		out IDisposable request )
	{
		request = null;
		if ( passengers is < 1 or > 8 || receive is null || !DrnFocus.Has ) return false;
		var sameGarage = GarageActions.CaptureGarageVisit();
		if ( !sameGarage() ) return false;
		return new NearestParkedRideRequest( model, passengers, sameGarage, row => receive( row.Id, row.Total ) )
			.TrySend( out request );
	}

	private sealed class NearestParkedRideRequest( string model, int passengers, Func<bool> sameGarage,
		Action<(string Id, int Total)> receive ) : InventoryActions.InventoryLookup<(string, int)>( receive )
	{
		protected override void Send( Guid token )
		{
			GameManager.NearestParkedRideReply += Reply;
			if ( model is null ) GameManager.ReadNearestParkedRide( passengers, token );
			else GameManager.ReadNearestParkedRide( model, passengers, token );
		}

		protected override void Unsubscribe() => GameManager.NearestParkedRideReply -= Reply;

		private void Reply( Guid token, string id, int total )
		{
			if ( !Matches( token ) ) return;
			if ( !DrnFocus.Has || !sameGarage() ) { Dispose(); return; }
			var valid = id == "" ? total == -1 : ValidGarageId( id ) && total >= passengers;
			if ( !valid ) { Dispose(); return; }
			Complete( (id, total) );
		}
	}

	/// <summary>Ask for the selected garage vehicle's private driver policy.
	/// True only validates the exact lowercase root ID. The host checks ownership.</summary>
	public static bool TryRequestDriverAccess( string id, bool french )
	{
		if ( !ValidGarageId( id ) ) return false;

		GameManager.ReadDriverAccess( id, french );
		return true;
	}

	internal static bool ValidGarageId( string id ) => id is { Length: 32 }
		&& Guid.TryParseExact( id, "N", out var key ) && key != Guid.Empty && key.ToString( "N" ) == id;

	/// <summary>Request one private title for an exact owned vehicle. An empty reply means unavailable.
	/// Dispose the handle on selection change or teardown, even if the host never replies.</summary>
	public static bool TryRequestGarageTitle( string id, bool french, Action<string> receive, out IDisposable request )
	{
		request = null;
		if ( !ValidGarageId( id ) || receive is null || !DrnFocus.Has ) return false;
		var sameGarage = GarageActions.CaptureGarageVisit();
		if ( !sameGarage() ) return false;

		var pending = new TitleRequest( id, sameGarage, receive );
		request = pending;
		try
		{
			pending.Send( french );
			return true;
		}
		catch
		{
			pending.Dispose();
			request = null;
			return false;
		}
	}

	private sealed class TitleRequest( string id, Func<bool> sameGarage, Action<string> receive ) : IDisposable
	{
		private readonly Guid token = Guid.NewGuid();
		private Action<string> callback = receive;

		internal void Send( bool french )
		{
			GameManager.GarageTitleReply += Reply;
			GameManager.ReadGarageTitle( id, token, french );
		}

		private void Reply( Guid request, string vehicle, string title )
		{
			if ( callback is null ) return;
			if ( !sameGarage() )
			{
				Dispose();
				return;
			}
			if ( request != token || vehicle != id ) return;
			var deliver = callback;
			Dispose();
			// A faulty addon must not interrupt delivery to the native garage panel.
			try { deliver( title ?? "" ); }
			catch ( Exception ) { }
		}

		public void Dispose()
		{
			if ( callback is null ) return;
			callback = null;
			GameManager.GarageTitleReply -= Reply;
		}
	}

	/// <summary>Ask the host for private active and parked totals across all garage batches.
	/// The reply determines availability. This does not open or refresh the garage panel.</summary>
	public static void RequestGarageCapacity( bool french ) =>
		TryRequestGarageCapacity( french );

	/// <summary>Check active and parked totals privately. True means local dispatch only.</summary>
	public static bool TryRequestGarageCapacity( bool french )
	{
		if ( !CanReadVehicleListings() ) return false;
		GameManager.ReadGarageCapacity( french );
		return true;
	}

	/// <summary>Ask privately for the nearest eligible unoccupied active vehicle.
	/// The host checks availability. This does not select or move a vehicle.</summary>
	public static void RequestNearestActiveVehicle( bool french ) =>
		TryRequestNearestActiveVehicle( french );

	/// <summary>Check the nearest eligible active vehicle privately. True means local dispatch only.</summary>
	public static bool TryRequestNearestActiveVehicle( bool french )
	{
		if ( !CanReadVehicleListings() ) return false;
		GameManager.ReadNearestActiveVehicle( french );
		return true;
	}

	/// <summary>Ask privately for the nearest eligible unoccupied active vehicle of this exact model.
	/// True means local dispatch only. The host checks ownership and availability.</summary>
	public static bool TryRequestNearestActiveModel( string modelId, bool french )
	{
		if ( !AddonMetadata.ValidId( modelId ) || !CanReadVehicleListings() ) return false;
		GameManager.ReadNearestActiveModel( modelId, french );
		return true;
	}

	/// <summary>Ask for the nearest eligible parked vehicle in a private reply.
	/// This does not select, retrieve or move a vehicle.</summary>
	public static void RequestNearestParkedVehicle( bool french ) =>
		TryRequestNearestParkedVehicle( french );

	/// <summary>Check the nearest eligible parked vehicle privately. True means local dispatch only.</summary>
	public static bool TryRequestNearestParkedVehicle( bool french )
	{
		if ( !CanReadVehicleListings() ) return false;
		GameManager.ReadNearestParkedVehicle( french );
		return true;
	}

	/// <summary>Ask privately for the nearest eligible parked vehicle of this exact model.
	/// True means local dispatch only. This does not select or retrieve a vehicle.</summary>
	public static bool TryRequestNearestParkedModel( string modelId, bool french )
	{
		if ( !AddonMetadata.ValidId( modelId ) || !CanReadVehicleListings() ) return false;
		GameManager.ReadNearestParkedModel( modelId, french );
		return true;
	}

	/// <summary>Ask for the caller's private driver lock totals across active and parked vehicles.
	/// This read leaves locks and guest access unchanged.</summary>
	public static void RequestGarageLockSummary( bool french ) =>
		GameManager.ReadGarageLockSummary( french );

	/// <summary>Request private active slot usage by model. True means local dispatch only.</summary>
	public static bool TryRequestActiveGarageUsage( int page, bool french )
	{
		if ( !ValidPage( page ) || !CanReadVehicleListings() ) return false;
		GameManager.ReadActiveGarageUsage( page, french );
		return true;
	}

	/// <summary>Request private parked slot usage by model. True means local dispatch only.</summary>
	public static bool TryRequestParkedGarageUsage( int page, bool french )
	{
		if ( !ValidPage( page ) || !CanReadVehicleListings() ) return false;
		GameManager.ReadParkedGarageUsage( page, french );
		return true;
	}

	/// <summary>Request a private page of up to three owned vehicle titles without selecting a vehicle.
	/// True means local dispatch only. The host determines ownership and page availability.</summary>
	public static bool TryRequestGarageTitles( int page, bool french )
	{
		if ( !ValidPage( page ) || !CanReadVehicleListings() ) return false;
		GameManager.ReadGarageTitles( page, french );
		return true;
	}

	/// <summary>Request up to three active or parked owner titles with guest access locked.
	/// True indicates a valid page number. The host checks ownership and current locks.</summary>
	public static bool TryRequestLockedGarageTitles( int page, bool french )
	{
		if ( !ValidPage( page ) ) return false;
		GameManager.ReadLockedGarageTitles( page, french );
		return true;
	}

	/// <summary>Request up to three owned vehicle IDs for an exact model and parking state,
	/// including untitled vehicles. True means local dispatch only. No vehicle is selected.</summary>
	public static bool TryRequestGarageModelMatches( string modelId, bool parked, int page, bool french )
	{
		if ( !ValidPage( page ) || !AddonMetadata.ValidId( modelId ) || !CanReadVehicleListings() ) return false;
		GameManager.ReadGarageModelMatches( modelId, parked, page, french );
		return true;
	}

	/// <summary>Request up to three owned titles for one exact model and parking state.
	/// True means local dispatch only. No vehicle is selected.</summary>
	public static bool TryRequestGarageModelTitles( string modelId, bool parked, int page, bool french )
	{
		if ( !ValidPage( page ) || !AddonMetadata.ValidId( modelId ) || !CanReadVehicleListings() ) return false;
		GameManager.ReadGarageModelTitles( modelId, parked, page, french );
		return true;
	}

	/// <summary>Request private active and parked counts by full English or French garage title.
	/// True means local dispatch only. The host checks ownership and matching vehicles.</summary>
	public static bool TryRequestGarageLabelMatches( string text, bool french )
	{
		if ( !ValidGarageLabel( text ) || !CanReadVehicleListings() ) return false;
		GameManager.ReadGarageLabelMatches( text, french );
		return true;
	}

	/// <summary>Ask privately for the nearest owned vehicle matching a full English or French
	/// title among active vehicles (false) or parked vehicles (true). True means local dispatch only.</summary>
	public static bool TryRequestNearestGarageLabel( string text, bool parked, bool french )
	{
		if ( !ValidGarageLabel( text ) || !CanReadVehicleListings() ) return false;
		GameManager.ReadNearestGarageLabel( text, parked, french );
		return true;
	}

	/// <summary>Request one private page of owned vehicles matching the full title.
	/// True means local dispatch only. No vehicle is selected and no summary is requested.</summary>
	public static bool TryRequestGarageLabelPage( string text, int page, bool french )
	{
		if ( !ValidPage( page ) || !ValidGarageLabel( text ) || !CanReadVehicleListings() ) return false;
		GameManager.ReadGarageLabelPage( text, page, french );
		return true;
	}

	/// <summary>Request private matches for a full title among owned vehicles with guest access locked.
	/// True indicates local label validation only. The host checks current locks and ownership.</summary>
	public static bool TryRequestLockedGarageLabelMatches( string text, bool french )
	{
		if ( !ValidGarageLabel( text ) ) return false;
		GameManager.ReadLockedGarageLabelMatches( text, french );
		return true;
	}

	internal static bool ValidGarageLabel( string text )
	{
		if ( text is null || text.Length > 64 || text.Any( char.IsControl ) ) return false;
		string label;
		try { label = text.Trim( ' ' ).Normalize(); }
		catch ( ArgumentException ) { return false; }
		return AddonMetadata.Plain( label, 32 ) && label.Count( char.IsDigit ) < 17
			&& label.All( c => char.IsLetterOrDigit( c ) || " -'’.".Contains( c ) );
	}

	/// <summary>Request one page of listed vehicles without a price filter. True means local dispatch only.</summary>
	public static bool TryRequestPage( int page )
	{
		if ( !ValidPage( page ) || !CanReadVehicleListings() ) return false;
		GameManager.BrowseVehicles( page );
		return true;
	}

	/// <summary>Request one page at or below a nonnegative maximum price, including zero.
	/// True means local dispatch only.</summary>
	public static bool TryRequestBudgetPage( int maximumPrice, int page )
	{
		if ( maximumPrice < 0 || !ValidPage( page ) || !CanReadVehicleListings() ) return false;
		GameManager.BrowseVehicleBudget( maximumPrice, page );
		return true;
	}

	private static bool ValidPage( int page ) => page is >= 1 and <= int.MaxValue / 3;
}
#endif
