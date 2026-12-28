namespace DarkRPNext;

/// <summary>A car a player can own: its model id (pack.name), English name and the prefab the garage spawns.</summary>
public sealed record OwnedVehicleModel( string Id, string Name, string Prefab );

/// <summary>
/// The cars a player can own and take out of their garage. Built in: DarkRP Next's own cars, and the old buggy id for those who already own one. Addon vehicle packs add every
/// catalogue vehicle that ships a Prefab (VehicleModel.PrefabPath); metadata-only vehicles can't be owned. A built-in id
/// wins over a pack id. Shared so client and server agree on names. Granting a car (a dealer sale, an admin) and taking
/// it out go through the host only.
/// </summary>
public static class OwnedVehicleModels
{
	private const float RefreshSeconds = 10f;

	private static readonly OwnedVehicleModel[] builtIn =
	{
		// The car lot's cars (StoreSites.DefaultCarPrices).
		new( "drn.hatchback", "Yellow hatchback", "prefabs/drn/vehicles/hatchback.prefab" ),
		new( "drn.hatchback_red", "Red hatchback", "prefabs/drn/vehicles/hatchback_red.prefab" ),
		new( "drn.pickup", "Blue pickup", "prefabs/drn/vehicles/pickup.prefab" ),
		new( "drn.pickup_yellow", "Yellow pickup", "prefabs/drn/vehicles/pickup_yellow.prefab" ),
		// The buggy is gone. Its id stays so a saved one still comes out, as a pickup.
		new( "drn.buggy", "Blue pickup", "prefabs/drn/vehicles/pickup.prefab" ),
		// Work vehicles: parked for staff as job cars (GameManager.JobCars.cs); stores sell them only if priced.
		new( "drn.police", "Police pickup", "prefabs/drn/vehicles/police.prefab" ),
		new( "drn.taxi", "Taxi", "prefabs/drn/vehicles/taxi.prefab" ),
		new( "drn.box_truck", "Box truck", "prefabs/drn/vehicles/box_truck.prefab" ),
		new( "drn.ambulance", "Ambulance", "prefabs/drn/vehicles/ambulance.prefab" ),
		new( "drn.service_van", "Service van", "prefabs/drn/vehicles/service_van.prefab" ),
	};

	private static IReadOnlyList<OwnedVehicleModel> cached = builtIn;
	private static RealTimeUntil refresh;

	/// <summary>Built-in cars, then pack cars with a prefab in id order. Re-read from mounted packs at most every 10 s.</summary>
	public static IReadOnlyList<OwnedVehicleModel> All
	{
		get
		{
			if ( !refresh ) return cached;
			refresh = RefreshSeconds;
			cached = Build();
			return cached;
		}
	}

	public static OwnedVehicleModel Find( string id ) =>
		string.IsNullOrEmpty( id ) ? null : All.FirstOrDefault( m => m.Id == id );

	private static IReadOnlyList<OwnedVehicleModel> Build()
	{
		try
		{
			if ( !VehicleModelCatalog.TryDiscover( out var vehicles, out var error ) )
			{
				if ( error != "Missing vehicle resources." ) Log.Warning( $"[drn.garage] vehicle packs not offered as owned cars: {error}" );
				return builtIn;
			}
			var models = builtIn.ToList();
			foreach ( var vehicle in vehicles )
			{
				if ( vehicle.PrefabPath is null || models.Any( m => m.Id == vehicle.Id ) ) continue;
				models.Add( new OwnedVehicleModel( vehicle.Id, vehicle.DisplayName, vehicle.PrefabPath ) );
			}
			return models.AsReadOnly();
		}
		catch ( Exception error )
		{
			Log.Warning( $"[drn.garage] vehicle packs unreadable: {error.Message}" );
			return builtIn;
		}
	}
}
