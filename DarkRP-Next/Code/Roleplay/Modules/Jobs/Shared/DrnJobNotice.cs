namespace DarkRPNext;

/// <summary>What a job notice reports (U4-03, Server APIs). Sent only by the host; see GameManager.JobNotice.cs.</summary>
public enum DrnJobNoticeKind : byte
{
	/// <summary>The host returned you to Citizen with a reason (demotion vote, staff ruling).</summary>
	Demoted,
	/// <summary>You lost your job without a demotion (away too long, the job was turned off).</summary>
	LeftJob,
	/// <summary>The approved agenda of your current job changed; <c>Text</c> is the new agenda.</summary>
	AgendaChanged,
	/// <summary>A job or city alert meant as a banner.</summary>
	Alert,
}

/// <summary>
/// One host notice for the HUD. <c>JobId</c> is the job it is about (the job you lost, the job whose agenda changed,
/// the job an alert targets), or empty for a city-wide alert. Title is at most 64 characters, Text at most 240.
/// </summary>
public readonly record struct DrnJobNotice( DrnJobNoticeKind Kind, string Title, string Text, string JobId )
{
	public const int TitleMax = 64;
	public const int TextMax = 240;
	public const int AgendaMax = 160;
	public const int JobIdMax = 64;
}
