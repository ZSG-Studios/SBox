// Double for Code/Roleplay/Client/Interface/Startup/DrnIntro.razor (Razor components aren't compiled in this
// suite). DrnMenuShell's Help · Replay introduction switches to it like any other overlay.
namespace DarkRPNext.Client
{
	public sealed class DrnIntro : CityOverlay
	{
		// 97f1fbb: menu openers call YieldToMenu first; like the real one, it closes the open introduction (seen-cookie not modelled).
		internal static int Yields;
		internal static bool Seen { get; set; }
		internal static bool Show() => Switch<DrnIntro>( "DarkRP Next introduction", onlyIfIdle: true ) is not null;
		internal static bool YieldToMenu( Scene scene )
		{
			Yields++;
			if ( !scene.IsValid() || ActiveOverlay( scene ) is not DrnIntro intro ) return false;
			intro.Close();
			return ActiveOverlay( scene ) == null;
		}
	}
}
