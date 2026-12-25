using DarkRPNext;
using DarkRPNext.Api;

public sealed partial class GameManager
{
	private readonly CourierRunConfig runRules = new();
	private bool runRulesLoaded;

	partial void CourierRunCommand( Connection owner, string action, bool french, ref string message )
	{
		if ( !ChallengeHost() || !ProfileReady( owner ) || !IsBuiltinJobEnabled( JobId.Courier ) ) return;
		var session = sessions[owner.Id];
		if ( !runRulesLoaded )
		{
			runRulesLoaded = true;
			if ( !runRules.TryReload( out var error ) ) { Log.Warning( error ); return; }
		}
		if ( !runRules.Enabled || !ChallengeHost() || !IsBuiltinJobEnabled( JobId.Courier )
			|| !ProfileReady( owner ) || sessions[owner.Id] != session || !owner.IsActive
			|| !ReferenceEquals( Connection.Find( owner.Id ), owner ) ) return;
		if ( action == "runbest" )
		{
			if ( !runRules.TrackPersonalBest ) return;
			if ( session.BestRunSeconds is double best )
				message = (french ? "Meilleur temps de la session : " : "Session best: ") + RunSeconds( best, french );
			else
				message = french ? "Aucun temps enregistré pour cette session." : "No time recorded this session.";
			return;
		}
		if ( action == "runrules" )
		{
			var legs = runRules.MinimumDistances.Select( (min, i) => $"{min}–{runRules.MaximumDistances[i]}" );
			message = (french ? "Tournée — distances au départ en unités : " : "Courier run — pickup distances in units: ")
				+ string.Join( " → ", legs ) + (french ? ". Aucun bonus." : ". No bonus.");
			ParcelRunRules( runRules.MinimumDistances.Count, french, ref message );
			return;
		}
		if ( !CurrentChallenger( owner, session ) ) return;

		var run = session.Run;
		var active = run is not null && run.Completed < run.MinimumDistances.Length;
		if ( action == "runstart" && !active )
		{
			var holding = session.Route.Active;
			HoldingParcel( owner, ref holding );
			if ( holding )
			{
				message = french ? "Terminez la livraison en cours." : "Finish your current delivery first.";
				return;
			}
			session.RunDistance = 0;
			var now = Time.NowDouble;
			double? start = runRules.TrackPersonalBest && double.IsFinite( now ) && now >= 0 ? now : null;
			session.Run = run = new CourierRun
			{
				StartedAt = start,
				LastSample = start,
				MinimumDistances = runRules.MinimumDistances.ToArray(),
				MaximumDistances = runRules.MaximumDistances.ToArray(),
				French = french
			};
		}
		else if ( action == "runcancel" && active )
		{
			session.Run = null;
			message = french ? "Tournée annulée." : "Courier run cancelled.";
			return;
		}

		message = run is null ? (french ? "Aucune tournée en cours." : "No active courier run.") : RunStatus( run, french );
	}

	private static string RunSeconds( double seconds, bool french )
	{
		var text = $"{seconds:F2}";
		return french ? text.Replace( '.', ',' ) + " s" : text.Replace( ',', '.' ) + "s";
	}

	static partial void ParcelRunRules( int legs, bool french, ref string message );
	static partial void ParcelRunStatus( int completed, int total, bool french, ref string status );

	private static string RunStatus( CourierRun run, bool french )
	{
		string parcel = null;
		ParcelRunStatus( run.Completed, run.MinimumDistances.Length, french, ref parcel );
		if ( parcel is not null ) return parcel;
		var total = run.MinimumDistances.Length;
		var title = french ? $"Tournée {run.Completed}/{total}" : $"Courier run {run.Completed}/{total}";
		if ( run.Completed == total ) return title + (french ? " — Terminée." : " — Complete.");
		var minimum = run.MinimumDistances[run.Completed];
		var maximum = run.MaximumDistances[run.Completed];
		return french ? $"{title} — Prochaine livraison : {minimum}–{maximum} unités."
			: $"{title} — Next delivery requires {minimum}–{maximum} units.";
	}

	partial void AdvanceCourierRun( Connection owner, Delivery<Vector3> route, CourierRun run, float distance, ref string message )
	{
		if ( run is null || run.Completed >= run.MinimumDistances.Length || !runRules.Enabled
			|| !ChallengeHost() || !IsBuiltinJobEnabled( JobId.Courier ) || !ProfileReady( owner ) ) return;
		var session = sessions[owner.Id];
		if ( session.Run != run || session.Route != route || !CurrentChallenger( owner, session )
			|| route.Active || session.RunParcel == Guid.Empty || session.RunParcel != Accounts.Get( owner.Id ).Receipt
			|| distance != session.RunDistance || distance is not (>= 300 and <= 900) ) return;

		// Consume only the run's pickup measurement. The route ticket and paid receipt remain untouched.
		session.RunDistance = 0;
		if ( distance < run.MinimumDistances[run.Completed] )
			message += run.French ? "\nLivraison trop courte." : "\nDelivery too short.";
		else if ( distance > run.MaximumDistances[run.Completed] )
			message += run.French ? "\nLivraison trop longue." : "\nDelivery too long.";
		else run.Completed++;
		message += "\n" + RunStatus( run, run.French );

		TimeRunLeg( session, run, ref message );
	}

	// A paid NPC parcel is one leg. Dispatchers send parcels much farther than the old ground legs, so no distance band applies.
	private void AdvanceParcelRun( Connection owner, Session session, ref string message )
	{
		var run = session.Run;
		if ( run is null || run.Completed >= run.MinimumDistances.Length || !runRules.Enabled || !ChallengeHost()
			|| !IsBuiltinJobEnabled( JobId.Courier ) || !ProfileReady( owner ) || !CurrentChallenger( owner, session ) ) return;
		run.Completed++;
		message += "\n" + RunStatus( run, run.French );
		TimeRunLeg( session, run, ref message );
	}

	private void TimeRunLeg( Session session, CourierRun run, ref string message )
	{
		// Sample every paid leg, including misses. A bad clock retires timing for this attempt only.
		if ( !runRules.TrackPersonalBest || run.StartedAt is not double start || run.LastSample is not double last ) return;
		var now = Time.NowDouble;
		if ( !double.IsFinite( now ) || now < last )
		{
			run.LastSample = null;
			return;
		}
		run.LastSample = now;
		if ( run.Completed != run.MinimumDistances.Length ) return;
		var elapsed = now - start;
		if ( !double.IsFinite( elapsed ) || elapsed <= 0 ) return;
		if ( session.BestRunSeconds is not double best || elapsed < best ) session.BestRunSeconds = elapsed;
		message += (run.French ? " Temps : " : " Time: ") + RunSeconds( elapsed, run.French );
	}
}
