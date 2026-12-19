using DarkRPNext.Client;

namespace DarkRPNext.Client
{
	// Stand-in for the settings record (the real DrnPlayerSettings reads storage): only the reads the crosshair uses.
	public static class DrnPlayerSettings
	{
		internal static readonly Dictionary<string, string> Values = new();
		public static int Revision { get; internal set; }
		public static string Effective( string id ) => Values.TryGetValue( id, out var value ) ? value : null;
		public static int Percent( string id ) => int.TryParse( Effective( id ), out var value ) ? value : 100;
	}
}

// DrnCrosshairPreference.Tint (Settings 8aab84d): accent is null so HUD follows the palette, never s&box's magenta
// from converting a null string; white by default and for a missing record; every named colour is a real colour.
static class CrosshairChecks
{
	internal static void Run( Action<bool, string> check )
	{
		var settings = DrnPlayerSettings.Values;
		try
		{
			settings.Clear();
			check( DrnCrosshairPreference.Tint == new Color( 1, 1, 1 ), "crosshair colour is white when the settings record is missing" );
			settings["crosshair.color"] = "white";
			check( DrnCrosshairPreference.Tint == new Color( 1, 1, 1 ), "crosshair colour white is white" );
			settings["crosshair.color"] = "accent";
			check( DrnCrosshairPreference.Tint == null, "crosshair colour accent is null (HUD uses the palette accent), not a converted magenta" );
			var magenta = new Color( 1, 0, 1 );
			foreach ( var name in new[] { "green", "yellow", "red", "cyan", "magenta" } )
			{
				settings["crosshair.color"] = name;
				check( DrnCrosshairPreference.Tint is { } tint && tint != magenta && tint != new Color( 1, 1, 1 ),
					$"crosshair colour {name} is its own colour" );
			}
			settings["crosshair.color"] = "nonsense";
			check( DrnCrosshairPreference.Tint == new Color( 1, 1, 1 ), "an unknown crosshair colour falls back to white" );
		}
		finally { settings.Clear(); }
	}
}
