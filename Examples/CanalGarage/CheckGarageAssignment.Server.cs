#if SERVER
using Sandbox;

namespace DarkRPNext;

// Optional same-assembly author check only. Never call admission or guest cleanup from diagnostics.
internal sealed partial class GarageBindings
{
	internal static string CanalAssignmentIssue( FourWheelVehicle car, GarageDriverSeat intendedDriver )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu
			|| !car.IsValid() || !car.Active || !car.Scene.IsValid() || car.Scene != Game.ActiveScene
			|| car.Scene.IsDestroyed || car.Scene.IsEditor || !car.GameObject.IsValid() || car.GameObject.IsDestroyed )
			return "Check the active vehicle on the current dedicated host.";
		var root = car.GameObject;
		if ( root.Root != root || !intendedDriver.IsValid() || !intendedDriver.Active
			|| !ReferenceEquals( car.Seat, intendedDriver ) || intendedDriver.GameObject.Root != root )
			return "Check the exact GarageDriverSeat referenced by the root vehicle.";
		var registry = Get( car.Scene );
		if ( registry is null || !registry.initialized || registry.bindingBusy || registry.pending is not null )
			return "Wait for the garage startup batch to finish before checking assignment.";
		if ( !registry.authored.TryGetValue( root.Id, out var original ) || !ReferenceEquals( original, car ) )
			return "This root was not uniquely captured at startup. Check the authored car and reload the scene.";
		if ( !registry.assigned.TryGetValue( car, out var entry ) )
			return "Unassigned vehicle. Check the private assignment and startup result. OwnerOnly alone cannot restrict entry.";
		if ( entry.RootId != root.Id || !ReferenceEquals( entry.DriverSeat, intendedDriver )
			|| !ReferenceEquals( entry.SeatObject, intendedDriver.GameObject ) )
			return "The assigned driver seat changed. Restore the authored reference and rebind on a fresh scene.";
		return null;
	}
}
#endif
