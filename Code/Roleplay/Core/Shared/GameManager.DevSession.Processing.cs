#if !SERVER
using DarkRPNext;
using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// Editor dev session stand-in for processing (GameManager.Processing.cs): the same requests and replies against the throwaway
/// dev profile, so the station screen can be seen in play mode. <c>rp_dev_station</c> puts a "workbench" station in front of
/// the player; one is placed near the first spawn. Three test recipes: apple juice (10 s, affordable), a bread basket (more
/// bread than the dev inventory holds: MissingInputs) and a field kit (Medic only: WrongJob). Same rules as the host: one at a time, free units only,
/// within reach to start, leaving the station or dying refunds, cancel refunds.
/// </summary>
public sealed partial class GameManager
{
	private static readonly DrnRecipe[] devRecipes =
	{
		// About 10 s, affordable with the starting dev inventory (5 apples, 2 waters).
		new( "dev.apple_juice", "workbench", [new( "goods.apple", 2 ), new( "goods.water_large", 1 )], "drn.coffee", 1, 10f ),
		// Can't be afforded with the starting dev inventory (3 breads): MissingInputs.
		new( "dev.bread_basket", "workbench", [new( "goods.bread", 6 ), new( "goods.apple", 1 )], "goods.medkit", 1, 15f ),
		// Another job's recipe: WrongJob until rp_dev applies Medic.
		new( "dev.field_kit", "workbench", [new( "goods.notebook", 1 ), new( "goods.bread", 1 )], "goods.medkit", 1, 5f, ["dev.medic"] ),
	};

	private bool devStationPlaced;

	private sealed record DevProcess( Guid Request, DrnRecipe Recipe, GameObject Station, double Due );

	private DevProcess devProcess;
	private double devProcessNext;

	[ConCmd( "rp_dev_station", Help = "Editor dev session only: place a processing station (workbench) in front of the player." )]
	public static void DevPlaceStation() => Current?.DevStation();

	private void DevStation()
	{
		var pawn = Player.FindLocalPlayer();
		if ( DevSessionFor( Connection.Local ) is null || !pawn.IsValid() )
		{
			Log.Info( "rp_dev_station works only in the editor with rp_dev_session 1, with a player spawned." );
			return;
		}
		var forward = pawn.EyeTransform.Forward.WithZ( 0 );
		forward = forward.Length < 0.1f ? pawn.WorldRotation.Forward : forward.Normal;
		var go = new GameObject( true, "Dev workbench" );
		go.WorldPosition = pawn.WorldPosition + forward * 80f;
		go.WorldRotation = Rotation.LookAt( -forward );
		go.LocalScale = new Vector3( 1.2f, 0.6f, 0.9f );
		var renderer = go.AddComponent<ModelRenderer>();
		renderer.Model = Model.Load( "models/dev/box.vmdl" );
		go.AddComponent<BoxCollider>().Scale = new Vector3( 50f, 50f, 50f );
		go.AddComponent<DrnProcessingStation>().Kind = "workbench";
		Log.Info( $"Dev workbench placed: {go.Id}" );
	}

	private void DevProcessSend( Guid request, DrnProcessStage stage, DrnProcessRefusal code, string recipe, string output, int units, float seconds )
	{
		using ( Rpc.FilterInclude( Connection.Local ) )
			ReceiveProcessUpdate( Connection.Local.Id, request, (int)stage, (int)code, recipe ?? "", output ?? "", units, seconds );
	}

	partial void DevProcessStation( Connection caller, Guid request, Guid station )
	{
		if ( DevSessionFor( caller ) is null || request == Guid.Empty ) return;
		var found = Scene.Directory.FindByGuid( station );
		var kind = found.IsValid() ? found.Components.Get<DrnProcessingStation>() : null;
		var pawn = Player.FindLocalPlayer();
		var reach = kind is not null && pawn.IsValid() && pawn.Health > 0 && pawn.WorldPosition.Distance( found.WorldPosition ) <= 150f;
		var running = devProcess;
		using ( Rpc.FilterInclude( Connection.Local ) )
			ReceiveProcessStation( Connection.Local.Id, request, station, (int)(reach ? DrnProcessRefusal.None : DrnProcessRefusal.WrongStation),
				kind?.Kind ?? "", EncodeRecipes( reach ? devRecipes.Where( x => x.Station == kind.Kind ) : null ),
				reach ? running?.Recipe.Id ?? "" : "", reach && running is not null ? (float)Math.Max( 0, running.Due - Time.NowDouble ) : 0 );
	}

	// Once per play session: a workbench a few steps in front of the first spawned player.
	private void DevPlaceStationOnce( Player pawn )
	{
		if ( devStationPlaced || !pawn.IsValid() ) return;
		devStationPlaced = true;
		DevStation();
	}

	partial void DevProcessStart( Connection caller, Guid request, string recipeId, Guid stationId )
	{
		if ( DevSessionFor( caller ) is not { } dev || request == Guid.Empty ) return;
		void Refuse( DrnProcessRefusal code ) => DevProcessSend( request, DrnProcessStage.Refused, code, recipeId, "", 0, 0 );
		var now = Time.NowDouble;
		if ( now < devProcessNext ) { Refuse( DrnProcessRefusal.Busy ); return; }
		devProcessNext = now + 0.5;
		if ( devProcess is not null ) { Refuse( DrnProcessRefusal.Busy ); return; }
		var recipe = devRecipes.FirstOrDefault( x => x.Id == recipeId );
		if ( recipe is null ) { Refuse( DrnProcessRefusal.UnknownRecipe ); return; }
		var pawn = Player.FindLocalPlayer();
		var station = Scene.Directory.FindByGuid( stationId );
		if ( !pawn.IsValid() || pawn.Health <= 0 || !station.IsValid()
			|| station.Components.Get<DrnProcessingStation>()?.Kind != recipe.Station
			|| !(pawn.WorldPosition.Distance( station.WorldPosition ) <= 150f) ) { Refuse( DrnProcessRefusal.WrongStation ); return; }
		if ( recipe.Jobs is { Count: > 0 } jobs && !jobs.Contains( dev.JobId ) ) { Refuse( DrnProcessRefusal.WrongJob ); return; }
		foreach ( var input in recipe.Inputs )
			if ( DevOwned( dev, input.Product ) - dev.Equipped.Values.Count( x => x == input.Product ) < input.Quantity )
			{
				Refuse( DrnProcessRefusal.MissingInputs );
				return;
			}
		foreach ( var input in recipe.Inputs ) DevAddUnits( dev, input.Product, -input.Quantity );
		devProcess = new( request, recipe, station, now + recipe.Seconds );
		DevProcessSend( request, DrnProcessStage.Started, DrnProcessRefusal.None, recipe.Id, recipe.Output, recipe.OutputQuantity, recipe.Seconds );
	}

	partial void DevProcessCancel( Connection caller, Guid request )
	{
		if ( DevSessionFor( caller ) is not { } dev || request == Guid.Empty ) return;
		if ( devProcess is null ) { DevProcessSend( request, DrnProcessStage.Refused, DrnProcessRefusal.NotRunning, "", "", 0, 0 ); return; }
		DevProcessSettle( dev, false, DrnProcessRefusal.Cancelled );
	}

	/// <summary>Per frame from <see cref="DevSessionTick"/>: finish when due, refund when the player wanders off or dies.</summary>
	private void DevProcessTick( DevProfile dev )
	{
		DevPlaceStationOnce( Player.FindLocalPlayer() );
		if ( devProcess is not { } job ) return;
		var pawn = Player.FindLocalPlayer();
		if ( !pawn.IsValid() || pawn.Health <= 0 || !job.Station.IsValid()
			|| !(pawn.WorldPosition.Distance( job.Station.WorldPosition ) <= 250f) )
			DevProcessSettle( dev, false, DrnProcessRefusal.Interrupted );
		else if ( Time.NowDouble >= job.Due )
			DevProcessSettle( dev, true, DrnProcessRefusal.None );
	}

	private void DevProcessSettle( DevProfile dev, bool finish, DrnProcessRefusal reason )
	{
		if ( devProcess is not { } job ) return;
		devProcess = null;
		if ( finish ) DevAddUnits( dev, job.Recipe.Output, job.Recipe.OutputQuantity );
		else foreach ( var input in job.Recipe.Inputs ) DevAddUnits( dev, input.Product, input.Quantity );
		DevProcessSend( job.Request, finish ? DrnProcessStage.Finished : DrnProcessStage.Refunded, reason, job.Recipe.Id,
			job.Recipe.Output, job.Recipe.OutputQuantity, 0 );
	}

	private void DevAddUnits( DevProfile dev, string product, int delta )
	{
		var left = DevOwned( dev, product ) + delta;
		if ( left > 0 ) dev.Inventory[product] = left; else dev.Inventory.Remove( product );
		dev.InventoryRevision++;
	}
}
#endif
