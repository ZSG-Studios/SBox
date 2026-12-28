#if SERVER
using System.Linq;
using Sandbox;

namespace DarkRPNext.Examples;

// Compile into the parent game. Call explicitly with the intended driver and a fresh catalog row.
public static class CheckGarageCar
{
	/// <summary>Returns the first author correction, or null for a matching layout. Never binds.</summary>
	public static string FirstIssue( FourWheelVehicle car, BaseChair intendedDriver, string key, VehicleModel model ) =>
		FirstIssue( car, intendedDriver, key, model, ownerOnly: false );

	/// <summary>Compare the authored seat against the intended policy without setting it.</summary>
	public static string FirstIssue( FourWheelVehicle car, BaseChair intendedDriver, string key, VehicleModel model, bool ownerOnly )
	{
		if ( !car.IsValid() || !car.Active || !car.Scene.IsValid() || car.Scene != Game.ActiveScene )
			return "Select an active car in the current scene.";
		var root = car.GameObject;
		if ( !root.IsValid() || root.IsDestroyed || root.Root != root || !root.Enabled
			|| root.GetComponentsInChildren<FourWheelVehicle>( true ).Count() != 1 )
			return "Use one FourWheelVehicle on an independent enabled root.";
		if ( !root.Network.Active || root.IsProxy || root.Network.Owner is not null
			|| root.GetComponentsInChildren<Ownable>( true ).Any() )
			return "Use a host-controlled unowned network root and remove Ownable from its hierarchy.";

		var maps = car.Scene.GetAllComponents<MapInstance>().Where( m => m.IsValid() && m.Active
			&& m.Scene == car.Scene && m.UseMapFromLaunch && m.IsLoaded ).Take( 2 ).ToArray();
		if ( maps.Length != 1 ) return "Load exactly one active launch map.";
		var mapId = RpConfig.NormalizeMapId( maps[0].MapName );
		var markers = root.GetComponentsInChildren<GarageVehicleMarker>( true ).Take( 2 ).ToArray();
		if ( markers.Length != 1 || markers[0].GameObject != root || !markers[0].Active )
			return "Place one enabled GarageVehicleMarker on the car root. Remove extra markers, including disabled ones.";
		if ( mapId.Length == 0 || markers[0].MapId != mapId )
			return "Match the marker MapId to the canonical launch map ID.";
		if ( !AddonMetadata.ValidId( key ) || markers[0].VehicleKey != key )
			return "Match the marker VehicleKey to the exact lowercase pack.bay key.";
		if ( car.Scene.GetComponentsInChildren<GarageVehicleMarker>( true ).Count( m => m.IsValid()
			&& m.Scene == car.Scene && m.VehicleKey == key ) != 1 )
			return "Give every other marker a different key, including disabled markers.";

		var renderer = root.GetComponent<SkinnedModelRenderer>( true );
		if ( model is null || !renderer.IsValid() || !renderer.Enabled
			|| renderer.Model is not { IsValid: true, IsError: false } mesh || mesh.ResourcePath != model.ModelPath )
			return "Resolve the selected model and match its exact path on the enabled root skinned renderer.";

		if ( !intendedDriver.IsValid() || !intendedDriver.Active || intendedDriver.GameObject.Root != root )
			return "Select the enabled driver chair under this car.";
		if ( !ReferenceEquals( car.Seat, intendedDriver ) )
			return "Point FourWheelVehicle.Seat at the intended driver chair, never a passenger.";
		if ( intendedDriver is not GarageDriverSeat driver )
			return "Replace the stock driver with GarageDriverSeat and reassign Seat. Leave passenger chairs unchanged.";
		if ( driver.OwnerOnly != ownerOnly )
			return ownerOnly
				? "Enable OwnerOnly on the assigned GarageDriverSeat in the authored source."
				: "Disable OwnerOnly on the assigned GarageDriverSeat in the authored source to allow guest passes.";
		var chairs = root.GetComponentsInChildren<BaseChair>( true ).ToArray();
		if ( chairs.Count( c => c.GameObject == intendedDriver.GameObject ) != 1
			|| chairs.OfType<GarageDriverSeat>().Count() != 1 )
			return "Keep only the garage driver on its chair object and use ordinary chairs for passengers.";
		if ( chairs.Any( c => c.IsOccupied ) || root.GetComponentsInChildren<PlayerController>( true ).Any()
			|| root.GetComponentsInChildren<Sandbox.Npcs.BaseNpc>( true ).Any() )
			return "Empty the driver and passenger seats and clear occupants before binding.";
		return null;
	}
}
#endif
