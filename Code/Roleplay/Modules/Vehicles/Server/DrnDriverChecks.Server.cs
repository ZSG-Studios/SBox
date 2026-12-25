using DarkRPNext;

/// <summary>
/// Host driver checks by root tag (job cars, GameManager.JobCars.Server.cs). A module registers
/// <c>SetVehicleDriverCheck( "drn_job_car", ( caller, root ) => ... )</c>; whenever someone sits in the driver seat of a vehicle whose
/// root carries that tag and the check says no (or throws), the host puts them out of the seat. Passenger seats are DrnPassengerSeats'.
/// Owned garage cars keep their own owner rule (DrnOwnedCarGuard). Host only.
/// </summary>
public sealed partial class GameManager
{
	private static readonly Dictionary<string, Func<Connection, GameObject, bool>> driverChecks = new( StringComparer.Ordinal );

	/// <summary>Register, replace or (with null) remove the driver check for vehicles whose root has <paramref name="tag"/>.</summary>
	internal static void SetDriverCheck( string tag, Func<Connection, bool> mayDrive )
	{
		if ( string.IsNullOrEmpty( tag ) ) return;
		if ( mayDrive is null ) driverChecks.Remove( tag );
		else driverChecks[tag] = ( caller, _ ) => mayDrive( caller );
	}

	/// <summary>Like SetDriverCheck, with the vehicle's root, so a check can tie a vehicle to one business or owner.</summary>
	internal static void SetVehicleDriverCheck( string tag, Func<Connection, GameObject, bool> mayDrive )
	{
		if ( string.IsNullOrEmpty( tag ) ) return;
		if ( mayDrive is null ) driverChecks.Remove( tag );
		else driverChecks[tag] = mayDrive;
	}

	/// <summary>True when every check registered for <paramref name="root"/>'s tags allows <paramref name="caller"/>.</summary>
	internal static bool DriverChecksAllow( GameObject root, Connection caller )
	{
		if ( driverChecks.Count == 0 || !root.IsValid() ) return true;
		foreach ( var (tag, check) in driverChecks )
		{
			if ( !root.Tags.Has( tag ) ) continue;
			try
			{
				if ( caller is null || !check( caller, root ) ) return false;
			}
			catch ( Exception )
			{
				return false;
			}
		}
		return true;
	}

	internal static int DriverCheckCount => driverChecks.Count;
}

namespace DarkRPNext
{
	/// <summary>Applies GameManager's driver checks ten times a second on the host.</summary>
	internal sealed class DrnDriverChecksSystem : GameObjectSystem
	{
		private TimeSince lastCheck;

		public DrnDriverChecksSystem( Scene scene ) : base( scene ) =>
			Listen( Stage.FinishFixedUpdate, 0, Check, "DrnDriverChecks" );

		private void Check()
		{
			if ( !Networking.IsHost || Scene.IsEditor || GameManager.DriverCheckCount == 0 || lastCheck < 0.1f ) return;
			lastCheck = 0;
			foreach ( var vehicle in Scene.GetAllComponents<FourWheelVehicle>() )
			{
				var seat = vehicle.Seat;
				if ( !seat.IsValid() || !seat.IsOccupied ) continue;
				var driver = seat.GetOccupant();
				if ( !driver.IsValid() ) continue;
				if ( !GameManager.DriverChecksAllow( vehicle.GameObject.Root, driver.Network.Owner ) ) seat.Eject( driver );
			}
		}
	}
}
