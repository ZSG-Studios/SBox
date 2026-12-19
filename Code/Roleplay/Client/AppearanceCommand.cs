#if !SERVER
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>rp_appearance: opens the Character page's Appearance card (UI Home's DrnAppearanceCard).</summary>
public static class AppearanceCommand
{
	// The language argument is kept for compatible calls and ignored: the menu follows the game language.
	[ConCmd( "rp_appearance", Help = "Open your clothing tint on the Character page." )]
	public static void Open( string language = "" ) => DrnAppearanceCard.TryOpen();
}
#endif
