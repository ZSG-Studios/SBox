using System.Security.Cryptography;

namespace DarkRPNext;

// Timed events and prize draws. Both run on a fixed UTC grid: occurrence k starts at k × EveryMinutes + OffsetMinutes
// minutes after 1970-01-01 00:00 UTC, so every host computes the same times and a restart keeps the schedule. Each
// payout has a fixed receipt built from the occurrence, so a retry or a restart can never pay twice.
//
// An event with RegistrationMinutes above 0 takes registrations (UI-Plan §26): they open that many minutes before the
// start and stay open until it ends; a player may cancel until it starts. Only registered players earn its progress,
// rewards and places. A registered player attended when online and not away for AttendancePercent of the event, and
// earns AttendanceReward when it ends. Registrations and attendance are saved with the rest of the state.
public sealed partial class DrnActivitiesHost
{
	private sealed class EventEntry
	{
		internal int Progress;
		internal double At;
		internal bool GoalDone;
		internal string Name = "";
		internal bool Registered;
		/// <summary>Seconds online and not away while the event ran (registered players only).</summary>
		internal double Present;
	}

	private sealed class EventRun
	{
		internal DrnEventDefinition Def;
		internal long Start, End;
		internal readonly Dictionary<long, EventEntry> Entries = new();
		internal bool Started, Finished, RegistrationAnnounced;
		internal string Key => EventKey( Def.Id, Start );
		internal int Registered => Entries.Values.Count( e => e.Registered );
	}

	private sealed class DrawRun
	{
		internal DrnDrawDefinition Def;
		internal long Opens, Closes;
		internal readonly List<(long Account, string Name)> Entrants = new();
		internal bool Drawn;
	}

	/// <summary>Event runs by "id@start", so the running occurrence and the next one taking registrations can coexist.</summary>
	private readonly Dictionary<string, EventRun> eventRuns = new( StringComparer.Ordinal );
	private readonly Dictionary<string, DrawRun> drawRuns = new( StringComparer.Ordinal );
	private double lastSchedule = double.NaN;
	private const int MaxEventEntries = 2000;

	/// <summary>Seconds added to the real clock: 0 in play; tests and the dev session (rp_dev_activities skip) move time forward.</summary>
	internal static long ClockShift { get; set; }

	/// <summary>The host's clock for every schedule, period and countdown.</summary>
	private static long Unix => DateTimeOffset.UtcNow.ToUnixTimeSeconds() + ClockShift;

	private static DateTime UtcNow => DateTime.UtcNow.AddSeconds( ClockShift );

	private static string EventKey( string id, long start ) => $"{id}@{start}";

	/// <summary>Start (Unix seconds) of the occurrence that contains <paramref name="unix"/>.</summary>
	internal static long Occurrence( long unix, int everyMinutes, int offsetMinutes )
	{
		var minutes = Math.Floor( unix / 60.0 );
		var k = Math.Floor( (minutes - offsetMinutes) / everyMinutes );
		return ((long)k * everyMinutes + offsetMinutes) * 60;
	}

	private static bool EventsOn => On && rules.Events.Enabled;
	private static bool DrawsOn => On && rules.Draws.Enabled;

	/// <summary>Seconds a registered player must be present to count as attended.</summary>
	private static int AttendanceSeconds( DrnEventDefinition def ) => (int)Math.Ceiling( def.DurationMinutes * 60.0 * def.AttendancePercent / 100.0 );

	private static DrnEventDefinition EventDef( string id ) => rules.Events.List?.FirstOrDefault( e => e.Id == id );

	private void ScheduleRulesChanged()
	{
		// A removed or switched-off event or draw, or one moved off its old times, is dropped without payouts for what
		// had not finished. One that stays takes the new settings.
		foreach ( var (key, run) in eventRuns.ToArray() )
		{
			var def = EventsOn ? EventDef( run.Def.Id ) : null;
			if ( def is null || Occurrence( run.Start, def.EveryMinutes, def.OffsetMinutes ) != run.Start ) eventRuns.Remove( key );
			else
			{
				run.Def = def;
				run.End = run.Start + def.DurationMinutes * 60L;
				if ( !def.Registration ) foreach ( var entry in run.Entries.Values ) entry.Registered = false;
			}
		}
		foreach ( var id in drawRuns.Keys.ToArray() )
			if ( !DrawsOn || rules.Draws.List?.Any( d => d.Id == id ) != true ) drawRuns.Remove( id );
	}

	private void ScheduleTick( double now )
	{
		var dt = double.IsFinite( lastSchedule ) ? Math.Clamp( now - lastSchedule, 0, 1 ) : 0;
		lastSchedule = now;
		var unix = Unix;
		if ( EventsOn )
		{
			foreach ( var def in rules.Events.List ?? [] )
			{
				var start = Occurrence( unix, def.EveryMinutes, def.OffsetMinutes );
				var end = start + def.DurationMinutes * 60L;
				if ( unix < end && EnsureRun( def, start ) is { Started: false } run ) StartEvent( run, unix );
				if ( !def.Registration ) continue;
				var next = start + def.EveryMinutes * 60L;
				if ( unix >= next - def.RegistrationMinutes * 60L && EnsureRun( def, next ) is { RegistrationAnnounced: false } upcoming )
				{
					upcoming.RegistrationAnnounced = true;
					Post( "event_available", $"{def.Title}: registration open",
						$"Starts in {Clock( (int)(next - unix) )} and runs {def.DurationMinutes} minutes. {Describe( def )} Register on the Home page.", 8 );
				}
			}
			foreach ( var (key, run) in eventRuns.ToArray() )
			{
				if ( unix < run.End ) continue;
				if ( run.Started && !run.Finished ) FinishEvent( run );
				eventRuns.Remove( key );
			}
			Attendance( unix, dt );
		}
		if ( DrawsOn )
		{
			foreach ( var def in rules.Draws.List ?? [] )
			{
				var opens = Occurrence( unix, def.EveryMinutes, def.OffsetMinutes );
				var closes = opens + def.OpenMinutes * 60L;
				drawRuns.TryGetValue( def.Id, out var run );
				if ( run is not null && (run.Opens != opens || unix >= run.Closes) && !run.Drawn ) ResolveDraw( run );
				if ( unix >= closes ) continue;
				if ( run is null || run.Opens != opens )
				{
					drawRuns[def.Id] = new DrawRun { Def = def, Opens = opens, Closes = closes };
					Post( "confirmation_number", $"{def.Title} is open",
						$"{Money( def.Prize )}{(def.Winners > 1 ? $" for each of {def.Winners} winners" : " to win")}. Entries close in {Clock( (int)(closes - unix) )}.", 8 );
					foreach ( var visitor in visitors.Values ) visitor.LastSnapshot = null;
				}
			}
		}
	}

	/// <summary>The run for one occurrence, created on first use with any registrations saved for it.</summary>
	private EventRun EnsureRun( DrnEventDefinition def, long start )
	{
		var key = EventKey( def.Id, start );
		if ( eventRuns.TryGetValue( key, out var run ) ) return run;
		run = new EventRun { Def = def, Start = start, End = start + def.DurationMinutes * 60L };
		eventRuns[key] = run;
		LoadState();
		if ( def.Registration )
			foreach ( var saved in state.Events.Where( e => e.Key == key && e.Account > 0 ).Take( MaxEventEntries ) )
				run.Entries[saved.Account] = new EventEntry
				{
					Registered = true, Name = saved.Name ?? "", Present = Math.Max( 0, saved.Present ), Progress = Math.Max( 0, saved.Progress ),
					GoalDone = saved.GoalDone, At = double.MaxValue
				};
		foreach ( var visitor in visitors.Values ) visitor.LastSnapshot = null;
		return run;
	}

	private void StartEvent( EventRun run, long unix )
	{
		run.Started = true;
		var def = run.Def;
		var left = Clock( (int)(run.End - unix) );
		if ( def.Registration )
		{
			Post( "celebration", $"{def.Title} has started",
				$"{Describe( def )} {run.Registered} registered; registration stays open until it ends in {left}.", 8 );
			foreach ( var (account, entry) in run.Entries )
				if ( entry.Registered && Find( account ) is { } visitor )
					Notice( visitor.Owner, "celebration", $"{def.Title} is on. Stay in the city for {Clock( AttendanceSeconds( def ) )} to count as attended.", 0, 7 );
		}
		else Post( "celebration", $"{def.Title} has started", $"{Describe( def )} Ends in {left}.", 8 );
		foreach ( var visitor in visitors.Values ) visitor.LastSnapshot = null;
	}

	private static string Describe( DrnEventDefinition def ) =>
		!string.IsNullOrEmpty( def.Description ) ? def.Description : def.HasGoal ? Goal( def.Metric, def.Goal ) : "";

	// Registered players who are online and not away earn attendance time while the event runs.
	private void Attendance( long unix, double dt )
	{
		if ( dt <= 0 ) return;
		foreach ( var run in eventRuns.Values )
		{
			if ( !run.Def.Registration || !run.Started || run.Finished || unix < run.Start || unix >= run.End ) continue;
			var needed = AttendanceSeconds( run.Def );
			foreach ( var (account, entry) in run.Entries )
			{
				if ( !entry.Registered || Find( account ) is not { Away: false } visitor ) continue;
				var before = entry.Present;
				entry.Present += dt;
				stateDirty = true;
				if ( (int)before != (int)entry.Present ) visitor.LastSnapshot = null;
				if ( before < needed && entry.Present >= needed )
					Notice( visitor.Owner, "how_to_reg", $"{run.Def.Title}: attendance counted.", 2, 5 );
			}
		}
	}

	private static string Goal( string metric, int goal ) => $"{goal} {DrnActivityMetrics.Unit( metric, goal )}.";
	internal static string Money( int amount ) => "$" + amount.ToString( "N0", System.Globalization.CultureInfo.InvariantCulture );

	private void EventProgress( Visitor visitor, string metric, int amount )
	{
		if ( !EventsOn ) return;
		var unix = Unix;
		foreach ( var run in eventRuns.Values )
		{
			if ( !run.Started || run.Finished || unix < run.Start || unix >= run.End || !run.Def.HasGoal || run.Def.Metric != metric
				|| !DrnActivityMetrics.JobMatches( run.Def.Jobs, visitor.Job ) ) continue;
			if ( !run.Entries.TryGetValue( visitor.Account, out var entry ) )
			{
				if ( run.Def.Registration || run.Entries.Count >= MaxEventEntries ) continue;
				run.Entries[visitor.Account] = entry = new EventEntry();
			}
			else if ( run.Def.Registration && !entry.Registered ) continue;
			entry.Progress = (int)Math.Min( 1_000_000L, (long)entry.Progress + amount );
			entry.At = RealTime.NowDouble;
			entry.Name = Name( visitor.Owner );
			visitor.LastSnapshot = null;
			if ( run.Def.Registration ) stateDirty = true;
			if ( entry.GoalDone || entry.Progress < run.Def.Goal ) continue;
			entry.GoalDone = true;
			if ( run.Def.Reward > 0 )
			{
				Queue( Receipt( $"event/{run.Def.Id}/{run.Start}/goal/{visitor.Account}" ), visitor.Account, run.Def.Reward, run.Def.Title, null );
				Notice( visitor.Owner, "celebration", $"{run.Def.Title}: goal reached. {Money( run.Def.Reward )} is on its way to your bank.", 2, 6 );
			}
			else Notice( visitor.Owner, "celebration", $"{run.Def.Title}: goal reached.", 2, 5 );
		}
	}

	private int ChallengeBonus( Visitor visitor )
	{
		if ( !EventsOn ) return 100;
		var unix = Unix;
		var bonus = 100;
		foreach ( var run in eventRuns.Values )
		{
			if ( !run.Started || run.Finished || unix < run.Start || unix >= run.End || !DrnActivityMetrics.JobMatches( run.Def.Jobs, visitor.Job ) ) continue;
			if ( run.Def.Registration && !(run.Entries.TryGetValue( visitor.Account, out var entry ) && entry.Registered) ) continue;
			bonus = Math.Max( bonus, run.Def.ChallengeBonusPercent );
		}
		return bonus;
	}

	private void FinishEvent( EventRun run )
	{
		run.Finished = true;
		var def = run.Def;
		var needed = AttendanceSeconds( def );
		bool Attended( EventEntry e ) => e.Registered && e.Present >= needed;

		// Places: with registration, only players who attended can place.
		var prizes = def.TopPrizes ?? [];
		var ranked = run.Entries.Where( e => e.Value.Progress > 0 && (!def.Registration || Attended( e.Value )) )
			.OrderByDescending( e => e.Value.Progress ).ThenBy( e => e.Value.At ).ToList();
		var winners = new List<string>();
		for ( var i = 0; i < prizes.Length && i < ranked.Count; i++ )
		{
			var (account, entry) = (ranked[i].Key, ranked[i].Value);
			winners.Add( $"{entry.Name} ({entry.Progress})" );
			if ( prizes[i] <= 0 ) continue;
			Queue( Receipt( $"event/{def.Id}/{run.Start}/top/{i}" ), account, prizes[i], $"{def.Title}, place {i + 1}", null );
			if ( Find( account ) is { } visitor )
				Notice( visitor.Owner, "emoji_events", $"{def.Title}: you placed {i + 1}. {Money( prizes[i] )} is on its way to your bank.", 2, 8 );
		}

		var attended = 0;
		if ( def.Registration )
		{
			foreach ( var (account, entry) in run.Entries )
			{
				if ( !entry.Registered ) continue;
				var visitor = Find( account );
				if ( !Attended( entry ) )
				{
					if ( visitor is not null )
						Notice( visitor.Owner, "event_busy", $"{def.Title} has ended. You were there for {Clock( (int)entry.Present )} of the {Clock( needed )} needed to attend.", 1, 7 );
					continue;
				}
				attended++;
				if ( def.AttendanceReward > 0 )
				{
					Queue( Receipt( $"event/{def.Id}/{run.Start}/attend/{account}" ), account, def.AttendanceReward, $"{def.Title}, attendance", null );
					if ( visitor is not null )
						Notice( visitor.Owner, "how_to_reg", $"Thanks for attending {def.Title}. {Money( def.AttendanceReward )} is on its way to your bank.", 2, 7 );
				}
				else if ( visitor is not null ) Notice( visitor.Owner, "how_to_reg", $"Thanks for attending {def.Title}.", 2, 6 );
			}
			Log.Info( $"[drn.activities] event {run.Key}: {run.Registered} registered, {attended} attended" );
		}

		var summary = new List<string>();
		if ( winners.Count > 0 ) summary.Add( $"Top: {string.Join( ", ", winners )}." );
		if ( def.Registration ) summary.Add( $"{attended} of {run.Registered} registered attended." );
		Post( "flag", $"{def.Title} has ended", summary.Count > 0 ? string.Join( " ", summary ) : "Thanks to everyone who took part.", 8 );
		stateDirty = true;
		foreach ( var visitor in visitors.Values ) visitor.LastSnapshot = null;
	}

	// ---- Registration ----

	private EventRun RegistrationRun( string id, long start ) =>
		id is not null && eventRuns.TryGetValue( EventKey( id, start ), out var run ) && run.Def.Registration ? run : null;

	/// <summary>Empty when the visitor may register, otherwise why not.</summary>
	private string RegistrationRefusal( Visitor visitor, EventRun run )
	{
		var unix = Unix;
		var def = run.Def;
		if ( !EventsOn || !def.Registration ) return "This event doesn't take registrations.";
		if ( run.Finished || unix >= run.End ) return "Registration is closed.";
		var opens = run.Start - def.RegistrationMinutes * 60L;
		if ( unix < opens ) return $"Registration opens in {Clock( (int)(opens - unix) )}.";
		if ( visitor.Account <= 0 ) return "Your profile isn't ready.";
		if ( run.Entries.TryGetValue( visitor.Account, out var entry ) && entry.Registered ) return "You're already registered.";
		if ( visitor.Away ) return "You're marked away.";
		if ( !DrnActivityMetrics.JobMatches( def.Jobs, visitor.Job ) ) return "Your job can't take part in this event.";
		var cap = def.MaxRegistrations > 0 ? Math.Min( def.MaxRegistrations, MaxEventEntries ) : MaxEventEntries;
		if ( run.Registered >= cap || run.Entries.Count >= MaxEventEntries ) return "This event is full.";
		return "";
	}

	private void Register( Visitor visitor, string id, long start )
	{
		if ( RegistrationRun( id, start ) is not { } run )
		{
			Notice( visitor.Owner, "block", "That event isn't taking registrations.", 1, 4 );
			return;
		}
		var refusal = RegistrationRefusal( visitor, run );
		if ( refusal.Length > 0 )
		{
			Notice( visitor.Owner, "block", refusal, 1, 4 );
			return;
		}
		if ( !run.Entries.TryGetValue( visitor.Account, out var entry ) ) run.Entries[visitor.Account] = entry = new EventEntry { At = double.MaxValue };
		entry.Registered = true;
		entry.Name = Name( visitor.Owner );
		MarkActive( visitor, RealTime.NowDouble );
		stateDirty = true;
		var unix = Unix;
		Notice( visitor.Owner, "how_to_reg", unix < run.Start
			? $"You're registered for {run.Def.Title}. It starts in {Clock( (int)(run.Start - unix) )}."
			: $"You're registered for {run.Def.Title}. It's on now: stay in the city for {Clock( AttendanceSeconds( run.Def ) )} to attend.", 2, 6 );
		foreach ( var other in visitors.Values ) other.LastSnapshot = null;
	}

	private void Cancel( Visitor visitor, string id, long start )
	{
		if ( RegistrationRun( id, start ) is not { } run || !run.Entries.TryGetValue( visitor.Account, out var entry ) || !entry.Registered )
		{
			Notice( visitor.Owner, "block", "You aren't registered for that event.", 1, 4 );
			return;
		}
		if ( run.Started || Unix >= run.Start )
		{
			Notice( visitor.Owner, "block", "You can't cancel once the event has started.", 1, 4 );
			return;
		}
		run.Entries.Remove( visitor.Account );
		stateDirty = true;
		Notice( visitor.Owner, "event_busy", $"Registration for {run.Def.Title} cancelled.", 0, 5 );
		foreach ( var other in visitors.Values ) other.LastSnapshot = null;
	}

	/// <summary>Registrations to save: open runs, plus saved ones whose run hasn't been rebuilt yet and isn't over.</summary>
	private List<SavedEventEntry> SavedEvents( long unix )
	{
		var list = state.Events.Where( e => e?.Key is not null && !eventRuns.ContainsKey( e.Key ) && StillOn( e.Key, unix ) ).ToList();
		foreach ( var run in eventRuns.Values )
		{
			if ( !run.Def.Registration || run.Finished ) continue;
			foreach ( var (account, entry) in run.Entries )
				if ( entry.Registered )
					list.Add( new SavedEventEntry
					{
						Key = run.Key, Account = account, Name = entry.Name, Present = Math.Round( entry.Present, 1 ), Progress = entry.Progress, GoalDone = entry.GoalDone
					} );
		}
		return list;
	}

	private static bool StillOn( string key, long unix )
	{
		var at = key.LastIndexOf( '@' );
		if ( at <= 0 || !long.TryParse( key[(at + 1)..], out var start ) || EventDef( key[..at] ) is not { Registration: true } def ) return false;
		return unix < start + def.DurationMinutes * 60L;
	}

	// ---- Prize draws ----

	private void Enter( Visitor visitor, string id )
	{
		if ( !drawRuns.TryGetValue( id ?? "", out var run ) ) return;
		var refusal = DrawRefusal( visitor, run );
		if ( refusal.Length > 0 )
		{
			Notice( visitor.Owner, "block", refusal, 1, 4 );
			return;
		}
		run.Entrants.Add( (visitor.Account, Name( visitor.Owner )) );
		MarkActive( visitor, RealTime.NowDouble );
		Notice( visitor.Owner, "confirmation_number", $"You're in the {run.Def.Title}. Winners are drawn in {Clock( (int)Math.Max( 0, run.Closes - Unix ) )}.", 2, 5 );
		foreach ( var other in visitors.Values ) other.LastSnapshot = null;
	}

	/// <summary>Empty when the visitor may enter, otherwise why not.</summary>
	private string DrawRefusal( Visitor visitor, DrawRun run )
	{
		var unix = Unix;
		if ( !DrawsOn || run.Drawn || unix < run.Opens || unix >= run.Closes ) return "This draw is closed.";
		if ( visitor.Account <= 0 ) return "Your profile isn't ready.";
		if ( run.Entrants.Any( e => e.Account == visitor.Account ) ) return "You've already entered.";
		if ( visitor.Away ) return "You're marked away.";
		if ( run.Def.Jobs is { Length: > 0 } && !DrnActivityMetrics.JobMatches( run.Def.Jobs, visitor.Job ) ) return "Your job can't enter this draw.";
		var needed = run.Def.MinPlayMinutes * 60 - (int)visitor.ActiveSeconds;
		if ( needed > 0 ) return $"Play {Clock( needed )} more to enter.";
		if ( run.Entrants.Count >= 1000 ) return "This draw is full.";
		return "";
	}

	private void ResolveDraw( DrawRun run )
	{
		run.Drawn = true;
		var def = run.Def;
		if ( run.Entrants.Count < def.MinEntrants )
		{
			if ( run.Entrants.Count > 0 )
				Post( "confirmation_number", $"{def.Title}: no winner", $"Only {run.Entrants.Count} of the {def.MinEntrants} entries needed. Nothing was paid.", 6 );
			return;
		}
		var pool = run.Entrants.ToList();
		var names = new List<string>();
		for ( var i = 0; i < def.Winners && pool.Count > 0; i++ )
		{
			var pick = Random.Shared.Next( pool.Count );
			var (account, name) = pool[pick];
			pool.RemoveAt( pick );
			names.Add( name );
			Queue( Receipt( $"draw/{def.Id}/{run.Opens}/{i}" ), account, def.Prize, def.Title, null );
			if ( Find( account ) is { } visitor )
				Notice( visitor.Owner, "emoji_events", $"You won the {def.Title}! {Money( def.Prize )} is on its way to your bank.", 2, 10 );
		}
		Log.Info( $"[drn.activities] draw {def.Id}@{run.Opens}: {run.Entrants.Count} entries, winners {string.Join( ", ", names )}" );
		Post( "emoji_events", $"{def.Title}: winner{(names.Count > 1 ? "s" : "")} drawn",
			$"{string.Join( ", ", names )} won {Money( def.Prize )}{(names.Count > 1 ? " each" : "")}, from {run.Entrants.Count} entries.", 8 );
		foreach ( var visitor in visitors.Values ) visitor.LastSnapshot = null;
	}

	// ---- City event messages ----

	/// <summary>
	/// Host: a city-wide event message. It goes to Communication's Events tab (DrnCommsHost.PostEvent, which also shows
	/// the title as a toast); when Communication's event messages are off or reach nobody, it shows as a toast instead.
	/// </summary>
	private static void Post( string icon, string title, string body, float seconds )
	{
		var reached = 0;
		try { reached = DrnCommsHost.PostEvent( icon, title, body ); }
		catch ( Exception e ) { Log.Warning( $"[drn.activities] event message \"{title}\" not posted: {e.Message}" ); }
		if ( reached == 0 ) Announce( icon, string.IsNullOrEmpty( body ) ? title : $"{title}. {body}", seconds );
	}

	// ---- Snapshot ----

	private void BuildSchedule( Visitor visitor, DrnActivitiesSnapshot snapshot )
	{
		var unix = Unix;
		if ( snapshot.EventsOn )
		{
			// When two run at once, the one this player registered for comes first, then one still taking
			// registrations, then the one ending soonest.
			var running = eventRuns.Values.Where( r => r.Started && !r.Finished && unix >= r.Start && unix < r.End )
				.OrderByDescending( r => r.Entries.TryGetValue( visitor.Account, out var e ) && e.Registered )
				.ThenByDescending( r => r.Def.Registration ).ThenBy( r => r.End ).FirstOrDefault();
			if ( running is not null ) snapshot.Event = View( running.Def, running.Start, running, visitor, unix );

			// Next: an upcoming occurrence already taking registrations comes first, then the soonest start.
			var registering = eventRuns.Values.Where( r => r.Def.Registration && !r.Started && unix < r.Start ).OrderBy( r => r.Start ).FirstOrDefault();
			if ( registering is not null ) snapshot.NextEvent = View( registering.Def, registering.Start, registering, visitor, unix );
			else
			{
				DrnEventDefinition soonest = null;
				long soonestStart = 0;
				foreach ( var def in rules.Events.List ?? [] )
				{
					var start = Occurrence( unix, def.EveryMinutes, def.OffsetMinutes ) + def.EveryMinutes * 60L;
					if ( soonest is null || start < soonestStart ) (soonest, soonestStart) = (def, start);
				}
				if ( soonest is not null )
				{
					eventRuns.TryGetValue( EventKey( soonest.Id, soonestStart ), out var run );
					snapshot.NextEvent = View( soonest, soonestStart, run, visitor, unix );
				}
			}
		}
		if ( snapshot.DrawsOn )
		{
			var open = drawRuns.Values.Where( r => !r.Drawn && unix >= r.Opens && unix < r.Closes ).OrderBy( r => r.Closes ).FirstOrDefault();
			if ( open is not null )
			{
				var refusal = DrawRefusal( visitor, open );
				var entered = open.Entrants.Any( e => e.Account == visitor.Account );
				snapshot.Draw = new DrnDrawView
				{
					Id = open.Def.Id, Title = open.Def.Title, OpensAt = open.Opens, ClosesAt = open.Closes, Prize = open.Def.Prize,
					Winners = open.Def.Winners, Entrants = open.Entrants.Count, MinEntrants = open.Def.MinEntrants, Entered = entered,
					CanEnter = refusal.Length == 0, Refusal = entered ? "" : refusal
				};
			}
			DrnDrawView next = null;
			foreach ( var def in rules.Draws.List ?? [] )
			{
				var opens = Occurrence( unix, def.EveryMinutes, def.OffsetMinutes ) + def.EveryMinutes * 60L;
				if ( next is null || opens < next.OpensAt )
					next = new DrnDrawView
					{
						Id = def.Id, Title = def.Title, OpensAt = opens, ClosesAt = opens + def.OpenMinutes * 60L, Prize = def.Prize,
						Winners = def.Winners, MinEntrants = def.MinEntrants
					};
			}
			snapshot.NextDraw = next;
		}
	}

	private DrnEventView View( DrnEventDefinition def, long start, EventRun run, Visitor visitor, long unix )
	{
		EventEntry entry = null;
		run?.Entries.TryGetValue( visitor.Account, out entry );
		var view = new DrnEventView
		{
			Id = def.Id, Title = def.Title, Description = def.Description ?? "", StartsAt = start, EndsAt = start + def.DurationMinutes * 60L,
			Metric = def.Metric ?? "", HasGoal = def.HasGoal, Goal = def.HasGoal ? def.Goal : 0, Progress = def.HasGoal ? Math.Min( entry?.Progress ?? 0, def.Goal ) : 0,
			Reward = def.Reward, Done = entry?.GoalDone == true, Eligible = DrnActivityMetrics.JobMatches( def.Jobs, visitor.Job ),
			ChallengeBonusPercent = def.ChallengeBonusPercent, TopPrizes = def.TopPrizes ?? []
		};
		if ( !def.Registration ) return view;
		var opens = start - def.RegistrationMinutes * 60L;
		var refusal = run is not null ? RegistrationRefusal( visitor, run )
			: unix < opens ? $"Registration opens in {Clock( (int)(opens - unix) )}." : "Registration is closed.";
		view.Registration = true;
		view.RegistrationOpensAt = opens;
		view.Registered = entry?.Registered == true;
		view.CanRegister = !view.Registered && refusal.Length == 0;
		view.Refusal = view.Registered ? "" : refusal;
		view.CanCancel = view.Registered && unix < start;
		view.Registrations = run?.Registered ?? 0;
		view.MaxRegistrations = def.MaxRegistrations;
		view.AttendanceSeconds = AttendanceSeconds( def );
		view.AttendedSeconds = view.Registered ? (int)Math.Min( entry.Present, view.AttendanceSeconds ) : 0;
		view.Attended = view.Registered && entry.Present >= view.AttendanceSeconds;
		view.AttendanceReward = def.AttendanceReward;
		return view;
	}

	private Visitor Find( long account ) => account <= 0 ? null : visitors.Values.FirstOrDefault( v => v.Account == account );

	private static string Name( Connection owner )
	{
		var name = new string( (owner?.DisplayName ?? "").Where( c => !char.IsControl( c ) ).Take( 32 ).ToArray() ).Trim();
		return name.Length > 0 ? name : "A player";
	}

	/// <summary>A fixed receipt for one reward: the same on every retry and restart.</summary>
	internal static Guid Receipt( string key )
	{
		var hash = SHA256.HashData( System.Text.Encoding.UTF8.GetBytes( $"drn.activities/{key}" ) );
		return new Guid( hash.AsSpan( 0, 16 ) );
	}
}
