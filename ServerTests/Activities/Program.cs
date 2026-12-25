using DarkRPNext;

// Activities offline checks. The host, client API, rules and policy are compiled as they are (Activities.csproj) and
// driven on a scripted clock: RealTime for ticks, DrnActivitiesHost.ClockShift for the UTC schedule. Backends that need
// the real game (DrnActivitiesHost.Server.cs, GameManager.Activities.Server.cs, .Dev.cs) are pinned as source.
return GuardedRunner.Run( Checks.Run );

static partial class Checks
{
	static int passed;
	static readonly List<string> failed = new();

	static void Check( bool ok, string label )
	{
		if ( ok ) passed++;
		else
		{
			failed.Add( label );
			Console.WriteLine( "FAIL " + label );
		}
	}

	internal static void Run()
	{
		RulesAndPolicy();
		Schedule();
		Registration();
		RegisteredProgress();
		Rewards();
		Afk();
		Emotes();
		EmoteGaps();
		Draws();
		SavedState();
		Sources();
		World.Close();
		Console.WriteLine( $"Activities: {passed} checks passed, {failed.Count} failed" );
		if ( failed.Count > 0 ) throw new Exception( $"{failed.Count} Activities checks failed: {string.Join( "; ", failed )}" );
	}

	// ---------------------------------------------------------------- helpers

	static long RealUnix => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
	static long NowUnix => RealUnix + DrnActivitiesHost.ClockShift;

	static void ShiftTo( long unix ) => DrnActivitiesHost.ClockShift += unix - NowUnix;

	/// <summary>Rules with only what a check needs: AFK off, no default events, draws or challenges.</summary>
	static DrnActivitiesRules Rules( DrnEventDefinition[] events = null, DrnChallengeDefinition[] challenges = null, DrnDrawDefinition[] draws = null )
	{
		var r = DrnActivitiesRules.Defaults;
		r.Afk.Enabled = false;
		r.Events.List = events ?? [];
		r.Challenges.List = challenges ?? [];
		r.Draws.List = draws ?? [];
		return r;
	}

	/// <summary>A registration event whose next occurrence starts <paramref name="lead"/> minutes from now (on a minute).</summary>
	static DrnEventDefinition Meet( int lead, out long start, int registration = 30, int max = 0, string metric = null, int goal = 1, int reward = 0 )
	{
		// Built before World resets the clock shift, so from the real clock.
		var minute = RealUnix / 60 + lead;
		start = minute * 60;
		return new DrnEventDefinition
		{
			Id = "meet", Title = "Meet", EveryMinutes = 60, OffsetMinutes = (int)(minute % 60), DurationMinutes = 20, Jobs = ["*"],
			RegistrationMinutes = registration, MaxRegistrations = max, AttendancePercent = 50, AttendanceReward = metric is null ? 100 : 0,
			Metric = metric, Goal = goal, Reward = reward
		};
	}

	static bool Shown( string text ) => DarkRPNext.Client.DrnNotify.Shown.Any( n => n.Title.Contains( text, StringComparison.Ordinal ) );
	static bool Posted( string title ) => DrnCommsHost.Posts.Any( p => p.Title == title );
	static bool Paid( long account, Guid receipt ) => TestBackend.Payments.Any( p => p.Account == account && p.Receipt == receipt );

	sealed class World
	{
		static World current;
		internal readonly Scene Scene = new();
		internal DrnActivitiesHost Host;

		internal World( DrnActivitiesRules rules, bool dedicated = false )
		{
			Close();
			TestBackend.Reset();
			Connection.All.Clear();
			Connection.Local = null;
			DarkRPNext.Client.DrnNotify.Shown.Clear();
			DrnCommsHost.Posts.Clear();
			DrnCommsHost.Reach = 3;
			Log.Lines.Clear();
			Permissions.Admins.Clear();
			Rpc.Caller = null;
			DrnActivities.Reset();
			DrnActivitiesHost.ClockShift = 0;
			Application.IsDedicatedServer = dedicated;
			DrnDevSession.Active = !dedicated;
			Networking.IsHost = true;
			Game.ActiveScene = Scene;
			if ( !DrnActivitiesHost.Apply( rules, "test", out var error ) ) throw new Exception( "rules refused: " + error );
			Host = new DrnActivitiesHost( Scene );
			current = this;
		}

		internal static void Close()
		{
			current?.Host.Dispose();
			current = null;
		}

		/// <summary>Dispose the host (it saves) and start a new one on the same scene, players and saved state.</summary>
		internal void Restart()
		{
			Host.Dispose();
			DrnActivities.Reset();
			Host = new DrnActivitiesHost( Scene );
		}

		internal Connection Join( string name, ulong steam, string job, bool local = false )
		{
			var c = new Connection { SteamId = new SteamId( steam ), DisplayName = name };
			Connection.All.Add( c );
			TestBackend.Ready.Add( c );
			TestBackend.Jobs[c] = job;
			Scene.Players.Add( new Player { Network = new NetworkInfo { Owner = c } } );
			if ( local ) Connection.Local = c;
			return c;
		}

		internal Player Pawn( Connection c ) => Scene.Players.First( p => p.Network.Owner == c );

		internal void Move( Connection c )
		{
			var pawn = Pawn( c );
			pawn.WorldPosition = new Vector3( pawn.WorldPosition.x + 64, 0, 0 );
		}

		internal void Run( double seconds, double step = 0.5 )
		{
			for ( var t = 0.0; t < seconds; t += step )
			{
				RealTime.NowDouble += step;
				foreach ( var listener in Host.Listeners ) listener();
			}
		}

		/// <summary>A request from <paramref name="c"/> (an RPC), spaced past the host's per-player pacing.</summary>
		internal void As( Connection c, Action request )
		{
			RealTime.NowDouble += 1.1;
			Rpc.Caller = c;
			try { request(); }
			finally { Rpc.Caller = null; }
		}
	}

	// ---------------------------------------------------------------- rules and policy

	static void RulesAndPolicy()
	{
		Check( DrnActivitiesRules.Defaults.Validate() is null, "rules: the defaults are valid" );
		string With( Action<DrnEventDefinition> change )
		{
			var r = DrnActivitiesRules.Defaults;
			var e = Meet( 5, out _ );
			change( e );
			r.Events.List = [e];
			return r.Validate();
		}
		Check( With( _ => { } ) is null, "rules: an attendance-only event with registration is valid" );
		Check( With( e => e.RegistrationMinutes = 41 ) is not null && With( e => e.RegistrationMinutes = 40 ) is null, "rules: RegistrationMinutes at most EveryMinutes - DurationMinutes" );
		Check( With( e => e.RegistrationMinutes = -1 ) is not null, "rules: negative RegistrationMinutes refused" );
		Check( With( e => e.MaxRegistrations = 2001 ) is not null && With( e => e.MaxRegistrations = -1 ) is not null, "rules: MaxRegistrations 0 to 2000" );
		Check( With( e => e.AttendancePercent = 0 ) is not null && With( e => e.AttendancePercent = 101 ) is not null, "rules: AttendancePercent 1 to 100" );
		Check( With( e => { e.RegistrationMinutes = 0; e.Metric = "delivery"; e.AttendanceReward = 5; } ) is not null, "rules: AttendanceReward needs registration" );
		Check( With( e => e.RegistrationMinutes = 0 ) is not null, "rules: no Metric needs registration" );
		Check( With( e => e.Reward = 10 ) is not null && With( e => e.TopPrizes = [10] ) is not null && With( e => e.ChallengeBonusPercent = 200 ) is not null,
			"rules: an attendance-only event pays only AttendanceReward" );
		Check( With( e => { e.Metric = "delivery"; e.Goal = 0; } ) is not null, "rules: a goal event needs Goal 1 or more" );
		var keep = DrnActivitiesRules.Defaults;
		keep.Afk.KeepJobs = ["*"];
		Check( keep.Validate() is not null, "rules: Afk.KeepJobs refuses \"*\"" );
		keep.Afk.KeepJobs = ["drn.mayor"];
		Check( keep.Validate() is null, "rules: Afk.KeepJobs takes job ids" );

		// The default events never run at the same time, and the meetup's registration window never overlaps rush hour.
		var d = DrnActivitiesRules.Defaults.Events.List;
		var rush = d.Single( e => e.Id == "rush.hour" );
		var meet = d.Single( e => e.Id == "city.meetup" );
		bool Running( DrnEventDefinition e, long unix ) => unix - DrnActivitiesHost.Occurrence( unix, e.EveryMinutes, e.OffsetMinutes ) < e.DurationMinutes * 60L;
		bool Registering( DrnEventDefinition e, long unix ) =>
			DrnActivitiesHost.Occurrence( unix, e.EveryMinutes, e.OffsetMinutes ) + e.EveryMinutes * 60L - unix <= e.RegistrationMinutes * 60L;
		var clash = false;
		for ( long unix = 1_798_675_200; unix < 1_798_675_200 + 7 * 86400; unix += 60 )
			clash |= Running( rush, unix ) && (Running( meet, unix ) || Registering( meet, unix ));
		Check( !clash, "rules: default rush hour never overlaps the meetup or its registration" );

		// Policy file: new fields accepted, unknown or repeated ones refused, missing sections keep the defaults.
		var parsed = ActivitiesPolicy.Parse( """
			{ "Afk": { "ReturnToCitizen": false, "KeepJobs": ["drn.mayor"] },
			  "Events": { "List": [ { "Id": "m", "Title": "M", "EveryMinutes": 60, "DurationMinutes": 20, "Jobs": ["*"],
			    "RegistrationMinutes": 30, "MaxRegistrations": 10, "AttendancePercent": 60, "AttendanceReward": 25 } ] } }
			""" );
		Check( !parsed.Afk.ReturnToCitizen && parsed.Afk.KeepJobs.Single() == "drn.mayor", "policy: Afk.ReturnToCitizen and KeepJobs read" );
		var ev = parsed.Events.List.Single();
		Check( ev.RegistrationMinutes == 30 && ev.MaxRegistrations == 10 && ev.AttendancePercent == 60 && ev.AttendanceReward == 25, "policy: registration fields read" );
		Check( parsed.Draws.List.Length == DrnActivitiesRules.Defaults.Draws.List.Length, "policy: a missing section keeps its defaults" );
		bool Refused( string json ) { try { ActivitiesPolicy.Parse( json ); return false; } catch ( System.Text.Json.JsonException ) { return true; } }
		Check( Refused( """{ "Afk": { "ReturnToCitizn": false } }""" ), "policy: a misspelt field is refused" );
		Check( Refused( """{ "Afk": { "WarnSeconds": 60, "WarnSeconds": 90 } }""" ), "policy: a repeated field is refused" );
		Check( Refused( """{ "Events": { "List": [ { "Id": "m", "Title": "M", "EveryMinutes": 60, "DurationMinutes": 20, "AttendanceReward": 5, "Metric": "sale", "Goal": 1 } ] } }""" ),
			"policy: invalid values are refused with the rules' reason" );
	}

	// ---------------------------------------------------------------- schedule maths

	static void Schedule()
	{
		Check( DrnActivitiesHost.Occurrence( 1_798_675_200 + 3600 + 59, 120, 60 ) == 1_798_675_200 + 3600, "schedule: occurrence start (every 120, offset 60)" );
		Check( DrnActivitiesHost.Occurrence( 1_798_675_200 + 3599, 120, 60 ) == 1_798_675_200 - 3600, "schedule: just before an occurrence belongs to the previous one" );
		var friday = new DateTime( 2026, 12, 18, 23, 59, 0, DateTimeKind.Utc );
		Check( DrnActivitiesHost.PeriodKey( "daily", friday ) == "d20261218" && DrnActivitiesHost.PeriodKey( "weekly", friday ) == "w20261214",
			"schedule: daily and weekly period keys (week from Monday, UTC)" );
		Check( DrnActivitiesHost.PeriodKey( "weekly", new DateTime( 2026, 12, 21, 0, 0, 0, DateTimeKind.Utc ) ) == "w20261221", "schedule: a new week starts Monday 00:00 UTC" );
		var r1 = DrnActivitiesHost.Receipt( "event/meet/60/attend/1" );
		Check( r1 == DrnActivitiesHost.Receipt( "event/meet/60/attend/1" ) && r1 != DrnActivitiesHost.Receipt( "event/meet/60/attend/2" ) && r1 != Guid.Empty,
			"receipts: fixed per key, different per player" );
	}

	// ---------------------------------------------------------------- registration and attendance

	static void Registration()
	{
		var w = new World( Rules( [Meet( 5, out var start )] ) );
		var a = w.Join( "Ann", 101, "drn.courier", local: true );
		var b = w.Join( "Bo", 102, "drn.medic" );
		var c = w.Join( "Cy", 103, "drn.citizen" );
		w.Run( 2 );

		var next = DrnActivities.NextEvent;
		Check( next is { Id: "meet", Registration: true, CanRegister: true, Registered: false, Registrations: 0 } && next.StartsAt == start,
			"registration: open 5 minutes before the start, shown as the next event" );
		Check( Posted( "Meet: registration open" ) && !Shown( "registration open" ), "registration: the opening is posted to the Events tab, no toast when it reached players" );

		// Register through the client API: waiting until the host's snapshot confirms it.
		w.As( a, () => DrnActivities.RegisterEvent( next ) );
		Check( DrnActivities.EventPending( next ) && !DrnActivities.NextEvent.Registered, "registration: waiting for the host is shown apart from registered" );
		w.Run( 1 );
		var view = DrnActivities.NextEvent;
		Check( view is { Registered: true, CanCancel: true, CanRegister: false, Registrations: 1 } && !DrnActivities.EventPending( view ), "registration: confirmed by the host" );
		Check( Shown( "You're registered for Meet. It starts in" ), "registration: the player is told" );

		w.As( a, () => DrnActivitiesHost.RegisterEvent( "meet", start ) );
		Check( Shown( "You're already registered." ), "registration: twice is refused" );
		w.As( a, () => DrnActivitiesHost.RegisterEvent( "meet", start + 3600 ) );
		Check( Shown( "That event isn't taking registrations." ), "registration: an occurrence not open yet is refused" );

		// A refusal clears a request still waiting.
		Rpc.Caller = null;
		DrnActivities.CancelEvent( view );
		var waiting = DrnActivities.EventPending( view );
		w.As( a, () => DrnActivitiesHost.CancelEvent( "meet", start + 60 ) );
		Check( waiting && !DrnActivities.EventPending( view ), "registration: a refused request stops waiting" );

		// Cancel before the start, then register again.
		w.As( a, () => DrnActivities.CancelEvent( DrnActivities.NextEvent ) );
		w.Run( 1 );
		Check( DrnActivities.NextEvent is { Registered: false, Registrations: 0, CanRegister: true }, "registration: cancel before the start" );
		w.As( a, () => DrnActivities.RegisterEvent( DrnActivities.NextEvent ) );
		w.As( b, () => DrnActivitiesHost.RegisterEvent( "meet", start ) );
		w.Run( 1 );
		Check( DrnActivities.NextEvent is { Registered: true, Registrations: 2 }, "registration: two players registered" );

		// Saved, and restored by a restarted host.
		w.Run( 31 );
		Check( TestBackend.Saved?.Contains( "\"Key\":\"meet@" + start + "\"" ) == true, "state: registrations are saved" );
		w.Restart();
		w.Run( 2 );
		Check( DrnActivities.NextEvent is { Registered: true, Registrations: 2 }, "state: registrations survive a restart" );

		// The start.
		ShiftTo( start + 1 );
		w.Run( 1 );
		var run = DrnActivities.Event;
		Check( run is { Id: "meet", Registered: true, CanCancel: false, Attended: false, AttendedSeconds: <= 2 } && run.AttendanceSeconds == 600,
			"start: running, attendance needs half of 20 minutes" );
		Check( Posted( "Meet has started" ), "start: posted to the Events tab" );
		w.As( a, () => DrnActivitiesHost.CancelEvent( "meet", start ) );
		w.Run( 1 );
		Check( Shown( "You can't cancel once the event has started." ) && DrnActivities.Event.Registered, "start: cancel refused once it has started" );
		w.As( c, () => DrnActivitiesHost.RegisterEvent( "meet", start ) );
		w.Run( 1 );
		Check( DrnActivities.Event.Registrations == 3, "start: late registration is open until the end" );

		// Attendance: online and not away. Bo leaves.
		b.IsActive = false;
		w.Run( 605, 1 );
		Check( DrnActivities.Event is { Attended: true } && Shown( "Meet: attendance counted." ), "attendance: counted after half the event online" );

		// The end: rewards to those who attended, with fixed receipts, exactly once.
		ShiftTo( start + 20 * 60 + 1 );
		w.Run( 1 );
		Check( Paid( 101, DrnActivitiesHost.Receipt( $"event/meet/{start}/attend/101" ) ), "end: Ann attended and is paid" );
		Check( Paid( 103, DrnActivitiesHost.Receipt( $"event/meet/{start}/attend/103" ) ), "end: Cy registered late, attended and is paid" );
		Check( !TestBackend.Payments.Any( p => p.Account == 102 ), "end: Bo left early and is not paid" );
		Check( DrnCommsHost.Posts.Any( p => p.Title == "Meet has ended" && p.Body.Contains( "2 of 3 registered attended" ) ), "end: the result is posted" );
		var count = TestBackend.Payments.Count;
		w.Run( 60 );
		Check( TestBackend.Payments.Count == count && TestBackend.Payments.Select( p => p.Receipt ).Distinct().Count() == count, "end: each reward is paid once" );

		// Capacity, and the refusal before the window opens.
		w = new World( Rules( [Meet( 5, out start, max: 1 )] ) );
		a = w.Join( "Ann", 101, "drn.courier", local: true );
		b = w.Join( "Bo", 102, "drn.medic" );
		w.Run( 2 );
		w.As( b, () => DrnActivitiesHost.RegisterEvent( "meet", start ) );
		w.Run( 1 );
		Check( DrnActivities.NextEvent is { CanRegister: false, Registrations: 1 } && DrnActivities.NextEvent.Refusal == "This event is full.", "registration: MaxRegistrations is a hard cap" );

		w = new World( Rules( [Meet( 10, out start, registration: 5 )] ) );
		a = w.Join( "Ann", 101, "drn.courier", local: true );
		w.Run( 2 );
		Check( DrnActivities.NextEvent is { Registration: true, CanRegister: false } && DrnActivities.NextEvent.Refusal.StartsWith( "Registration opens in" ),
			"registration: closed before RegistrationMinutes" );

		// Marked away during the event: attendance stops counting.
		var away = Rules( [Meet( 5, out start )] );
		away.Afk = new DrnAfkRules { Enabled = true, WarnSeconds = 30, ActionSeconds = 45, Action = "away", ReturnToCitizen = false };
		w = new World( away );
		a = w.Join( "Ann", 101, "drn.courier", local: true );
		w.Run( 2 );
		w.As( a, () => DrnActivitiesHost.RegisterEvent( "meet", start ) );
		ShiftTo( start + 1 );
		w.Run( 120, 1 );
		Check( DrnActivities.Away && DrnActivities.Event is { Registered: true } e && e.AttendedSeconds is > 30 and < 60,
			"attendance: stops while the player is marked away" );

		// Communication's event messages off: the news falls back to a toast.
		w = new World( Rules( [Meet( 5, out _ )] ) );
		DrnCommsHost.Reach = 0;
		a = w.Join( "Ann", 101, "drn.courier", local: true );
		w.Run( 2 );
		Check( Shown( "Meet: registration open." ), "messages: a toast when PostEvent reaches nobody" );
	}

	// With registration, only registered players earn the event's goal; without it, everyone in Jobs does.
	static void RegisteredProgress()
	{
		var w = new World( Rules( [Meet( 5, out var start, registration: 10, metric: "delivery", goal: 2, reward: 50 )] ) );
		var a = w.Join( "Ann", 101, "drn.courier", local: true );
		var c = w.Join( "Cy", 103, "drn.courier" );
		w.Run( 2 );
		w.As( a, () => DrnActivitiesHost.RegisterEvent( "meet", start ) );
		ShiftTo( start + 1 );
		w.Run( 1 );
		DrnActivitiesHost.Record( a, "delivery", 2 );
		DrnActivitiesHost.Record( c, "delivery", 2 );
		w.Run( 3 );
		Check( Paid( 101, DrnActivitiesHost.Receipt( $"event/meet/{start}/goal/101" ) ), "progress: a registered player's goal is paid" );
		Check( !TestBackend.Payments.Any( p => p.Account == 103 ), "progress: an unregistered player earns nothing from a registration event" );

		var open = Meet( 0, out var now, registration: 0, metric: "delivery", goal: 2, reward: 50 );
		open.AttendanceReward = 0;
		w = new World( Rules( [open] ) );
		c = w.Join( "Cy", 103, "drn.courier", local: true );
		w.Run( 2 );
		DrnActivitiesHost.Record( c, "delivery", 2 );
		w.Run( 3 );
		Check( Paid( 103, DrnActivitiesHost.Receipt( $"event/meet/{now}/goal/103" ) ), "progress: without registration everyone in Jobs takes part" );
	}

	// ---------------------------------------------------------------- reward queue and the city cap

	static void Rewards()
	{
		DrnChallengeDefinition Daily( string id, string metric, int reward ) =>
			new() { Id = id, Title = id, Period = "daily", Metric = metric, Goal = 1, Reward = reward, Jobs = ["*"] };

		var rules = Rules( challenges: [Daily( "c1", "delivery", 10 ), Daily( "c2", "sale", 20 ), Daily( "c3", "repair", 30 )] );
		rules.PaySource = "city";
		var w = new World( rules );
		var a = w.Join( "Ann", 101, "drn.courier", local: true );
		w.Run( 2 );

		// Over today's cap: kept, not retried until 00:00 UTC, the player told once.
		TestBackend.PayResults.Enqueue( DrnRewardResult.OverCap );
		DrnActivitiesHost.Record( a, "delivery" );
		w.Run( 3 );
		var key = $"challenge/c1@{DrnActivitiesHost.PeriodKey( "daily", DateTime.UtcNow.AddSeconds( DrnActivitiesHost.ClockShift ) )}/101";
		Check( TestBackend.Payments.Count( p => p.Receipt == DrnActivitiesHost.Receipt( key ) ) == 1 && TestBackend.Payments.All( p => p.City ),
			"cap: a city reward is tried once" );
		Check( Shown( "The city's reward budget for today is used up." ), "cap: the player is told the reward waits for tomorrow" );
		w.Run( 120 );
		Check( TestBackend.Payments.Count == 1, "cap: no retry before midnight UTC" );
		var untilMidnight = (NowUnix / 86400 + 1) * 86400 - NowUnix;
		RealTime.NowDouble += untilMidnight + 10;
		w.Run( 3 );
		Check( TestBackend.Payments.Count == 2 && TestBackend.Payments[1].Receipt == TestBackend.Payments[0].Receipt, "cap: retried after midnight with the same receipt" );
		Check( DarkRPNext.Client.DrnNotify.Shown.Count( n => n.Title.Contains( "reward budget for today" ) ) == 1, "cap: told only once" );
		w.Run( 1 );
		Check( DrnActivities.Challenges.Single( x => x.Id == "c1" ).Paid, "cap: the challenge shows Paid once it went through" );

		// Unavailable: retried with the same receipt. Refused: dropped, the player told.
		TestBackend.Payments.Clear();
		TestBackend.PayResults.Enqueue( DrnRewardResult.Refused );
		DrnActivitiesHost.Record( a, "sale" );
		w.Run( 40 );
		Check( TestBackend.Payments.Count( p => p.Amount == 20 ) == 1 && Shown( "The city treasury couldn't pay your reward (c2)." ),
			"queue: a refused reward is dropped and the player told" );
		TestBackend.PayResults.Enqueue( DrnRewardResult.Unavailable );
		DrnActivitiesHost.Record( a, "repair" );
		w.Run( 3 );
		var first = TestBackend.Payments.Count( p => p.Amount == 30 );
		w.Run( 20 );
		var thirty = TestBackend.Payments.Where( p => p.Amount == 30 ).ToList();
		Check( first == 1 && thirty.Count == 2 && thirty[0].Receipt == thirty[1].Receipt, "queue: an unavailable reward is retried after 15 s with the same receipt" );
	}

	// ---------------------------------------------------------------- AFK and the return to Citizen

	static DrnActivitiesRules AfkRules( string action = "away", bool release = true )
	{
		var r = Rules();
		r.Afk = new DrnAfkRules { Enabled = true, WarnSeconds = 30, ActionSeconds = 45, Action = action, ReturnToCitizen = release, KeepJobs = ["drn.mayor"] };
		return r;
	}

	static void Afk()
	{
		var w = new World( AfkRules() );
		var a = w.Join( "Ann", 101, "drn.courier", local: true );
		var b = w.Join( "Bo", 102, "drn.mayor" );
		var c = w.Join( "Cy", 103, "drn.citizen" );
		w.Run( 36 );
		Check( DrnActivities.AfkWarning && DrnActivities.AfkSecondsLeft is > 0 and <= 15 && !DrnActivities.Away, "afk: warned after WarnSeconds" );
		Check( TestBackend.Releases.Count == 0, "afk: the warning never changes the job" );
		w.Move( a );
		w.Run( 1 );
		Check( !DrnActivities.AfkWarning, "afk: moving clears the warning" );
		w.Run( 50 );
		Check( DrnActivities.Away && DrnActivities.IsAway( a.Id ), "afk: marked away after ActionSeconds" );
		Check( TestBackend.Releases.Any( r => r.Owner == a && r.Reason == "drn.activities.afk" ) && TestBackend.Jobs[a] == "drn.citizen",
			"afk: an away player is returned to Citizen" );
		Check( Shown( "You were returned to Citizen while away" ), "afk: and is told" );
		Check( !TestBackend.Releases.Any( r => r.Owner == b ) && !TestBackend.Releases.Any( r => r.Owner == c ), "afk: KeepJobs and Citizens are left alone" );
		w.Move( a );
		w.Run( 1 );
		Check( !DrnActivities.Away && TestBackend.Jobs[a] == "drn.citizen", "afk: coming back does not restore the job" );

		w = new World( AfkRules( release: false ) );
		a = w.Join( "Ann", 101, "drn.courier", local: true );
		w.Run( 50 );
		Check( DrnActivities.Away && TestBackend.Releases.Count == 0, "afk: ReturnToCitizen false keeps the job" );

		w = new World( AfkRules() );
		TestBackend.ReleaseRefusal = "on_duty_staff";
		a = w.Join( "Ann", 101, "drn.courier", local: true );
		w.Run( 50 );
		Check( TestBackend.Releases.Count == 1 && TestBackend.Jobs[a] == "drn.courier" && Log.Lines.Any( l => l.Contains( "kept drn.courier while away: on_duty_staff" ) ),
			"afk: Server's refusal changes nothing and is logged" );

		// Dedicated host, kick: disconnected, not released; an admin is marked away instead.
		w = new World( AfkRules( "kick" ), dedicated: true );
		a = w.Join( "Ann", 101, "drn.courier" );
		b = w.Join( "Bo", 102, "drn.courier" );
		Permissions.Admins.Add( b );
		w.Run( 50 );
		Check( a.KickedFor == "Disconnected for inactivity." && !TestBackend.Releases.Any( r => r.Owner == a ), "afk: kick disconnects without a job change" );
		Check( b.KickedFor is null && TestBackend.Releases.Any( r => r.Owner == b ), "afk: an exempt admin is marked away and released instead" );
	}

	// ---------------------------------------------------------------- emotes

	static void Emotes()
	{
		var w = new World( Rules() );
		var a = w.Join( "Ann", 101, "drn.courier", local: true );
		w.Run( 2 );
		var pawn = w.Pawn( a ).GameObject.Id;
		w.As( a, () => DrnActivitiesHost.RequestEmote( "sit" ) );
		Check( DrnActivities.EmoteOf( pawn, DrnEmoteKind.Pose )?.Id == "sit", "emotes: a pose is shown on the pawn" );
		Rpc.Caller = a;
		DrnActivitiesHost.RequestEmote( "crouch" );
		Rpc.Caller = null;
		Check( DrnActivities.EmoteOf( pawn, DrnEmoteKind.Pose )?.Id == "sit", "emotes: a second request within pacing is ignored" );
		w.Pawn( a ).IsSeated = true;
		w.As( a, () => DrnActivitiesHost.RequestEmote( "sit2" ) );
		Check( DrnActivities.EmoteOf( pawn, DrnEmoteKind.Pose )?.Id != "sit2", "emotes: no pose while seated" );
		w.Pawn( a ).IsSeated = false;
		w.Run( 1 );
		w.As( a, () => DrnActivitiesHost.RequestEmote( "sit" ) );
		w.Move( a );
		w.Run( 1 );
		Check( DrnActivities.EmoteOf( pawn, DrnEmoteKind.Pose ) is null, "emotes: moving away ends the pose" );
		var off = Rules();
		off.Emotes.Allowed = ["smile"];
		w = new World( off );
		a = w.Join( "Ann", 101, "drn.courier", local: true );
		w.Run( 2 );
		w.As( a, () => DrnActivitiesHost.RequestEmote( "sit" ) );
		Check( DrnActivities.EmoteOf( w.Pawn( a ).GameObject.Id, DrnEmoteKind.Pose ) is null && DrnActivities.Emotes.Single().Id == "smile",
			"emotes: only Allowed emotes" );
	}

	// ---------------------------------------------------------------- draws

	static void Draws()
	{
		var minute = RealUnix / 60;
		var draw = new DrnDrawDefinition { Id = "lotto", Title = "Lotto", EveryMinutes = 60, OffsetMinutes = (int)(minute % 60), OpenMinutes = 10, Prize = 500, Winners = 1, MinEntrants = 1, MinPlayMinutes = 0 };
		var w = new World( Rules( draws: [draw] ) );
		var a = w.Join( "Ann", 101, "drn.courier", local: true );
		w.Run( 2 );
		Check( DrnActivities.Draw is { CanEnter: true, Entered: false } && Posted( "Lotto is open" ), "draws: open and posted" );
		w.As( a, () => DrnActivities.EnterDraw() );
		Check( DrnActivities.DrawPending, "draws: entering waits for the host" );
		w.Run( 1 );
		Check( DrnActivities.Draw is { Entered: true, Entrants: 1 } && !DrnActivities.DrawPending, "draws: entered" );
		w.As( a, () => DrnActivitiesHost.EnterDraw( "lotto" ) );
		Check( Shown( "You've already entered." ), "draws: one entry each" );
		ShiftTo( minute * 60 + 10 * 60 + 1 );
		w.Run( 2 );
		Check( Paid( 101, DrnActivitiesHost.Receipt( $"draw/lotto/{minute * 60}/0" ) ) && Posted( "Lotto: winner drawn" ), "draws: the winner is paid and posted" );
	}

	// ---------------------------------------------------------------- saved state

	static void SavedState()
	{
		// A file written before registrations existed (no "Events") loads, and a done-but-unpaid challenge is paid.
		var rules = Rules( challenges: [new() { Id = "c1", Title = "c1", Period = "daily", Metric = "delivery", Goal = 1, Reward = 15, Jobs = ["*"] }] );
		var w = new World( rules );
		var key = $"c1@{DrnActivitiesHost.PeriodKey( "daily", DateTime.UtcNow )}";
		TestBackend.Saved = "{\"Version\":1,\"Challenges\":{\"101\":{\"" + key + "\":{\"Progress\":1,\"Done\":true,\"Paid\":false}}},\"Pending\":[]}";
		var a = w.Join( "Ann", 101, "drn.courier", local: true );
		w.Run( 3 );
		Check( !Log.Lines.Any( l => l.Contains( "unreadable" ) ), "state: an older file without Events loads" );
		Check( Paid( 101, DrnActivitiesHost.Receipt( $"challenge/{key}/101" ) ), "state: a completed unpaid challenge is paid after loading" );

		w = new World( rules );
		TestBackend.Saved = "{ not json";
		w.Join( "Ann", 101, "drn.courier", local: true );
		w.Run( 2 );
		Check( Log.Lines.Any( l => l.Contains( "saved state unreadable" ) ), "state: an unreadable file is reported, not trusted" );
	}

	// ---------------------------------------------------------------- backends read as source

	static void Sources()
	{
		string Read( string name ) => File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "sources", name ) ).ReplaceLineEndings( "\n" );
		string Body( string text, string signature )
		{
			var start = text.IndexOf( signature, StringComparison.Ordinal );
			if ( start < 0 ) return "";
			var end = text.IndexOf( "\n\t}", start, StringComparison.Ordinal );
			return end < 0 ? text[start..] : text[start..end];
		}
		bool InOrder( string text, params string[] steps )
		{
			var at = 0;
			foreach ( var step in steps )
			{
				var i = text.IndexOf( step, at, StringComparison.Ordinal );
				if ( i < 0 ) return false;
				at = i + step.Length;
			}
			return true;
		}

		var server = Read( "DrnActivitiesHost.Server.cs" );
		Check( server.Contains( "StateRoot = \"drn_activities\", StatePath = StateRoot + \"/state.json\"" ) && server.Contains( "LegacyStatePath = \"darkrp/activities-state.json\"" ),
			"migration: state in drn_activities/state.json, the old path known" );
		var load = Body( server, "static partial void BackendLoad(" );
		Check( InOrder( load, "data.FileExists( StatePath )", "json = data.ReadAllText( StatePath )", "else if ( data.FileExists( LegacyStatePath ) )", "json = data.ReadAllText( LegacyStatePath )" ),
			"migration: the new file wins; the old one is read only when the new one is missing" );
		var save = Body( server, "static partial void BackendSave(" );
		Check( save.Contains( "WriteAllText( StatePath, json )" ) && !server.Contains( "WriteAllText( LegacyStatePath" ) && !server.Contains( "DeleteFile" ),
			"migration: only the new file is written; the old one is never changed or deleted" );
		var pay = Read( "GameManager.Activities.Server.cs" );
		Check( Body( server, "static partial void BackendReturnToCitizen(" ).Contains( "done = GameManager.ActivitiesReturnToCitizen( owner );" )
			&& pay.Contains( "manager.ReturnToCitizen( owner, \"\" )" ),
			"afk release: the dedicated host uses Server's ReturnToCitizen, with no reply of its own (Activities tells the player)" );
		Check( InOrder( Body( pay, "internal static DrnRewardResult ActivitiesPay(" ), "(long)owner.SteamId.Value != account", "!manager.ProfileReady( owner )",
			"city ? CityReward( owner, amount, receipt ) : ServerReward( manager, account, amount, receipt )" ),
			"pay: the account must be the caller's own ready profile; city rewards go through CityReward" );
		var city = Body( pay, "private static DrnRewardResult CityReward(" );
		Check( city.Contains( "Businesses.PayReward( owner, amount, receipt )" ) && city.Contains( "DrnBusinessRefusal.None => DrnRewardResult.Paid" )
			&& city.Contains( "DrnBusinessRefusal.OverCap => DrnRewardResult.OverCap" )
			&& city.Contains( "DrnBusinessRefusal.Unavailable or DrnBusinessRefusal.NotOnline => DrnRewardResult.Unavailable" )
			&& city.Contains( "_ => DrnRewardResult.Refused" ), "pay: city rewards through Business's capped PayReward, results mapped" );
		var outside = Body( pay, "private static DrnRewardResult ServerReward(" );
		Check( outside.Contains( "BusinessLegKind.Outside, 0, -amount" ) && outside.Contains( "BusinessLegKind.PlayerBank, account, amount" ) && !outside.Contains( "Treasury" ),
			"pay: server rewards are new money to the bank, never the treasury" );

		var requests = Read( "DrnActivitiesHost.cs" );
		var devRequests = Read( "DrnActivitiesHost.Requests.Dev.cs" ).Trim();
		Check( devRequests.StartsWith( "#if !SERVER\n", StringComparison.Ordinal ) && devRequests.EndsWith( "\n#endif", StringComparison.Ordinal )
			&& devRequests.Split( '\n' ).Count( line => line.TrimStart().StartsWith( "#", StringComparison.Ordinal ) ) == 2,
			"requests: all editor handlers are excluded from the dedicated build" );
		Check( InOrder( Body( requests, "private Visitor Caller(" ), "!ReferenceEquals( visitor.Owner, caller )", "!Ready( caller )",
			"if ( now < visitor.NextRequest ) return null;", "visitor.NextRequest = now + spacing;" ),
			"requests: host checks the exact admitted caller and applies its request spacing" );
		foreach ( var (name, arguments, caller, action) in new[] {
			("RequestEmote", ", id", "caller", "host.StartEmote( visitor, id );"),
			("StopEmote", "", "caller, 0.05", "host.ClearEmotes( visitor );"),
			("EnterDraw", ", id", "caller, 0.5", "host.Enter( visitor, id );"),
			("RegisterEvent", ", id, start", "caller, 0.5", "host.Register( visitor, id, start );"),
			("CancelEvent", ", id, start", "caller, 0.5", "host.Cancel( visitor, id, start );"),
			("RequestSnapshot", "", "caller, 1", "visitor.LastSnapshot = null;")
		} )
		{
			var rpc = Body( requests, $"internal static void {name}(" );
			var route = $"#if SERVER\n\t\t{name}OnHost( Rpc.Caller{arguments} );\n#else\n\t\tDev{name}( Rpc.Caller{arguments} );\n#endif";
			Check( requests.Contains( $"[Rpc.Host]\n\tinternal static void {name}(", StringComparison.Ordinal ) &&
				rpc[(rpc.IndexOf( '\n' ) + 1)..].Trim() == "{\n" + route,
				$"requests: {name} passes the RPC caller to exactly one build-specific branch" );

			var host = Body( requests, $"private static void {name}OnHost(" );
			Check( host[(host.IndexOf( '\n' ) + 1)..].Trim() ==
				$"{{\n\t\tif ( Current is {{ }} host && host.Caller( {caller} ) is {{ }} visitor ) {action}",
				$"requests: {name} uses the real admitted-host path and current spacing" );

			var editor = Body( devRequests, $"private static void Dev{name}(" );
			Check( editor[(editor.IndexOf( '\n' ) + 1)..].Trim() ==
				$"{{\n\t\tif ( DrnDevSession.Active ) {name}OnHost( caller{arguments} );",
				$"requests: {name} outside the editor dev session cannot reach the host handler" );
		}

		var dev = Read( "DrnActivitiesHost.Dev.cs" );
		Check( dev.StartsWith( "#if !SERVER" ) && Body( dev, "static partial void BackendReturnToCitizen(" ).Contains( "if ( !DrnDevSession.Active ) return;" )
			&& Body( dev, "static partial void BackendPay(" ).Contains( "if ( !DrnDevSession.Active ) return;" ), "dev: the stand-ins are client-build only and inert outside the dev session" );
	}
}
