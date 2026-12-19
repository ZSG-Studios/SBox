namespace DarkRPNext;

// Host console status: the rules in force and what each feature is doing right now.
public sealed partial class DrnActivitiesHost
{
	[ConCmd( "rp_activities_status", ConVarFlags.Server | ConVarFlags.Admin, Help = "Activities: rules in force, players, running events, open draws and unpaid rewards." )]
	internal static void StatusCommand()
	{
		if ( !Networking.IsHost || Current is not { } host ) return;
		var r = rules;
		Log.Info( $"[drn.activities] active={Active} rules from {RulesSource}: Enabled={r.Enabled} PaySource={r.PaySource}"
			+ $" Emotes={r.Emotes.Enabled} ({DrnEmotes.Allowed( r.Emotes.Allowed ).Count()} allowed, cooldown {r.Emotes.CooldownSeconds}s)"
			+ $" Afk={r.Afk.Enabled} (warn {r.Afk.WarnSeconds}s, {r.Afk.Action} at {r.Afk.ActionSeconds}s)"
			+ $" Challenges={r.Challenges.Enabled} ({r.Challenges.List?.Length ?? 0}) Events={r.Events.Enabled} ({r.Events.List?.Length ?? 0}) Draws={r.Draws.Enabled} ({r.Draws.List?.Length ?? 0})" );
		var now = RealTime.NowDouble;
		foreach ( var v in host.visitors.Values )
			Log.Info( $"[drn.activities]   {Name( v.Owner )} ({v.Account}) job={v.Job} idle={(int)(now - v.LastActive)}s warned={v.Warned} away={v.Away}"
				+ $" active={(int)v.ActiveSeconds}s pose={v.Pose ?? "-"} face={v.Face ?? "-"}" );
		var unix = Unix;
		foreach ( var run in host.eventRuns.Values )
			Log.Info( $"[drn.activities]   event {run.Def.Id}: {(run.Finished ? "finished" : unix < run.End ? $"running, ends in {run.End - unix}s" : "ended")}, {run.Entries.Count} taking part" );
		foreach ( var run in host.drawRuns.Values )
			Log.Info( $"[drn.activities]   draw {run.Def.Id}: {(run.Drawn ? "drawn" : $"open, closes in {run.Closes - unix}s")}, {run.Entrants.Count} entries" );
		host.LoadState();
		Log.Info( $"[drn.activities]   {host.state.Pending.Count} unpaid rewards ({Money( (int)Math.Min( int.MaxValue, host.state.Pending.Sum( p => (long)p.Amount ) ) )})" );
	}
}
