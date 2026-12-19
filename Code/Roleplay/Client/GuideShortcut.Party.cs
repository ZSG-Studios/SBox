#if !SERVER
using Sandbox;

namespace DarkRPNext.Client;

internal sealed partial class GuideShortcut
{
	private ulong? pageKeyFrame;

	// Keys that open the M menu straight on one page (Settings · Controls, Off by default).
	private static readonly (DrnControl Key, string Page)[] pageKeys =
		[(DrnControl.PartyMenu, "party"), (DrnControl.Messages, "messages")];

	partial void CheckPartyShortcut( ref bool opened ) => opened = TryPageShortcut();

	// A page key opens the M menu on its page, or switches an open menu to it. Same gates as the Inventory key:
	// no capture, no text field, no other overlay or shortcut held; nothing while the page isn't compiled in.
	internal bool TryPageShortcut()
	{
		var frame = Application.FrameCount;
		if ( pageKeyFrame == frame ) return false;
		pageKeyFrame = frame;
		if ( toggledFrame == frame || DrnKeyCapture.HoldsKeys || Input.UsingController || !CurrentScene( Scene ) ) return false;

		foreach ( var (key, page) in pageKeys )
		{
			if ( DrnControls.State( key ) != DrnControlState.Ready || !DrnControls.Pressed( key ) ||
				!DrnMenuPageHost.Exists( page ) ) continue;
			var opened = DrnMenu.IsOpen( Scene )
				? DrnMenu.ShowPage( page )
				: InventoryIdle( key ) && DrnMenu.TryOpenPage( page );
			if ( !opened ) return false;
			MarkToggle();
			Input.Suppressed = true;
			return true;
		}
		return false;
	}
}
#endif
