using DarkRPNext;

public sealed partial class GameManager
{
	private sealed partial class Session
	{
		internal readonly ActivityReminder Reminder = new();
		internal readonly RestSession Rest = new();
		internal Vector3 RestOrigin;
		internal object RestActor;
	}

	private readonly ActivityConfig activityPolicy = new();
	private readonly RestConfig restPolicy = new();
	private bool activityLoaded;
	private double nextActivitySample;

	private void LoadActivity()
	{
		if ( activityLoaded ) return;
		activityLoaded = true;
		activityPolicy.TryReload( out _ );
		restPolicy.TryReload( out _ );
	}

	private bool CurrentActivitySession( Session session ) =>
		ProfileReady( session.Owner ) && sessions.GetValueOrDefault( session.Owner.Id ) == session;

	partial void ActivityCommand( Connection owner, string action, double now, ref string message )
	{
		if ( !Application.IsDedicatedServer || !sessions.TryGetValue( owner.Id, out var session ) ) return;
		LoadActivity();
		if ( !CurrentActivitySession( session ) ) return;
		if ( action == "activitystatus" )
		{
			message = "Away reminders are handled by the Activities module.";
			return;
		}
		if ( action != "restbenefit" ) session.Reminder.MarkActive();
		if ( action == "activity" )
		{
			message = "Activity acknowledged.";
			return;
		}
		if ( !restPolicy.Enabled ) return;
		if ( action == "restbenefit" )
		{
			if ( !CanPauseDrain( session ) )
			{
				message = "Rest benefits are disabled.";
				return;
			}
			var remaining = session.Rest.BenefitRemaining( now );
			var wait = session.Rest.BenefitCooldownRemaining( now );
			if ( wait > 0 )
			{
				message = $"You can rest now. Next fullness pause available in {wait}s.";
				return;
			}
			message = remaining > 0
				? $"Fullness drain paused for {remaining}s."
				: $"Complete a rest to pause fullness drain for {restPolicy.RestBenefitSeconds}s.";
			return;
		}
		if ( action == "stoprest" )
		{
			message = session.Rest.Active ? "Rest cancelled." : "You are not resting.";
			session.Rest.Cancel();
			session.RestActor = null;
			return;
		}
		message = SampleActivity( session, now, action == "rest" )
			?? (session.Rest.Active ? $"Resting. {session.Rest.RemainingSeconds( now )} seconds remaining." : "You are not resting.");
	}

	private bool CanPauseDrain( Session session ) =>
		restPolicy.Enabled && restPolicy.RestBenefitSeconds > 0 && session.Needs is not null
		&& needs.TryGetStatus( session.Owner.Id, session.Needs, out var status ) && status.Enabled;

	private string CompleteRest( Session session, double now )
	{
		if ( !CanPauseDrain( session ) ) return "Rest complete.";

		// Charge through completion before pausing future drain. Never stack two rewards.
		var duration = restPolicy.RestBenefitSeconds;
		if ( !needs.Sample( session.Owner.Id, session.Needs, now, CurrentActivitySession( session ), true, true )
			|| !session.Rest.BeginBenefit( now, duration, restPolicy.RestBenefitCooldownSeconds ) )
		{
			var wait = session.Rest.BenefitCooldownRemaining( now );
			return wait > 0 ? $"Rest complete. Next fullness pause available in {wait}s." : "Rest complete.";
		}

		session.Needs.PauseDrainUntil( now + duration );
		return $"Rest complete. Fullness drain paused for {duration}s.";
	}

	private string SampleActivity( Session session, double now, bool start )
	{
		var actor = FindLivePlayer( session.Owner );
		var eligible = session.Owner.IsActive && actor.IsValid() && actor.Health > 0
			&& actor.Controller.IsValid() && IsCurrentPlayerData( actor.PlayerData, session.Owner )
			&& actor.WorldPosition.IsFinite;
		var position = eligible ? actor.WorldPosition : default;

		if ( session.Rest.Active )
		{
			var stationary = ReferenceEquals( actor, session.RestActor )
				&& session.RestOrigin.Distance( position ) <= restPolicy.MovementTolerance;
			var complete = session.Rest.Advance( now, eligible && restPolicy.Enabled, stationary );
			if ( !session.Rest.Active )
			{
				session.RestActor = null;
				return complete ? CompleteRest( session, now ) : "Rest interrupted.";
			}
			return null;
		}

		if ( start )
		{
			if ( !session.Rest.TryStart( now, eligible, eligible, restPolicy.SecondsToRest ) )
				return "Spawn before resting.";
			session.RestActor = actor;
			session.RestOrigin = position;
			return $"Rest started. Stay still for {restPolicy.SecondsToRest} seconds.";
		}

		return null;
	}

	private void AdvanceActivity()
	{
		if ( !Networking.IsHost || !OwnsActiveScene() || sessions.Count == 0 ) return;
		LoadActivity();
		// AFK reminders moved to the Activities module (darkrp/activities.json); this samples rests only.
		if ( !restPolicy.Enabled ) return;
		var now = Time.NowDouble;
		if ( now < nextActivitySample ) return;
		nextActivitySample = now + 0.25;
		foreach ( var session in sessions.Values.ToArray() )
		{
			if ( !session.Rest.Active ) continue;
			if ( !CurrentActivitySession( session ) ) continue;
			if ( SampleActivity( session, now, false ) is { } result && CurrentActivitySession( session ) )
				Reply( session.Owner, result );
		}
	}
}
