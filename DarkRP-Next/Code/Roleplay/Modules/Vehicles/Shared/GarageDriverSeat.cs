namespace DarkRPNext;

/// <summary>
/// Opt-in driver chair for an authored FourWheelVehicle. Assign this chair as the vehicle's
/// Seat instead of adding a second chair. The host validates garage assignment before seating.
/// </summary>
[Title( "Garage Driver Seat" ), Category( "DarkRP Next" )]
public sealed class GarageDriverSeat : BaseChair
{
	[Property, Description( "Prevent guest driver passes while this driver seat is assigned to a garage owner. Existing occupants stay seated." )]
	public bool OwnerOnly { get; set; } = false;

	public override bool CanEnter( PlayerController player )
	{
		if ( !base.CanEnter( player ) ) return false;
#if SERVER
		return GameManager.CanEnterGarageDriverSeat( this, player );
#else
		// The local Use prompt must not require private assignment data.
		return true;
#endif
	}
}
