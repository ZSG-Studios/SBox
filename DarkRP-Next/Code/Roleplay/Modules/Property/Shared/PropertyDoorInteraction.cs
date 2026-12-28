namespace DarkRPNext;

/// <summary>
/// Explicit opt-in interaction for one authored property door. Authors must place this, one
/// <see cref="PropertyDoorMarker"/> and one native door on the same object, and disable the
/// native door's <c>IsUsable</c> option so there is only one player-facing activation path.
/// </summary>
[Title( "Property Door Interaction" ), Category( "DarkRP Next" ), Icon( "door_front" )]
public sealed partial class PropertyDoorInteraction : Component, Component.IPressable
{
	private bool TryResolveAuthored( bool requireUnlocked, out Sandbox.Mapping.Door door, out PropertyDoorMarker marker )
	{
		door = null;
		marker = null;
		var target = GameObject;
		if ( !this.IsValid() || !Active || !target.IsValid() || target.IsDestroyed || !target.Active ) return false;

		var doors = target.Components.GetAll<Sandbox.Mapping.Door>().Take( 2 ).ToArray();
		var markers = target.Components.GetAll<PropertyDoorMarker>().Take( 2 ).ToArray();
		var adapters = target.Components.GetAll<PropertyDoorInteraction>().Take( 2 ).ToArray();
		if ( doors.Length != 1 || markers.Length != 1 || adapters.Length != 1
			|| !ReferenceEquals( adapters[0], this ) ) return false;

		door = doors[0];
		marker = markers[0];
		if ( !door.IsValid() || !door.Active || door.GameObject != target || door.IsUsable
			|| (requireUnlocked && door.IsLocked)
			|| door.LinkedDoor is not null || !marker.IsValid() || !marker.Active || marker.GameObject != target
			|| string.IsNullOrWhiteSpace( marker.DoorKey ) ) return false;

		// The disabled native door remains present for movement only. Any third pressable would
		// make PlayerController selection ambiguous and is therefore not a supported authored door.
		foreach ( var component in target.Components.GetAll() )
		{
			if ( component is not Component.IPressable ) continue;
			if ( !ReferenceEquals( component, this ) && !ReferenceEquals( component, door ) ) return false;
		}

		return true;
	}

	internal bool TryResolveHostDoor( out Sandbox.Mapping.Door door, out PropertyDoorMarker marker ) =>
		TryResolveAuthored( true, out door, out marker );

	internal bool TryResolveHostLockDoor( out Sandbox.Mapping.Door door, out PropertyDoorMarker marker ) =>
		TryResolveAuthored( false, out door, out marker );

	private bool HasCurrentClientAim( Component.IPressable.Event e )
	{
#if SERVER
		return true;
#else
		if ( e.Source is not PlayerController controller || !controller.IsValid()
			|| Connection.Local is not { IsActive: true } local ) return false;
		var player = Player.FindLocalPlayer();
		return player.IsValid() && player.Active && ReferenceEquals( player.Controller, controller )
			&& ReferenceEquals( player.Network.Owner, local ) && player.HasPropertyDoorAim( this );
#endif
	}

	private bool HasCurrentClientPress( Component.IPressable.Event e )
	{
#if SERVER
		return true;
#else
		if ( !HasCurrentClientAim( e ) || e.Source is not PlayerController controller ) return false;
		return controller.EnablePressing && ReferenceEquals( controller.Hovered, this )
			&& Input.Pressed( controller.UseButton );
#endif
	}

	Component.IPressable.Tooltip? Component.IPressable.GetTooltip( Component.IPressable.Event e )
	{
		if ( !HasCurrentClientAim( e ) || !TryResolveAuthored( true, out var door, out _ ) ) return null;
		var opening = door.State is Sandbox.Mapping.Door.DoorState.Closed or Sandbox.Mapping.Door.DoorState.Closing;
		var title = opening ? door.OpenTooltipTitle : door.CloseTooltipTitle;
		var description = opening ? door.OpenTooltipDescription : door.CloseTooltipDescription;
		if ( string.IsNullOrWhiteSpace( description ) && !string.IsNullOrWhiteSpace( PropertyTitle )
			&& !string.Equals( title?.Trim(), PropertyTitle.Trim(), System.StringComparison.OrdinalIgnoreCase ) )
			description = PropertyTitle.Trim();

		return new Component.IPressable.Tooltip(
			title,
			opening ? door.OpenTooltipIcon : door.CloseTooltipIcon,
			description );
	}

	bool Component.IPressable.CanPress( Component.IPressable.Event e ) =>
		HasCurrentClientAim( e ) && TryResolveAuthored( true, out _, out _ );

	bool Component.IPressable.Press( Component.IPressable.Event e )
	{
		if ( !HasCurrentClientPress( e ) || !TryResolveAuthored( true, out _, out _ ) ) return false;
		RequestUse();
		return true;
	}

	[Rpc.Host]
	private void RequestUse()
	{
#if SERVER
		UseOnHost( Rpc.Caller );
#endif
	}

	[Rpc.Host]
	internal void RequestLockState( bool locked )
	{
#if SERVER
		LockStateOnHost( Rpc.Caller, locked );
#endif
	}

	partial void UseOnHost( Connection caller );
	partial void LockStateOnHost( Connection caller, bool locked );
}
