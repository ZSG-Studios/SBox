/// <summary>
/// Where these limits were kept before: one saved console variable of Buildkit's Extender. It is declared under the same
/// name, because the engine gives a saved value only to a variable with that name. We read it and never set or clear it,
/// so going back to a version with the Extender finds the old limits.
/// </summary>
public static partial class DrnAddonLimits
{
	[ConVar( "extender_settings_data", ConVarFlags.Protected | ConVarFlags.Saved | ConVarFlags.Hidden )]
	private static string ExtenderSettings { get; set; } = "";

	/// <summary>The old limits we still have: <c>id=value&amp;id=value</c>, both sides escaped. Others were for features that are gone.</summary>
	private static Dictionary<string, string> OldValues()
	{
		var values = new Dictionary<string, string>();
		foreach ( var part in (ExtenderSettings ?? "").Split( '&', StringSplitOptions.RemoveEmptyEntries ) )
		{
			var at = part.IndexOf( '=' );
			if ( at <= 0 ) continue;
			var id = Uri.UnescapeDataString( part[..at] );
			if ( catalog.ContainsKey( id ) ) values[id] = Uri.UnescapeDataString( part[(at + 1)..] );
		}
		return values;
	}
}
