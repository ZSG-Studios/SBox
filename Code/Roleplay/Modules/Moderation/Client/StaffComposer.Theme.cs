using Sandbox.UI;

namespace DarkRPNext.Client;

// The composer uses Theme's drn-* classes on its own native controls (so every @ref focus guard stays).
// Load the component layout once and keep the live palette sheet bound for colours and contrast.
public partial class StaffComposer
{
	private StyleSheet themePalette;
	private bool themeComponentsLoaded;

	protected override void OnTreeBuilt()
	{
		base.OnTreeBuilt();
		var root = Panel;
		if ( !root.IsValid() || root.IsDeleting ) return;
		if ( !themeComponentsLoaded )
		{
			root.StyleSheet.Load( DrnThemedPanel.ComponentSheet );
			themeComponentsLoaded = true;
		}
		DrnThemeSheet.Bind( root, ref themePalette );
	}
}
