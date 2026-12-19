#if SERVER
using System;
using System.Collections.Generic;
using System.Linq;
using DarkRPNext;
using DarkRPNext.Api;

// Vote demotion (Plan.md "Voting and contracts", P-19). Any ready player can start one vote at a time against a player who
// holds a job other than Citizen. Everyone online but the target may vote once (final). When the time is up, the vote
// counts only if at least DemoteQuorumPercent of eligible voters took part; it passes when yes beats no, and the target
// goes back to Citizen through Server's ReturnToCitizen. Staff (drn.admin.view) and the Mayor are exempt. Every step is
// audited in drn_government/audit.log, and the outcome is posted as a city event. Settings: darkrp/government.json Demote*.
public sealed partial class GameManager
{
	private sealed class DemotionVote
	{
		public long Target;
		public string TargetName, Job, JobId, Reason, StartedByName;
		public long StartedBy;
		public double EndsAt;
		public int Eligible;
		public readonly Dictionary<long, bool> Ballots = new();
	}

	private DemotionVote demotion;
	private readonly Dictionary<long, double> demoteStartedBy = new();
	private readonly Dictionary<long, double> demoteTargetedAt = new();

	private static bool DemotionExempt( Connection target ) =>
		Rp.Server.HasStaffCapability( target, "drn.admin.view" ) || Rp.CityOffice.IsMayor( target );

	private string CurrentJobId( Connection owner ) =>
		sessions.TryGetValue( owner.Id, out var session ) && Accounts.Get( owner.Id ) is { } profile ? SessionJobId( profile, session ) : null;

	private static string JobLabel( string id )
	{
		var known = Rp.Jobs.GetAll().FirstOrDefault( j => Rp.Jobs.GetCanonicalId( j.Id ) == id );
		if ( known is not null && !string.IsNullOrWhiteSpace( known.Name ) ) return known.Name;
		var tail = (id ?? "").Split( '.' ).Last().Replace( '_', ' ' );
		return tail.Length == 0 ? "job" : char.ToUpperInvariant( tail[0] ) + tail[1..];
	}

	private int DemotionNeeded( int eligible ) =>
		Math.Max( 2, (int)Math.Ceiling( eligible * governmentConfig.Current.DemoteQuorumPercent / 100.0 ) );

	private DrnDemotionVote? DemotionFor( Connection reader )
	{
		if ( demotion is not { } d ) return null;
		var account = reader?.SteamId.Value ?? 0;
		var mine = account == d.Target ? 2 : d.Ballots.TryGetValue( account, out var yes ) ? (yes ? 1 : 0) : -1;
		return new DrnDemotionVote( d.Target, d.TargetName, d.Job, d.Reason, d.StartedByName,
			(int)Math.Max( 0, Math.Ceiling( d.EndsAt - RealTime.NowDouble ) ), d.Ballots.Count( b => b.Value ), d.Ballots.Count( b => !b.Value ),
			DemotionNeeded( d.Eligible ), mine );
	}

	private DrnGovernmentRefusal StartDemotion( Connection caller, Connection target, string reason, double now, out string message )
	{
		message = null;
		var rules = governmentConfig.Current;
		if ( !rules.DemoteEnabled ) return DrnGovernmentRefusal.Disabled;
		if ( target is null ) return DrnGovernmentRefusal.NotOnline;
		if ( target == caller ) return DrnGovernmentRefusal.Self;
		if ( !PolicyValidation.Plain( reason, 5, 120 ) ) return DrnGovernmentRefusal.InvalidInput;
		if ( demotion is not null ) return DrnGovernmentRefusal.Busy;
		if ( CustodySecondsLeft( caller.SteamId.Value ) > 0 ) return DrnGovernmentRefusal.InCustody;
		var people = CitizensOnline();
		if ( people.Length < rules.DemoteMinPlayers ) return DrnGovernmentRefusal.TooFewPlayers;
		if ( DemotionExempt( target ) ) return DrnGovernmentRefusal.Exempt;
		var job = CurrentJobId( target );
		if ( job is null or "drn.citizen" ) return DrnGovernmentRefusal.NoJob;
		var starter = caller.SteamId.Value;
		var account = target.SteamId.Value;
		if ( demoteStartedBy.TryGetValue( starter, out var last ) && now - last < rules.DemoteCooldownSeconds ) return DrnGovernmentRefusal.Cooldown;
		if ( demoteTargetedAt.TryGetValue( account, out var faced ) && now - faced < rules.DemoteTargetCooldownSeconds ) return DrnGovernmentRefusal.Cooldown;

		demoteStartedBy[starter] = now;
		demoteTargetedAt[account] = now;
		demotion = new DemotionVote
		{
			Target = account, TargetName = DrnGovernmentWire.Clean( target.DisplayName, 64 ), Job = DrnGovernmentWire.Clean( JobLabel( job ), 64 ), JobId = job,
			Reason = DrnGovernmentWire.Clean( reason, 120 ), StartedBy = starter, StartedByName = DrnGovernmentWire.Clean( caller.DisplayName, 64 ),
			EndsAt = now + rules.DemoteSeconds, Eligible = people.Count( p => p.SteamId.Value != account ),
		};
		demotion.Ballots[starter] = true;
		AuditGovernment( $"demotion vote on {account} ({target.DisplayName}, {job}) started by {starter} ({caller.DisplayName}): {reason}" );
		Notify( $"Demotion vote · {caller.DisplayName} wants {target.DisplayName} removed as {demotion.Job}: {reason}. Vote in the City page or rp_demote_vote yes|no." );
		PushGovernmentStatusToAll();
		message = $"Demotion vote on {target.DisplayName} started.";
		return DrnGovernmentRefusal.None;
	}

	private DrnGovernmentRefusal CastDemotionBallot( Connection caller, int choice, out string message )
	{
		message = null;
		if ( demotion is not { } d ) return DrnGovernmentRefusal.NotActive;
		if ( choice is not (0 or 1) ) return DrnGovernmentRefusal.InvalidInput;
		var account = caller.SteamId.Value;
		if ( account == d.Target ) return DrnGovernmentRefusal.Self;
		if ( d.Ballots.ContainsKey( account ) ) return DrnGovernmentRefusal.AlreadyVoted;
		d.Ballots[account] = choice == 1;
		PushGovernmentStatusToAll();
		message = choice == 1 ? "You voted yes." : "You voted no.";
		return DrnGovernmentRefusal.None;
	}

	/// <summary>Government tick: close the vote when its time is up, or early once every eligible player has voted.</summary>
	private void AdvanceDemotion( double now )
	{
		if ( demotion is not { } d ) return;
		var target = Connection.All.FirstOrDefault( c => c.IsActive && c.SteamId.Value == d.Target && ProfileReady( c ) );
		if ( target is null ) { EndDemotion( d, null, "the player left the city" ); return; }
		if ( CurrentJobId( target ) is null or "drn.citizen" ) { EndDemotion( d, null, "the player already left the job" ); return; }
		if ( !governmentConfig.Current.DemoteEnabled ) { EndDemotion( d, null, "demotion votes were turned off" ); return; }
		if ( now < d.EndsAt && d.Ballots.Count < d.Eligible ) return;

		var yes = d.Ballots.Count( b => b.Value );
		var no = d.Ballots.Count - yes;
		var needed = DemotionNeeded( d.Eligible );
		if ( d.Ballots.Count < needed ) { EndDemotion( d, null, $"too few votes ({d.Ballots.Count} of {needed} needed)" ); return; }
		if ( yes <= no ) { EndDemotion( d, null, $"the city voted no ({yes} yes, {no} no)" ); return; }
		if ( DemotionExempt( target ) ) { EndDemotion( d, null, "the player is now exempt" ); return; }
		var done = ReturnToCitizen( target, $"The city voted you out of your job as {d.Job} ({yes} yes, {no} no): {d.Reason}" );
		EndDemotion( d, done ? target : null, done ? $"passed ({yes} yes, {no} no)" : "passed, but the job change was refused" );
	}

	private void EndDemotion( DemotionVote d, Connection demoted, string outcome )
	{
		if ( !ReferenceEquals( demotion, d ) ) return;
		demotion = null;
		AuditGovernment( $"demotion vote on {d.Target} ({d.TargetName}, {d.Job}) ended: {outcome}" );
		var title = demoted is not null ? $"{d.TargetName} was voted out" : $"Demotion vote on {d.TargetName} failed";
		var body = demoted is not null ? $"{d.TargetName} is no longer {d.Job}. Reason: {d.Reason}." : $"{d.TargetName} stays {d.Job}: {outcome}.";
		Notify( $"{title}. {body}" );
		CivicEvent( "how_to_vote", title, body );
		// HUD banners for the two people it concerns. A demoted target already gets Server APIs' Demoted notice from ReturnToCitizen.
		Connection Online( long account ) => Connection.All.FirstOrDefault( c => c.IsActive && c.SteamId.Value == account && ProfileReady( c ) );
		PlayerAlert( Online( d.StartedBy ), title, body );
		if ( demoted is null ) PlayerAlert( Online( d.Target ), title, body );
		// And the target's job team (current holders of that job; the target is no longer one when demoted).
		try { SendJobAlert( d.JobId, title, body ); }
		catch ( Exception e ) { Log.Warning( $"[drn.government] Demotion team alert failed: {e.Message}" ); }
		PushGovernmentStatusToAll();
	}
}
#endif
