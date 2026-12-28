using Sandbox.UI;

namespace Sandbox.UI
{
	public partial class Panel
	{
		protected virtual int BuildHash() => 0;
		public virtual void OnDeleted() { }
	}
}

namespace DarkRPNext.Client
{
	// The Razor halves of the rail pages: the generator makes each class a Panel.
	public partial class DrnPaymentsPage : Panel { }
	public partial class DrnShopPage : Panel { }
	public partial class DrnAtmScreen : Panel { }

	// Theme types the page logic names. Copied signatures from Theme's .razor @code blocks.
	public partial class DrnBadge : Panel { public enum Tone { Neutral, Accent, Success, Warning, Danger } }
	public partial class DrnPage : Panel { public enum Status { Ready, Loading, Empty, Error } }
	public partial class DrnTabs : Panel { public sealed record Tab( string Id, string Label, string Icon = null, string Badge = null, bool Disabled = false ); }
	public partial class DrnButton : Panel { public enum Kind { Secondary, Primary, Danger, Ghost } }
	public partial class DrnRailDrawer : Panel { public bool Close() => false; }
}

namespace Sandbox.UI
{
	// The engine's stylesheet type, named by panels that bind Theme's live palette (ReportPanel, 11f6d8c).
	public sealed class StyleSheet { }
}

namespace DarkRPNext.Client
{
	// Theme's live palette binding records which roots were bound; layout and colours are not modelled here.
	public static class DrnThemeSheet
	{
		internal static readonly List<Sandbox.UI.Panel> Bound = [];
		// appearance.highContrast (Theme); settable here so panels that redraw on it can be checked.
		public static bool HighContrast { get; internal set; }
		public static bool ReducedMotion { get; internal set; }
		public static void Bind( Sandbox.UI.Panel root, ref Sandbox.UI.StyleSheet sheet )
		{
			sheet ??= new();
			if ( !Bound.Contains( root ) ) Bound.Add( root );
		}
	}
	public static class DrnThemedPanel { public const string ComponentSheet = "/Roleplay/Client/Interface/Theme/DrnComponents.scss"; }
}
