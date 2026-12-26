/// <summary>What a joined build is doing. Every guard judges the whole group, never one part of it.</summary>
public static class SafeguardUse
{
	/// <summary>Someone sits in it, in something joined to it, or is carried by it as a child.</summary>
	public static bool Occupied( List<GameObject> group )
	{
		foreach ( var part in group )
		{
			if ( SafeguardBodies.DrivenVehicle( part ) || part.Components.Get<Player>( FindMode.EverythingInSelfAndDescendants ).IsValid() ) return true;
			foreach ( var seat in part.Components.GetAll<BaseChair>( FindMode.EverythingInSelfAndDescendants ) )
				if ( seat.IsOccupied ) return true;
		}
		return false;
	}

	/// <summary>A player holds some part of it.</summary>
	public static bool Held( List<GameObject> group )
	{
		foreach ( var part in group )
			if ( part.Components.Get<SafeguardPropSafety>() is { } safety && safety.Held ) return true;
		return false;
	}

	// What moves a build by itself, by saved type name, so Circuit's parts are known without needing Circuit.
	static readonly string[] driveTypes =
		{ "ThrusterEntity", "WheelEntity", "HoverballEntity", "CircuitVectorThruster", "CircuitForcer", "CircuitHoverball", "CircuitWheel" };
	// A component never changes its type, and saving one to read it is not for every tick.
	static readonly Dictionary<Component, bool> drives = new();

	/// <summary>It has thrusters, wheels, hoverballs, forcers or a vehicle of its own.</summary>
	public static bool Driven( List<GameObject> group )
	{
		foreach ( var part in group )
		{
			if ( SafeguardBodies.IsVehicle( part ) ) return true;
			foreach ( var component in part.Components.GetAll<Component>( FindMode.EverythingInSelfAndDescendants ) )
				if ( Drives( component ) ) return true;
		}
		return false;
	}

	static bool Drives( Component component )
	{
		if ( drives.TryGetValue( component, out var known ) ) return known;
		if ( drives.Count >= 8192 ) drives.Clear();
		var type = component.Serialize()?["__type"]?.ToString();
		return drives[component] = type is not null && driveTypes.Contains( type.Split( '.' ).Last() );
	}

	public static Connection Owner( GameObject part ) => part.GetComponent<Ownable>( true )?.Owner;
}
