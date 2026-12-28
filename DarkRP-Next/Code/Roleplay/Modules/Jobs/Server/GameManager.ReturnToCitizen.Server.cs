using DarkRPNext;
using DarkRPNext.Api;

/// <summary>
/// Return a player to Citizen from host code (PauseReports ruling "Return to Citizen"; Activities uses it for AFK so job seats
/// free up). No switch policy, cooldown or rejoin wait applies: it is a host decision, like an approval being withdrawn.
/// The player gets <c>reason</c> as a private reply. Business duty is not changed; a duty-only city job simply stops holding.
/// </summary>
public sealed partial class GameManager
{
	/// <summary>True when <paramref name="owner"/> held a job other than Citizen and now holds Citizen.</summary>
	internal bool ReturnToCitizen( Connection owner, string reason )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost || admitting || owner is null || !ProfileReady( owner )
			|| !sessions.TryGetValue( owner.Id, out var session ) || Accounts.Get( owner.Id ) is not { } profile ) return false;
		var previous = SessionJobId( profile, session );
		if ( previous == "drn.citizen" ) return false;
		if ( session.CustomJob is not null ) session.ClearCustomJob();
		if ( profile.Job != JobId.Citizen && !Accounts.Commit( owner.Id, profile, profile with { Job = JobId.Citizen } ) ) return false;
		session.Route.Cancel();
		CommittedJobSwitch( profile.Account, previous, "drn.citizen" );
		JobReturnedToCitizen( owner, previous, reason );
		if ( !string.IsNullOrWhiteSpace( reason ) && ProfileReady( owner ) ) Reply( owner, reason.Trim() );
		return true;
	}

	// U4-03 job notice (Server APIs implements it with JobNoticeLeft: Demoted with a reason, LeftJob without). Compiles away until then.
	partial void JobReturnedToCitizen( Connection owner, string previousJobId, string reason );
}
