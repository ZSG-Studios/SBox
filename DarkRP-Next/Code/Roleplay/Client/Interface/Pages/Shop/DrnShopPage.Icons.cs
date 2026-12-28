#if !SERVER
using System.Collections.Generic;

namespace DarkRPNext.Client;

/// <summary>
/// A tile's picture is read and decoded on the main thread the first time it is drawn, so a new catalogue would decode
/// every weapon picture in one frame. This decodes one a frame first, while the page still shows its loading state.
/// Pictures that are already loaded cost nothing, so a refresh usually swaps in at once.
/// </summary>
public partial class DrnShopPage
{
	private readonly Queue<string> iconQueue = new();
	// Textures are only held weakly by the engine; keep these while the page is open.
	private readonly Dictionary<string, Texture> icons = new( System.StringComparer.Ordinal );

	partial void HoldForIcons( ref bool hold )
	{
		iconQueue.Clear();
		foreach ( var product in incoming )
		{
			var path = DrnItemLook.Product( product.Id ).Image;
			if ( string.IsNullOrEmpty( path ) || icons.ContainsKey( path ) || iconQueue.Contains( path ) ) continue;
			if ( Texture.Find( path ) is { } loaded ) icons[path] = loaded;
			else iconQueue.Enqueue( path );
		}
		hold = iconQueue.Count > 0;
		// The reply is here: only the icons are left, so the unanswered-request retry must not start.
		if ( hold ) requestedAt = RealTime.NowDouble;
	}

	partial void StepIcons()
	{
		if ( !iconQueue.TryDequeue( out var path ) ) return;
		// A missing picture is remembered too, so it is tried once and never blocks the page.
		icons[path] = Texture.Load( path );
		requestedAt = RealTime.NowDouble;
		if ( iconQueue.Count == 0 ) ShowCatalogue();
	}

	partial void DropIcons() => iconQueue.Clear();
}
#endif