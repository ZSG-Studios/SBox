// Stand-ins for the engine panel types DrnTooltip and the colour picker touch.
namespace Sandbox.UI
{
	public sealed class StyleSheet { public void Load( string path ) { } }

	public class Panel
	{
		public readonly List<string> Classes = new();
		public readonly List<(string Text, string Class)> Texts = new();
		public StyleSheet StyleSheet { get; } = new();
		public string Tooltip { get; set; }
		public string TooltipClass { get; set; }
		public Action<Panel> OnTooltip { get; set; }
		public void AddClass( string name ) => Classes.Add( name );
		public void SetClass( string name, bool on ) { Classes.Remove( name ); if ( on ) Classes.Add( name ); }
		public virtual void Tick() { }
		protected virtual int BuildHash() => 0;
	}
}

namespace DarkRPNext.Client
{
	using Sandbox.UI;

	public sealed class ParameterAttribute : Attribute { }
	internal static class DrnThemedPanel { internal const string ComponentSheet = "components"; }
	internal static class DrnThemeSheet { internal static void Bind( Panel panel, ref StyleSheet sheet ) { } }
	internal static class DrnOverlayHost { internal static void AddText( Panel tip, string text, string cls ) => tip.Texts.Add( (text, cls) ); }
	internal static partial class DrnTheme { internal static string Ink( string hex ) => "#000000"; }

	public partial class DrnColorPicker
	{
		public string Draft => draft;
		public string Error => draftError;
		public void Type( string text ) => Typed( text );
		public void Click( string hex ) => Pick( hex );
	}
}
