namespace DarkRPNext;

/// <summary>
/// Dedicated host: who may take a passenger seat of an owned car, by any seat that is not the vehicle's driver seat.
/// The owner and those they gave Vehicles may at any time; anyone else only while someone who may drive sits at the
/// wheel, and never past an assigned car's guest lock. Asked once, as a rider sits down: nobody is put out later.
/// A job car goes by staff on duty instead of an owner (GameManager.JobCarPassenger). Other cars nobody owns stay open.
/// </summary>
internal sealed partial class DrnPassengerSeats : GameObjectSystem<DrnPassengerSeats>
{
	private const string Refused = "This car is private.";

	private readonly Dictionary<BaseChair, PlayerController> admitted = new();
	private TimeSince lastCheck;

	public DrnPassengerSeats( Scene scene ) : base( scene ) =>
		Listen( Stage.FinishFixedUpdate, 0, Check, "DrnPassengerSeats" );

	/// <summary>The owner, or someone holding the owner's Vehicles permission.</summary>
	internal static bool Shares( long account, Connection actor ) =>
		actor is not null && ((long)actor.SteamId == account || DrnParties.Allows( account, (long)actor.SteamId, DrnPartyPermission.Vehicles ));

	private void Check()
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || Scene.IsEditor || lastCheck < 0.1f ) return;
		lastCheck = 0;
		foreach ( var gone in admitted.Keys.Where( x => !x.IsValid() ).ToArray() ) admitted.Remove( gone );
		foreach ( var vehicle in Scene.GetAllComponents<FourWheelVehicle>() )
		{
			foreach ( var seat in vehicle.GameObject.Root.Components.GetAll<BaseChair>( FindMode.EverythingInSelfAndDescendants ) )
			{
				if ( ReferenceEquals( seat, vehicle.Seat ) ) continue;
				var rider = seat.IsOccupied ? seat.GetOccupant() : null;
				if ( !rider.IsValid() )
				{
					admitted.Remove( seat );
					continue;
				}
				if ( admitted.TryGetValue( seat, out var known ) && known == rider ) continue;

				var caller = rider.Network.Owner;
				if ( MayRide( vehicle, caller ) )
				{
					admitted[seat] = rider;
					continue;
				}
				seat.Eject( rider );
				if ( caller is not null ) DarkRPNext.Client.DrnNotify.Send( caller, DarkRPNext.Client.DrnNotifyKind.Warning, Refused, icon: "lock", seconds: 5 );
				if ( caller is not null ) LogRefused( caller, vehicle.GameObject );
			}
		}
	}

	// Implemented by the activity log.
	static partial void LogRefused( Connection rider, GameObject vehicle );

	private bool MayRide( FourWheelVehicle vehicle, Connection rider )
	{
		var wheel = vehicle.Seat;
		var driver = wheel.IsValid() && wheel.IsOccupied && wheel.GetOccupant() is { } occupant && occupant.IsValid() ? occupant.Network.Owner : null;
		if ( GameManager.Current?.JobCarPassenger( vehicle.GameObject.Root, rider, driver ) is { } allowed ) return allowed;
		if ( vehicle.GameObject.Root.Components.Get<DrnOwnedCarGuard>() is { Account: > 0 } bought )
			return Shares( bought.Account, rider ) || Shares( bought.Account, driver );
		return GarageBindings.Get( Scene )?.PassengerAllowed( GameManager.Current, vehicle, rider, driver ) ?? true;
	}
}

internal sealed partial class GarageBindings
{
	/// <summary>The passenger rule for an assigned map car. A guest pass counts as the right to drive it.</summary>
	internal bool PassengerAllowed( GameManager manager, FourWheelVehicle car, Connection rider, Connection driver )
	{
		// Assignments are not read yet: a garage car takes nobody until they are.
		if ( !initialized ) return car.Seat is not GarageDriverSeat;
		if ( !assigned.TryGetValue( car, out var entry ) ) return true;
		if ( rider is null || manager is null ) return false;
		if ( DrnPassengerSeats.Shares( entry.Account, rider ) ) return true;
		if ( GuestLocked( manager, entry ) ) return false;
		var guest = entry.DriverSeat is GarageDriverSeat { OwnerOnly: false } ? CurrentGuest( manager, car, entry ) : null;
		if ( guest is not null && ReferenceEquals( guest, rider ) ) return true;
		return driver is not null && (DrnPassengerSeats.Shares( entry.Account, driver ) || ReferenceEquals( guest, driver ));
	}
}
