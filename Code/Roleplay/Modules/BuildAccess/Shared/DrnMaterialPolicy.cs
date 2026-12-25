namespace DarkRPNext;

/// <summary>
/// Which surface materials players may put on their builds: the Material tool, rope, elastic and slider lines,
/// builder blocks and the material overrides Sandbox's inspector RPCs set. The same rule runs on the client (to
/// list and grey out choices) and on the host (to refuse). The host never trusts the client's answer.
/// <list type="bullet">
/// <item>Local, mounted <c>.vmat</c> files only. Workshop packages are refused.</item>
/// <item>Not under engine, editor, effect or interface folders of <c>materials/</c>, and not error, line, helper or
/// decal materials.</item>
/// <item>The rope and cable looks Sandbox offers (<see cref="RopePresets"/>) are always allowed.</item>
/// </list>
/// </summary>
public static class DrnMaterialPolicy
{
	/// <summary>A material players may choose, for pickers.</summary>
	public sealed record Choice( string Path, string Title );

	private const int MaxPath = 260;

	// Folders under materials/ that hold engine, editor, effect or interface materials, not building surfaces.
	private static readonly string[] SkippedFolders =
	{
		"effects/", "dev/", "editor/", "tools/", "skybox/", "sky/", "ui/", "game/", "particle/", "particles/",
		"sprites/", "postprocess/", "debug/", "default/hud", "overlays/", "decals/", "hud/", "vgui/",
		"models/editor/", "gizmo/", "core/",
	};

	// Engine fallbacks and helper lines that are not building surfaces, wherever they sit.
	private static readonly string[] SkippedNames = { "error", "default_line", "line" };

	/// <summary>The rope looks the rope, elastic and slider tools offer. Always allowed.</summary>
	public static IReadOnlyList<string> RopePresets => RopeLook.Presets;

	/// <summary>The builder block default. Always allowed.</summary>
	public static string BuilderDefault => BuilderCatalog.DefaultMaterial;

	private static readonly Dictionary<string, bool> verdicts = new( StringComparer.OrdinalIgnoreCase );
	private static Choice[] choices;

	/// <summary>
	/// True when players may use <paramref name="path"/>. An empty path means "no override" and is not a material;
	/// callers that reset decide that themselves.
	/// </summary>
	public static bool Allows( string path )
	{
		if ( string.IsNullOrWhiteSpace( path ) || path.Length > MaxPath ) return false;
		var key = Normalize( path );
		if ( key is null ) return false;
		lock ( verdicts )
		{
			if ( verdicts.TryGetValue( key, out var known ) ) return known;
		}
		var verdict = Decide( key );
		lock ( verdicts )
		{
			if ( verdicts.Count > 4096 ) verdicts.Clear();
			verdicts[key] = verdict;
		}
		return verdict;
	}

	/// <summary>True for no material (a reset) or a material whose resource path <see cref="Allows(string)"/> accepts.</summary>
	public static bool Allows( Material material )
	{
		if ( material is null ) return true;
		var path = material.ResourcePath;
		return !string.IsNullOrEmpty( path ) && !FromPackage( path ) && Allows( path );
	}

	/// <summary>Every allowed mounted material, builder default first, then by title. Built once per session.</summary>
	public static IReadOnlyList<Choice> Choices()
	{
		if ( choices is not null ) return choices;
		var paths = new List<string> { BuilderDefault };
		try
		{
			foreach ( var file in FileSystem.Mounted.FindFile( "materials", "*.vmat_c", true ) )
			{
				var relative = file.Replace( '\\', '/' ).TrimStart( '/' );
				// The map's ceiling fixture skins are not surfaces, and their pictures are empty.
				if ( Skipped( relative ) || relative.StartsWith( "props/ceiling_fixture", StringComparison.OrdinalIgnoreCase ) ) continue;
				paths.Add( "materials/" + relative[..^2] );
			}
		}
		catch ( Exception )
		{
			Log.Warning( "DarkRP Next could not list materials." );
		}
		choices = paths.Distinct( StringComparer.OrdinalIgnoreCase )
			.Select( p => new Choice( p, Title( p ) ) )
			.OrderBy( c => string.Equals( c.Path, BuilderDefault, StringComparison.OrdinalIgnoreCase ) ? 0 : 1 )
			.ThenBy( c => c.Title, StringComparer.OrdinalIgnoreCase )
			.ToArray();
		return choices;
	}

	/// <summary>A readable name for a material path: the file name with spaces.</summary>
	public static string Title( string path )
	{
		if ( string.Equals( path, BuilderDefault, StringComparison.OrdinalIgnoreCase ) ) return "Default material";
		var name = System.IO.Path.GetFileNameWithoutExtension( path ?? "" );
		return string.IsNullOrWhiteSpace( name ) ? "Material" : name.Replace( '_', ' ' );
	}

	// Lower-risk canonical form, or null for anything that is not a plain relative file path.
	private static string Normalize( string path )
	{
		var p = path.Trim().Replace( '\\', '/' ).TrimStart( '/' );
		if ( p.Length == 0 || p.Contains( ".." ) || p.IndexOfAny( new[] { ':', '?', '#', '%', '*', '|', '"', '<', '>' } ) >= 0
			|| p.Any( char.IsControl ) ) return null;
		return p;
	}

	private static bool Decide( string path )
	{
		if ( RopeLook.Presets.Contains( path, StringComparer.OrdinalIgnoreCase )
			|| string.Equals( path, BuilderDefault, StringComparison.OrdinalIgnoreCase ) ) return true;
		// A workshop package ident has no folder and no extension; it never ends in .vmat.
		if ( !path.EndsWith( ".vmat", StringComparison.OrdinalIgnoreCase ) ) return false;
		if ( path.StartsWith( "materials/", StringComparison.OrdinalIgnoreCase ) && Skipped( path["materials/".Length..] ) ) return false;
		if ( SkippedName( path ) || FromPackage( path ) ) return false;
		try
		{
			return FileSystem.Mounted.FileExists( path + "_c" ) || FileSystem.Mounted.FileExists( path );
		}
		catch ( Exception )
		{
			return false;
		}
	}

	// A downloaded workshop material mounts under an ordinary-looking path; its package gives it away.
	private static bool FromPackage( string path )
	{
		try { return Cloud.ResolvePrimaryAsset( path ) is not null; }
		catch ( Exception ) { return false; }
	}

	private static bool Skipped( string relative ) =>
		SkippedFolders.Any( f => relative.StartsWith( f, StringComparison.OrdinalIgnoreCase ) ) || SkippedName( relative );

	private static bool SkippedName( string path )
	{
		var name = System.IO.Path.GetFileNameWithoutExtension( path );
		return SkippedNames.Contains( name, StringComparer.OrdinalIgnoreCase )
			|| name.EndsWith( "_helper", StringComparison.OrdinalIgnoreCase )
			|| name.StartsWith( "decal", StringComparison.OrdinalIgnoreCase );
	}
}
