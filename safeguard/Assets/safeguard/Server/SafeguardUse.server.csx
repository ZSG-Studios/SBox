/// <summary>What a joined build is doing, and who moves it. Every guard judges the whole group.</summary>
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

	/// <summary>Sat in, held or driven. Spares it from freezing, within a budget; never from ghosting.</summary>
	public static bool InUse( List<GameObject> group ) =>
		Occupied( group ) || Held( group ) || group.Any( x => Driver( x ) is not null );

	/// <summary>Who drives this prop with Sandbox's Drive.</summary>
	public static Connection Driver( GameObject part ) =>
		part.Components.Get<DrivenProp>( FindMode.EverythingInSelfAndDescendants )?.Driver?.Network.Owner;

	/// <summary>
	/// Who moves this build: those holding it; else who drives it; else who sits in it; else who held it
	/// last; else its owners. Empty when nobody can be named.
	/// </summary>
	public static List<Connection> Movers( List<GameObject> group, List<Connection> holders )
	{
		var movers = holders.Distinct().ToList();
		if ( movers.Count > 0 ) return movers;
		foreach ( var part in group )
			if ( Driver( part ) is { } driver ) movers.Add( driver );
		if ( movers.Count > 0 ) return movers;
		foreach ( var part in group )
			foreach ( var player in part.Components.GetAll<Player>( FindMode.EverythingInSelfAndDescendants ) )
				if ( player.Network.Owner is { } seated ) movers.Add( seated );
		if ( movers.Count > 0 ) return movers;
		foreach ( var part in group )
			if ( part.Components.Get<SafeguardPropSafety>()?.LastHolder is { } last ) movers.Add( last );
		if ( movers.Count > 0 ) return movers;
		foreach ( var part in group )
			if ( Owner( part ) is { } owner ) movers.Add( owner );
		return movers;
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
