using System.Text.RegularExpressions;

namespace DarkRPNext;

// Activities settings: emotes, AFK and inactivity, timed events, prize draws and job challenges. The dedicated host
// reads them from darkrp/activities.json (Configuration/ActivitiesPolicy.Server.cs); the editor dev session uses the
// defaults. Every section has its own off switch and Enabled turns the whole module off. See
// Docs/Configuration/Activities.md.

/// <summary>Everything Activities can be told by a server owner. Plain properties so the policy file maps one to one.</summary>
public sealed class DrnActivitiesRules
{
	/// <summary>Master switch. Off: no emotes, no AFK handling, no events, draws or challenges, and nothing is shown.</summary>
	public bool Enabled { get; set; } = true;

	/// <summary>Who pays rewards: "server" (new money, like salary) or "city" (the city treasury through Businesses.PayReward, within its daily rewards cap; refused when it is short).</summary>
	public string PaySource { get; set; } = "server";

	public DrnEmoteRules Emotes { get; set; } = new();
	public DrnAfkRules Afk { get; set; } = new();
	public DrnChallengeRules Challenges { get; set; } = new();
	public DrnEventRules Events { get; set; } = new();
	public DrnDrawRules Draws { get; set; } = new();

	public static DrnActivitiesRules Defaults => new()
	{
		Challenges = new DrnChallengeRules
		{
			List =
			[
				new() { Id = "shift.daily", Title = "Work a 30 minute shift", Period = "daily", Metric = DrnActivityMetrics.JobMinutes, Goal = 30, Reward = 250 },
				new() { Id = "shift.weekly", Title = "Work 5 hours this week", Period = "weekly", Metric = DrnActivityMetrics.JobMinutes, Goal = 300, Reward = 1500 },
				new() { Id = "courier.daily", Title = "Make 5 deliveries", Period = "daily", Jobs = ["drn.courier"], Metric = DrnActivityMetrics.Delivery, Goal = 5, Reward = 300 },
			]
		},
		Events = new DrnEventRules
		{
			List =
			[
				new() { Id = "rush.hour", Title = "Rush hour", Description = "Work 10 minutes in any job during the event.", EveryMinutes = 120,
					OffsetMinutes = 60, DurationMinutes = 20, Metric = DrnActivityMetrics.JobMinutes, Goal = 10, Reward = 150, ChallengeBonusPercent = 200 },
				new() { Id = "city.meetup", Title = "City meetup", Description = "Register, then spend at least half the meetup in the city.", EveryMinutes = 240,
					OffsetMinutes = 120, DurationMinutes = 30, Jobs = ["*"], RegistrationMinutes = 30, AttendancePercent = 50, AttendanceReward = 100 },
			]
		},
		Draws = new DrnDrawRules
		{
			List =
			[
				new() { Id = "city.lottery", Title = "City prize draw", EveryMinutes = 60, OffsetMinutes = 30, OpenMinutes = 10, Prize = 500,
					Winners = 1, MinEntrants = 2, MinPlayMinutes = 10 },
			]
		},
	};

	internal bool CityPays => PaySource == "city";

	/// <summary>Null when the rules are usable, otherwise the first problem in plain English.</summary>
	public string Validate()
	{
		if ( PaySource is not ("server" or "city") ) return "PaySource must be \"server\" or \"city\".";
		if ( Emotes is null || Afk is null || Challenges is null || Events is null || Draws is null ) return "A section is null.";
		if ( Emotes.CooldownSeconds is < 0 or > 600 ) return "Emotes.CooldownSeconds must be 0 to 600.";
		if ( Emotes.CancelDistance is < 4 or > 512 ) return "Emotes.CancelDistance must be 4 to 512.";
		if ( Emotes.FaceSeconds is < 1 or > 120 ) return "Emotes.FaceSeconds must be 1 to 120.";
		if ( Emotes.Allowed is { } allowed && allowed.Any( id => DrnEmotes.Find( id ) is null ) )
			return "Emotes.Allowed lists an unknown emote id.";
		if ( Afk.WarnSeconds is < 30 or > 86400 ) return "Afk.WarnSeconds must be 30 to 86400.";
		if ( Afk.ActionSeconds < Afk.WarnSeconds + 15 || Afk.ActionSeconds > 172800 ) return "Afk.ActionSeconds must be at least WarnSeconds + 15.";
		if ( Afk.Action is not ("away" or "kick" or "none") ) return "Afk.Action must be \"away\", \"kick\" or \"none\".";
		if ( Afk.MovementTolerance is < 0 or > 256 ) return "Afk.MovementTolerance must be 0 to 256.";
		if ( Afk.KickMinPlayers is < 0 or > 1000 ) return "Afk.KickMinPlayers must be 0 to 1000.";
		if ( Afk.KeepJobs is { } keep && (keep.Contains( "*" ) || !ValidJobs( keep )) ) return "Afk.KeepJobs must be job ids (no \"*\"; use ReturnToCitizen false instead).";

		var ids = new HashSet<string>( StringComparer.Ordinal );
		foreach ( var c in Challenges.List ?? [] )
		{
			if ( c is null || !DrnActivityMetrics.ValidId( c.Id ) || !ids.Add( "c/" + c.Id ) ) return $"Challenge id \"{c?.Id}\" is missing, invalid or repeated.";
			if ( !ValidTitle( c.Title ) ) return $"Challenge {c.Id}: Title must be 1 to 60 characters.";
			if ( c.Period is not ("daily" or "weekly") ) return $"Challenge {c.Id}: Period must be \"daily\" or \"weekly\".";
			if ( !DrnActivityMetrics.ValidId( c.Metric ) ) return $"Challenge {c.Id}: Metric is invalid.";
			if ( c.Goal is < 1 or > 100000 ) return $"Challenge {c.Id}: Goal must be 1 to 100000.";
			if ( c.Reward is < 0 or > 1000000 ) return $"Challenge {c.Id}: Reward must be 0 to 1000000.";
			if ( !ValidJobs( c.Jobs ) ) return $"Challenge {c.Id}: Jobs must be job ids, or [\"*\"] for everyone.";
		}
		if ( (Challenges.List?.Length ?? 0) > 64 ) return "At most 64 challenges.";

		foreach ( var e in Events.List ?? [] )
		{
			if ( e is null || !DrnActivityMetrics.ValidId( e.Id ) || !ids.Add( "e/" + e.Id ) ) return $"Event id \"{e?.Id}\" is missing, invalid or repeated.";
			if ( !ValidTitle( e.Title ) || (e.Description?.Length ?? 0) > 160 ) return $"Event {e.Id}: Title 1 to 60 characters, Description at most 160.";
			if ( e.EveryMinutes is < 10 or > 10080 || e.DurationMinutes < 1 || e.DurationMinutes >= e.EveryMinutes )
				return $"Event {e.Id}: EveryMinutes 10 to 10080 and DurationMinutes from 1 to less than EveryMinutes.";
			if ( e.OffsetMinutes < 0 || e.OffsetMinutes >= e.EveryMinutes ) return $"Event {e.Id}: OffsetMinutes must be 0 to EveryMinutes - 1.";
			if ( e.RegistrationMinutes < 0 || e.RegistrationMinutes > e.EveryMinutes - e.DurationMinutes )
				return $"Event {e.Id}: RegistrationMinutes must be 0 to EveryMinutes - DurationMinutes.";
			if ( e.MaxRegistrations is < 0 or > 2000 ) return $"Event {e.Id}: MaxRegistrations must be 0 (no limit) to 2000.";
			if ( e.AttendancePercent is < 1 or > 100 ) return $"Event {e.Id}: AttendancePercent must be 1 to 100.";
			if ( e.AttendanceReward is < 0 or > 1000000 ) return $"Event {e.Id}: AttendanceReward must be 0 to 1000000.";
			if ( e.AttendanceReward > 0 && e.RegistrationMinutes == 0 ) return $"Event {e.Id}: AttendanceReward needs RegistrationMinutes above 0.";
			if ( string.IsNullOrEmpty( e.Metric ) )
			{
				// Attendance only: no progress goal, so it needs registration and pays only for attendance.
				if ( e.RegistrationMinutes == 0 ) return $"Event {e.Id}: Metric is required unless the event takes registrations.";
				if ( e.Reward != 0 || e.TopPrizes is { Length: > 0 } || e.ChallengeBonusPercent != 100 )
					return $"Event {e.Id}: an event without Metric pays only AttendanceReward (no Reward, TopPrizes or ChallengeBonusPercent).";
			}
			else if ( !DrnActivityMetrics.ValidId( e.Metric ) || e.Goal is < 1 or > 100000 ) return $"Event {e.Id}: Metric is invalid or Goal is not 1 to 100000.";
			if ( e.Reward is < 0 or > 1000000 ) return $"Event {e.Id}: Reward must be 0 to 1000000.";
			if ( e.TopPrizes is { } top && (top.Length > 5 || top.Any( p => p is < 0 or > 1000000 )) ) return $"Event {e.Id}: TopPrizes at most 5 amounts, each 0 to 1000000.";
			if ( e.ChallengeBonusPercent is < 100 or > 500 ) return $"Event {e.Id}: ChallengeBonusPercent must be 100 to 500.";
			if ( !ValidJobs( e.Jobs ) ) return $"Event {e.Id}: Jobs must be job ids, or [\"*\"] for everyone.";
		}
		if ( (Events.List?.Length ?? 0) > 32 ) return "At most 32 events.";

		foreach ( var d in Draws.List ?? [] )
		{
			if ( d is null || !DrnActivityMetrics.ValidId( d.Id ) || !ids.Add( "d/" + d.Id ) ) return $"Draw id \"{d?.Id}\" is missing, invalid or repeated.";
			if ( !ValidTitle( d.Title ) ) return $"Draw {d.Id}: Title must be 1 to 60 characters.";
			if ( d.EveryMinutes is < 10 or > 10080 || d.OpenMinutes < 1 || d.OpenMinutes >= d.EveryMinutes )
				return $"Draw {d.Id}: EveryMinutes 10 to 10080 and OpenMinutes from 1 to less than EveryMinutes.";
			if ( d.OffsetMinutes < 0 || d.OffsetMinutes >= d.EveryMinutes ) return $"Draw {d.Id}: OffsetMinutes must be 0 to EveryMinutes - 1.";
			if ( d.Prize is < 1 or > 1000000 ) return $"Draw {d.Id}: Prize must be 1 to 1000000.";
			if ( d.Winners is < 1 or > 10 ) return $"Draw {d.Id}: Winners must be 1 to 10.";
			if ( d.MinEntrants < d.Winners || d.MinEntrants > 1000 ) return $"Draw {d.Id}: MinEntrants must be at least Winners.";
			if ( d.MinPlayMinutes is < 0 or > 1440 ) return $"Draw {d.Id}: MinPlayMinutes must be 0 to 1440.";
			if ( !ValidJobs( d.Jobs ) ) return $"Draw {d.Id}: Jobs must be job ids, or [\"*\"] for everyone.";
		}
		if ( (Draws.List?.Length ?? 0) > 16 ) return "At most 16 draws.";
		return null;
	}

	private static bool ValidTitle( string text ) => text is { Length: >= 1 and <= 60 } && text.Trim().Length > 0 && !text.Any( char.IsControl );

	private static bool ValidJobs( string[] jobs ) =>
		jobs is null || (jobs.Length <= 32 && jobs.All( j => j == "*" || (j is { Length: >= 1 and <= 64 } && j.All( c => char.IsAsciiLetterOrDigit( c ) || c is '.' or '_' or '-' ))));
}

public sealed class DrnEmoteRules
{
	public bool Enabled { get; set; } = true;
	/// <summary>Seconds between two emote requests.</summary>
	public float CooldownSeconds { get; set; } = 1.5f;
	/// <summary>A pose ends once the player has moved this far (units) from where it started.</summary>
	public float CancelDistance { get; set; } = 24;
	/// <summary>How long a facial expression lasts.</summary>
	public float FaceSeconds { get; set; } = 8;
	/// <summary>Emote ids players may use; null or missing means all.</summary>
	public string[] Allowed { get; set; }
}

public sealed class DrnAfkRules
{
	public bool Enabled { get; set; } = true;
	/// <summary>Seconds without moving or looking around before the player sees a warning.</summary>
	public int WarnSeconds { get; set; } = 600;
	/// <summary>Seconds without activity before <see cref="Action"/> happens.</summary>
	public int ActionSeconds { get; set; } = 900;
	/// <summary>"away" (marked away: shown on the scoreboard, no draw entries, no challenge or event progress), "kick" or "none" (warning only).</summary>
	public string Action { get; set; } = "away";
	/// <summary>Admins are marked away instead of kicked.</summary>
	public bool ExemptAdmins { get; set; } = true;
	/// <summary>Kick only while at least this many players are online; otherwise mark away. 0 = always.</summary>
	public int KickMinPlayers { get; set; } = 0;
	/// <summary>Movement (units) that does not count as activity.</summary>
	public float MovementTolerance { get; set; } = 8;
	/// <summary>
	/// When a player is marked away (or kept on the server instead of being kicked), they are returned to Citizen so
	/// their job seat is free for someone else. Server keeps the job only when the change can't be made; list jobs to keep in KeepJobs.
	/// </summary>
	public bool ReturnToCitizen { get; set; } = true;
	/// <summary>Job ids never released for being away (for example "drn.mayor"). Null or missing: none.</summary>
	public string[] KeepJobs { get; set; }
}

public sealed class DrnChallengeRules
{
	public bool Enabled { get; set; } = true;
	public DrnChallengeDefinition[] List { get; set; } = [];
}

public sealed class DrnChallengeDefinition
{
	public string Id { get; set; }
	public string Title { get; set; }
	/// <summary>Job ids that see this challenge. Empty or missing: every job except Citizen. ["*"]: everyone.</summary>
	public string[] Jobs { get; set; }
	/// <summary>"daily" (resets 00:00 UTC) or "weekly" (resets Monday 00:00 UTC).</summary>
	public string Period { get; set; } = "daily";
	public string Metric { get; set; }
	public int Goal { get; set; }
	public int Reward { get; set; }
}

public sealed class DrnEventRules
{
	public bool Enabled { get; set; } = true;
	public DrnEventDefinition[] List { get; set; } = [];
}

public sealed class DrnEventDefinition
{
	public string Id { get; set; }
	public string Title { get; set; }
	public string Description { get; set; } = "";
	/// <summary>Starts every this many minutes, counted from 00:00 UTC plus <see cref="OffsetMinutes"/>.</summary>
	public int EveryMinutes { get; set; } = 120;
	public int OffsetMinutes { get; set; }
	public int DurationMinutes { get; set; } = 20;
	public string[] Jobs { get; set; }
	public string Metric { get; set; }
	public int Goal { get; set; } = 1;
	/// <summary>Paid to everyone who reaches the goal during the event.</summary>
	public int Reward { get; set; }
	/// <summary>Extra prizes for the most progress when the event ends (first, second, ...), ties broken by who got there first.</summary>
	public int[] TopPrizes { get; set; }
	/// <summary>Challenge progress counts this much while the event runs (100 = normal, 200 = double).</summary>
	public int ChallengeBonusPercent { get; set; } = 100;
	/// <summary>
	/// Minutes before the start that registration opens; it stays open until the event ends, and a player may cancel
	/// until it starts. 0: no registration, everyone in <see cref="Jobs"/> takes part. Above 0: only registered players
	/// earn progress, rewards and places.
	/// </summary>
	public int RegistrationMinutes { get; set; }
	/// <summary>Most registrations per occurrence; 0 = no limit (the host caps at 2000).</summary>
	public int MaxRegistrations { get; set; }
	/// <summary>A registered player attended when online and not away for at least this share (percent) of the event.</summary>
	public int AttendancePercent { get; set; } = 50;
	/// <summary>Paid to every registered player who attended, when the event ends.</summary>
	public int AttendanceReward { get; set; }
	internal bool Registration => RegistrationMinutes > 0;
	internal bool HasGoal => !string.IsNullOrEmpty( Metric );
}

public sealed class DrnDrawRules
{
	public bool Enabled { get; set; } = true;
	public DrnDrawDefinition[] List { get; set; } = [];
}

public sealed class DrnDrawDefinition
{
	public string Id { get; set; }
	public string Title { get; set; }
	/// <summary>Opens every this many minutes, counted from 00:00 UTC plus <see cref="OffsetMinutes"/>.</summary>
	public int EveryMinutes { get; set; } = 60;
	public int OffsetMinutes { get; set; }
	/// <summary>Minutes entries stay open; the winners are drawn when it closes.</summary>
	public int OpenMinutes { get; set; } = 10;
	/// <summary>Paid to each winner.</summary>
	public int Prize { get; set; } = 500;
	public int Winners { get; set; } = 1;
	/// <summary>Fewer entrants than this when it closes: nobody wins and nothing is paid.</summary>
	public int MinEntrants { get; set; } = 2;
	/// <summary>Active (not away) minutes this visit before a player may enter.</summary>
	public int MinPlayMinutes { get; set; } = 10;
	public string[] Jobs { get; set; }
}

/// <summary>Progress counters. Built in: job minutes (measured by the host) and courier deliveries; other modules report theirs through <see cref="DrnActivitiesHost.Record(Sandbox.Connection, string, int)"/>.</summary>
public static class DrnActivityMetrics
{
	/// <summary>Active (not away) minutes in a job other than Citizen, or in the challenge's own jobs.</summary>
	public const string JobMinutes = "job_minutes";
	/// <summary>A completed courier delivery (observed from Rp.Server deliveries).</summary>
	public const string Delivery = "delivery";
	/// <summary>Suggested ids for other modules: a staffed sale, a paid service, a fare, a repair, a treatment, a revive, an arrest.</summary>
	public const string Sale = "sale", Service = "service", Fare = "fare", Repair = "repair", Treatment = "treatment", Revive = "revive", Arrest = "arrest";

	private static readonly Regex id = new( "^[a-z0-9][a-z0-9_.-]{0,31}$", RegexOptions.CultureInvariant );

	public static bool ValidId( string value ) => value is not null && id.IsMatch( value );

	/// <summary>Plain English for a metric, for progress lines ("3/5 deliveries").</summary>
	public static string Unit( string metric, int amount ) => metric switch
	{
		JobMinutes => amount == 1 ? "minute worked" : "minutes worked",
		Delivery => amount == 1 ? "delivery" : "deliveries",
		Sale => amount == 1 ? "sale" : "sales",
		Service => amount == 1 ? "service" : "services",
		Fare => amount == 1 ? "fare" : "fares",
		Repair => amount == 1 ? "repair" : "repairs",
		Treatment => amount == 1 ? "treatment" : "treatments",
		Revive => amount == 1 ? "revive" : "revives",
		Arrest => amount == 1 ? "arrest" : "arrests",
		_ => metric.Replace( '_', ' ' )
	};

	/// <summary>True when <paramref name="job"/> may take part in something limited to <paramref name="jobs"/>.</summary>
	public static bool JobMatches( string[] jobs, string job )
	{
		if ( jobs is { Length: > 0 } ) return jobs.Contains( "*" ) || (!string.IsNullOrEmpty( job ) && jobs.Contains( job ));
		return !string.IsNullOrEmpty( job ) && job != "drn.citizen";
	}
}
