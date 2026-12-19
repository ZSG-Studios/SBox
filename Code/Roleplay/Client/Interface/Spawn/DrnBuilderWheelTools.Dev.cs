using System.Linq;
using Sandbox;

#if !SERVER
namespace DarkRPNext.Client;

/// <summary>Editor dev session helper for screen checks (Docs/Team/screenchecks/ui-tools.md): opens the middle-mouse
/// tool picker without the key. Inactive outside the dev session.</summary>
public partial class DrnBuilderWheelTools
{
	[ConCmd( "rp_dev_tool_wheel", Help = "Editor dev session: 1 opens the middle-mouse tool picker without the key (the pointed slot follows the cursor; click a tool to pick it); 0 closes it." )]
	public static void DevToolWheelCommand( int show = 1 )
	{
		if ( !DrnDevSession.Active ) { Log.Info( "rp_dev_tool_wheel works only in the editor dev session (rp_dev_session 1)." ); return; }
		devOpen = show != 0;
		if ( devOpen ) return;
		foreach ( var wheel in Game.ActiveScene?.Get<HudLayer>()?.Canvas?.Descendants.OfType<DrnBuilderWheelTools>() ?? Enumerable.Empty<DrnBuilderWheelTools>() )
			wheel.Close( false );
	}
}
#endif
