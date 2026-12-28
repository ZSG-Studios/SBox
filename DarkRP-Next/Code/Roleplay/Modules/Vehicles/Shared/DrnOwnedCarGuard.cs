namespace DarkRPNext;

/// <summary>
/// Added by the host to an owned car taken out of the garage (the prefab's own driver seat is Sandbox's plain chair).
/// On a dedicated host, anyone in the driver seat who is not the owner, and not given Vehicles by the owner through
/// Parties, is put out of the seat at once. Passenger seats are DrnPassengerSeats'. Does nothing on clients, listen hosts or the editor.
/// </summary>
[Title( "Owned Car Guard" ), Category( "DarkRP Next" ), Hide]
public sealed class DrnOwnedCarGuard : Component
{
	/// <summary>The owning account (SteamID64). Set by the host before the car spawns.</summary>
	[Property] public long Account { get; set; }

#if SERVER
	private TimeSince lastCheck;

	protected override void OnFixedUpdate()
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || Account <= 0 || lastCheck < 0.1f ) return;
		lastCheck = 0;
		var vehicle = GameObject.Root.GetComponent<FourWheelVehicle>( true );
		var seat = vehicle.IsValid() ? vehicle.Seat : null;
		if ( !seat.IsValid() || !seat.IsOccupied ) return;
		var driver = seat.GetOccupant();
		var caller = driver.IsValid() ? driver.Network.Owner : null;
		if ( caller is not null && Allowed( (long)caller.SteamId ) ) return;
		if ( driver.IsValid() ) seat.Eject( driver );
	}

	private bool Allowed( long actor ) =>
		actor == Account || DrnParties.Allows( Account, actor, DrnPartyPermission.Vehicles );
#endif
}
