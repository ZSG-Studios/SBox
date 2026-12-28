using Sandbox;

namespace DarkRPNext;

/// <summary>What the Props lists leave out: vehicle frames and anything longer than MaxSide (user, 2026-12-23).</summary>
public static partial class DrnSpawnPolicy
{
	// Steel models whose longest side is over 512 units, measured from their compiled meshes.
	private static readonly string[] TooLong =
	{
		"box_beam_48", "i_beam2_48", "i_beam2_60", "i_beam2_96", "i_beam_48", "i_beam_64",
		"i_beam_96", "l_beam__48", "plank_48", "step_beam_48", "step_beam_64", "step_beam_96",
		"truss_144", "truss_48", "truss_96", "u_beam_48",
	};

	private static bool Unlisted( SpawnlistResource.Entry item )
	{
		if ( item?.Kind != SpawnlistItemKind.Item || item.GetIdent() is not { } ident ) return false;
		const string steel = "prop:models/construction/steel-structures/";
		if ( !ident.StartsWith( steel, System.StringComparison.OrdinalIgnoreCase ) ) return false;
		var path = ident["prop:".Length..];
		return VehiclePart( path ) || TooLong.Contains( System.IO.Path.GetFileNameWithoutExtension( path ) );
	}

	// Trims the loaded list in memory (the Sandbox asset is not edited), then drops headings left with nothing under them.
	static partial void Tidy( SpawnlistResource list )
	{
		if ( list.Items is not { } items || !items.Any( Unlisted ) ) return;
		items.RemoveAll( Unlisted );
		for ( var i = items.Count - 1; i >= 0; i-- )
			if ( items[i].Kind == SpawnlistItemKind.Title && (i == items.Count - 1 || items[i + 1].Kind == SpawnlistItemKind.Title) )
				items.RemoveAt( i );
	}
}
