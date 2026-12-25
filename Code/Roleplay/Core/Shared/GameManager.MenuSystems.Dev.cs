using System;
using Sandbox;

#if !SERVER
// The editor dev session's answer to RequestMenuSystems: whatever rp_dev_menu_off last set, or all on without a dev session.
public sealed partial class GameManager
{
	private static int devMenuSystemsOff;

	private void DevMenuSystemsRead()
	{
		menuSystemsOff = DarkRPNext.DrnDevSession.Active ? devMenuSystemsOff : 0;
	}

	[ConCmd( "rp_dev_menu_off", Help = "Editor dev session: rail systems shown as switched off: business=1, services=2, party=4, added; 0 = none." )]
	public static void DevMenuSystemsOff( int off = 0 )
	{
		if ( !DarkRPNext.DrnDevSession.Active ) { Log.Info( "rp_dev_menu_off needs the editor dev session (rp_dev_session 1)." ); return; }
		devMenuSystemsOff = off & 7;
		if ( Current is { } m ) m.menuSystemsOff = devMenuSystemsOff;
	}
}
#endif
