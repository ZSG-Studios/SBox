#if !SERVER
using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;

namespace DarkRPNext.Client;

// Editor dev session only: open the processing screen with sample recipes and stand in for the host's answers, so
// every state can be shot before the server's open path and dev stand-ins land. Does nothing unless
// DrnDevSession.Active, which is always false on a server and outside the editor.
internal static class DrnProcessingDev
{
	private static readonly DrnRecipe[] Samples =
	{
		new( "dev.bread", "workbench", new[] { new DrnRecipeItem( "goods.apple", 2 ) }, "goods.bread", 1, 10 ),
		new( "dev.feast", "workbench", new[] { new DrnRecipeItem( "goods.apple", 40 ), new DrnRecipeItem( "goods.bread", 12 ) },
			"goods.bread", 4, 75 ),
		new( "dev.badge", "workbench", new[] { new DrnRecipeItem( "goods.bread", 1 ) }, "dev.badge", 1, 30, new[] { "police" } ),
	};

	[ConCmd( "rp_dev_process_screen", Help = "Editor dev session: open the processing screen with sample recipes (empty = none) at the nearest station, else at the player; real = ask the host as Use would." )]
	public static void OpenScreen( string mode = "" )
	{
		if ( !DrnDevSession.Active || Game.ActiveScene is not { } scene ) return;
		var pawn = Player.FindLocalPlayer();
		if ( !pawn.IsValid() ) return;
		var station = scene.GetAll<DrnProcessingStation>().Where( x => x.IsValid() )
			.OrderBy( x => x.WorldPosition.Distance( pawn.WorldPosition ) ).FirstOrDefault();
		// "real": ask the dev stand-in as Use would (needs a station: rp_dev_station).
		if ( mode == "real" ) { if ( station.IsValid() ) GameManager.RequestProcessStation( Guid.NewGuid(), station.StationId ); else Log.Info( "No station: run rp_dev_station first." ); return; }
		var id = station.IsValid() ? station.GameObject.Id : pawn.GameObject.Id;
		var recipes = mode == "empty" ? Array.Empty<DrnRecipe>() : Samples;
		DrnProcessOverlay.Open( id, station.IsValid() ? station.Kind : "workbench", recipes, new[] { "dev.badge" } );
	}

	[ConCmd( "rp_dev_process_reply", Help = "Editor dev session: answer as the host: started [recipe], finished, refunded [reason], refused <reason> (reason = DrnProcessRefusal name)." )]
	public static void Reply( string stage, string arg = "" )
	{
		if ( !DrnDevSession.Active ) return;
		var request = DrnProcessing.Pending;
		var reason = Enum.TryParse<DrnProcessRefusal>( arg, true, out var parsed ) ? parsed : DrnProcessRefusal.None;
		switch ( stage )
		{
			case "started":
				var recipe = DrnProcessing.Recipe( arg ) ?? Samples[0];
				DrnProcessing.Apply( request, DrnProcessStage.Started, DrnProcessRefusal.None, recipe.Id, recipe.Output,
					recipe.OutputQuantity, recipe.Seconds );
				break;
			case "finished":
				DrnProcessing.Apply( request, DrnProcessStage.Finished, DrnProcessRefusal.None, DrnProcessing.Running,
					DrnProcessing.RunningOutput, DrnProcessing.RunningUnits, 0 );
				break;
			case "refunded":
				DrnProcessing.Apply( request, DrnProcessStage.Refunded, reason == DrnProcessRefusal.None ? DrnProcessRefusal.Cancelled : reason,
					DrnProcessing.Running, DrnProcessing.RunningOutput, DrnProcessing.RunningUnits, 0 );
				break;
			case "refused":
				DrnProcessing.Apply( request, DrnProcessStage.Refused, reason == DrnProcessRefusal.None ? DrnProcessRefusal.MissingInputs : reason,
					"", "", 0, 0 );
				break;
			default:
				Log.Info( "Use started, finished, refunded or refused." );
				return;
		}
	}
}
#endif
