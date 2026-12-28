// Test-only parts of the Razor components: what the markup's @ref and @onclick would do.
using Sandbox.UI;

namespace DarkRPNext.Client;

public partial class DrnJoiningView
{
	internal void Click() => Cancel( Parent );
	internal string StageText => Stage();
	internal float Progress => Fraction();
}

public partial class DrnStartupView
{
	internal void Render()
	{
		browse = servers != null && !guide ? Child() : null;
		help = guide ? null : Child();
		prefs = settings != null && !guide ? Child() : null;
		keys = controls != null && !guide ? Child() : null;
		goBack = guide || leave != null ? Child() : null;
		Panel Child() => new() { Parent = this };
	}
	internal void Click( int index ) => Select( revision, index );
	internal void StaleClick( int index ) => Select( revision - 1, index );
	internal Panel Button( int index ) => Target( index );
	internal bool Compact => compact;
	internal bool Short => shortView;
	internal string NoticeText => notice;
	internal static (string Key, string Text)[] Guide => GuideRows;
}

public partial class DrnIntro
{
	internal int PageIndex => page;
	internal void Next() => Activate();
	internal void Step( int by ) => ChangePage( by );
	internal bool Escape() => DismissLayer();
	internal bool Shortcut() => HandleShortcut();
	internal static string KeyText( string action, string fallback ) => Key( action, fallback );
}
