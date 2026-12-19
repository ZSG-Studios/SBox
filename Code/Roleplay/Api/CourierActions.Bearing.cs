#if !SERVER
using System;
using Sandbox;

namespace DarkRPNext.Api;

public static partial class CourierActions
{
	private static bool TryGetRoutePositions( out Vector3 origin, out Vector3 destination )
	{
		origin = default;
		if ( !TryGetDestination( out destination ) || !destination.IsFinite ) return false;

		var player = Player.FindLocalPlayer();
		if ( !player.IsValid() || player.Scene != Game.ActiveScene || player.GameObject.IsDestroyed ||
			!player.IsLocalPlayer || player.Health <= 0 || !ReferenceEquals( player.Network.Owner, Connection.Local ) )
			return false;

		origin = player.WorldPosition;
		return origin.IsFinite;
	}

	/// <summary>Read the local drop bearing with +X north and -Y east.
	/// Returns false within one horizontal unit or without a current player and route.</summary>
	public static bool TryGetBearing( out string compass )
	{
		compass = null;
		if ( !TryGetRoutePositions( out var origin, out var destination ) ) return false;

		var north = destination.x - origin.x;
		var east = origin.y - destination.y;
		if ( !float.IsFinite( north ) || !float.IsFinite( east ) || north * north + east * east <= 1f )
			return false;

		// Round to the nearest eighth turn, wrapping negative angles west of north.
		var sector = (int)Math.Floor( Math.Atan2( east, north ) * 4 / Math.PI + 0.5 );
		compass = (sector & 7) switch
		{
			0 => "N",
			1 => "NE",
			2 => "E",
			3 => "SE",
			4 => "S",
			5 => "SW",
			6 => "W",
			_ => "NW"
		};
		return true;
	}
}
#endif
