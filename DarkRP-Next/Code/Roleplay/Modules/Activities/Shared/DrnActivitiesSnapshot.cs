using System.Text.Json;

namespace DarkRPNext;

// The owner-only state the host sends each player (DrnActivitiesHost.ReceiveSnapshot). Times are UTC Unix seconds
// on the host's clock; DrnActivities turns them into local countdowns with the host time sent alongside.

/// <summary>One player's view of every active Activities feature. Sections whose feature is off are null or empty.</summary>
public sealed class DrnActivitiesSnapshot
{
	public long ServerUnix { get; set; }
	public bool EmotesOn { get; set; }
	public bool AfkOn { get; set; }
	public bool EventsOn { get; set; }
	public bool DrawsOn { get; set; }
	public bool ChallengesOn { get; set; }
	public string[] Emotes { get; set; } = [];
	public bool Away { get; set; }
	/// <summary>Unix time the AFK action happens if the player stays idle; 0 when no warning is showing.</summary>
	public long AfkActionAt { get; set; }
	/// <summary>What happens then: "away" or "kick". Empty for a warning-only server.</summary>
	public string AfkAction { get; set; } = "";
	public DrnEventView Event { get; set; }
	public DrnEventView NextEvent { get; set; }
	public DrnDrawView Draw { get; set; }
	public DrnDrawView NextDraw { get; set; }
	public DrnChallengeView[] Challenges { get; set; } = [];

	private static readonly JsonSerializerOptions options = new() { MaxDepth = 8 };

	internal string Encode() => JsonSerializer.Serialize( this, options );

	internal static DrnActivitiesSnapshot Decode( string json )
	{
		if ( string.IsNullOrEmpty( json ) || json.Length > 32768 ) return null;
		try { return JsonSerializer.Deserialize<DrnActivitiesSnapshot>( json, options ); }
		catch ( JsonException ) { return null; }
	}
}

public sealed class DrnEventView
{
	public string Id { get; set; } = "";
	public string Title { get; set; } = "";
	public string Description { get; set; } = "";
	public long StartsAt { get; set; }
	public long EndsAt { get; set; }
	public string Metric { get; set; } = "";
	public int Goal { get; set; }
	public int Progress { get; set; }
	public int Reward { get; set; }
	public bool Done { get; set; }
	/// <summary>False when the player's job cannot take part.</summary>
	public bool Eligible { get; set; }
	public int ChallengeBonusPercent { get; set; } = 100;
	public int[] TopPrizes { get; set; } = [];
	/// <summary>False for an attendance-only event (no Metric, Goal or Progress).</summary>
	public bool HasGoal { get; set; } = true;
	/// <summary>True when the event takes registrations; the fields below apply only then.</summary>
	public bool Registration { get; set; }
	public long RegistrationOpensAt { get; set; }
	public bool Registered { get; set; }
	public bool CanRegister { get; set; }
	/// <summary>True while the player is registered and the event hasn't started.</summary>
	public bool CanCancel { get; set; }
	/// <summary>Why the player can't register right now (English); empty when they can or already have.</summary>
	public string Refusal { get; set; } = "";
	public int Registrations { get; set; }
	public int MaxRegistrations { get; set; }
	/// <summary>Seconds the player has been present so far, and the seconds needed to count as attended.</summary>
	public int AttendedSeconds { get; set; }
	public int AttendanceSeconds { get; set; }
	public bool Attended { get; set; }
	public int AttendanceReward { get; set; }
}

public sealed class DrnDrawView
{
	public string Id { get; set; } = "";
	public string Title { get; set; } = "";
	public long OpensAt { get; set; }
	public long ClosesAt { get; set; }
	public int Prize { get; set; }
	public int Winners { get; set; }
	public int Entrants { get; set; }
	public int MinEntrants { get; set; }
	public bool Entered { get; set; }
	public bool CanEnter { get; set; }
	/// <summary>Why the player can't enter right now (English), empty when they can or already have.</summary>
	public string Refusal { get; set; } = "";
}

public sealed class DrnChallengeView
{
	public string Id { get; set; } = "";
	public string Title { get; set; } = "";
	public string Period { get; set; } = "";
	public string Metric { get; set; } = "";
	public int Goal { get; set; }
	public int Progress { get; set; }
	public int Reward { get; set; }
	public bool Done { get; set; }
	/// <summary>Done and the reward is in the bank (or there was no reward).</summary>
	public bool Paid { get; set; }
	public long ResetsAt { get; set; }
}
