using DarkRPNext;
using System.Text.RegularExpressions;

/// <summary>
/// Host side of processing (P-11, GameManager.Processing.cs). Server-owner configuration lists the recipes
/// (<see cref="ReadProcessingRecipes"/>, implemented by Settings). A start takes every input in one journal row (version 9,
/// stage 0) whose process id and receipt derive from the request, so a retry never takes twice. One process runs per player.
/// When it is due and the player is still near the station, one row gives the output; leaving the station (or dying, or the
/// station going away) or cancelling gives the inputs back in one row. Either closes the process for good. A process still
/// open with no running job (the server restarted, or the player left) is refunded on the owner's next ready session.
/// </summary>
public sealed partial class GameManager
{
	/// <summary>Seconds between processing requests from one player.</summary>
	private const double ProcessRequestInterval = 0.5;
	/// <summary>How close to the station a start must be, and how far the player may wander while it runs.</summary>
	private const float ProcessReach = 150f, ProcessLeash = 250f;
	/// <summary>Longest recipe, in seconds.</summary>
	private const float ProcessMaxSeconds = 3600f;

	private static readonly Regex RecipeIdPattern = new( "^[a-z0-9][a-z0-9_.-]{0,63}$", RegexOptions.CultureInvariant );

	private sealed record ProcessJob( Guid Process, Guid Request, long Account, string RecipeId, GameObject Station, long Due,
		string Output, int Quantity );

	private readonly Dictionary<Guid, ProcessJob> processJobs = new();
	private readonly Dictionary<Guid, double> processNext = new(), processOpenNext = new();
	private double processRecoveryNext;

	/// <summary>Server-owner configuration fills this with the recipe list. Left null when processing has no recipes.</summary>
	static partial void ReadProcessingRecipes( ref IReadOnlyList<DrnRecipe> recipes );

	// Server owners can turn processing off with the module switch "Processing" (unknown to an older config: on).
	private static bool ProcessingOn( RpSettings settings ) => settings is not null && settings.Enabled( "Characters" )
		&& settings.Enabled( "Inventory" ) && (!settings.TryGetModule( "Processing", out var on ) || on);

	/// <summary>The configured recipe <paramref name="id"/>, only when it is well formed. Unreadable configuration means none.</summary>
	internal static DrnRecipe FindRecipe( string id )
	{
		if ( id is null || !RecipeIdPattern.IsMatch( id ) ) return null;
		IReadOnlyList<DrnRecipe> recipes = null;
		try { ReadProcessingRecipes( ref recipes ); }
		catch ( Exception ) { return null; }
		var recipe = recipes?.FirstOrDefault( x => x is not null && string.Equals( x.Id, id, StringComparison.Ordinal ) );
		return recipe is not null && ValidRecipe( recipe ) ? recipe : null;
	}

	internal static bool ValidRecipe( DrnRecipe recipe ) =>
		recipe.Id is not null && RecipeIdPattern.IsMatch( recipe.Id ) && recipe.Station is { Length: > 0 and <= 32 }
		&& recipe.Inputs is not null && recipe.Inputs.All( x => x is not null )
		&& ProfileJournal.ProcessItems( recipe.Inputs.Select( x => new KeyValuePair<string, int>( x.Product, x.Quantity ) ) ) is not null
		&& Purchase.ValidProduct( recipe.Output ) && recipe.OutputQuantity is >= 1 and <= ProfileJournal.MaxProcessUnits
		&& recipe.Seconds is >= 1f and <= ProcessMaxSeconds;

	private static long ProcessClock() => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

	private void SendProcessUpdate( Connection caller, Guid request, DrnProcessStage stage, DrnProcessRefusal code, string recipeId,
		string output, int quantity, float seconds )
	{
		if ( caller is null || !caller.IsActive ) return;
		using ( Rpc.FilterInclude( caller ) )
			ReceiveProcessUpdate( caller.Id, request, (int)stage, (int)code, recipeId ?? "", output ?? "", quantity, seconds );
	}

	private bool BeginProcessRequest( Connection caller, out Session session, out Player pawn, out DrnProcessRefusal refusal )
	{
		session = null;
		pawn = null;
		refusal = DrnProcessRefusal.Unavailable;
		if ( !Application.IsDedicatedServer || !Networking.IsHost || !OwnsActiveScene() || caller is null || !ProfileReady( caller )
			|| !sessions.TryGetValue( caller.Id, out session ) ) return false;
		var now = Time.NowDouble;
		if ( processNext.TryGetValue( caller.Id, out var next ) && now < next ) { refusal = DrnProcessRefusal.Busy; return false; }
		processNext[caller.Id] = now + ProcessRequestInterval;
		if ( !RpConfig.EnsureLoaded() || !ProcessingOn( RpConfig.Current ) ) { refusal = DrnProcessRefusal.Disabled; return false; }
		pawn = LivePawn( caller );
		if ( pawn is null ) { refusal = DrnProcessRefusal.WrongStation; return false; }
		refusal = DrnProcessRefusal.None;
		return true;
	}

	private void HandleProcessStart( Connection caller, Guid request, string recipeId, Guid stationId )
	{
		if ( request == Guid.Empty ) return;
		void Refuse( DrnProcessRefusal code ) => SendProcessUpdate( caller, request, DrnProcessStage.Refused, code, recipeId, "", 0, 0 );
		if ( !BeginProcessRequest( caller, out var session, out var pawn, out var refusal ) )
		{
			if ( refusal != DrnProcessRefusal.Unavailable ) Refuse( refusal );
			return;
		}
		var before = Accounts.Get( caller.Id );
		if ( before is null || Accounts is not IProcessingSession processing ) { Refuse( DrnProcessRefusal.Unavailable ); return; }
		if ( processJobs.ContainsKey( caller.Id ) || before.Processes.Count > 0 ) { Refuse( DrnProcessRefusal.Busy ); return; }

		var recipe = FindRecipe( recipeId );
		if ( recipe is null ) { Refuse( DrnProcessRefusal.UnknownRecipe ); return; }
		var station = stationId == Guid.Empty ? null : Scene.Directory.FindByGuid( stationId );
		var kind = station.IsValid() ? station.Components.Get<DrnProcessingStation>() : null;
		if ( kind is null || !string.Equals( kind.Kind, recipe.Station, StringComparison.Ordinal )
			|| !(pawn.WorldPosition.Distance( station.WorldPosition ) <= ProcessReach) ) { Refuse( DrnProcessRefusal.WrongStation ); return; }
		if ( recipe.Jobs is { Count: > 0 } jobs
			&& !(TryReadSessionJob( caller, out var job ) && jobs.Contains( job, StringComparer.Ordinal )) ) { Refuse( DrnProcessRefusal.WrongJob ); return; }

		var inputs = recipe.Inputs.Select( x => new KeyValuePair<string, int>( x.Product, x.Quantity ) ).ToList();
		foreach ( var (product, need) in inputs )
			if ( before.Inventory.GetValueOrDefault( product ) - EquippedUnits( caller, product ) < need ) { Refuse( DrnProcessRefusal.MissingInputs ); return; }

		// The output must fit once the inputs are gone. Starting keeps that room, so finishing is never refused.
		var left = before.Inventory.ToDictionary( x => x.Key, x => x.Value );
		foreach ( var (product, need) in inputs )
			if ( (left[product] = left.GetValueOrDefault( product ) - need) <= 0 ) left.Remove( product );
		if ( !DrnInventoryRoom.Fits( left, RpConfig.Current, recipe.Output, recipe.OutputQuantity ) ) { Refuse( DrnProcessRefusal.InventoryFull ); return; }

		var process = ProfileJournal.ProcessIdentity( $"process/{before.Account:X16}/{request:N}" );
		var due = ProcessClock() + (long)MathF.Ceiling( recipe.Seconds );
		int sequence;
		try
		{
			sequence = processing.TryStartProcess( caller.Id, before, inputs, recipe.Output, recipe.OutputQuantity, due,
				ProfileJournal.ProcessIdentity( $"process-start/{process:N}" ), process );
		}
		catch ( Exception )
		{
			// The start may have committed: the next ready session refunds an open process.
			Log.Error( $"Process start {process:N} interrupted. Profile recovery required." );
			ProfileUnavailable( caller );
			return;
		}
		if ( sequence <= 0 ) { Refuse( DrnProcessRefusal.MissingInputs ); return; }

		processJobs[caller.Id] = new( process, request, before.Account, recipe.Id, station, due, recipe.Output, recipe.OutputQuantity );
		Log.Info( $"[drn.process] {before.Account} started {recipe.Id} as {process:N}, due {due}" );
		ReconcileEquipment( caller, session, false );
		SendProcessUpdate( caller, request, DrnProcessStage.Started, DrnProcessRefusal.None, recipe.Id, recipe.Output,
			recipe.OutputQuantity, recipe.Seconds );
	}

	private void HandleProcessStation( Connection caller, Guid request, Guid stationId )
	{
		if ( request == Guid.Empty || caller is null || !caller.IsActive ) return;
		void Answer( DrnProcessRefusal code, string kind, IEnumerable<DrnRecipe> offered, string running, float left )
		{
			using ( Rpc.FilterInclude( caller ) )
				ReceiveProcessStation( caller.Id, request, stationId, (int)code, kind ?? "", EncodeRecipes( offered ), running ?? "", left );
		}
		if ( !Application.IsDedicatedServer || !Networking.IsHost || !OwnsActiveScene() || !ProfileReady( caller ) )
		{
			Answer( DrnProcessRefusal.Unavailable, "", null, "", 0 );
			return;
		}
		// Opening is read-only and paced on its own, so a start right after it is not refused as Busy.
		var now = Time.NowDouble;
		if ( processOpenNext.TryGetValue( caller.Id, out var next ) && now < next ) { Answer( DrnProcessRefusal.Busy, "", null, "", 0 ); return; }
		processOpenNext[caller.Id] = now + 0.25;
		if ( !RpConfig.EnsureLoaded() || !ProcessingOn( RpConfig.Current ) ) { Answer( DrnProcessRefusal.Disabled, "", null, "", 0 ); return; }
		var station = Scene.Directory.FindByGuid( stationId );
		var kind = station.IsValid() ? station.Components.Get<DrnProcessingStation>() : null;
		var pawn = LivePawn( caller );
		if ( kind is null || pawn is null || !(pawn.WorldPosition.Distance( station.WorldPosition ) <= ProcessReach) )
		{
			Answer( DrnProcessRefusal.WrongStation, kind?.Kind, null, "", 0 );
			return;
		}
		IReadOnlyList<DrnRecipe> recipes = null;
		try { ReadProcessingRecipes( ref recipes ); } catch ( Exception ) { recipes = null; }
		var offered = (recipes ?? []).Where( x => x is not null && ValidRecipe( x ) && string.Equals( x.Station, kind.Kind, StringComparison.Ordinal ) );
		var running = processJobs.TryGetValue( caller.Id, out var job ) ? job : null;
		Answer( DrnProcessRefusal.None, kind.Kind, offered, running?.RecipeId ?? "",
			running is null ? 0 : Math.Max( 0, running.Due - ProcessClock() ) );
	}

	private void HandleProcessCancel( Connection caller, Guid request )
	{
		if ( request == Guid.Empty ) return;
		if ( !BeginProcessRequest( caller, out _, out _, out var refusal ) && refusal != DrnProcessRefusal.WrongStation )
		{
			if ( refusal != DrnProcessRefusal.Unavailable )
				SendProcessUpdate( caller, request, DrnProcessStage.Refused, refusal, "", "", 0, 0 );
			return;
		}
		if ( !processJobs.TryGetValue( caller.Id, out var job ) )
		{
			SendProcessUpdate( caller, request, DrnProcessStage.Refused, DrnProcessRefusal.NotRunning, "", "", 0, 0 );
			return;
		}
		SettleProcess( caller, job, false, DrnProcessRefusal.Cancelled );
	}

	partial void AdvanceProcessing()
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost ) return;
		if ( processJobs.Count > 0 )
		{
			var now = ProcessClock();
			foreach ( var (id, job) in processJobs.ToList() )
			{
				var owner = Connection.Find( id );
				// Gone: leave the process open; the next ready session refunds it.
				if ( owner is null || !owner.IsActive || !ProfileReady( owner ) || Accounts.Get( id )?.Account != job.Account )
				{
					processJobs.Remove( id );
					continue;
				}
				var pawn = LivePawn( owner );
				if ( pawn is null || !job.Station.IsValid() || !(pawn.WorldPosition.Distance( job.Station.WorldPosition ) <= ProcessLeash) )
					SettleProcess( owner, job, false, DrnProcessRefusal.Interrupted );
				else if ( now >= job.Due )
					SettleProcess( owner, job, true, DrnProcessRefusal.None );
			}
		}

		// Recovery: open processes with no running job are refunded, about once a second.
		if ( Time.NowDouble < processRecoveryNext ) return;
		processRecoveryNext = Time.NowDouble + 1;
		foreach ( var (id, session) in sessions.ToList() )
		{
			var owner = session.Owner;
			if ( owner is null || !owner.IsActive || !ProfileReady( owner ) ) continue;
			var profile = Accounts.Get( id );
			if ( profile is null || profile.Processes.Count == 0 ) continue;
			foreach ( var (process, open) in profile.Processes.ToList() )
			{
				if ( processJobs.TryGetValue( id, out var running ) && running.Process == process ) continue;
				SettleProcess( owner, new( process, Guid.Empty, profile.Account, "", null, open.Due, open.ProductId, open.Quantity ), false,
					DrnProcessRefusal.Recovered );
			}
		}
	}

	private void SettleProcess( Connection owner, ProcessJob job, bool finish, DrnProcessRefusal reason )
	{
		if ( processJobs.TryGetValue( owner.Id, out var running ) && running.Process == job.Process ) processJobs.Remove( owner.Id );
		var before = Accounts.Get( owner.Id );
		if ( before is null || Accounts is not IProcessingSession processing || !before.Processes.ContainsKey( job.Process ) ) return;
		int sequence;
		try
		{
			sequence = processing.TrySettleProcess( owner.Id, before, job.Process, finish, ProcessClock(),
				ProfileJournal.ProcessIdentity( $"process-settle/{job.Process:N}" ) );
		}
		catch ( Exception )
		{
			Log.Error( $"Process {job.Process:N} settlement interrupted. Profile recovery required." );
			ProfileUnavailable( owner );
			return;
		}
		if ( sequence <= 0 )
		{
			// Still open (storage refused): recovery retries it on a later tick.
			Log.Warning( $"[drn.process] {job.Account} could not settle {job.Process:N}; retrying." );
			return;
		}
		Log.Info( $"[drn.process] {job.Account} {(finish ? "finished" : "refunded")} {job.Process:N} ({reason})" );
		if ( sessions.TryGetValue( owner.Id, out var session ) ) ReconcileEquipment( owner, session, false );
		SendProcessUpdate( owner, job.Request, finish ? DrnProcessStage.Finished : DrnProcessStage.Refunded, reason, job.RecipeId,
			job.Output, job.Quantity, 0 );
	}
}
