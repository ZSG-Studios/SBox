#if !SERVER
using System;
using System.Collections.Generic;
using Sandbox;

namespace DarkRPNext.Client;

// Editor dev session only: force the Inventory page's loading, error and empty states for screen checks
// (Coordinator ruling, "Forcing loading and error states in the dev session"). Does nothing unless
// DrnDevSession.Active, which is always false on a server and outside the editor.
internal static partial class DrnInventoryBrowser
{
	/// <summary>ok (default), hold (no answer: loading, then the real timeout and its error with Reload), fail (the host's error), empty (no items).</summary>
	internal static string DevState { get; private set; } = "ok";

	[ConCmd( "rp_dev_inventory_state", Help = "Editor dev session: ok, hold (loading, then timeout), fail (error + Retry) or empty (no items) for the Inventory page's item reads." )]
	public static void SetDevState( string state )
	{
		if ( !DrnDevSession.Active ) return;
		DevState = state is "hold" or "fail" or "empty" ? state : "ok";
		Log.Info( $"Dev inventory reads: {DevState}." );
		Reload();
	}

	/// <summary>rp_dev_inventory_capacity: stacks used to report instead of the host's (-1 = off), to see a near-full inventory.</summary>
	internal static int DevCapacityUsed { get; private set; } = -1;

	[ConCmd( "rp_dev_inventory_capacity", Help = "Editor dev session: report this many of the 4096 item kinds as used on the Inventory page (-1 = the real dev answer)." )]
	public static void SetDevCapacity( int used )
	{
		if ( !DrnDevSession.Active ) return;
		DevCapacityUsed = used < 0 ? -1 : Math.Min( used, GameManager.InventoryMaxStacks );
		Log.Info( $"Dev inventory capacity: {(DevCapacityUsed < 0 ? "real" : DevCapacityUsed.ToString())}." );
		Reload();
	}

	/// <summary>True when the reply was swallowed (hold). Otherwise may replace the reply before it is applied.</summary>
	private static bool DevAnswer( ref long revision, ref int total, ref IReadOnlyList<DrnInventoryRow> rows, ref string status )
	{
		if ( !DrnDevSession.Active || DevState == "ok" ) return false;
		switch ( DevState )
		{
			case "hold":
				return true;
			case "fail":
				revision = -1;
				rows = null;
				status = "The server didn't answer.";
				return false;
			default:
				total = 0;
				rows = Array.Empty<DrnInventoryRow>();
				return false;
		}
	}
}
#endif
