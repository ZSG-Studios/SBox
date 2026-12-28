using DarkRPNext;

public sealed partial class GameManager
{
	/// <summary>Additional host admission check for a project-owned driver chair. Never moves an occupant.</summary>
	internal static bool CanEnterGarageDriverSeat( BaseChair seat, PlayerController controller )
	{
		if ( !Application.IsDedicatedServer ) return true;
		if ( !Networking.IsHost || Game.IsOnMenu || !seat.IsValid() || !seat.Active
			|| !seat.GameObject.IsValid() || seat.GameObject.IsDestroyed || !seat.Scene.IsValid()
			|| seat.Scene.IsDestroyed || seat.Scene.IsEditor || seat.Scene != Game.ActiveScene ) return false;

		var bindings = GarageBindings.Get( seat.Scene );
		if ( bindings is null || !bindings.TryDriverRestriction( seat, out var account ) ) return false;
		if ( account is null ) return true;

		var manager = Current;
		if ( manager is null || manager.Scene != seat.Scene || manager.changingGarage || manager.editingGarageGuest
			|| !controller.IsValid() || !controller.Active || controller.Scene != seat.Scene
			|| !controller.GameObject.IsValid() || controller.GameObject.IsDestroyed ) return false;
		var caller = controller.Network.Owner;
		if ( caller is null || !caller.IsActive || account.Value <= 0
			|| !ReferenceEquals( Connection.Find( caller.Id ), caller ) || !Connection.All.Contains( caller )
			|| !manager.ProfileReady( caller ) ) return false;
		var player = manager.FindLivePlayer( caller );
		return player.IsValid() && player.Active && player.Health > 0 && player.Scene == seat.Scene
			&& !player.GameObject.IsDestroyed && ReferenceEquals( player.Network.Owner, caller )
			&& ReferenceEquals( player.Controller, controller ) && manager.IsCurrentPlayerData( player.PlayerData, caller )
			&& ReferenceEquals( Current, manager ) && ReferenceEquals( GarageBindings.Get( seat.Scene ), bindings )
			&& bindings.TryDriverRestriction( seat, out var currentAccount ) && currentAccount == account
			&& ((long)caller.SteamId == account.Value || bindings.GuestMayDrive( manager, seat, caller )
				// Parties: the owner gave this player (or their party) the Vehicles permission.
				|| DrnParties.Allows( account.Value, (long)caller.SteamId, DrnPartyPermission.Vehicles ));
	}
}

namespace DarkRPNext
{
	internal sealed partial class GarageBindings
	{
		private bool PendingDriverSeat( BaseChair seat, Guid rootId, bool driver ) =>
			pending is not null && pending.Slots.Values.Any( slot =>
				(driver && slot.Id == rootId) || (slot.Car.IsValid() && ReferenceEquals( seat, slot.Car.Seat )) );

		// No restriction for unrelated seats. A changed driver chair must not turn into an unassigned seat.
		internal bool TryDriverRestriction( BaseChair seat, out long? account, bool inspectOnly = false )
		{
			account = null;
			var root = seat.GameObject.Root;
			if ( !root.IsValid() || root.IsDestroyed || Scene != seat.Scene ) return false;
			var vehicle = root.GetComponent<FourWheelVehicle>( true );
			var driver = vehicle.IsValid() && ReferenceEquals( seat, vehicle.Seat );
			// While reading or committing a file the candidate set may not be published yet.
			// Between those phases only the queued driver seats are reserved.
			if ( driver && (!initialized || (bindingBusy && authored.ContainsKey( root.Id ))) ) return false;
			if ( PendingDriverSeat( seat, root.Id, driver ) ) return false;

			foreach ( var (car, entry) in assigned )
			{
				var original = ReferenceEquals( seat, entry.DriverSeat );
				var current = car.IsValid() && ReferenceEquals( seat, car.Seat );
				var replacement = root.Id == entry.RootId && driver;
				if ( !original && !current && !replacement ) continue;
				if ( car.IsValid() && !ReferenceEquals( car.Seat, entry.DriverSeat ) )
				{
					if ( !inspectOnly ) RetireChangedDriver( car, entry );
					return false;
				}

				// GetAllObjects(false) captures the original root first, before any descendants.
				if ( bindingBusy || account.HasValue || !original || !current || !replacement || !ReferenceEquals( car, vehicle )
					|| entry.Members.Length == 0 || !ReferenceEquals( entry.Members[0], root ) || !Unclaimed( root )
					|| !ReferenceEquals( seat.GameObject, entry.SeatObject ) || !ReferenceEquals( car.GameObject, root )
					|| !car.Active || car.Scene != Scene || root.IsDestroyed || !root.Enabled || seat.IsOccupied
					|| !ReferenceEquals( Scene.Directory.FindByGuid( entry.RootId ), root )
					|| !ReferenceEquals( authored.GetValueOrDefault( entry.RootId ), car )
					|| GameManager.Current?.CanChangeGarageBinding( Scene, entry.RootId ) != true ) return false;
				if ( !inspectOnly ) RetireOwnerOnlyPass( car, entry );
				account = entry.Account;
			}
			return true;
		}
	}
}
