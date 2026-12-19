using DarkRPNext.Api;
using Sandbox;

namespace CityExamples;

/// <summary>Read both action hints for the current connection and exact door.</summary>
public static class DoorActions
{
	public static (bool Use, bool Lock) Read( Connection actor, GameObject door )
	{
		if ( actor is null || door is null ) return (false, false);

		return (Rp.Property.CanUse( actor, door ), Rp.Property.CanLock( actor, door ));
	}
}
