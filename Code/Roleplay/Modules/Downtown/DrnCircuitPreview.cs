#if SANDBOX
using System;
using Sandbox;
using DarkRPNext;

/// <summary>Resolve the current Circuit registration without retaining a script callback. Permissions stay on the host.</summary>
public static class DrnCircuitPreview
{
	public static bool Supported( GameObject root ) =>
		root.IsValid() && !root.IsDestroyed && root.Active && root.Root == root && root.Scene == Game.ActiveScene &&
		root.GetComponent<DowntownDoor>( true ) is { } door && door.IsValid() &&
		root.GetComponent<PropertyDoorMarker>( true ) is { } marker && marker.IsValid() &&
		!Hatch( door.JobDoorKey ) && !Hatch( marker.DoorKey ) &&
		root.GetComponent<DowntownDoorPresentation>( true )?.Manhole != true;

	private static bool Hatch( string key ) => key is "downtown-manhole001" or "downtown-manhole002";

	// Only the leaf may use the native path. An unverified extra pressable must
	// still block Use while the script world is being replaced.
	private static Component Candidate( GameObject root, out bool attached )
	{
		attached = false;
		if ( !root.IsValid() || root.IsDestroyed ) return null;
		Component candidate = null;
		foreach ( var part in root.Components.GetAll<Component>( FindMode.EverythingInSelf ) )
		{
			if ( part is DowntownDoor ) continue;
			if ( part is not Component.IPressable && part.GetType().Name != "CircuitDoorDevice" ) continue;
			if ( attached ) return null;
			attached = true;
			candidate = part;
		}
		return candidate;
	}

	public static bool HasHardware( GameObject root )
	{
		Candidate( root, out var attached );
		return attached;
	}

	// Match CircuitDoorExtension.Resolve on the exact leaf. A script publication can
	// replace a registered type without changing its name. Never cache the old type.
	private static bool RegisteredDevice( Component part )
	{
		var actual = part.GetType();
		if ( actual.Name != "CircuitDoorDevice" || actual.BaseType?.Name != "CircuitComponent" ) return false;
		var library = Game.TypeLibrary;
		var device = library.GetType( actual );
		var parent = library.GetType( actual.BaseType );
		if ( device is not { IsValid: true } || device.TargetType != actual ||
			parent is not { IsValid: true } || parent.TargetType != actual.BaseType ) return false;

		var matches = 0;
		foreach ( var entry in library.GetTypes<Component.IPressable>() )
		{
			if ( entry.TargetType.Name != "CircuitDoorDevice" ) continue;
			if ( entry.TargetType != actual || ++matches != 1 ) return false;
		}
		if ( matches != 1 ) return false;
		var id = device.GetProperty( "CatalogId" );
		var revision = device.Revision;
		var baseRevision = parent.Revision;
		return id?.PropertyType == typeof( string ) && id.GetValue( part ) is string value && value == "control.door" &&
			device.IsValid && parent.IsValid && device.Revision == revision && parent.Revision == baseRevision &&
			ReferenceEquals( Game.TypeLibrary.GetType( actual ), device ) &&
			ReferenceEquals( Game.TypeLibrary.GetType( actual.BaseType ), parent );
	}

	internal static Component Hardware( GameObject root )
	{
		var part = Candidate( root, out _ );
		if ( part is not Component.IPressable || !part.IsValid() || !part.Active || part.GameObject != root ||
			!Supported( root ) || root.Tags.Has( "player" ) ) return null;
		try
		{
			return RegisteredDevice( part ) && Supported( root ) && !root.Tags.Has( "player" ) &&
				part.IsValid() && part.Active && part.GameObject == root &&
				ReferenceEquals( part, Candidate( root, out _ ) ) ? part : null;
		}
		catch ( Exception )
		{
			// A retiring registration or property must not authorize the native path.
			return null;
		}
	}

#if !SERVER
	public static bool TryPress( GameObject root, Component.IPressable.Event e, out bool handled )
	{
		handled = false;
		if ( !HasHardware( root ) ) return false;
		if ( Hardware( root ) is not Component.IPressable part ) return true;
		try
		{
			handled = part.CanPress( e ) && ReferenceEquals( part, Hardware( root ) ) && part.Press( e );
		}
		catch ( Exception )
		{
			// A retiring device must never fall through to RequestUse.
			handled = false;
		}
		return true;
	}
#endif
}

#if !SERVER
// The editor also checks host script calls against the client assembly.
public static class DrnCircuitHost
{
	public static bool Open( GameObject root ) => false;
	public static bool Locked( GameObject root ) => true;
	public static bool Request( GameObject root, Connection caller, string action, bool commit, Action<Component> forget ) => false;
	public static void Press( GameObject root, Action handle ) => handle();
	public static void Fit( GameObject root, Action handle ) => handle();
}
#endif
#endif
