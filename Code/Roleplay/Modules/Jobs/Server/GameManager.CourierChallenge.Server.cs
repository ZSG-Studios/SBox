using DarkRPNext;
using DarkRPNext.Api;

public sealed partial class GameManager
{
	private readonly CourierChallengeConfig challengeRules = new();
	private bool challengeRulesLoaded;

	private bool ChallengeHost() => Application.IsDedicatedServer && Networking.IsHost && !Game.IsOnMenu && OwnsActiveScene()
		&& RpConfig.Current is { } settings && settings.Enabled( "Characters" ) && settings.Enabled( "Jobs" )
		&& settings.Enabled( "Economy" );

	internal bool TryReadChallengeRules( out int target, out int durationSeconds, out int minimumSecondsBetweenStarts )
	{
		target = durationSeconds = minimumSecondsBetweenStarts = 0;
		if ( !ChallengeHost() || !IsBuiltinJobEnabled( JobId.Courier ) ) return false;
		if ( !challengeRulesLoaded )
		{
			challengeRulesLoaded = true;
			if ( !challengeRules.TryReload( out var error ) ) { Log.Warning( error ); return false; }
		}
		if ( !ChallengeHost() || !IsBuiltinJobEnabled( JobId.Courier )
			|| !challengeRules.CanFitDeliveries( builtinJobs.Current.DeliverySeconds ) ) return false;
		target = challengeRules.TargetDeliveries;
		durationSeconds = challengeRules.DurationSeconds;
		minimumSecondsBetweenStarts = challengeRules.MinimumSecondsBetweenStarts;
		return true;
	}

	partial void ReadChallengeRules( Connection owner, bool french, ref string message )
	{
		if ( !ProfileReady( owner ) ) return;
		var session = sessions[owner.Id];
		if ( !TryReadChallengeRules( out var target, out var duration, out var delay )
			|| !ProfileReady( owner ) || sessions[owner.Id] != session || !owner.IsActive
			|| !ReferenceEquals( Connection.Find( owner.Id ), owner ) ) return;

		message = french
			? $"Défi de livraison — objectif {target} en {duration} s. Délai entre les départs : {delay} s. Aucun bonus."
			: $"Courier challenge — target {target} in {duration}s. Minimum time between starts: {delay}s. No bonus.";
	}

	// A run or challenge starts empty-handed, so a parcel taken earlier can't count (GameManager.CourierProgress.Server.cs).
	partial void HoldingParcel( Connection owner, ref bool holding );

	private bool CurrentChallenger( Connection owner, Session session ) =>
		ProfileReady( owner ) && owner.IsActive && ReferenceEquals( Connection.Find( owner.Id ), owner )
		&& sessions[owner.Id] == session && session.CustomJob is null && Accounts.Get( owner.Id ).Job == JobId.Courier;

	private static bool ObserveChallengeClock( Session session, double now )
	{
		if ( !double.IsFinite( now ) || now < session.LastChallengeSample ) return false;
		session.LastChallengeSample = now;
		return true;
	}

	partial void CourierChallengeCommand( Connection owner, string action, bool french, double now, ref string message )
	{
		if ( !ProfileReady( owner ) ) return;
		var session = sessions[owner.Id];
		if ( !TryReadChallengeRules( out var target, out var duration, out var delay )
			|| !CurrentChallenger( owner, session ) || !ObserveChallengeClock( session, now ) ) return;

		var challenge = session.Challenge;
		var active = challenge is not null && !challenge.Cancelled && challenge.Count < target && now < challenge.Deadline;
		var wait = Math.Ceiling( session.NextChallengeStart - now );
		if ( action == "challengestart" && !active && wait <= 0 )
		{
			var holding = session.Route.Active;
			HoldingParcel( owner, ref holding );
			if ( holding )
			{
				message = french ? "Terminez la livraison en cours." : "Finish your current delivery first.";
				return;
			}
			var player = FindLivePlayer( owner );
			if ( !player.IsValid() || !float.IsFinite( player.Health ) || player.Health < 1 || !IsCurrentPlayerData( player.PlayerData, owner )
				|| !(now + duration > now) || (delay > 0 && !(now + delay > now)) ) return;

			session.Challenge = challenge = new CourierChallenge
			{
				French = french,
				Deadline = now + duration,
				LastDelivery = session.Route.CompletedCount
			};
			session.NextChallengeStart = now + delay;
			wait = delay;
		}
		else if ( action == "challengecancel" && active )
		{
			challenge.Cancelled = true;
			french = challenge.French;
		}

		var prefix = french ? "Défi de livraison" : "Courier challenge";
		if ( challenge is null )
			message = french ? $"{prefix} — {target} en {duration} s. Aucun défi en cours."
				: $"{prefix} — {target} in {duration}s. No active challenge.";
		else
		{
			var remaining = Math.Ceiling( challenge.Deadline - now );
			var status = challenge.Cancelled ? (french ? "Annulé." : "Cancelled.")
				: challenge.Count >= target ? (french ? "Réussi." : "Complete.")
				: remaining <= 0 ? (french ? "Temps écoulé." : "Time expired.")
				: french ? $"{remaining} s restantes." : $"{remaining}s remaining.";
			message = $"{prefix} {challenge.Count}/{target} — {status}";
		}
		if ( wait > 0 ) message += french ? $" Prochain départ dans {wait} s." : $" Next start in {wait}s.";
	}

	// Core calls this only when the paid delivery just incremented this attempt.
	partial void AppendChallengeProgress( Connection owner, Delivery<Vector3> route, double now, ref string message )
	{
		if ( !ChallengeHost() || !challengeRules.ShowChallengeProgress || owner is null
			|| !sessions.TryGetValue( owner.Id, out var session ) || session.Route != route
			|| !CurrentChallenger( owner, session ) || session.LastChallengeSample != now
			|| session.Challenge is not { Cancelled: false, Count: > 0 } challenge
			|| challenge.LastDelivery != route.CompletedCount || now >= challenge.Deadline
			|| !TryReadChallengeRules( out var target, out _, out _ ) || challenge.Count > target ) return;

		var title = challenge.French ? "Défi de livraison" : "Courier challenge";
		message += $"\n{title} {challenge.Count}/{target}";
		if ( challenge.Count == target ) message += challenge.French ? " — Réussi." : " — Complete.";
	}

	partial void CountChallengeDelivery( Connection owner, Delivery<Vector3> route, double now )
	{
		if ( !ChallengeHost() || owner is null || !sessions.TryGetValue( owner.Id, out var session )
			|| session.Route != route || !CurrentChallenger( owner, session )
			|| session.Challenge is not { Cancelled: false } challenge || challenge.Count >= challengeRules.TargetDeliveries
			|| route.CompletedCount <= challenge.LastDelivery ) return;

		// Retire the paid counter even on an invalid sample. A retry cannot backdate a late delivery.
		challenge.LastDelivery = route.CompletedCount;
		if ( !ObserveChallengeClock( session, now ) || now >= challenge.Deadline ) return;
		challenge.Count++;
	}
}
