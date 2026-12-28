#if !SERVER
namespace DarkRPNext;

// Editor dev session stand-in (see DrnDevSession). Inert unless DrnDevSession.Active. The editor host is the only
// player: it is always ready, rewards are "paid" in memory only (logged, never written), and nothing is saved.
// rp_dev_activities sets up screen checks: a job, progress, idle time, a running event and draw, and switches.
public sealed partial class DrnActivitiesHost
{
	private static string devJob = "";
	private static long devPaid;

	static partial void BackendStart( DrnActivitiesHost host )
	{
		if ( DrnDevSession.Active ) Log.Info( "[drn.activities] dev session: default rules, rewards in memory only. rp_dev_activities help" );
	}

	static partial void BackendReady( Connection owner, ref bool ready ) =>
		ready = DrnDevSession.Active && owner is not null && ReferenceEquals( owner, Connection.Local );

	// The editor may run without a Steam id; the dev session then uses a stand-in account.
	static partial void StandInAccount( Connection owner, ref long account )
	{
		if ( account <= 0 && DrnDevSession.Active ) account = 1000000000000009;
	}

	static partial void BackendJob( Connection owner, ref string job )
	{
		if ( DrnDevSession.Active && devJob.Length > 0 ) job = devJob;
	}

	// Dev stand-in for Server's return to Citizen: only the dev job override (rp_dev_activities job) is cleared.
	static partial void BackendReturnToCitizen( Connection owner, string reason, ref bool done, ref string refusal )
	{
		if ( !DrnDevSession.Active ) return;
		if ( devJob.Length == 0 || devJob == "drn.citizen" )
		{
			refusal = "dev: no dev job set (rp_dev_activities job <id>)";
			return;
		}
		Log.Info( $"[drn.activities] dev: {devJob} → drn.citizen ({reason})" );
		devJob = "drn.citizen";
		done = true;
	}

	static partial void BackendPay( Connection owner, long account, int amount, Guid receipt, bool city, ref DrnRewardResult result )
	{
		if ( !DrnDevSession.Active ) return;
		devPaid += amount;
		Log.Info( $"[drn.activities] dev reward {Money( amount )} ({(city ? "city" : "server")}) receipt {receipt}; {Money( (int)Math.Min( int.MaxValue, devPaid ) )} this play" );
		result = DrnRewardResult.Paid;
	}

	[ConCmd( "rp_dev_activities", Help = "Dev session: job <id>|record <metric> [n]|idle <seconds>|now|soon [minutes]|attend [seconds]|skip [minutes]|on|off [emotes|afk|events|draws|challenges]|status" )]
	internal static void DevCommand( string action = "help", string a = "", string b = "" )
	{
		if ( !DrnDevSession.Active || Current is not { } host || !host.visitors.TryGetValue( Connection.Local?.Id ?? Guid.Empty, out var me ) )
		{
			Log.Info( "rp_dev_activities works only in the editor dev session (rp_dev_session 1), after spawning." );
			return;
		}
		switch ( action )
		{
			case "job":
				devJob = a;
				Log.Info( $"[drn.activities] dev job: {(a.Length > 0 ? a : "(the real one)")}" );
				break;
			case "record":
				var count = int.TryParse( b, out var n ) ? n : 1;
				Log.Info( $"[drn.activities] record {a} x{count}: {Record( me.Owner, a, count )}" );
				break;
			case "idle":
				var seconds = int.TryParse( a, out var s ) ? s : rules.Afk.WarnSeconds;
				me.LastActive = RealTime.NowDouble - seconds;
				Log.Info( $"[drn.activities] idle for {seconds}s (do not move or look around)" );
				break;
			case "now":
				// Move every event and draw so one occurrence starts this minute, and let one player enter.
				var copy = Copy( rules );
				var minutes = (int)(Unix / 60);
				// Events that take registrations are left alone: "soon" moves those.
				foreach ( var e in copy.Events.List.Where( e => e.RegistrationMinutes == 0 ) ) e.OffsetMinutes = minutes % e.EveryMinutes;
				foreach ( var d in copy.Draws.List )
				{
					d.OffsetMinutes = minutes % d.EveryMinutes;
					d.MinEntrants = d.Winners;
					d.MinPlayMinutes = 0;
				}
				Report( Apply( copy, "dev: now", out var error ), error );
				break;
			case "soon":
				// Move every event that takes registrations so its next occurrence starts in N minutes (default 2):
				// registration is open, Register and Cancel work, and it starts while you watch.
				var later = Copy( rules );
				var lead = int.TryParse( a, out var m ) ? Math.Clamp( m, 1, 60 ) : 2;
				var at = (int)(Unix / 60) + lead;
				var moved = 0;
				foreach ( var e in later.Events.List.Where( e => e.RegistrationMinutes > 0 ) )
				{
					e.RegistrationMinutes = Math.Clamp( Math.Max( e.RegistrationMinutes, lead + 1 ), 1, e.EveryMinutes - e.DurationMinutes );
					e.OffsetMinutes = at % e.EveryMinutes;
					moved++;
				}
				if ( moved == 0 ) Log.Info( "[drn.activities] no event takes registrations (RegistrationMinutes 0 everywhere)" );
				else Report( Apply( later, $"dev: soon {lead}", out var why ), why );
				break;
			case "skip":
				// Move the Activities clock forward (dev session only; reset puts it back): see an event end or a period reset now.
				var skip = int.TryParse( a, out var mins ) ? Math.Clamp( mins, 1, 10080 ) : 5;
				ClockShift += skip * 60L;
				foreach ( var v in host.visitors.Values ) v.LastSnapshot = null;
				Log.Info( $"[drn.activities] clock +{skip} min (now {ClockShift / 60} min ahead)" );
				break;
			case "attend":
				// Add attendance time to your registrations in running events.
				var add = int.TryParse( a, out var sec ) ? Math.Clamp( sec, 1, 86400 ) : 60;
				foreach ( var run in host.eventRuns.Values.Where( r => r.Started && !r.Finished ) )
					if ( run.Entries.TryGetValue( me.Account, out var entry ) && entry.Registered )
					{
						entry.Present += add;
						Log.Info( $"[drn.activities] {run.Def.Title}: attended {(int)entry.Present}s of {AttendanceSeconds( run.Def )}s" );
					}
				me.LastSnapshot = null;
				break;
			case "on" or "off":
				var next = Copy( rules );
				var on = action == "on";
				switch ( a )
				{
					case "emotes": next.Emotes.Enabled = on; break;
					case "afk": next.Afk.Enabled = on; break;
					case "events": next.Events.Enabled = on; break;
					case "draws": next.Draws.Enabled = on; break;
					case "challenges": next.Challenges.Enabled = on; break;
					default: next.Enabled = on; break;
				}
				Report( Apply( next, $"dev: {action} {a}", out var problem ), problem );
				break;
			case "reset":
				ClockShift = 0;
				Report( Apply( DrnActivitiesRules.Defaults, "defaults", out var reason ), reason );
				break;
			case "status":
				StatusCommand();
				break;
			default:
				Log.Info( "rp_dev_activities job <id> | record <metric> [n] | idle <seconds> | now | soon [minutes] | attend [seconds] | skip [minutes] | on|off [emotes|afk|events|draws|challenges] | reset | status" );
				break;
		}
	}

	private static void Report( bool ok, string error ) =>
		Log.Info( ok ? $"[drn.activities] rules now: {RulesSource}" : $"[drn.activities] refused: {error}" );

	private static DrnActivitiesRules Copy( DrnActivitiesRules source ) =>
		System.Text.Json.JsonSerializer.Deserialize<DrnActivitiesRules>( System.Text.Json.JsonSerializer.Serialize( source ) );
}
#endif
