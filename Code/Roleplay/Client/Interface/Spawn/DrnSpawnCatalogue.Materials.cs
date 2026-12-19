using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>
/// The Props tab's material picker for builder shapes, replacing Sandbox's ResourceSelectPopup. The list is
/// Protection's <see cref="DrnMaterialPolicy"/>, the same rule the host runs (and the tool sheet's grid lists from),
/// so the picker never offers a material the host would refuse. The choice is the same <c>builder.material</c>
/// cookie the builder tool reads; the host still decides every placement.
/// </summary>
public partial class DrnSpawnCatalogue
{
	internal sealed record MaterialChoice( string Path, string Title );

	private const int MaterialLimit = 120;

	private static MaterialChoice[] materialChoices;

	private bool pickingMaterial;
	private int materialThumbsReady;
	private readonly Dictionary<string, Texture> materialThumbs = new( StringComparer.OrdinalIgnoreCase );

	private static IReadOnlyList<MaterialChoice> MaterialChoices() =>
		materialChoices ??= DrnMaterialPolicy.Choices().Select( c => new MaterialChoice( c.Path, c.Title ) ).ToArray();

	private static string MaterialTitle( string path ) => DrnMaterialPolicy.Title( path );

	private string MaterialName() => MaterialTitle( MaterialPath() );

	/// <summary>The materials the picker shows for the current search, capped so the grid stays light.</summary>
	private IReadOnlyList<MaterialChoice> VisibleMaterials()
	{
		var q = query.Trim();
		return MaterialChoices()
			.Where( m => q.Length == 0 || m.Title.Contains( q, StringComparison.OrdinalIgnoreCase ) || m.Path.Contains( q, StringComparison.OrdinalIgnoreCase ) )
			.Take( MaterialLimit )
			.ToArray();
	}

	private void ToggleMaterialPicker()
	{
		pickingMaterial = !pickingMaterial;
		query = "";
		StateHasChanged();
	}

	private void ChooseMaterial( MaterialChoice choice )
	{
		if ( choice == null ) return;
		try { Game.Cookies.Set( MaterialKey, choice.Path ); } catch { }
		pickingMaterial = false;
		query = "";
		StateHasChanged();
	}

	private Texture MaterialThumb( MaterialChoice choice ) =>
		choice != null && materialThumbs.TryGetValue( choice.Path, out var texture ) ? texture : null;

	// The preview is the material's own colour texture: in game a "thumb:" path for a material is a 1x1 placeholder.
	// Loads share ThumbnailLoader's per-frame budget, so opening the picker never stalls a frame.
	private void TickMaterialThumbs()
	{
		if ( !pickingMaterial || section != "props" || !IsVisible ) return;
		foreach ( var choice in VisibleMaterials() )
		{
			if ( materialThumbs.ContainsKey( choice.Path ) ) continue;
			if ( !ThumbnailLoader.TryTakeSlot() ) return;
			var started = System.Diagnostics.Stopwatch.GetTimestamp();
			Texture texture = null;
			try
			{
				var material = Material.Load( choice.Path );
				texture = material?.GetTexture( "Color" ) ?? material?.FirstTexture;
			}
			catch ( Exception ) { }
			ThumbnailLoader.Spend( started );
			// A 4x4 fallback texture means a flat-colour material: show the glyph instead of a white square.
			materialThumbs[choice.Path] = texture is { IsValid: true, Width: > 4 } ? texture : null;
			materialThumbsReady++;
		}
	}
}
