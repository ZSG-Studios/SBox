using System;
using System.Globalization;
using System.Text;

namespace DarkRPNext.Client;

/// <summary>
/// The fixed item category palette (Food green, Drink cyan, Medical red, Armor blue, Weapon neutral, Tool amber,
/// Gear violet, Other grey), fitted to the player's palette: each hue is darkened or lightened until the glyph reads
/// on the tile (3:1, or 4.5:1 in high contrast), and the plate behind it is the same hue at low opacity.
/// </summary>
public static class DrnItemTints
{
	private static readonly (DrnItemTile.Category Category, string Hue)[] Hues =
	{
		(DrnItemTile.Category.Food, "#7FD36E"),
		(DrnItemTile.Category.Drink, "#4FCFE0"),
		(DrnItemTile.Category.Medical, "#FF6B6B"),
		(DrnItemTile.Category.Armor, "#6FA3FF"),
		(DrnItemTile.Category.Weapon, null), // neutral: the palette's text colour
		(DrnItemTile.Category.Tool, "#FFB547"),
		(DrnItemTile.Category.Gear, "#B98CFF"),
		(DrnItemTile.Category.Other, "#A3A3A3"),
	};

	public static string Key( DrnItemTile.Category category ) => category.ToString().ToLowerInvariant();

	/// <summary>Class for a panel outside DrnItemTile (the HUD hotbar slot): tints its .drn-item-glyph and .drn-item-plate descendants.</summary>
	public static string ClassFor( DrnItemTile.Category category ) => "drn-tint-" + Key( category );

	/// <summary>Glyph colour for <paramref name="category"/> on this palette's raised surface.</summary>
	public static string Tint( DrnTheme.Palette p, DrnItemTile.Category category, bool highContrast = false )
	{
		ArgumentNullException.ThrowIfNull( p );
		var hue = Array.Find( Hues, h => h.Category == category ).Hue;
		if ( hue == null ) return p.Text;
		var minimum = highContrast ? 4.5 : 3.0;
		var toward = DrnTheme.Ink( p.Raised ) == "#000000" ? "#000000" : "#FFFFFF";
		for ( var percent = 0; percent <= 90; percent += 10 )
		{
			var candidate = DrnTheme.Mix( hue, toward, percent );
			if ( DrnTheme.Ratio( candidate, p.Raised ) >= minimum ) return candidate;
		}
		return p.Text;
	}

	/// <summary>Plate colour (rgba) behind the glyph or picture: the category hue at low opacity. Weapon is neutral, so
	/// its glyph is the text colour and a plate of that colour only lifts the background under light art on dark
	/// palettes (low contrast, HUD 2026-12-18); there the plate darkens the box instead.</summary>
	public static string Plate( DrnTheme.Palette p, DrnItemTile.Category category, bool highContrast = false )
	{
		ArgumentNullException.ThrowIfNull( p );
		if ( category == DrnItemTile.Category.Weapon && DrnTheme.Ink( p.Raised ) != "#000000" )
			return Rgba( "#000000", highContrast ? "0.5" : "0.35" );
		return Rgba( Tint( p, category, highContrast ), highContrast ? "0.24" : "0.14" );
	}

	/// <summary>The runtime sheet rules for every category: glyph and picture colour, and the soft plate.</summary>
	internal static string Css( DrnTheme.Palette p, bool highContrast )
	{
		var css = new StringBuilder();
		foreach ( var (category, _) in Hues )
		{
			var tint = Tint( p, category, highContrast );
			var key = Key( category );
			css.Append( $".drn-item.tint-{key} .drn-item-glyph, .drn-tint-{key} .drn-item-glyph {{ color: {tint}; }}\n" );
			var plate = Plate( p, category, highContrast );
			css.Append( $".drn-item.tint-{key} .drn-item-plate, .drn-tint-{key} .drn-item-plate {{ background-color: {plate}; }}\n" );
			// Only white line art (upstream ui/weapons pictures and weapon DisplayIcon textures) is tinted, to give it the glyphs'
			// contrast on every palette. Colour renders (Assets/UI/drn/weapons) keep their own colours and shading.
			css.Append( $".drn-item.tint-{key} .drn-item-image.line-art, .drn-tint-{key} .drn-item-image.line-art {{ background-tint: {tint}; }}\n" );
		}
		return css.ToString();
	}

	/// <summary>#RRGGBB as rgba() with the given alpha, for glows and plates.</summary>
	internal static string Alpha( string hex, string alpha ) => Rgba( hex, alpha );

	private static string Rgba( string hex, string alpha )
	{
		int Channel( int at ) => int.Parse( hex.AsSpan( at, 2 ), NumberStyles.HexNumber, CultureInfo.InvariantCulture );
		return $"rgba({Channel( 1 )}, {Channel( 3 )}, {Channel( 5 )}, {alpha})";
	}
}
