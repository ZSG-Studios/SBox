using DarkRPNext;
using DarkRPNext.Client;

// Who may drive and ride in a job car (GameManager.JobCars.cs). One rule for every job: staff on duty with Serve at the
// car's own business. DrnDriverChecksSystem applies the driver rule, DrnPassengerSeats the passenger rule.
public sealed partial class GameManager
{
	partial void GuardJobCars() => SetVehicleDriverCheck( JobCarTag, MayDriveJobCar );

	partial void JobCarServes( Connection player, string business, ref bool serves ) => serves = Serving( player, business );

	private JobCar JobCarOf( GameObject root ) => jobCars.FirstOrDefault( car => car.Root.IsValid() && car.Root == root );

	// A tagged car this host didn't park refuses everyone.
	private bool MayDriveJobCar( Connection caller, GameObject root )
	{
		if ( caller is null || JobCarOf( root ) is not { Closed: false } car ) return false;
		if ( !JobCarStaff( caller, car.Bay.Business ) )
		{
			DrnNotify.Send( caller, DrnNotifyKind.Warning, "Only staff on duty can drive this.", key: "job_car", icon: "lock", seconds: 5 );
			return false;
		}
		if ( JobCarOneOut( car, caller ) ) return true;
		DrnNotify.Send( caller, DrnNotifyKind.Warning, "You already have a job car out. Park it at its bay first.", key: "job_car", icon: "lock", seconds: 5 );
		return false;
	}

	/// <summary>
	/// The passenger rule for a job car, or null when this isn't one: staff on duty may get in at any time, anyone else
	/// (a fare, a patient, a detainee) while staff on duty sit at the wheel.
	/// </summary>
	internal bool? JobCarPassenger( GameObject root, Connection rider, Connection driver )
	{
		if ( !root.Tags.Has( JobCarTag ) ) return null;
		return JobCarOf( root ) is { } car && (JobCarStaff( rider, car.Bay.Business ) || JobCarStaff( driver, car.Bay.Business ));
	}

	/// <summary>True when the player stands by a car of <paramref name="business"/> that is parked in its bay.</summary>
	private bool NearParkedJobCar( Player pawn, string business, float range ) =>
		pawn.IsValid() && jobCars.Any( car => car.Bay.Business == business && car.Root.IsValid() && JobCarParked( car )
			&& car.Root.WorldPosition.Distance( pawn.WorldPosition ) <= range );
}
