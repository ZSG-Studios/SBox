using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>
/// The materials a tool's material grid (DrnToolSheetMaterials) offers, grouped for display. Which materials players
/// may use is Protection's rule, <see cref="DrnMaterialPolicy"/>: the same check the host runs before it applies one,
/// so the grid never offers a material the host would refuse. Rope tools add their recommended rope and beam looks
/// as a first category. This class adds only categories and budgeted preview loading.
/// </summary>
internal static class DrnMaterialLibrary
{
	internal sealed record Entry( string Path, string Title, string Category );

	internal const string RopeCategory = "Rope looks";
	private const string OtherCategory = "Other";

	private static Entry[] local;
	private static readonly Dictionary<string, Texture> thumbs = new( StringComparer.OrdinalIgnoreCase );

	/// <summary>Every material the policy allows, sorted by category then name. Listed once per session.</summary>
	internal static IReadOnlyList<Entry> Local()
	{
		if ( local != null ) return local;
		local = DrnMaterialPolicy.Choices()
			.Select( c => new Entry( c.Path, Title( c.Path ), CategoryOf( c.Path ) ) )
			.OrderBy( e => e.Category == OtherCategory ? 1 : 0 )
			.ThenBy( e => e.Category, StringComparer.OrdinalIgnoreCase )
			.ThenBy( e => e.Title, StringComparer.OrdinalIgnoreCase )
			.ToArray();
		return local;
	}

	/// <summary>
	/// What one material setting offers: its recommended looks first (rope tools), the current value when the policy
	/// allows it and it is not otherwise listed, then every allowed material.
	/// </summary>
	internal static IReadOnlyList<Entry> For( IReadOnlyList<(string Path, string Title)> recommended, string current )
	{
		var list = new List<Entry>();
		var seen = new HashSet<string>( StringComparer.OrdinalIgnoreCase );
		foreach ( var (path, title) in recommended ?? Array.Empty<(string, string)>() )
			if ( Allowed( path ) && seen.Add( path ) ) list.Add( new Entry( path, title ?? Title( path ), RopeCategory ) );

		var all = Local();
		var recommendedOnly = new HashSet<string>( seen, StringComparer.OrdinalIgnoreCase );
		foreach ( var entry in all ) seen.Add( entry.Path );
		if ( !string.IsNullOrWhiteSpace( current ) && !seen.Contains( current ) && Allowed( current ) )
			list.Add( new Entry( current, Title( current ), CategoryOf( current ) ) );

		// A recommended look that is also a mounted material is listed once, under the rope looks.
		list.AddRange( all.Where( e => !recommendedOnly.Contains( e.Path ) ).ToList() );
		return list;
	}

	/// <summary>The host's own rule (Protection's DrnMaterialPolicy).</summary>
	internal static bool Allowed( string path ) => DrnMaterialPolicy.Allows( path );

	internal static string Title( string path )
	{
		var name = System.IO.Path.GetFileNameWithoutExtension( path ?? "" );
		if ( string.IsNullOrWhiteSpace( name ) ) return "Material";
		if ( string.Equals( path, DrnMaterialPolicy.BuilderDefault, StringComparison.OrdinalIgnoreCase ) ) return DrnMaterialPolicy.Title( path );
		name = name.Replace( '_', ' ' ).Replace( '-', ' ' ).Trim();
		return char.ToUpperInvariant( name[0] ) + name[1..];
	}

	// A short fixed set of chips, matched on the path's words. Folder names alone gave dozens of chips such as "3t" or
	// "67thway" (seen in the editor), so anything unmatched goes to Other.
	private static readonly (string Category, string[] Words)[] Kinds =
	{
		("Wood", ["wood", "plank", "timber", "bark", "plywood"]),
		("Metal", ["metal", "steel", "iron", "rust", "alumin", "chrome", "copper", "brass"]),
		("Concrete", ["concrete", "cement", "asphalt", "pavement", "paving", "cinder", "road"]),
		("Stone & brick", ["stone", "brick", "marble", "rock", "granite", "cobble", "slate"]),
		("Glass", ["glass", "window", "mirror"]),
		("Ground", ["grass", "dirt", "sand", "mud", "ground", "soil", "gravel", "nature", "snow", "water", "leaves", "moss"]),
		("Walls & floors", ["tile", "floor", "carpet", "wallpaper", "plaster", "trim", "wall", "ceiling", "parquet"]),
		("Fabric & plastic", ["fabric", "cloth", "plastic", "rubber", "leather", "foam", "paper", "cardboard"]),
	};

	private static string CategoryOf( string path )
	{
		var p = (path ?? "").ToLowerInvariant();
		foreach ( var (category, words) in Kinds )
			if ( words.Any( p.Contains ) ) return category;
		return OtherCategory;
	}

	/// <summary>The loaded preview for a material, or null while it is pending or when it has no picture.</summary>
	internal static Texture Thumb( string path ) => path != null && thumbs.TryGetValue( path, out var t ) ? t : null;

	/// <summary>
	/// Loads previews for the given paths within the shared per-frame thumbnail budget. The preview is the
	/// material's own colour texture: in game a "thumb:" path for a material is a 1x1 placeholder. Returns how many
	/// finished this call.
	/// </summary>
	internal static int LoadThumbs( IEnumerable<string> paths )
	{
		var done = 0;
		foreach ( var path in paths )
		{
			if ( path == null || thumbs.ContainsKey( path ) ) continue;
			if ( !ThumbnailLoader.TryTakeSlot() ) break;
			var started = System.Diagnostics.Stopwatch.GetTimestamp();
			Texture texture = null;
			try
			{
				var material = Material.Load( path );
				texture = material?.GetTexture( "Color" ) ?? material?.FirstTexture;
			}
			catch ( Exception ) { }
			ThumbnailLoader.Spend( started );
			// A tiny fallback texture means a flat-colour material: the tile shows its glyph instead of a white square.
			thumbs[path] = texture is { IsValid: true, Width: > 4 } && !Placeholder( texture ) ? texture : null;
			done++;
		}
		return done;
	}

	/// <summary>
	/// True for the engine's stand-in textures (the orange stripes a glass or water material reports when it has no
	/// colour texture of its own): such tiles show the glyph, which reads better than a stripe pattern.
	/// </summary>
	private static bool Placeholder( Texture texture )
	{
		var source = texture.ResourcePath;
		if ( string.IsNullOrEmpty( source ) ) return false;
		source = source.Replace( '\\', '/' ).ToLowerInvariant();
		return source.Contains( "materials/default/" ) || source.Contains( "default_color" ) || source.Contains( "materials/dev/" );
	}
}
