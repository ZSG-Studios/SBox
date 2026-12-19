using System;
using System.Collections.Generic;
using System.Text.Json;

namespace DarkRPNext;

// Starting loadout: which weapon prefabs a player spawns with, applied by Server through Sandbox's OnPlayerLoadout.
public sealed partial class RpSettings
{
	/// <summary>Most prefabs one starting loadout may list.</summary>
	public const int MaxStartingLoadout = 16;
	/// <summary>Longest accepted prefab path.</summary>
	public const int StartingLoadoutPathMaxLength = 120;

	private static readonly string[] defaultStartingLoadout =
		{ "weapons/physgun/physgun.prefab", "weapons/toolgun/toolgun.prefab" };

	private IReadOnlyList<string> startingLoadout = Array.AsReadOnly( defaultStartingLoadout );

	/// <summary>False leaves Sandbox's own player loadout untouched. Default true.</summary>
	public bool StartingLoadoutEnabled { get; private set; } = true;

	/// <summary>Weapon prefab resource paths a new spawn receives, in hotbar order (as GameObject.GetPrefab takes them).
	/// Default: physics gun and tool gun. Empty means no starting weapons. Null when <see cref="StartingLoadoutEnabled"/> is false.</summary>
	public IReadOnlyList<string> StartingLoadout => StartingLoadoutEnabled ? startingLoadout : null;

	private static IReadOnlyList<string> ReadStartingLoadout( JsonElement value )
	{
		const string shape = "StartingLoadout must be an array of up to 16 unique weapon prefab paths such as \"weapons/physgun/physgun.prefab\".";
		if ( value.ValueKind != JsonValueKind.Array || value.GetArrayLength() > MaxStartingLoadout ) throw new JsonException( shape );
		var list = new List<string>();
		var seen = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
		foreach ( var entry in value.EnumerateArray() )
		{
			var path = entry.ValueKind == JsonValueKind.String ? entry.GetString() : null;
			if ( !ValidPrefabPath( path ) || !seen.Add( path ) ) throw new JsonException( shape );
			list.Add( path );
		}
		return list.AsReadOnly();
	}

	// A relative resource path: ends with .prefab, no leading slash, no "..", backslashes, drive letters or control characters.
	internal static bool ValidPrefabPath( string path )
	{
		if ( string.IsNullOrEmpty( path ) || path.Length > StartingLoadoutPathMaxLength ) return false;
		if ( !path.EndsWith( ".prefab", StringComparison.Ordinal ) || path.Length == ".prefab".Length ) return false;
		if ( path[0] == '/' || path.Contains( ".." ) || path.Contains( '\\' ) || path.Contains( ':' ) || path.Contains( "//" ) ) return false;
		foreach ( var c in path )
			if ( char.IsControl( c ) || char.IsWhiteSpace( c ) ) return false;
		return true;
	}

	private static string DescribeLoadout( RpSettings settings ) => settings.StartingLoadoutEnabled
		? "[" + string.Join( ", ", settings.startingLoadout ) + "]"
		: "off (Sandbox default)";
}
