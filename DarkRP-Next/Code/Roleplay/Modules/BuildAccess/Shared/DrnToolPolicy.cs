namespace DarkRPNext;

/// <summary>Exact CLR mode names for Q and host admission. A match grants no build rights.</summary>
public static class DrnToolPolicy
{
	public static bool Allows( string typeName ) => (typeName is
		"BuilderTool" or "RemoverTool" or
		"ColourTool" or "MaterialTool" or "NoCollideTool" or
		"AlignTool" or "StackTool" or "BlueprintTool" or "SignTool" or "SurfaceTool" or
		"CircuitWireTool" or "CircuitDoorTool" or "CircuitGateTool" or "CircuitChipTool" or "CircuitSpawnTool") && DrnSpawnHooks.Allows( "tool", typeName );

	/// <summary>The least opacity Surface may give a prop: see-through, never invisible. The host clamps to it.</summary>
	public const float MinSurfaceOpacity = 0.5f;
}

/// <summary>Register the same pure veto on client and host. Return false to hide and deny.
/// For example DrnSpawnHooks.Filter += (kind, id) => kind != "tool" || id != "ColourTool".
/// Kinds: prop (model path), entity (lowercase .sent path), builder (piece ID), tool,
/// tab and utility (CLR names). Tab and utility filters only control navigation.
/// Keep a reference and unsubscribe on unload. No filter can grant an unlisted item.</summary>
public static class DrnSpawnHooks
{
	public delegate bool Rule( string kind, string id );
	private static readonly System.Collections.Generic.List<Rule> rules = new();
	public static event Rule Filter
	{
		add { if ( value != null && !rules.Contains( value ) ) rules.Add( value ); }
		remove { rules.Remove( value ); }
	}

	internal static bool Allows( string kind, string id )
	{
		foreach ( var rule in rules )
			if ( !rule( kind, id ) ) return false;
		return true;
	}
}
