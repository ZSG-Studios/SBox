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

	/// <summary>It has thrusters, wheels, hoverballs or a vehicle of its own.</summary>
	public static bool Driven( List<GameObject> group )
	{
		foreach ( var part in group )
			if ( part.Components.Get<ThrusterEntity>( FindMode.EverythingInSelfAndDescendants ).IsValid() ||
				part.Components.Get<WheelEntity>( FindMode.EverythingInSelfAndDescendants ).IsValid() ||
				part.Components.Get<HoverballEntity>( FindMode.EverythingInSelfAndDescendants ).IsValid() ||
				SafeguardBodies.IsVehicle( part ) ) return true;
		return false;
	}

	public static Connection Owner( GameObject part ) => part.GetComponent<Ownable>( true )?.Owner;
}
