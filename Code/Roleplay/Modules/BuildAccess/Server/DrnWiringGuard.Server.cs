namespace DarkRPNext;

/// <summary>
/// Host: the wiring rule (U3-23), asked by DrnSandboxHooks for each end when Sandbox checks access on a link, connect or
/// unlink. Wiring needs Building on and MaxWireLinks above zero;
/// Sandbox checks access on both ends after this preliminary city and link limit check.
/// The player gets the reason through the building refusal notice. Links are counted from ManualLink pairs, so a link
/// Sandbox refuses after this listener never counts.
/// </summary>
internal static class DrnWiringGuard
{
	/// <summary>True when this player may not wire this end; they are told why.</summary>
	internal static bool Refuses( Connection caller, GameObject end, bool connecting )
	{
		if ( Decide( end.Scene, caller, end, connecting ) is not { } reason ) return false;
		DrnBuildRefusals.Send( caller, reason );
		return true;
	}

	/// <summary>Null when allowed; otherwise the reason the caller is refused.</summary>
	internal static DrnBuildRefusal? Decide( Scene scene, Connection caller, GameObject end, bool connecting )
	{
		if ( !DrnBuildAccess.BuildingEnabled() ) return DrnBuildRefusal.BuildingOff;
		if ( DrnWiring.MaxLinks <= 0 ) return DrnBuildRefusal.WireLimit;

		if ( !Permissions.Has( caller, Permissions.Admin ) && DrnCityLock.IsCity( end.Root ) ) return DrnBuildRefusal.CityProperty;

		if ( connecting && DrnWiring.LinksOf( scene, (long)caller.SteamId ) >= DrnWiring.MaxLinks ) return DrnBuildRefusal.WireLimit;
		return null;
	}
}
