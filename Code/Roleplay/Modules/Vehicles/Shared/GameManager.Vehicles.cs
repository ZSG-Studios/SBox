public sealed partial class GameManager
{
	/// <summary>Read the direction and rounded distance in native units to one unoccupied active owned car.</summary>
	public static void ReadOwnedLocation( string id, Guid request )
	{
#if !SERVER
		if ( Current?.TryAnswerDevLocation( id, request ) == true ) return;
#endif
		if ( request != Guid.Empty ) Current?.RequestOwnedLocation( id, request );
	}

	[Rpc.Host]
	private void RequestOwnedLocation( string id, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty && TryLocateOwned( Rpc.Caller, id, request ) ) return;
		if ( request != Guid.Empty )
			ReadGarageOverview( Rpc.Caller, false, id ?? string.Empty, locationRequest: request );
#endif
	}

	/// <summary>Read direction and native distance to one approved parked vehicle through OwnedLocationReply.</summary>
	public static void ReadOwnedParkedLocation( string id, Guid request )
	{
#if !SERVER
		if ( Current?.TryAnswerDevLocation( id, request ) == true ) return;
#endif
		if ( request != Guid.Empty ) Current?.RequestOwnedParkedLocation( id, request );
	}

	[Rpc.Host]
	private void RequestOwnedParkedLocation( string id, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty && TryLocateOwned( Rpc.Caller, id, request ) ) return;
		if ( request != Guid.Empty )
			ReadGarageOverview( Rpc.Caller, false, id ?? string.Empty, locationRequest: request, locationParked: true );
#endif
	}

#if !SERVER
	/// <summary>Request, near/north/south/east/west/above/below and distance. Unavailable is an empty direction and -1.</summary>
	internal static event Action<Guid, string, int> OwnedLocationReply;
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveOwnedLocation( Guid recipient, Guid request, string direction, int distance )
	{
#if !SERVER
		if ( request == Guid.Empty || Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) ) return;
		if ( direction == "" ? distance != -1 : distance < 0 ||
			direction is not ("near" or "north" or "south" or "east" or "west" or "above" or "below") ) return;
		OwnedLocationReply?.Invoke( request, direction, distance );
#endif
	}

	/// <summary>Privately request the nearest eligible owned root in one state, or an empty ID if none match.</summary>
	public static void RequestNearestGarageChoice( bool parked, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestNearestGarageSnapshot( parked, request );
	}

	[Rpc.Host]
	private void RequestNearestGarageSnapshot( bool parked, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty )
			ReadGarageOverview( Rpc.Caller, false, null, nearestParked: parked, nearestRequest: request );
#endif
	}

	/// <summary>Find the nearest empty assigned car with an unlocked guest driver seat and no current pass.</summary>
	public static void RequestNearestUnlockedGarageChoice( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestNearestUnlockedGarageSnapshot( request );
	}

	[Rpc.Host]
	private void RequestNearestUnlockedGarageSnapshot( Guid request )
	{
#if SERVER
		if ( request != Guid.Empty )
			ReadGarageOverview( Rpc.Caller, false, null, nearestParked: false, nearestRequest: request, nearestUnlocked: true );
#endif
	}

	/// <summary>Find an empty shareable active car with at least the requested number of free passenger seats.</summary>
	public static void RequestNearestUnlockedSeatChoice( int passengers, Guid request )
	{
		if ( request != Guid.Empty && passengers is >= 1 and <= 8 )
			Current?.RequestNearestUnlockedSeatSnapshot( passengers, request );
	}

	[Rpc.Host]
	private void RequestNearestUnlockedSeatSnapshot( int passengers, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty && passengers is >= 1 and <= 8 )
			ReadGarageOverview( Rpc.Caller, false, null, nearestParked: false, nearestRequest: request,
				nearestPassengers: passengers, nearestUnlocked: true );
#endif
	}

	/// <summary>Find the nearest empty shareable active car of one exact model with room for 1–8 passengers.</summary>
	public static void RequestNearestUnlockedModelSeatChoice( string modelId, int passengers, Guid request )
	{
		if ( ValidUnlockedModelSeatRequest( modelId, passengers, request ) )
			Current?.RequestNearestUnlockedModelSeatSnapshot( modelId, passengers, request );
	}

	private static bool ValidUnlockedModelSeatRequest( string modelId, int passengers, Guid request ) =>
		request != Guid.Empty && passengers is >= 1 and <= 8 && DarkRPNext.AddonMetadata.ValidId( modelId );

	[Rpc.Host]
	private void RequestNearestUnlockedModelSeatSnapshot( string modelId, int passengers, Guid request )
	{
#if SERVER
		if ( ValidUnlockedModelSeatRequest( modelId, passengers, request ) )
			ReadGarageOverview( Rpc.Caller, false, null, nearestParked: false, nearestModel: modelId,
				nearestRequest: request, nearestPassengers: passengers, nearestUnlocked: true );
#endif
	}

	/// <summary>Find your nearest parked vehicle by design capacity. Request 1–8 passengers. Availability and retrieval are unchecked.</summary>
	public static void ReadNearestParkedRide( int passengers, Guid request )
	{
		if ( request != Guid.Empty && passengers is >= 1 and <= 8 )
			Current?.RequestNearestParkedRide( passengers, request );
	}

	[Rpc.Host]
	private void RequestNearestParkedRide( int passengers, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty && passengers is >= 1 and <= 8 )
			ReadGarageOverview( Rpc.Caller, false, null, nearestParked: true, nearestRequest: request,
				nearestPassengers: passengers, nearestRide: true );
#endif
	}

	/// <summary>Find your nearest parked vehicle of one exact model by design capacity for 1–8 passengers.</summary>
	public static void ReadNearestParkedRide( string model, int passengers, Guid request )
	{
		if ( request != Guid.Empty && passengers is >= 1 and <= 8 && DarkRPNext.AddonMetadata.ValidId( model ) )
			Current?.RequestNearestParkedModelRide( model, passengers, request );
	}

	[Rpc.Host]
	private void RequestNearestParkedModelRide( string model, int passengers, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty && passengers is >= 1 and <= 8 && DarkRPNext.AddonMetadata.ValidId( model ) )
			ReadGarageOverview( Rpc.Caller, false, null, nearestParked: true, nearestModel: model,
				nearestRequest: request, nearestPassengers: passengers, nearestRide: true );
#endif
	}

#if !SERVER
	/// <summary>Request, parked root and authored passenger capacity. Unavailable is an empty ID and -1.</summary>
	internal static event Action<Guid, string, int> NearestParkedRideReply;
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveNearestParkedRide( Guid recipient, Guid request, string id, int total )
	{
#if !SERVER
		if ( request == Guid.Empty || Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) ) return;
		if ( id == string.Empty ? total != -1 : total < 1 || !Guid.TryParseExact( id, "N", out var root )
			|| root == Guid.Empty || root.ToString( "N" ) != id ) return;
		NearestParkedRideReply?.Invoke( request, id, total );
#endif
	}

	/// <summary>Find your nearest active ride of one exact model with a free driver seat and room for 1–8 passengers.</summary>
	public static void ReadNearestOwnedModelRide( string model, int passengers, Guid request )
	{
		if ( request != Guid.Empty && passengers is >= 1 and <= 8 && DarkRPNext.AddonMetadata.ValidId( model ) )
			Current?.RequestNearestOwnedModelRide( model, passengers, request );
	}

	[Rpc.Host]
	private void RequestNearestOwnedModelRide( string model, int passengers, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty && passengers is >= 1 and <= 8 && DarkRPNext.AddonMetadata.ValidId( model ) )
			ReadGarageOverview( Rpc.Caller, false, null, nearestParked: false, nearestModel: model,
				nearestRequest: request, nearestPassengers: passengers, nearestRide: true );
#endif
	}

	/// <summary>Find your nearest active ride with a free driver seat and 1–8 requested passenger seats.</summary>
	public static void ReadNearestOwnedRide( int passengers, Guid request )
	{
		if ( request != Guid.Empty && passengers is >= 1 and <= 8 )
			Current?.RequestNearestOwnedRide( passengers, request );
	}

	[Rpc.Host]
	private void RequestNearestOwnedRide( int passengers, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty && passengers is >= 1 and <= 8 )
			ReadGarageOverview( Rpc.Caller, false, null, nearestParked: false, nearestRequest: request,
				nearestPassengers: passengers, nearestRide: true );
#endif
	}

#if !SERVER
	/// <summary>Request, vehicle root, free and total passenger seats. A miss has an empty root and zero counts.</summary>
	internal static event Action<Guid, string, int, int> NearestOwnedRideReply;
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveNearestOwnedRide( Guid recipient, Guid request, string id, int free, int total )
	{
#if !SERVER
		if ( request == Guid.Empty || Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) ) return;
		if ( id == string.Empty ? free != 0 || total != 0
			: free < 1 || free > total || !Guid.TryParseExact( id, "N", out var root ) || root == Guid.Empty || root.ToString( "N" ) != id ) return;
		NearestOwnedRideReply?.Invoke( request, id, free, total );
#endif
	}

	/// <summary>Request the nearest owned active car with a free driver seat and 1–8 requested free passenger seats.</summary>
	public static void RequestNearestSeatChoice( int passengers, Guid request )
	{
		if ( request != Guid.Empty && passengers is >= 1 and <= 8 )
			Current?.RequestNearestSeatSnapshot( passengers, request );
	}

	[Rpc.Host]
	private void RequestNearestSeatSnapshot( int passengers, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty && passengers is >= 1 and <= 8 )
			ReadGarageOverview( Rpc.Caller, false, null, nearestParked: false, nearestRequest: request, nearestPassengers: passengers );
#endif
	}

	/// <summary>Request the nearest owned active car of one exact model with a free driver seat and 1–8 free passenger seats requested.</summary>
	public static void RequestNearestModelSeatChoice( string modelId, int passengers, Guid request )
	{
		if ( request != Guid.Empty && passengers is >= 1 and <= 8 )
			Current?.RequestNearestModelSeatSnapshot( modelId, passengers, request );
	}

	[Rpc.Host]
	private void RequestNearestModelSeatSnapshot( string modelId, int passengers, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty && passengers is >= 1 and <= 8 )
			ReadGarageOverview( Rpc.Caller, false, null, nearestParked: false, nearestModel: modelId ?? string.Empty,
				nearestRequest: request, nearestPassengers: passengers );
#endif
	}

	/// <summary>Find your nearest parked car with this exact title and enough authored passenger seats.</summary>
	public static void RequestNearestParkedLabelSeats( string text, int passengers, Guid request )
	{
		if ( request != Guid.Empty && passengers is >= 1 and <= 8 && !string.IsNullOrWhiteSpace( text ) )
			Current?.RequestNearestParkedLabelSeatSnapshot( text, passengers, request );
	}

	[Rpc.Host]
	private void RequestNearestParkedLabelSeatSnapshot( string text, int passengers, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty && passengers is >= 1 and <= 8 && !string.IsNullOrWhiteSpace( text ) )
			ReadGarageOverview( Rpc.Caller, false, null, labelQuery: text, nearestParked: true,
				nearestRequest: request, nearestPassengers: passengers );
#endif
	}

	/// <summary>Find your nearest active car with this exact title, a free driver seat and enough free passenger seats.</summary>
	public static void RequestNearestGarageLabelSeats( string text, int passengers, Guid request )
	{
		if ( request != Guid.Empty && passengers is >= 1 and <= 8 && !string.IsNullOrWhiteSpace( text ) )
			Current?.RequestNearestGarageLabelSeatSnapshot( text, passengers, request );
	}

	[Rpc.Host]
	private void RequestNearestGarageLabelSeatSnapshot( string text, int passengers, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty && passengers is >= 1 and <= 8 && !string.IsNullOrWhiteSpace( text ) )
			ReadGarageOverview( Rpc.Caller, false, null, labelQuery: text, nearestParked: false,
				nearestRequest: request, nearestPassengers: passengers );
#endif
	}

	/// <summary>Request the nearest eligible owned root matching a full English or French title in one scope.</summary>
	public static void RequestNearestGarageLabelChoice( string text, bool parked, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestNearestGarageLabelSnapshot( text, parked, request );
	}

	[Rpc.Host]
	private void RequestNearestGarageLabelSnapshot( string text, bool parked, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty )
			ReadGarageOverview( Rpc.Caller, false, null, labelQuery: text ?? string.Empty, nearestParked: parked,
				nearestRequest: request );
#endif
	}

	/// <summary>Request the nearest eligible owned root of one exact model in the specified state.</summary>
	public static void RequestNearestGarageModelChoice( string modelId, bool parked, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestNearestGarageModelSnapshot( modelId, parked, request );
	}

	[Rpc.Host]
	private void RequestNearestGarageModelSnapshot( string modelId, bool parked, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty )
			ReadGarageOverview( Rpc.Caller, false, null, nearestParked: parked, nearestModel: modelId ?? string.Empty,
				nearestRequest: request );
#endif
	}

#if !SERVER
	internal static event Action<Guid, string> NearestGarageChoiceReply;
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveNearestGarageChoice( Guid recipient, Guid request, string id )
	{
#if !SERVER
		if ( request == Guid.Empty || Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) ) return;
		if ( id != string.Empty && (!Guid.TryParseExact( id, "N", out var root ) || root == Guid.Empty || root.ToString( "N" ) != id) ) return;
		NearestGarageChoiceReply?.Invoke( request, id );
#endif
	}

	[ConCmd( "rp_garage_nearest", Help = "rp_garage_nearest active|parked [french] [modelId]. Read your nearest eligible vehicle privately in private replies (P). Use true or fr for French, false or en for English. Only parked accepts an exact model after the language, e.g. rp_garage_nearest parked en millhaven.market_cart. No retrieval." )]
	public static void GarageNearestCommand( string scope, string french = "false", string modelId = null )
	{
		if ( !TryGarageLanguage( french, out var useFrench ) ) return;
		switch ( scope )
		{
			case "active" when modelId is null: ReadNearestActiveVehicle( useFrench ); break;
			case "parked" when modelId is null: ReadNearestParkedVehicle( useFrench ); break;
			case "parked" when DarkRPNext.AddonMetadata.ValidId( modelId ): ReadNearestParkedModel( modelId, useFrench ); break;
		}
	}

	/// <summary>Privately locate the nearest eligible unoccupied active vehicle.</summary>
	public static void ReadNearestActiveVehicle( bool french ) => Current?.RequestNearestActiveVehicle( french );

	[Rpc.Host]
	private void RequestNearestActiveVehicle( bool french )
	{
#if SERVER
		ReadGarageOverview( Rpc.Caller, french, null, nearestParked: false );
#endif
	}

	/// <summary>Locate your nearest eligible vehicle with this full English or French title in one scope.</summary>
	internal static void ReadNearestGarageLabel( string text, bool parked, bool french ) =>
		Current?.RequestNearestGarageLabel( text, parked, french );

	[Rpc.Host]
	private void RequestNearestGarageLabel( string text, bool parked, bool french )
	{
#if SERVER
		ReadGarageOverview( Rpc.Caller, french, null, labelQuery: text ?? string.Empty, nearestParked: parked );
#endif
	}

	/// <summary>Privately locate the nearest eligible unoccupied active vehicle of one exact model.</summary>
	internal static void ReadNearestActiveModel( string modelId, bool french ) =>
		Current?.RequestNearestActiveModel( modelId, french );

	[Rpc.Host]
	private void RequestNearestActiveModel( string modelId, bool french )
	{
#if SERVER
		ReadGarageOverview( Rpc.Caller, french, null, nearestParked: false, nearestModel: modelId ?? string.Empty );
#endif
	}

	/// <summary>Privately locate the nearest eligible parked vehicle without retrieving it.</summary>
	public static void ReadNearestParkedVehicle( bool french ) => Current?.RequestNearestParkedVehicle( french );

	[Rpc.Host]
	private void RequestNearestParkedVehicle( bool french )
	{
#if SERVER
		ReadGarageOverview( Rpc.Caller, french, null, nearestParked: true );
#endif
	}

	/// <summary>Privately locate the nearest eligible parked vehicle of one exact canonical model ID.</summary>
	public static void ReadNearestParkedModel( string modelId, bool french ) =>
		Current?.RequestNearestParkedModel( modelId, french );

	[Rpc.Host]
	private void RequestNearestParkedModel( string modelId, bool french )
	{
#if SERVER
		ReadGarageOverview( Rpc.Caller, french, null, nearestParked: true, nearestModel: modelId ?? string.Empty );
#endif
	}

	/// <summary>Privately count assigned driver seat policies and live passes suspended by guest locks.</summary>
	public static void ReadGarageLockSummary( bool french ) => Current?.RequestGarageLockSummary( french );

	[Rpc.Host]
	private void RequestGarageLockSummary( bool french )
	{
#if SERVER
		ReadGarageOverview( Rpc.Caller, french, null, lockSummary: true );
#endif
	}

	[ConCmd( "rp_garage_seats", Help = "rp_garage_seats active|parked <passengers 1-8> [page] [french]. Active requires a free driver seat and enough free passenger seats. Parked checks design capacity only. Pages start at 1. Try rp_garage_seats active 3 1 fr. Use true or fr for French, false or en for English. Read the answer in private replies (P)." )]
	public static void GarageSeatsCommand( string mode, string passengers, string page = "1", string french = "false" )
	{
		if ( passengers is not { Length: 1 } || passengers[0] is < '1' or > '8'
			|| !TryGaragePage( page, out var number ) || !TryGarageLanguage( french, out var useFrench ) ) return;
		var minimum = passengers[0] - '0';
		switch ( mode )
		{
			case "active": FindGarageSeats( minimum, number, useFrench ); break;
			case "parked": FindParkedGarageSeats( minimum, number, useFrench ); break;
		}
	}

	/// <summary>List assigned active vehicles with an empty driver seat and room for 1–8 passengers. Pages start at one.</summary>
	public static void FindGarageSeats( int passengers, int page, bool french ) =>
		Current?.RequestGarageSeatSearch( passengers, page, french );

	[Rpc.Host]
	private void RequestGarageSeatSearch( int passengers, int page, bool french )
	{
#if SERVER
		ReadGarageOverview( Rpc.Caller, french, null, seatSearch: (passengers, page, false) );
#endif
	}

	/// <summary>List parked assignments by authored passenger capacity only. No retrieval or entry check.</summary>
	public static void FindParkedGarageSeats( int passengers, int page, bool french ) =>
		Current?.RequestParkedGarageSeatSearch( passengers, page, french );

	[Rpc.Host]
	private void RequestParkedGarageSeatSearch( int passengers, int page, bool french )
	{
#if SERVER
		ReadGarageOverview( Rpc.Caller, french, null, seatSearch: (passengers, page, true) );
#endif
	}

	/// <summary>Request three owned IDs by free passenger seats when active or design capacity when parked.</summary>
	public static void RequestGarageSeatChoices( int passengers, bool parked, int page, bool french, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestGarageSeatChoicePage( passengers, parked, page, french, request );
	}

	[Rpc.Host]
	private void RequestGarageSeatChoicePage( int passengers, bool parked, int page, bool french, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty )
			ReadGarageOverview( Rpc.Caller, french, null, seatSearch: (passengers, page, parked), modelRequest: request );
#endif
	}

	[ConCmd( "rp_garage_inspect_owned", Help = "rp_garage_inspect_owned seats|driver|issued <vehicleId> [french]. Use your 32 lowercase hex vehicle ID for active seats, driver access or an issued pass. Borrowed return codes do not apply. Use true or fr for French, false or en for English. Read the answer in private replies (P)." )]
	public static void GarageInspectOwnedCommand( string mode, string vehicleId, string french = "false" )
	{
		if ( !TryGarageLanguage( french, out var useFrench ) || vehicleId is not { Length: 32 }
			|| !Guid.TryParseExact( vehicleId, "N", out var root ) || root == Guid.Empty || root.ToString( "N" ) != vehicleId ) return;
		switch ( mode )
		{
			case "seats": ReadGarageSeats( vehicleId, useFrench ); break;
			case "driver": ReadDriverAccess( vehicleId, useFrench ); break;
			case "issued": ReadIssuedPass( vehicleId, useFrench ); break;
		}
	}

	/// <summary>Read the authored passenger capacity of one parked vehicle. Availability and retrieval are unchecked.</summary>
	public static void ReadOwnedParkedCapacity( string id, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestOwnedParkedCapacity( id, request );
	}

	[Rpc.Host]
	private void RequestOwnedParkedCapacity( string id, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty )
			ReadGarageOverview( Rpc.Caller, false, id ?? string.Empty, seatsOnly: true, seatsRequest: request, parkedCapacity: true );
#endif
	}

#if !SERVER
	/// <summary>Request and authored passenger count, or -1 when unavailable.</summary>
	internal static event Action<Guid, int> OwnedParkedCapacityReply;
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveOwnedParkedCapacity( Guid recipient, Guid request, int passengers )
	{
#if !SERVER
		if ( request == Guid.Empty || Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) || passengers < -1 ) return;
		OwnedParkedCapacityReply?.Invoke( request, passengers );
#endif
	}

	/// <summary>Read the driver and passenger seat counts for one active owned vehicle.</summary>
	public static void ReadOwnedSeats( string id, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestOwnedSeats( id, request );
	}

	[Rpc.Host]
	private void RequestOwnedSeats( string id, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty )
			ReadGarageOverview( Rpc.Caller, false, id ?? string.Empty, seatsOnly: true, seatsRequest: request );
#endif
	}

#if !SERVER
	/// <summary>Request, driver free, free passenger seats and total passenger seats. Unavailable is false, -1, -1.</summary>
	internal static event Action<Guid, bool, int, int> OwnedSeatsReply;
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveOwnedSeats( Guid recipient, Guid request, bool driverFree, int free, int total )
	{
#if !SERVER
		if ( request == Guid.Empty || Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) ) return;
		if ( total == -1 ? driverFree || free != -1 : free < 0 || free > total ) return;
		OwnedSeatsReply?.Invoke( request, driverFree, free, total );
#endif
	}

	/// <summary>Privately check driver occupancy and free passenger chairs on an active assigned vehicle.</summary>
	public static void ReadGarageSeats( string id, bool french ) => Current?.RequestGarageSeats( id, french );

	[Rpc.Host]
	private void RequestGarageSeats( string id, bool french )
	{
#if SERVER
		ReadGarageOverview( Rpc.Caller, french, id ?? string.Empty, seatsOnly: true );
#endif
	}

	/// <summary>Request a private summary of the selected vehicle's driver policy and current pass.</summary>
	public static void ReadDriverAccess( string id, bool french ) => Current?.RequestDriverAccess( id, french );

	[Rpc.Host]
	private void RequestDriverAccess( string id, bool french )
	{
#if SERVER
		ShowDriverAccess( Rpc.Caller, id, french );
#endif
	}

	[ConCmd( "rp_garage_find", Help = "rp_garage_find all|locked \"full title\" [french]. Count owned active and parked vehicles by English or French title. Use locked for guest access locks only. Try rp_garage_find locked \"Harbor Van\" fr. Use true or fr for French, false or en for English. Read the answer in private replies (P)." )]
	public static void GarageFindCommand( string mode, string label, string french = "false" )
	{
		if ( !TryGarageLanguage( french, out var useFrench ) || label is null || label.Length > 64
			|| string.IsNullOrWhiteSpace( label ) ) return;
		foreach ( var character in label )
			if ( char.IsControl( character ) ) return;
		switch ( mode )
		{
			case "all": ReadGarageLabelMatches( label, useFrench ); break;
			case "locked": ReadLockedGarageLabelMatches( label, useFrench ); break;
		}
	}

	/// <summary>Read private active and parked totals for a full English or French marker title.</summary>
	public static void ReadGarageLabelMatches( string text, bool french ) => Current?.RequestGarageLabelMatches( text, french );

	/// <summary>Request active and parked counts for one full English or French owner title.</summary>
	internal static void ReadGarageLabelCounts( string text, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestGarageLabelCounts( text, request );
	}

	[Rpc.Host]
	private void RequestGarageLabelCounts( string text, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty )
			ReadGarageOverview( Rpc.Caller, false, null, labelQuery: text ?? string.Empty, labelCountRequest: request );
#endif
	}

#if !SERVER
	internal static event Action<Guid, int, int> GarageLabelCountsReply;
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveGarageLabelCounts( Guid recipient, Guid request, int active, int parked )
	{
#if !SERVER
		if ( request == Guid.Empty || Connection.Local?.Id != recipient || !HasLocalRecipient( recipient )
			|| active < 0 || parked < 0 ) return;
		GarageLabelCountsReply?.Invoke( request, active, parked );
#endif
	}

	/// <summary>Privately page through owned active and parked IDs matching one full English or French title.</summary>
	internal static void ReadGarageLabelPage( string text, int page, bool french )
	{
		if ( page >= 1 && page <= int.MaxValue / 3 ) Current?.RequestGarageLabelPage( text, page, french );
	}

	[Rpc.Host]
	private void RequestGarageLabelPage( string text, int page, bool french )
	{
#if SERVER
		if ( page >= 1 && page <= int.MaxValue / 3 )
			ReadGarageOverview( Rpc.Caller, french, null, labelQuery: text ?? string.Empty, titlePage: page );
#endif
	}

	/// <summary>Request the first three owned root IDs matching a full English or French marker label.</summary>
	public static void RequestGarageLabelChoices( string label, bool french, Guid request ) =>
		RequestGarageLabelChoices( label, 1, french, request );

	/// <summary>Page through active and parked matches using a fresh request ID for each page.</summary>
	public static void RequestGarageLabelChoices( string label, int page, bool french, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestGarageLabelChoicePage( label, page, french, request );
	}

	[Rpc.Host]
	private void RequestGarageLabelChoicePage( string label, int page, bool french, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty && page >= 1 && page <= int.MaxValue / 3 )
			ReadGarageOverview( Rpc.Caller, french, null, labelQuery: label ?? string.Empty, titlePage: page, modelRequest: request );
#endif
	}

	/// <summary>Request only locked owned roots matching a full English or French marker title.</summary>
	public static void RequestLockedGarageLabelChoices( string label, int page, bool french, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestLockedGarageLabelChoicePage( label, page, french, request );
	}

	[Rpc.Host]
	private void RequestLockedGarageLabelChoicePage( string label, int page, bool french, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty && page >= 1 && page <= int.MaxValue / 3 )
			ReadGarageOverview( Rpc.Caller, french, null, labelQuery: label ?? string.Empty, titlePage: page, lockedOnly: true, modelRequest: request );
#endif
	}

	[Rpc.Host]
	private void RequestGarageLabelMatches( string text, bool french )
	{
#if SERVER
		ReadGarageOverview( Rpc.Caller, french, null, text ?? string.Empty );
#endif
	}

	/// <summary>Count owned cars with guest access locked and a matching full English or French title.</summary>
	public static void ReadLockedGarageLabelMatches( string text, bool french ) =>
		Current?.RequestLockedGarageLabelMatches( text, french );

	[Rpc.Host]
	private void RequestLockedGarageLabelMatches( string text, bool french )
	{
#if SERVER
		ReadGarageOverview( Rpc.Caller, french, null, text ?? string.Empty, lockedOnly: true );
#endif
	}

	/// <summary>Browse three authored titles per private page, starting at one.</summary>
	public static void ReadGarageTitles( int page, bool french ) => Current?.RequestGarageTitles( page, french );

	[Rpc.Host]
	private void RequestGarageTitles( int page, bool french )
	{
#if SERVER
		ReadGarageOverview( Rpc.Caller, french, null, titlePage: page );
#endif
	}

	/// <summary>Request the owned roots in the same order as the locked title page.</summary>
	public static void RequestLockedGarageChoices( int page, bool french, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestLockedGarageChoicePage( page, french, request );
	}

	[Rpc.Host]
	private void RequestLockedGarageChoicePage( int page, bool french, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty && page >= 1 && page <= int.MaxValue / 3 )
			ReadGarageOverview( Rpc.Caller, french, null, titlePage: page, lockedOnly: true, modelRequest: request );
#endif
	}

	/// <summary>Browse active and parked cars with guest access locked for this owner session.</summary>
	public static void ReadLockedGarageTitles( int page, bool french ) => Current?.RequestLockedGarageTitles( page, french );

	[Rpc.Host]
	private void RequestLockedGarageTitles( int page, bool french )
	{
#if SERVER
		ReadGarageOverview( Rpc.Caller, french, null, titlePage: page, lockedOnly: true );
#endif
	}

	[ConCmd( "rp_garage_model", Help = "rp_garage_model summary|occupied|active|parked <modelId> [page] [french]. Use the exact lowercase model ID. Summary accepts page 1 only. Occupied lists vehicle IDs. Active and parked list titles. Try rp_garage_model parked millhaven.market_cart 1 fr. Use true or fr for French, false or en for English. Read the answer in private replies (P)." )]
	public static void GarageModelCommand( string mode, string modelId, string page = "1", string french = "false" )
	{
		if ( !DarkRPNext.AddonMetadata.ValidId( modelId ) || !TryGaragePage( page, out var number )
			|| !TryGarageLanguage( french, out var useFrench ) ) return;
		switch ( mode )
		{
			case "summary" when number == 1: ReadOwnedModelSummary( modelId, useFrench ); break;
			case "occupied": ReadOccupiedModelVehicles( modelId, number, useFrench ); break;
			case "active": ReadGarageModelTitles( modelId, false, number, useFrench ); break;
			case "parked": ReadGarageModelTitles( modelId, true, number, useFrench ); break;
		}
	}

	/// <summary>Count your vehicles of one exact model. Parked vehicles are included in the total.</summary>
	public static void ReadOwnedModelCount( string id, Guid request )
	{
		if ( request != Guid.Empty && DarkRPNext.AddonMetadata.ValidId( id ) )
			Current?.RequestOwnedModelCount( id, request );
	}

	[Rpc.Host]
	private void RequestOwnedModelCount( string id, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty && DarkRPNext.AddonMetadata.ValidId( id ) )
			ReadGarageOverview( Rpc.Caller, false, null, summaryModel: id, countRequest: request );
#endif
	}

#if !SERVER
	internal static event Action<Guid, int, int> OwnedModelCountReply;
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveOwnedModelCount( Guid recipient, Guid request, int owned, int parked )
	{
#if !SERVER
		if ( request == Guid.Empty || Connection.Local?.Id != recipient || !HasLocalRecipient( recipient )
			|| parked < 0 || owned < parked ) return;
		OwnedModelCountReply?.Invoke( request, owned, parked );
#endif
	}

	/// <summary>Privately count one exact owned model across active and parked vehicles, with owner-wide slot headroom.</summary>
	public static void ReadOwnedModelSummary( string modelId, bool french ) =>
		Current?.RequestOwnedModelSummary( modelId, french );

	[Rpc.Host]
	private void RequestOwnedModelSummary( string modelId, bool french )
	{
#if SERVER
		ReadGarageOverview( Rpc.Caller, french, null, summaryModel: modelId ?? string.Empty );
#endif
	}

	/// <summary>Read three occupied vehicle IDs per private page for one exact owned model.</summary>
	public static void ReadOccupiedModelVehicles( string modelId, int page, bool french ) =>
		Current?.RequestOccupiedModelVehicles( modelId, page, french );

	[Rpc.Host]
	private void RequestOccupiedModelVehicles( string modelId, int page, bool french )
	{
#if SERVER
		ReadGarageOverview( Rpc.Caller, french, null, summaryModel: modelId ?? string.Empty, occupiedPage: page );
#endif
	}

	/// <summary>Privately list three owned vehicle IDs per page for an exact model and state, including untitled cars.</summary>
	public static void ReadGarageModelMatches( string modelId, bool parked, int page, bool french ) =>
		Current?.RequestGarageModelMatches( modelId, parked, page, french );

	[Rpc.Host]
	private void RequestGarageModelMatches( string modelId, bool parked, int page, bool french )
	{
#if SERVER
		ReadGarageOverview( Rpc.Caller, french, null, modelPage: (modelId, parked, page) );
#endif
	}

	/// <summary>Request owned root IDs for one exact model ID. A valid empty first page returns three empty slots.</summary>
	public static void RequestGarageExactModelChoices( string model, bool parked, int page, bool french, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestGarageExactModelChoicePage( model, parked, page, french, request );
	}

	[Rpc.Host]
	private void RequestGarageExactModelChoicePage( string model, bool parked, int page, bool french, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty )
			ReadGarageOverview( Rpc.Caller, french, null, modelPage: (model, parked, page), searchMetadata: false, modelRequest: request );
#endif
	}

	/// <summary>Privately search owned vehicle labels, tags and aliases. Returns three vehicle IDs per page.</summary>
	public static void SearchGarageModels( string term, bool parked, int page, bool french ) =>
		Current?.RequestGarageModelSearch( term, parked, page, french );

	/// <summary>Request one private page of owned root IDs. Use a fresh nonempty request ID.</summary>
	public static void RequestGarageModelChoices( string term, bool parked, int page, bool french, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestGarageModelChoicePage( term, parked, page, french, request );
	}

	[Rpc.Host]
	private void RequestGarageModelChoicePage( string term, bool parked, int page, bool french, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty )
			ReadGarageOverview( Rpc.Caller, french, null, modelPage: (term, parked, page), searchMetadata: true, modelRequest: request );
#endif
	}

#if !SERVER
	internal static event Action<Guid, string, string, string> GarageModelChoicesReply;
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveGarageModelChoices( Guid recipient, Guid request, string first, string second, string third )
	{
#if !SERVER
		if ( request == Guid.Empty || Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) ) return;
		GarageModelChoicesReply?.Invoke( request, first, second, third );
#endif
	}

	[Rpc.Host]
	private void RequestGarageModelSearch( string term, bool parked, int page, bool french )
	{
#if SERVER
		ReadGarageOverview( Rpc.Caller, french, null, modelPage: (term, parked, page), searchMetadata: true );
#endif
	}

	/// <summary>Browse owned titles for one exact model and parking state, three per private page starting at one.</summary>
	public static void ReadGarageModelTitles( string modelId, bool parked, int page, bool french ) =>
		Current?.RequestGarageModelTitles( modelId, parked, page, french );

	[Rpc.Host]
	private void RequestGarageModelTitles( string modelId, bool parked, int page, bool french )
	{
#if SERVER
		ReadGarageOverview( Rpc.Caller, french, null, titlePage: page, titleFilter: (modelId, parked) );
#endif
	}

	/// <summary>Read three private active slot totals per page. Counts do not authorize parking.</summary>
	public static void ReadActiveGarageUsage( int page, bool french ) => Current?.RequestActiveGarageUsage( page, french );

	[Rpc.Host]
	private void RequestActiveGarageUsage( int page, bool french )
	{
#if SERVER
		ReadGarageOverview( Rpc.Caller, french, null, usagePage: page );
#endif
	}

	/// <summary>Read three private parked slot totals per page, including unavailable models.</summary>
	public static void ReadParkedGarageUsage( int page, bool french ) => Current?.RequestParkedGarageUsage( page, french );

	[Rpc.Host]
	private void RequestParkedGarageUsage( int page, bool french )
	{
#if SERVER
		ReadGarageOverview( Rpc.Caller, french, null, usagePage: page, parkedUsage: true );
#endif
	}

	/// <summary>Read the permitted two-minute, ten-minute and session durations independently of remaining allowance.</summary>
	public static void ReadGarageGrantDurations( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestGarageGrantDurations( request );
	}

	[Rpc.Host]
	private void RequestGarageGrantDurations( Guid request )
	{
#if SERVER
		if ( request != Guid.Empty )
			ReadGarageOverview( Rpc.Caller, false, null, passTerms: true, durationRequest: request );
#endif
	}

#if !SERVER
	internal static event Action<Guid, bool, bool, bool> GarageGrantDurationsReply;
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveGarageGrantDurations( Guid recipient, Guid request, bool shortEnabled, bool tenEnabled, bool sessionEnabled )
	{
#if !SERVER
		if ( request == Guid.Empty || Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) ) return;
		GarageGrantDurationsReply?.Invoke( request, shortEnabled, tenEnabled, sessionEnabled );
#endif
	}

	/// <summary>Request the current admission's remaining grant budget and policy without reserving a pass.</summary>
	public static void RequestGarageGrantAllowance( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestGarageAllowanceSnapshot( request );
	}

	[Rpc.Host]
	private void RequestGarageAllowanceSnapshot( Guid request )
	{
#if SERVER
		if ( request != Guid.Empty )
			ReadGarageOverview( Rpc.Caller, false, null, passTerms: true, allowanceRequest: request );
#endif
	}

#if !SERVER
	internal static event Action<Guid, int, int, bool, bool> GarageGrantAllowanceReply;
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveGarageGrantAllowance( Guid recipient, Guid request, int remaining, int maximum,
		bool grantsEnabled, bool sessionPassesEnabled )
	{
#if !SERVER
		if ( request == Guid.Empty || Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) ) return;
		GarageGrantAllowanceReply?.Invoke( request, remaining, maximum, grantsEnabled, sessionPassesEnabled );
#endif
	}

	private static bool TryGarageLanguage( string french, out bool useFrench )
	{
		useFrench = french is "true" or "fr";
		return useFrench || french is "false" or "en";
	}

	[ConCmd( "rp_garage_incoming", Help = "rp_garage_incoming [status|default|pause|resume|none|short|timed|all] [french]. Omit the mode to read status. Use default to follow server policy and keep any pause. Use pause to block new passes for 5 minutes or resume to end the pause early. Choose short for 2 minutes or timed for 2 or 10. Use true or fr for French, false or en for English. Read the answer in private replies (P)." )]
	public static void GarageIncomingCommand( string mode = "status", string french = "false" )
	{
		if ( !TryGarageLanguage( french, out var useFrench ) ) return;
		switch ( mode )
		{
			case "status": ReadIncomingGaragePasses( useFrench ); break;
			case "default": ResetIncomingGaragePasses( useFrench ); break;
			case "pause": PauseIncomingGaragePasses( useFrench ); break;
			case "resume": ResumeIncomingGaragePasses( useFrench ); break;
			case "none": SetIncomingGaragePasses( false, useFrench ); break;
			case "short": AcceptShortGaragePasses( useFrench ); break;
			case "timed": AcceptTimedGaragePasses( useFrench ); break;
			case "all": SetIncomingGaragePasses( true, useFrench ); break;
		}
	}

	/// <summary>Allow or decline new driver passes for this session. Existing passes are unchanged.</summary>
	public static void SetIncomingGaragePasses( bool enabled, bool french ) =>
		Current?.RequestIncomingGaragePasses( true, enabled, french );

	/// <summary>Accept only new two- or ten-minute driver passes for this session.</summary>
	public static void AcceptTimedGaragePasses( bool french ) => Current?.RequestTimedIncomingGaragePasses( french );

	[Rpc.Host]
	private void RequestTimedIncomingGaragePasses( bool french )
	{
#if SERVER
		ShowIncomingGaragePasses( Rpc.Caller, null, french, timedOnly: true );
#endif
	}

	/// <summary>Accept only new two-minute driver passes for this session.</summary>
	public static void AcceptShortGaragePasses( bool french ) => Current?.RequestShortIncomingGaragePasses( french );

	[Rpc.Host]
	private void RequestShortIncomingGaragePasses( bool french )
	{
#if SERVER
		ShowIncomingGaragePasses( Rpc.Caller, null, french, shortOnly: true );
#endif
	}

	/// <summary>Pause new driver passes for five minutes without changing existing passes or the saved session choice.</summary>
	public static void PauseIncomingGaragePasses( bool french ) => Current?.RequestIncomingGaragePause( french );

	[Rpc.Host]
	private void RequestIncomingGaragePause( bool french )
	{
#if SERVER
		ShowIncomingGaragePasses( Rpc.Caller, null, french, pause: true );
#endif
	}

	/// <summary>End an active pause early and restore this admission's saved incoming preference.</summary>
	public static void ResumeIncomingGaragePasses( bool french ) => Current?.RequestIncomingGarageResume( french );

	[Rpc.Host]
	private void RequestIncomingGarageResume( bool french )
	{
#if SERVER
		ShowIncomingGaragePasses( Rpc.Caller, null, french, resume: true );
#endif
	}

	/// <summary>Follow the server default for new driver passes without ending an active break.</summary>
	public static void ResetIncomingGaragePasses( bool french ) => Current?.RequestIncomingGarageReset( french );

	[Rpc.Host]
	private void RequestIncomingGarageReset( bool french )
	{
#if SERVER
		ShowIncomingGaragePasses( Rpc.Caller, null, french, reset: true );
#endif
	}

	/// <summary>Privately read this session's preference for incoming driver passes.</summary>
	public static void ReadIncomingGaragePasses( bool french ) =>
		Current?.RequestIncomingGaragePasses( false, false, french );

	/// <summary>Read the underlying mode, break seconds and whether this admission has an explicit choice.</summary>
	public static void ReadIncomingPassSource( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestIncomingPassSource( request );
	}

	[Rpc.Host]
	private void RequestIncomingPassSource( Guid request )
	{
#if SERVER
		ShowIncomingGaragePasses( Rpc.Caller, null, false, request: request, readSource: true );
#endif
	}

#if !SERVER
	internal static event Action<Guid, string, int, bool> IncomingPassSourceReply;
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveIncomingPassSource( Guid recipient, Guid request, string mode, int remaining, bool personal )
	{
#if !SERVER
		if ( request == Guid.Empty || remaining is < 0 or > 300 || mode is not ("all" or "timed" or "short" or "none")
			|| Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) ) return;
		IncomingPassSourceReply?.Invoke( request, mode, remaining, personal );
#endif
	}

	/// <summary>Read the saved preference and seconds left on this admission's incoming pass pause.</summary>
	public static void ReadIncomingBreak( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestIncomingBreak( request );
	}

	[Rpc.Host]
	private void RequestIncomingBreak( Guid request )
	{
#if SERVER
		ShowIncomingGaragePasses( Rpc.Caller, null, false, request: request, readBreak: true );
#endif
	}

#if !SERVER
	internal static event Action<Guid, int, string> IncomingBreakReply;
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveIncomingBreak( Guid recipient, Guid request, int seconds, string mode )
	{
#if !SERVER
		if ( request == Guid.Empty || seconds is < 0 or > 300 || mode is not ("all" or "timed" or "short" or "none")
			|| Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) ) return;
		IncomingBreakReply?.Invoke( request, seconds, mode );
#endif
	}

	/// <summary>Read only the caller's incoming preference (all, timed, short or none) for this admission.</summary>
	public static void RequestIncomingPassChoice( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestIncomingPassSnapshot( request );
	}

	[Rpc.Host]
	private void RequestIncomingPassSnapshot( Guid request )
	{
#if SERVER
		if ( request != Guid.Empty ) ShowIncomingGaragePasses( Rpc.Caller, null, false, request: request );
#endif
	}

#if !SERVER
	internal static event Action<Guid, string> IncomingPassChoiceReply;
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveIncomingPassChoice( Guid recipient, Guid request, string mode )
	{
#if !SERVER
		if ( request == Guid.Empty || Connection.Local?.Id != recipient || !HasLocalRecipient( recipient )
			|| mode is not ("all" or "timed" or "short" or "none") ) return;
		IncomingPassChoiceReply?.Invoke( request, mode );
#endif
	}

	[Rpc.Host]
	private void RequestIncomingGaragePasses( bool change, bool enabled, bool french )
	{
#if SERVER
		ShowIncomingGaragePasses( Rpc.Caller, change ? enabled : null, french );
#endif
	}

	[ConCmd( "rp_garage_terms", Help = "rp_garage_terms [french]. Privately read server pass rules, grant allowance and incoming preference in private replies (P). English by default (false or en). Use rp_garage_terms true or rp_garage_terms fr for French. Changes nothing." )]
	public static void GarageTermsCommand( string french = "false" )
	{
		if ( TryGarageLanguage( french, out var useFrench ) ) ReadGaragePassTerms( useFrench );
	}

	/// <summary>Read current guest pass durations and remaining grants privately without requesting a pass.</summary>
	public static void ReadGaragePassTerms( bool french ) => Current?.RequestGaragePassTerms( french );

	[Rpc.Host]
	private void RequestGaragePassTerms( bool french )
	{
#if SERVER
		ReadGarageOverview( Rpc.Caller, french, null, passTerms: true );
#endif
	}

	/// <summary>Read remaining slots privately. Active room is -1 when unlimited. No slot is reserved.</summary>
	public static void RequestGarageRoom( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestGarageRoomSnapshot( request );
	}

	[Rpc.Host]
	private void RequestGarageRoomSnapshot( Guid request )
	{
#if SERVER
		if ( request != Guid.Empty ) ReadGarageOverview( Rpc.Caller, false, null, roomRequest: request );
#endif
	}

#if !SERVER
	internal static event Action<Guid, int, int> GarageRoomReply;
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveGarageRoom( Guid recipient, Guid request, int remainingActive, int remainingParked )
	{
#if !SERVER
		if ( request == Guid.Empty || Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) ) return;
		GarageRoomReply?.Invoke( request, remainingActive, remainingParked );
#endif
	}

	private static bool TryGaragePage( string page, out int number ) =>
		int.TryParse( page, out number ) && number >= 1 && number <= int.MaxValue / 3 && number.ToString() == page;

	[ConCmd( "rp_garage_usage", Help = "rp_garage_usage [capacity|active|parked|locks|locked] [page] [french]. Defaults to capacity. For capacity or the locks summary, omit the page or use 1. Active and parked usage and locked titles start at page 1. Try rp_garage_usage locked 1 fr. Use true or fr for French, false or en for English. Read the answer in private replies (P)." )]
	public static void GarageUsageCommand( string mode = "capacity", string page = "1", string french = "false" )
	{
		if ( !TryGarageLanguage( french, out var useFrench ) || !TryGaragePage( page, out var number ) ) return;
		switch ( mode )
		{
			case "capacity" when number == 1: ReadGarageCapacity( useFrench ); break;
			case "active": ReadActiveGarageUsage( number, useFrench ); break;
			case "parked": ReadParkedGarageUsage( number, useFrench ); break;
			case "locks" when number == 1: ReadGarageLockSummary( useFrench ); break;
			case "locked": ReadLockedGarageTitles( number, useFrench ); break;
		}
	}

	/// <summary>Read personal vehicle slot usage privately. This does not check placement or change the selected batch.</summary>
	public static void ReadGarageCapacity( bool french ) => Current?.RequestGarageCapacity( french );

	[Rpc.Host]
	private void RequestGarageCapacity( bool french )
	{
#if SERVER
		ShowGarageCapacity( Rpc.Caller, french );
#endif
	}

	[ConCmd( "rp_garage_passes", Help = "rp_garage_passes borrowed|issued|next-borrowed|next-issued|suspended-borrowed|suspended-issued [page] [french]. Suspended pages show borrowed return codes or issued vehicle IDs under guest locks. Lists start at page 1. For the next timed expiry, omit the page or use 1. Try rp_garage_passes next-borrowed 1 fr. Use true or fr for French, false or en for English. Read the answer in private replies (P)." )]
	public static void GaragePassesCommand( string mode, string page = "1", string french = "false" )
	{
		if ( !TryGarageLanguage( french, out var useFrench ) || !TryGaragePage( page, out var number ) ) return;
		switch ( mode )
		{
			case "borrowed": ReadBorrowedVehicles( number, useFrench ); break;
			case "issued": ReadSharedVehicles( number, useFrench ); break;
			case "suspended-borrowed": Current?.RequestSuspendedPassPage( number, useFrench, false ); break;
			case "suspended-issued": Current?.RequestSuspendedPassPage( number, useFrench, true ); break;
			case "next-borrowed" when number == 1: ReadNextBorrowedPass( useFrench ); break;
			case "next-issued" when number == 1: ReadNextIssuedPass( useFrench ); break;
		}
	}

	[Rpc.Host]
	private void RequestSuspendedPassPage( int page, bool french, bool issued )
	{
#if SERVER
		ShowDriverPasses( Rpc.Caller, page, french, issued, scope: DarkRPNext.PassChoiceScope.Suspended );
#endif
	}

	/// <summary>Request a private, one-based page of this session's borrowed driver passes.</summary>
	public static void ReadBorrowedVehicles( int page, bool french ) =>
		Current?.RequestBorrowedVehicles( page, french );

	[Rpc.Host]
	private void RequestBorrowedVehicles( int page, bool french )
	{
#if SERVER
		ShowBorrowedVehicles( Rpc.Caller, page, french );
#endif
	}

	/// <summary>Request only the return reference for the nearest available borrowed driver seat, or empty if none.</summary>
	public static void RequestNearestBorrowedPassChoice( Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestNearestBorrowedChoice( request );
	}

	[Rpc.Host]
	private void RequestNearestBorrowedChoice( Guid request )
	{
#if SERVER
		if ( request != Guid.Empty )
			ShowDriverPasses( Rpc.Caller, 1, false, issued: false, choiceRequest: request, nearestBorrowed: true );
#endif
	}

	/// <summary>Request a borrowed return reference for the nearest free driver seat with room for 1–8 passengers.</summary>
	public static void RequestNearestBorrowedSeatChoice( int passengers, Guid request )
	{
		if ( request != Guid.Empty && passengers is >= 1 and <= 8 )
			Current?.RequestNearestBorrowedSeatSnapshot( passengers, request );
	}

	[Rpc.Host]
	private void RequestNearestBorrowedSeatSnapshot( int passengers, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty && passengers is >= 1 and <= 8 )
			ShowDriverPasses( Rpc.Caller, 1, false, issued: false, choiceRequest: request,
				nearestBorrowed: true, passengers: passengers );
#endif
	}

	/// <summary>Find a borrowed seat for 1–8 passengers with a session pass or at least 60 seconds remaining.</summary>
	public static void RequestNearestBorrowedMinuteChoice( int passengers, Guid request )
	{
		if ( request != Guid.Empty && passengers is >= 1 and <= 8 )
			Current?.RequestNearestBorrowedMinuteSnapshot( passengers, request );
	}

	[Rpc.Host]
	private void RequestNearestBorrowedMinuteSnapshot( int passengers, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty && passengers is >= 1 and <= 8 )
			ShowDriverPasses( Rpc.Caller, 1, false, issued: false, choiceRequest: request,
				nearestBorrowed: true, passengers: passengers, requireMinute: true );
#endif
	}

#if !SERVER
	internal static event Action<Guid, string> NearestBorrowedPassChoiceReply;
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveNearestBorrowedPassChoice( Guid recipient, Guid request, string reference )
	{
#if !SERVER
		if ( request == Guid.Empty || Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) ) return;
		if ( reference != string.Empty && (!Guid.TryParseExact( reference, "N", out var code )
			|| code == Guid.Empty || code.ToString( "N" ) != reference) ) return;
		NearestBorrowedPassChoiceReply?.Invoke( request, reference );
#endif
	}

	/// <summary>Request a private page of borrowed pass return references without returning any pass.</summary>
	public static void RequestBorrowedPassChoices( int page, bool french, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestBorrowedPassChoicePage( page, french, request );
	}

	[Rpc.Host]
	private void RequestBorrowedPassChoicePage( int page, bool french, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty )
			ShowDriverPasses( Rpc.Caller, page, french, issued: false, choiceRequest: request );
#endif
	}

	/// <summary>Request only borrowed session-length passes through the private borrowed picker.</summary>
	public static void RequestSessionBorrowedChoices( int page, bool french, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestSessionBorrowedChoicePage( page, french, request );
	}

	[Rpc.Host]
	private void RequestSessionBorrowedChoicePage( int page, bool french, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty )
			ShowDriverPasses( Rpc.Caller, page, french, issued: false, choiceRequest: request, scope: DarkRPNext.PassChoiceScope.Session );
#endif
	}

	/// <summary>Request only live timed passes through the private borrowed picker.</summary>
	public static void RequestTimedBorrowedChoices( int page, bool french, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestTimedBorrowedChoicePage( page, french, request );
	}

	[Rpc.Host]
	private void RequestTimedBorrowedChoicePage( int page, bool french, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty )
			ShowDriverPasses( Rpc.Caller, page, french, issued: false, choiceRequest: request, scope: DarkRPNext.PassChoiceScope.Timed );
#endif
	}

	/// <summary>Request live borrowed passes suspended by an owner lock, regardless of seat occupancy.</summary>
	public static void RequestSuspendedBorrowedChoices( int page, bool french, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestSuspendedBorrowedChoicePage( page, french, request );
	}

	[Rpc.Host]
	private void RequestSuspendedBorrowedChoicePage( int page, bool french, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty )
			ShowDriverPasses( Rpc.Caller, page, french, issued: false, choiceRequest: request, scope: DarkRPNext.PassChoiceScope.Suspended );
#endif
	}

#if !SERVER
	internal static event Action<Guid, string, string, string> BorrowedPassChoicesReply;
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveBorrowedPassChoices( Guid recipient, Guid request, string first, string second, string third )
	{
#if !SERVER
		if ( request == Guid.Empty || Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) ) return;
		BorrowedPassChoicesReply?.Invoke( request, first, second, third );
#endif
	}

	/// <summary>Request the earliest timed borrowed reference in slot one, or three empty slots when none remain.</summary>
	public static void RequestNextBorrowedPassChoice( bool french, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestNextBorrowedChoice( french, request );
	}

	[Rpc.Host]
	private void RequestNextBorrowedChoice( bool french, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty )
			ShowDriverPasses( Rpc.Caller, 1, french, issued: false, nextExpiring: true, choiceRequest: request );
#endif
	}

	/// <summary>Privately show the next timed pass to expire and its return code. Leaves the pass intact.</summary>
	public static void ReadNextBorrowedPass( bool french ) =>
		Current?.RequestNextBorrowedPass( french );

	[Rpc.Host]
	private void RequestNextBorrowedPass( bool french )
	{
#if SERVER
		ShowDriverPasses( Rpc.Caller, 1, french, issued: false, nextExpiring: true );
#endif
	}

	/// <summary>Request the verified root of the earliest timed pass issued by this session in slot one, if available.</summary>
	public static void RequestNextIssuedPassChoice( bool french, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestNextIssuedChoice( french, request );
	}

	[Rpc.Host]
	private void RequestNextIssuedChoice( bool french, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty )
			ShowDriverPasses( Rpc.Caller, 1, french, issued: true, nextExpiring: true, choiceRequest: request );
#endif
	}

	/// <summary>Privately show the next expiring pass issued by this session and its verified vehicle ID when available.</summary>
	public static void ReadNextIssuedPass( bool french ) =>
		Current?.RequestNextIssuedPass( french );

	[Rpc.Host]
	private void RequestNextIssuedPass( bool french )
	{
#if SERVER
		ShowDriverPasses( Rpc.Caller, 1, french, issued: true, nextExpiring: true );
#endif
	}

	/// <summary>Check only the remaining duration of a personal borrowed pass by its exact return code.</summary>
	public static void ReadBorrowedPassWindow( string reference, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestBorrowedPassWindow( reference?.Length == 32 ? reference : string.Empty, request );
	}

	[Rpc.Host]
	private void RequestBorrowedPassWindow( string reference, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty )
			ShowDriverPasses( Rpc.Caller, 1, false, issued: false, reference: reference ?? string.Empty, choiceRequest: request );
#endif
	}

#if !SERVER
	/// <summary>Zero unavailable, -1 session length, otherwise seconds remaining rounded up.</summary>
	internal static event Action<Guid, int> BorrowedPassWindowReply;
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveBorrowedPassWindow( Guid recipient, Guid request, int seconds )
	{
#if !SERVER
		if ( request != Guid.Empty && seconds >= -1 && HasLocalRecipient( recipient ) )
			BorrowedPassWindowReply?.Invoke( request, seconds );
#endif
	}

	/// <summary>Read the duration of the pass issued for one owned vehicle by its exact root ID.</summary>
	public static void ReadIssuedPassWindow( string vehicleId, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestIssuedPassWindow( vehicleId?.Length == 32 ? vehicleId : string.Empty, request );
	}

	[Rpc.Host]
	private void RequestIssuedPassWindow( string vehicleId, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty )
			ShowDriverPasses( Rpc.Caller, 1, false, issued: true, reference: vehicleId ?? string.Empty, choiceRequest: request );
#endif
	}

#if !SERVER
	/// <summary>Zero unavailable, -1 session length, otherwise seconds remaining rounded up.</summary>
	internal static event Action<Guid, int> IssuedPassWindowReply;
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveIssuedPassWindow( Guid recipient, Guid request, int seconds )
	{
#if !SERVER
		if ( request != Guid.Empty && seconds >= -1 && HasLocalRecipient( recipient ) )
			IssuedPassWindowReply?.Invoke( request, seconds );
#endif
	}

	[ConCmd( "rp_garage_inspect_borrowed", Help = "rp_garage_inspect_borrowed <reference> [french]. Use the 32 lowercase hex return code from rp_garage_passes borrowed. Owned vehicle IDs do not apply. Inspection never returns a pass. Use true or fr for French, false or en for English. Read the answer in private replies (P)." )]
	public static void GarageInspectBorrowedCommand( string reference, string french = "false" )
	{
		if ( !TryGarageLanguage( french, out var useFrench ) || reference is not { Length: 32 }
			|| !Guid.TryParseExact( reference, "N", out var code ) || code == Guid.Empty || code.ToString( "N" ) != reference ) return;
		ReadBorrowedPass( reference, useFrench );
	}

	/// <summary>Privately check one borrowed pass by its return code without returning it.</summary>
	public static void ReadBorrowedPass( string reference, bool french ) =>
		Current?.RequestBorrowedPass( reference, french );

	[Rpc.Host]
	private void RequestBorrowedPass( string reference, bool french )
	{
#if SERVER
		ShowDriverPasses( Rpc.Caller, 1, french, issued: false, reference: reference ?? string.Empty );
#endif
	}

	/// <summary>Privately check the lock and duration of this session's pass for one listed vehicle.</summary>
	public static void ReadIssuedPass( string vehicleId, bool french ) =>
		Current?.RequestIssuedPass( vehicleId, french );

	[Rpc.Host]
	private void RequestIssuedPass( string vehicleId, bool french )
	{
#if SERVER
		ShowDriverPasses( Rpc.Caller, 1, french, issued: true, reference: vehicleId ?? string.Empty );
#endif
	}

	/// <summary>Privately list active vehicle IDs with live issued passes, including occupied cars and suspended passes.</summary>
	public static void ReadActivePassIds( int page, bool french ) =>
		Current?.RequestActivePassIds( page, french );

	/// <summary>Request only owned active root IDs with live issued passes. Review and revocation are separate.</summary>
	public static void RequestIssuedPassChoices( int page, bool french, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestIssuedPassChoicePage( page, french, request );
	}

	[Rpc.Host]
	private void RequestIssuedPassChoicePage( int page, bool french, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty )
			ShowDriverPasses( Rpc.Caller, page, french, issued: true, parkedPassIds: false, choiceRequest: request );
#endif
	}

	/// <summary>Request only owned parked root IDs with live issued passes. Review and revocation are separate.</summary>
	public static void RequestParkedIssuedChoices( int page, bool french, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestParkedIssuedChoicePage( page, french, request );
	}

	[Rpc.Host]
	private void RequestParkedIssuedChoicePage( int page, bool french, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty )
			ShowDriverPasses( Rpc.Caller, page, french, issued: true, parkedPassIds: true, choiceRequest: request );
#endif
	}

	/// <summary>Request active and parked vehicle IDs with a session pass issued by this admission.</summary>
	public static void RequestSessionIssuedChoices( int page, bool french, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestIssuedDurationPage( page, french, request, false );
	}

	/// <summary>Request active and parked vehicle IDs with an unexpired timed pass issued by this admission.</summary>
	public static void RequestTimedIssuedChoices( int page, bool french, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestIssuedDurationPage( page, french, request, true );
	}

	[Rpc.Host]
	private void RequestIssuedDurationPage( int page, bool french, Guid request, bool timed )
	{
#if SERVER
		if ( request != Guid.Empty )
			ShowDriverPasses( Rpc.Caller, page, french, issued: true, choiceRequest: request,
				scope: timed ? DarkRPNext.PassChoiceScope.Timed : DarkRPNext.PassChoiceScope.Session );
#endif
	}

	/// <summary>Request owned active and parked vehicle IDs with a live pass suspended by the owner's lock.</summary>
	public static void RequestSuspendedIssuedChoices( int page, bool french, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestSuspendedIssuedChoicePage( page, french, request );
	}

	[Rpc.Host]
	private void RequestSuspendedIssuedChoicePage( int page, bool french, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty )
			ShowDriverPasses( Rpc.Caller, page, french, issued: true, choiceRequest: request, scope: DarkRPNext.PassChoiceScope.Suspended );
#endif
	}

	[Rpc.Host]
	private void RequestActivePassIds( int page, bool french )
	{
#if SERVER
		ShowDriverPasses( Rpc.Caller, page, french, issued: true, parkedPassIds: false );
#endif
	}

	/// <summary>Privately list parked vehicle IDs with live passes issued by this session. Pages start at one.</summary>
	public static void ReadParkedPassIds( int page, bool french ) =>
		Current?.RequestParkedPassIds( page, french );

	[Rpc.Host]
	private void RequestParkedPassIds( int page, bool french )
	{
#if SERVER
		ShowDriverPasses( Rpc.Caller, page, french, issued: true, parkedPassIds: true );
#endif
	}

	/// <summary>Request a private page of driver passes issued by this session, without guest identities.</summary>
	public static void ReadSharedVehicles( int page, bool french ) =>
		Current?.RequestSharedVehicles( page, french );

	[Rpc.Host]
	private void RequestSharedVehicles( int page, bool french )
	{
#if SERVER
		ShowSharedVehicles( Rpc.Caller, page, french );
#endif
	}

	/// <summary>Read approved vehicle prices without buying or spawning anything.</summary>
	[ConCmd( "rp_vehicles", Help = "Browse listed vehicle prices, e.g. rp_vehicles 2." )]
	public static void BrowseVehicles( int page = 1 ) => Current?.RequestVehiclePage( page );

	[Rpc.Host]
	private void RequestVehiclePage( int page )
	{
#if SERVER
		ShowVehiclePage( Rpc.Caller, page );
#endif
	}

	/// <summary>Request a private page using the selected vehicle display language.</summary>
	public static void BrowseLocalizedVehicles( int page, bool french ) =>
		Current?.RequestLocalizedVehicles( page, french );

	[Rpc.Host]
	private void RequestLocalizedVehicles( int page, bool french )
	{
#if SERVER
		ReadVehiclePage( Rpc.Caller, page, null, french );
#endif
	}

	/// <summary>Find the cheapest matching listing. An empty term searches all priced models.</summary>
	public static void ReadCheapestVehicle( string term, bool french, Guid request )
	{
		if ( request != Guid.Empty && term != null ) Current?.RequestCheapestVehicle( term, french, request );
	}

	[Rpc.Host]
	private void RequestCheapestVehicle( string term, bool french, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty && term != null )
			ReadVehiclePage( Rpc.Caller, 1, null, french, term, request, cheapest: true );
#endif
	}

	/// <summary>Find the cheapest listing with known design capacity for the requested 1–8 passengers.</summary>
	public static void ReadCheapestVehicle( string term, bool french, int passengers, Guid request )
	{
		if ( request != Guid.Empty && term != null && passengers is >= 1 and <= 8 )
			Current?.RequestCheapestVehicleForParty( term, french, passengers, request );
	}

	[Rpc.Host]
	private void RequestCheapestVehicleForParty( string term, bool french, int passengers, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty && term != null && passengers is >= 1 and <= 8 )
			ReadVehiclePage( Rpc.Caller, 1, null, french, term, request, cheapest: true, passengers: passengers );
#endif
	}

#if !SERVER
	/// <summary>Request, model ID and price. An empty ID with -1 means no matching listing.</summary>
	internal static event Action<Guid, string, int> CheapestVehicleReply;
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveCheapestVehicle( Guid recipient, Guid request, string id, int price )
	{
#if !SERVER
		if ( request == Guid.Empty || Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) ) return;
		if ( id == "" ? price != -1 : price <= 0 || !DarkRPNext.AddonMetadata.ValidId( id ) ) return;
		CheapestVehicleReply?.Invoke( request, id, price );
#endif
	}

	/// <summary>Find the most authored passenger seats. Empty term browses all, -1 removes the price ceiling.</summary>
	internal static void ReadRoomiestVehicle( string term, int maximum, bool french, Guid request )
	{
		if ( request != Guid.Empty && term != null && maximum >= -1 )
			Current?.RequestRoomiestVehicle( term, maximum, french, request );
	}

	[Rpc.Host]
	private void RequestRoomiestVehicle( string term, int maximum, bool french, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty && term != null && maximum >= -1 )
			ReadVehiclePage( Rpc.Caller, 1, maximum, french, term, request, roomiest: true );
#endif
	}

#if !SERVER
	/// <summary>Request, model ID, price and passenger capacity. No match returns an empty ID and two -1 values.</summary>
	internal static event Action<Guid, string, int, int> RoomiestVehicleReply;
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveRoomiestVehicle( Guid recipient, Guid request, string id, int price, int passengers )
	{
#if !SERVER
		if ( request == Guid.Empty || Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) ) return;
		if ( id == "" ? price != -1 || passengers != -1 : price <= 0 || passengers < 1 || !DarkRPNext.AddonMetadata.ValidId( id ) ) return;
		RoomiestVehicleReply?.Invoke( request, id, price, passengers );
#endif
	}

	/// <summary>Compare two exact listings on one publication, in request order.</summary>
	internal static void ReadVehicleComparison( string first, string second, Guid request )
	{
		if ( ValidVehiclePricePair( first, second, request ) ) Current?.RequestVehicleComparison( first, second, request );
	}

	[Rpc.Host]
	private void RequestVehicleComparison( string first, string second, Guid request )
	{
#if SERVER
		if ( ValidVehiclePricePair( first, second, request ) )
			ReadVehiclePage( Rpc.Caller, 1, null, choiceRequest: request, priceId: first, secondPriceId: second, comparison: true );
#endif
	}

#if !SERVER
	/// <summary>Price and authored passenger seats per model. Unknown values are -1. Zero seats means driver only.</summary>
	internal static event Action<Guid, int, int, int, int> VehicleComparisonReply;
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveVehicleComparison( Guid recipient, Guid request, int firstPrice, int firstSeats, int secondPrice, int secondSeats )
	{
#if !SERVER
		static bool Valid( int price, int seats ) => price == -1 ? seats == -1 : price > 0 && seats >= -1;
		if ( request == Guid.Empty || Connection.Local?.Id != recipient || !HasLocalRecipient( recipient )
			|| !Valid( firstPrice, firstSeats ) || !Valid( secondPrice, secondSeats ) ) return;
		VehicleComparisonReply?.Invoke( request, firstPrice, firstSeats, secondPrice, secondSeats );
#endif
	}

	/// <summary>Compare two distinct IDs in request order using one current listing snapshot.</summary>
	public static void ReadVehiclePricePair( string first, string second, Guid request )
	{
		if ( ValidVehiclePricePair( first, second, request ) ) Current?.RequestVehiclePricePair( first, second, request );
	}

	private static bool ValidVehiclePricePair( string first, string second, Guid request ) =>
		request != Guid.Empty && first != second && DarkRPNext.AddonMetadata.ValidId( first ) && DarkRPNext.AddonMetadata.ValidId( second );

	[Rpc.Host]
	private void RequestVehiclePricePair( string first, string second, Guid request )
	{
#if SERVER
		if ( ValidVehiclePricePair( first, second, request ) )
			ReadVehiclePage( Rpc.Caller, 1, null, choiceRequest: request, priceId: first, secondPriceId: second );
#endif
	}

#if !SERVER
	/// <summary>Request and two catalog prices. Each unavailable model has price -1.</summary>
	internal static event Action<Guid, int, int> VehiclePricePairReply;
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveVehiclePricePair( Guid recipient, Guid request, int firstPrice, int secondPrice )
	{
#if !SERVER
		if ( request == Guid.Empty || Connection.Local?.Id != recipient || !HasLocalRecipient( recipient )
			|| (firstPrice != -1 && firstPrice <= 0) || (secondPrice != -1 && secondPrice <= 0) ) return;
		VehiclePricePairReply?.Invoke( request, firstPrice, secondPrice );
#endif
	}

	/// <summary>Compare one listed price with your current funds without making a purchase.</summary>
	public static void ReadVehicleAffordability( string id, Guid request )
	{
		if ( request != Guid.Empty && DarkRPNext.AddonMetadata.ValidId( id ) )
			Current?.RequestVehicleAffordability( id, request );
	}

	[Rpc.Host]
	private void RequestVehicleAffordability( string id, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty && DarkRPNext.AddonMetadata.ValidId( id ) )
			ReadVehiclePage( Rpc.Caller, 1, null, choiceRequest: request, priceId: id, affordability: true );
#endif
	}

#if !SERVER
	/// <summary>Request, price and amount still needed. Both amounts are -1 when unavailable.</summary>
	internal static event Action<Guid, int, int> VehicleAffordabilityReply;
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveVehicleAffordability( Guid recipient, Guid request, int price, int shortfall )
	{
#if !SERVER
		if ( request == Guid.Empty || Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) ) return;
		if ( price == -1 ? shortfall != -1 : price <= 0 || shortfall < 0 || shortfall > price ) return;
		VehicleAffordabilityReply?.Invoke( request, price, shortfall );
#endif
	}

	/// <summary>Compare each distinct listing independently against your current funds.</summary>
	internal static void ReadVehicleAffordabilityPair( string first, string second, Guid request )
	{
		if ( ValidVehiclePricePair( first, second, request ) ) Current?.RequestVehicleAffordabilityPair( first, second, request );
	}

	[Rpc.Host]
	private void RequestVehicleAffordabilityPair( string first, string second, Guid request )
	{
#if SERVER
		if ( ValidVehiclePricePair( first, second, request ) )
			ReadVehiclePage( Rpc.Caller, 1, null, choiceRequest: request, priceId: first, secondPriceId: second, affordability: true );
#endif
	}

#if !SERVER
	/// <summary>Request, then price and shortfall for each model in order. An unavailable pair is -1, -1.</summary>
	internal static event Action<Guid, int, int, int, int> VehicleAffordabilityPairReply;
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveVehicleAffordabilityPair( Guid recipient, Guid request, int firstPrice, int firstShortfall,
		int secondPrice, int secondShortfall )
	{
#if !SERVER
		static bool Valid( int price, int shortfall ) =>
			price == -1 ? shortfall == -1 : price > 0 && shortfall >= 0 && shortfall <= price;
		if ( request == Guid.Empty || Connection.Local?.Id != recipient || !HasLocalRecipient( recipient )
			|| !Valid( firstPrice, firstShortfall ) || !Valid( secondPrice, secondShortfall ) ) return;
		VehicleAffordabilityPairReply?.Invoke( request, firstPrice, firstShortfall, secondPrice, secondShortfall );
#endif
	}

	/// <summary>Compare the authored passenger counts of two distinct listings in request order.</summary>
	public static void ReadVehicleCapacityPair( string first, string second, Guid request )
	{
		if ( request != Guid.Empty && first != second && DarkRPNext.AddonMetadata.ValidId( first )
			&& DarkRPNext.AddonMetadata.ValidId( second ) )
			Current?.RequestVehicleCapacityPair( first, second, request );
	}

	[Rpc.Host]
	private void RequestVehicleCapacityPair( string first, string second, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty && first != second && DarkRPNext.AddonMetadata.ValidId( first )
			&& DarkRPNext.AddonMetadata.ValidId( second ) )
			ReadVehiclePage( Rpc.Caller, 1, null, choiceRequest: request, capacityModel: first, secondCapacityModel: second );
#endif
	}

#if !SERVER
	/// <summary>Request and two passenger counts. Each is zero for driver only or -1 when unknown.</summary>
	internal static event Action<Guid, int, int> VehicleCapacityPairReply;
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveVehicleCapacityPair( Guid recipient, Guid request, int first, int second )
	{
#if !SERVER
		if ( request == Guid.Empty || first < -1 || second < -1 || Connection.Local?.Id != recipient
			|| !HasLocalRecipient( recipient ) ) return;
		VehicleCapacityPairReply?.Invoke( request, first, second );
#endif
	}

	/// <summary>Read authored passenger capacity for one exact listing. Excludes the driver and ignores occupancy.</summary>
	public static void ReadVehicleListingCapacity( string model, Guid request )
	{
		if ( request != Guid.Empty && DarkRPNext.AddonMetadata.ValidId( model ) )
			Current?.RequestVehicleListingCapacity( model, request );
	}

	[Rpc.Host]
	private void RequestVehicleListingCapacity( string model, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty && DarkRPNext.AddonMetadata.ValidId( model ) )
			ReadVehiclePage( Rpc.Caller, 1, null, choiceRequest: request, capacityModel: model );
#endif
	}

#if !SERVER
	/// <summary>Request and passenger count. Zero means driver only. Unknown capacity is -1.</summary>
	internal static event Action<Guid, int> VehicleListingCapacityReply;
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveVehicleListingCapacity( Guid recipient, Guid request, int total )
	{
#if !SERVER
		if ( request == Guid.Empty || total < -1 || Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) ) return;
		VehicleListingCapacityReply?.Invoke( request, total );
#endif
	}

	/// <summary>Read one exact catalog price. This does not reserve, purchase or activate a vehicle.</summary>
	public static void ReadVehicleListingPrice( string id, Guid request )
	{
		if ( request != Guid.Empty && DarkRPNext.AddonMetadata.ValidId( id ) )
			Current?.RequestVehicleListingPrice( id, request );
	}

	[Rpc.Host]
	private void RequestVehicleListingPrice( string id, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty && DarkRPNext.AddonMetadata.ValidId( id ) )
			ReadVehiclePage( Rpc.Caller, 1, null, choiceRequest: request, priceId: id );
#endif
	}

#if !SERVER
	/// <summary>Request, exact model ID and positive catalog price, or -1 when unavailable.</summary>
	internal static event Action<Guid, string, int> VehicleListingPriceReply;
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveVehicleListingPrice( Guid recipient, Guid request, string id, int price )
	{
#if !SERVER
		if ( request == Guid.Empty || Connection.Local?.Id != recipient || !HasLocalRecipient( recipient )
			|| !DarkRPNext.AddonMetadata.ValidId( id ) || (price != -1 && price <= 0) ) return;
		VehicleListingPriceReply?.Invoke( request, id, price );
#endif
	}

	/// <summary>Request three listed model IDs. Use an empty term to browse, -1 for no budget and a fresh nonce.</summary>
	public static void RequestVehicleListingChoices( string term, int maximum, int page, bool french, Guid request )
	{
		if ( request != Guid.Empty ) Current?.RequestVehicleListingChoicePage( term, maximum, page, french, request );
	}

	[Rpc.Host]
	private void RequestVehicleListingChoicePage( string term, int maximum, int page, bool french, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty ) ReadVehiclePage( Rpc.Caller, page, maximum, french, term, request );
#endif
	}

	/// <summary>Page matching listings by authored passenger capacity, with -1 for no budget.</summary>
	public static void RequestVehicleListingChoices( string term, int maximum, int page, bool french, int passengers, Guid request )
	{
		if ( request != Guid.Empty && passengers is >= 1 and <= 8 && page is >= 1 and <= 9999 && maximum >= -1 && term != null )
			Current?.RequestPartyListingPage( term, maximum, page, french, passengers, request );
	}

	[Rpc.Host]
	private void RequestPartyListingPage( string term, int maximum, int page, bool french, int passengers, Guid request )
	{
#if SERVER
		if ( request != Guid.Empty && passengers is >= 1 and <= 8 && page is >= 1 and <= 9999 && maximum >= -1 && term != null )
			ReadVehiclePage( Rpc.Caller, page, maximum, french, term, request, passengers: passengers );
#endif
	}

#if !SERVER
	internal static event Action<Guid, string, string, string> VehicleListingChoicesReply;
#endif

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveVehicleListingChoices( Guid recipient, Guid request, string first, string second, string third )
	{
#if !SERVER
		if ( request == Guid.Empty || Connection.Local?.Id != recipient || !HasLocalRecipient( recipient ) ) return;
		VehicleListingChoicesReply?.Invoke( request, first, second, third );
#endif
	}

	/// <summary>Privately search priced vehicles up to an inclusive maximum, one page at a time.</summary>
	[ConCmd( "rp_vehicle_find_budget", Help = "Quote multiword searches. Inclusive maximum, page (1), French (false). Try rp_vehicle_find_budget \"Market Cleanup Cart\" 12500. A zero budget returns no listings. Try rp_vehicle_find_budget cart 0 1 true." )]
	public static void SearchVehicleBudget( string term, int maximum, int page = 1, bool french = false ) =>
		Current?.RequestVehicleBudgetSearch( term, maximum, page, french );

	[Rpc.Host]
	private void RequestVehicleBudgetSearch( string term, int maximum, int page, bool french )
	{
#if SERVER
		ReadVehiclePage( Rpc.Caller, page, maximum, french, term ?? string.Empty );
#endif
	}

	/// <summary>Search approved priced models by a contiguous phrase.</summary>
	[ConCmd( "rp_vehicle_find", Help = "Quote multiword searches. Try rp_vehicle_find \"Market Cleanup Cart\" 1 true for French output." )]
	public static void SearchVehicles( string term, int page = 1, bool french = false ) =>
		Current?.RequestVehicleSearch( term, page, french );

	[Rpc.Host]
	private void RequestVehicleSearch( string term, int page, bool french )
	{
#if SERVER
		ReadVehiclePage( Rpc.Caller, page, null, french, term ?? string.Empty );
#endif
	}
}
