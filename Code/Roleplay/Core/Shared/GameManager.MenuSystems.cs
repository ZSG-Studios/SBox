using System;
using Sandbox;

// Which whole menu systems this server has switched off (Business, Services, Party), so the M-menu rail can leave
// their entries out. Asked on arrival (DrnMenuSystemsAsk) and again per menu opening; the host answers from its own
// policies and takes nothing from the client. Until the first answer those entries stay hidden, so a switched-off page
// never flashes up. In the editor the client answers itself (rp_dev_menu_off).
public sealed partial class GameManager
{
	// Only a client keeps and reads the answer; the server just sends it.
#if !SERVER
	private int menuSystemsOff = -1;

	/// <summary>Bits of the switched-off systems, or -1 before the first answer; part of the menu shell's render hash.</summary>
	internal static int MenuSystemsOff => Current?.menuSystemsOff ?? -1;
#else
	internal static int MenuSystemsOff => 0;
#endif

	internal static bool MenuSystemOff( string id ) => MenuSystemsOff > 0 && (MenuSystemsOff & MenuSystemBit( id )) != 0;

	/// <summary>The server has not yet said whether this system is on.</summary>
	internal static bool MenuSystemPending( string id ) => MenuSystemsOff < 0 && MenuSystemBit( id ) != 0;

	internal static int MenuSystemBit( string id ) => id switch { "business" => 1, "services" => 2, "party" => 4, _ => 0 };

	internal static void RequestMenuSystems() => Current?.RequestMenuSystemsRead();

	[Rpc.Host]
	private void RequestMenuSystemsRead()
	{
#if SERVER
		MenuSystemsOnHost( Rpc.Caller );
#else
		DevMenuSystemsRead();
#endif
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	private void ReceiveMenuSystems( Guid recipient, int off )
	{
#if !SERVER
		if ( recipient == Connection.Local?.Id ) menuSystemsOff = off;
#endif
	}

}
