#if !SERVER
namespace DarkRPNext.Client;

public partial class DrnIntro
{
	// The menu key (M or its alternate) never gets swallowed: it finishes the introduction and opens the menu.
	private protected override bool HandleShortcut()
	{
		if ( !GuideShortcut.CityPressed ) return false;
		Finish();
		DrnMenu.Toggle();
		return true;
	}
}
#endif
