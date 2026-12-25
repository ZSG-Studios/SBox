#if !SERVER
using System.Linq;
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>
/// Our picture and words on the engine's loading overlay, for as long as our code is running under it: the last part
/// of a join and every later world load. Before that the engine shows presentation/screenshots/01.png by itself. The
/// overlay, its progress and its Cancel stay the engine's, and an error or a kick has its own window.
/// </summary>
internal sealed class DrnLoadingArt : GameObjectSystem
{
	public DrnLoadingArt( Scene scene ) : base( scene )
	{
		if ( Application.IsDedicatedServer || !scene.IsValid() || scene.IsEditor ) return;
		Listen( Stage.FinishUpdate, 21, Fill, "DarkRP Next loading art" );
		if ( !LoadingScreen.IsVisible || !Networking.IsClient || Game.IsOnMenu ) return;

		// The city's scene is being built: the earliest moment our code runs in a join. Same words as our arrival screen.
		LoadingScreen.Title = "Entering the city";
		LoadingScreen.Subtitle = Networking.ServerName ?? "";
		Fill();
	}

	// Loading a saved world puts the overlay up without the game's picture until the scene change begins.
	private void Fill()
	{
		if ( !LoadingScreen.IsVisible || Game.IsOnMenu || !string.IsNullOrWhiteSpace( LoadingScreen.Media ) ) return;
		if ( Art() is { Length: > 0 } art ) LoadingScreen.Media = art;
	}

	// The overlay reads files from the platform menu, not from the game, so a path into our own assets would not load.
	// This is the picture the overlay picks for our package, so nothing changes when the engine takes over again.
	private static string Art()
	{
		if ( string.IsNullOrWhiteSpace( Game.Ident ) || !Package.TryGetCached( Game.Ident, out var package, false ) ) return null;
		if ( !string.IsNullOrWhiteSpace( package.LoadingScreen.MediaUrl ) ) return package.LoadingScreen.MediaUrl;
		var shot = package.Screenshots?.FirstOrDefault( x => !x.IsVideo );
		if ( shot is null ) return null;
		return string.IsNullOrWhiteSpace( shot.Thumb ) ? shot.Url : shot.GetThumbUrl( 1024, 576 );
	}
}
#endif
