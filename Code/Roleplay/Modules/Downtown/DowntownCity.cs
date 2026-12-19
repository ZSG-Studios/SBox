using System;
using System.Collections.Generic;
using Sandbox;
#if SERVER
using DarkRPNext.Api;
#endif

namespace DarkRPNext;

/// <summary>
/// City-owned downtown doors: the public entrances of city buildings. During a lockdown with the server owner's
/// LockdownLocksCityDoors on (Government, R-48) they refuse to open for anyone but on-duty police and the Mayor.
/// Closing stays open to everyone. These are the Downtown Courthouse's two street entrances and City Hall's (Docs/Downtown/Sites.md);
/// other public buildings join as they are named. Never a for-sale property group.
/// </summary>
internal static class DowntownCity
{
	internal static readonly HashSet<string> Doors = new( StringComparer.Ordinal )
	{
		"downtown.pair027_left", "downtown.pair027_right", "downtown.pair028_left", "downtown.pair028_right",
		"downtown.pair016_left", "downtown.pair016_right"
	};

	/// <summary>Host only: a lockdown keeps city doors shut right now (server build only).</summary>
	internal static bool LockdownActive( Scene scene ) =>
#if SERVER
		Rp.Government.LockdownLocksCityDoors( scene );
#else
		false;
#endif

	/// <summary>Host only: true while a lockdown keeps city doors shut and the caller is neither police on duty nor Mayor.
	/// Government's API is server-build only, so the editor dev session never locks down.</summary>
	internal static bool LockedDown( Scene scene, Connection caller ) =>
#if SERVER
		Rp.Government.LockdownLocksCityDoors( scene ) &&
		!(caller is not null && (Rp.Government.IsPoliceOnDuty( caller ) || Rp.CityOffice.IsMayor( caller )));
#else
		false;
#endif
}
