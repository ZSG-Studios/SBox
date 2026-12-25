using System;
using System.Text.Json.Serialization;

namespace DarkRPNext;

/// <summary>What kind of activity a log entry records (Docs/Logging.md). The number is stored in the log files.</summary>
public enum DrnLogCategory
{
	Session = 0,
	Chat = 1,
	/// <summary>Private messages, letters and asides. Read only with <see cref="DrnStaffCapability.LogMessages"/>.</summary>
	Message = 2,
	Combat = 3,
	Police = 4,
	Building = 5,
	Property = 6,
	Money = 7,
	Job = 8,
	Command = 9,
	Suspicious = 10,
	Staff = 11
}

/// <summary>One log line. Accounts are SteamID64 text, empty when there is none.</summary>
public sealed record DrnLogEntry
{
	/// <summary>UTC time, Unix milliseconds.</summary>
	[JsonPropertyName( "t" )] public long Time { get; init; }
	[JsonPropertyName( "c" )] public DrnLogCategory Category { get; init; }
	[JsonPropertyName( "a" )] public string Action { get; init; } = "";
	[JsonPropertyName( "u" )] public string Actor { get; init; } = "";
	[JsonPropertyName( "un" )] public string ActorName { get; init; } = "";
	[JsonPropertyName( "v" )] public string Target { get; init; } = "";
	[JsonPropertyName( "vn" )] public string TargetName { get; init; } = "";
	/// <summary>World position "x y z", empty when unknown.</summary>
	[JsonPropertyName( "p" )] public string Position { get; init; } = "";
	[JsonPropertyName( "d" )] public string Detail { get; init; } = "";
	/// <summary>Job, health, armour and weapon of each side when it happened; absent when not known.</summary>
	[JsonPropertyName( "x" ), JsonIgnore( Condition = JsonIgnoreCondition.WhenWritingNull )] public string ActorState { get; init; }
	[JsonPropertyName( "y" ), JsonIgnore( Condition = JsonIgnoreCondition.WhenWritingNull )] public string TargetState { get; init; }
}

/// <summary>A search. <see cref="Player"/> is a SteamID64 or part of a name; 0 categories or times mean no limit.</summary>
public sealed record DrnLogQuery
{
	public const int PageSize = 40;

	public string Player { get; init; } = "";
	/// <summary>A second player: only entries between the two.</summary>
	public string With { get; init; } = "";
	/// <summary>Bit (1 &lt;&lt; category) for each category wanted.</summary>
	public int Categories { get; init; }
	/// <summary>Unix seconds, inclusive.</summary>
	public long From { get; init; }
	public long To { get; init; }
	public string Text { get; init; } = "";
	public int Page { get; init; }
}

/// <summary>Newest first. <see cref="Truncated"/>: the scan limit was reached before the oldest file.</summary>
public sealed record DrnLogPage( DrnLogEntry[] Rows, int Page, bool More, bool Truncated, bool MessagesHidden );


/// <summary>What a reader may see beyond <see cref="DrnStaffCapability.Logs"/>.</summary>
[Flags]
public enum DrnLogSight
{
	None = 0,
	/// <summary>Private messages and ballots.</summary>
	Messages = 1,
	/// <summary>Staff entries, which repeat the staff audit: needs <c>drn.audit.read</c>.</summary>
	Staff = 2,
	/// <summary>Player reports and their handling: needs <c>drn.reports.read</c>.</summary>
	Reports = 4,
	All = Messages | Staff | Reports
}

/// <summary>What is private, and what a chat line is.</summary>
public static class DrnLogRules
{
	/// <summary>A ballot: kept from readers without <see cref="DrnStaffCapability.LogMessages"/>, like a private message.</summary>
	public const string VoteAction = "vote cast";

	public static bool Private( DrnLogEntry e ) => e.Category == DrnLogCategory.Message || e.Action == VoteAction;

	public static bool Visible( DrnLogEntry e, DrnLogSight sight ) =>
		((sight & DrnLogSight.Messages) != 0 || !Private( e ))
		&& ((sight & DrnLogSight.Staff) != 0 || e.Category != DrnLogCategory.Staff)
		&& ((sight & DrnLogSight.Reports) != 0 || !e.Action.StartsWith( "report ", StringComparison.Ordinal ));

	/// <summary>Category and action of a line typed in chat. A mistyped private command counts as private too.</summary>
	public static (DrnLogCategory Category, string Action) Chat( string text )
	{
		if ( !text.StartsWith( '/' ) )
			return (DrnLogCategory.Chat, text.StartsWith( "* ", StringComparison.Ordinal ) ? "action" : "local");
		foreach ( var secret in new[] { "/aside", "/pm", "/msg" } )
			if ( text.StartsWith( secret, StringComparison.OrdinalIgnoreCase ) ) return (DrnLogCategory.Message, secret[1..]);
		var command = text.Split( ' ', 2 )[0].ToLowerInvariant();
		return (DrnLogCategory.Chat, command switch { "/p" => "party", "/b" or "/biz" => "business", _ => command[1..] });
	}
}
