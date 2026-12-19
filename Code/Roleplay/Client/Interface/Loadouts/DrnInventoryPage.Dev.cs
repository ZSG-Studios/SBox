#if !SERVER
using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;

namespace DarkRPNext.Client;

// Editor dev session only: force a hotbar cell's state on the Inventory page for screen checks (Coordinator ruling,
// "Forcing loading and error states in the dev session"). Does nothing unless DrnDevSession.Active, which is always false
// on a server and outside the editor. The host never sees it: it changes only how the cell is drawn.
public partial class DrnInventoryPage
{
	private static readonly Dictionary<int, string> devSlots = new();

	[ConCmd( "rp_dev_hotbar_state", Help = "Editor dev session: draw hotbar cell 1-30 as warning (out of stock), blocked (restricted), pending or off; 'all off' clears every cell." )]
	public static void SetDevHotbarState( string slot, string state = "off" )
	{
		if ( !DrnDevSession.Active ) return;
		if ( slot == "all" ) devSlots.Clear();
		else if ( !int.TryParse( slot, out var number ) || number is < 1 or > DrnLayout.Bars * DrnLayout.Width )
		{
			Log.Info( $"Use a cell number 1-{DrnLayout.Bars * DrnLayout.Width} (or all)." );
			return;
		}
		else if ( state is "warning" or "blocked" or "pending" ) devSlots[number - 1] = state;
		else devSlots.Remove( number - 1 );
		Log.Info( $"Dev hotbar states: {(devSlots.Count == 0 ? "none" : string.Join( ", ", devSlots.Select( x => $"{x.Key + 1}={x.Value}" ) ))}." );
		if ( Game.ActiveScene is not { } scene ) return;
		foreach ( var page in scene.GetAllComponents<ScreenPanel>().SelectMany( x => x.GetPanel()?.Descendants ?? Enumerable.Empty<Sandbox.UI.Panel>() )
			.OfType<DrnInventoryPage>() )
		{
			page.StateHasChanged();
		}
	}

	static partial void DevSlotState( int index, ref string state )
	{
		if ( DrnDevSession.Active && devSlots.TryGetValue( index, out var forced ) ) state = forced;
	}
}
#endif
