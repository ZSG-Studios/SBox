using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace DarkRPNext;

// Communication: private messages, letters, channels (party, business, job), bulletin boards and event messages.
// Shared wire types and rules. The host checks everything (DrnCommsHost); clients read DrnComms. Docs/Communication.md.

/// <summary>One request a client can make. Append only: the byte goes over the wire.</summary>
public enum DrnCommsAction : byte
{
	State,
	/// <summary>Private message: player, body.</summary>
	Send,
	/// <summary>Mark one entry read (text = entry id), or every entry with an empty id.</summary>
	Read,
	/// <summary>Delete one entry (text = entry id).</summary>
	Delete,
	Block,
	Unblock,
	Mute,
	Unmute,
	/// <summary>Say on a channel: value = DrnChannel, text = business id for Business, body.</summary>
	Channel,
	/// <summary>Post a letter at a mailbox: player, subject, body, object = the mailbox.</summary>
	LetterPost,
	/// <summary>Collect every delivered letter at a mailbox: object = the mailbox.</summary>
	LetterCollect,
	/// <summary>Hand a letter to a player standing next to you: player, subject, body.</summary>
	LetterHand,
	/// <summary>Open a bulletin board: object = the board.</summary>
	BoardOpen,
	/// <summary>Pin a notice: object = the board, subject = title, body.</summary>
	BoardPost,
	/// <summary>Take a notice down (author or staff): object = the board, text = post id.</summary>
	BoardRemove,
	/// <summary>Delete every read entry.</summary>
	ClearRead,
}

/// <summary>Why a request was refused. None = done. Append only.</summary>
public enum DrnCommsRefusal : byte
{
	None,
	Unavailable,
	Disabled,
	Busy,
	Self,
	PlayerOffline,
	/// <summary>The recipient does not take messages from the sender. The sender is not told who blocked whom beyond this.</summary>
	Blocked,
	Empty,
	TooLong,
	NotFound,
	NotNear,
	NoChannel,
	BoardFull,
	PostLimit,
	NotAllowed,
	ListFull,
	Unknown,
	StaffMuted,
}

public enum DrnMailKind : byte { Message, Letter, Event }

public enum DrnChannel : byte { Party, Business, Job }

/// <summary>One saved entry in a player's mail: a private message (either direction), a letter or an event message.</summary>
public sealed record DrnMailEntry
{
	public string Id { get; init; } = "";
	public DrnMailKind Kind { get; init; }
	/// <summary>The other player (0 for events).</summary>
	public long Other { get; init; }
	public string OtherName { get; init; } = "";
	/// <summary>True when the owner sent it.</summary>
	public bool Outgoing { get; init; }
	public string Subject { get; init; } = "";
	public string Body { get; init; } = "";
	public long Unix { get; init; }
	public bool Read { get; init; }
	/// <summary>Letters only: when it reaches the mailbox (UTC Unix). Incoming letters stay hidden until delivered and collected.</summary>
	public long DeliverAt { get; init; }
	/// <summary>Letters only: picked up at a mailbox or handed over.</summary>
	public bool Collected { get; init; }
	/// <summary>Event messages: a short icon name.</summary>
	public string Icon { get; init; } = "";
}

public sealed record DrnCommsPerson( long Account, string Name );

public sealed record DrnChannelChoice( DrnChannel Channel, string Id, string Name );

public sealed record DrnChannelLine( DrnChannel Channel, string Id, long From, string FromName, string Text, long Unix );

/// <summary>What the host tells one player about their own mail. Owner-only.</summary>
public sealed class DrnCommsState
{
	public bool Enabled { get; set; }
	public bool MessagesOn { get; set; }
	public bool LettersOn { get; set; }
	public bool ChannelsOn { get; set; }
	public bool BoardsOn { get; set; }
	public int MaxBody { get; set; } = DrnCommsRules.DefaultMaxBody;
	public int MaxSubject { get; set; } = DrnCommsRules.DefaultMaxSubject;
	public int LetterMinutes { get; set; }
	/// <summary>Messages, delivered-and-collected letters, sent letters and events, newest first.</summary>
	public List<DrnMailEntry> Mail { get; set; } = new();
	/// <summary>Letters delivered to a mailbox and waiting to be collected.</summary>
	public int LettersWaiting { get; set; }
	public List<DrnCommsPerson> Blocked { get; set; } = new();
	public List<DrnCommsPerson> Muted { get; set; } = new();
	/// <summary>Online players the owner can write to (never the owner).</summary>
	public List<DrnCommsPerson> Players { get; set; } = new();
	public List<DrnChannelChoice> Channels { get; set; } = new();

	internal static readonly JsonSerializerOptions Options = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault, MaxDepth = 16 };

	public string Encode() => JsonSerializer.Serialize( this, Options );

	public static DrnCommsState Decode( string json )
	{
		try { return string.IsNullOrEmpty( json ) || json.Length > 400_000 ? null : JsonSerializer.Deserialize<DrnCommsState>( json, Options ); }
		catch ( Exception ) { return null; }
	}

	/// <summary>Unread incoming messages, collected letters and events.</summary>
	[JsonIgnore] public int Unread => Mail.Count( m => !m.Outgoing && !m.Read );
}

public sealed record DrnBoardPost( string Id, long Author, string AuthorName, string Title, string Body, long Posted, long Expires );

/// <summary>One board as shown to one player.</summary>
public sealed class DrnBoardView
{
	public Guid Board { get; set; }
	public string Label { get; set; } = "";
	public List<DrnBoardPost> Posts { get; set; } = new();
	/// <summary>Notices the viewer may still pin here.</summary>
	public int PostsLeft { get; set; }
	public bool Staff { get; set; }
	public long Viewer { get; set; }

	public string Encode() => JsonSerializer.Serialize( this, DrnCommsState.Options );

	public static DrnBoardView Decode( string json )
	{
		try { return string.IsNullOrEmpty( json ) || json.Length > 200_000 ? null : JsonSerializer.Deserialize<DrnBoardView>( json, DrnCommsState.Options ); }
		catch ( Exception ) { return null; }
	}
}

/// <summary>Server-owner rules: <c>darkrp/communication.json</c>. See Docs/Configuration/Communication.md.</summary>
public sealed class DrnCommsRules
{
	public const int DefaultMaxBody = 500;
	public const int DefaultMaxSubject = 60;

	public bool Enabled { get; set; } = true;
	public bool Messages { get; set; } = true;
	public bool Letters { get; set; } = true;
	public bool Channels { get; set; } = true;
	public bool Boards { get; set; } = true;
	public bool Events { get; set; } = true;
	/// <summary>Shortest gap between two requests from one player, in ms.</summary>
	public int RequestIntervalMs { get; set; } = 250;
	/// <summary>Shortest gap between two sent messages, channel lines, letters or notices from one player, in ms.</summary>
	public int SendIntervalMs { get; set; } = 1500;
	/// <summary>Most sends per player per minute (all kinds together).</summary>
	public int SendsPerMinute { get; set; } = 20;
	public int MaxBody { get; set; } = DefaultMaxBody;
	public int MaxSubject { get; set; } = DefaultMaxSubject;
	/// <summary>Saved entries per player; the oldest read ones go first, then the oldest.</summary>
	public int MaxMail { get; set; } = 200;
	/// <summary>Entries older than this many days are deleted (0 keeps them).</summary>
	public int KeepDays { get; set; } = 30;
	public int MaxBlocked { get; set; } = 100;
	/// <summary>Minutes a posted letter takes to reach the recipient's mailbox.</summary>
	public int LetterMinutes { get; set; } = 2;
	/// <summary>Letters one player may have in transit at once.</summary>
	public int LettersInTransit { get; set; } = 5;
	/// <summary>World units from a mailbox to post or collect, from a board to read or pin, and between players to hand a letter.</summary>
	public int UseRange { get; set; } = 160;
	/// <summary>Notices per board.</summary>
	public int BoardPosts { get; set; } = 24;
	/// <summary>Notices one player may have on one board.</summary>
	public int BoardPostsPerPlayer { get; set; } = 2;
	/// <summary>Hours a notice stays up.</summary>
	public int BoardHours { get; set; } = 48;
	/// <summary>Seconds the "just spoke" text indicator lasts.</summary>
	public int SpeechPulseSeconds { get; set; } = 4;
	/// <summary>Channel lines kept per channel for players who open the page later (memory only).</summary>
	public int ChannelHistory { get; set; } = 40;
	/// <summary>Proximity voice: world units a voice carries (fades out to nothing there). 0 keeps Sandbox's map-wide voice.</summary>
	public int VoiceRange { get; set; } = 1000;
	public List<DrnCommsSiteList> Sites { get; set; } = new();

	public static DrnCommsRules Defaults => new();

	private static readonly string[] rootFields = ["Enabled", "Messages", "Letters", "Channels", "Boards", "Events", "RequestIntervalMs",
		"SendIntervalMs", "SendsPerMinute", "MaxBody", "MaxSubject", "MaxMail", "KeepDays", "MaxBlocked", "LetterMinutes", "LettersInTransit",
		"UseRange", "BoardPosts", "BoardPostsPerPlayer", "BoardHours", "SpeechPulseSeconds", "ChannelHistory", "VoiceRange", "Sites"];
	private static readonly string[] listFields = ["Map", "Mailboxes", "Boards"];
	private static readonly string[] siteFields = ["Id", "Label", "Position", "Yaw", "Model"];

	private static readonly JsonSerializerOptions parseOptions = new()
	{
		ReadCommentHandling = JsonCommentHandling.Skip,
		AllowTrailingCommas = true,
		MaxDepth = 16,
	};

	/// <summary>
	/// Parse <c>darkrp/communication.json</c>. Every field is optional; unknown or repeated fields are refused so a typo
	/// never silently does nothing. Throws <see cref="JsonException"/> with a plain-English reason. Call <see cref="Validate"/> after.
	/// </summary>
	public static DrnCommsRules Parse( string json )
	{
		using ( var document = JsonDocument.Parse( json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true, MaxDepth = 16 } ) )
		{
			var root = document.RootElement;
			Known( root, "", rootFields );
			if ( root.TryGetProperty( "Sites", out var sites ) && sites.ValueKind != JsonValueKind.Null )
			{
				if ( sites.ValueKind != JsonValueKind.Array ) throw new JsonException( "Sites must be a list." );
				var i = 0;
				foreach ( var list in sites.EnumerateArray() )
				{
					Known( list, $"Sites[{i}].", listFields );
					foreach ( var name in new[] { "Mailboxes", "Boards" } )
						if ( list.TryGetProperty( name, out var items ) && items.ValueKind != JsonValueKind.Null )
						{
							if ( items.ValueKind != JsonValueKind.Array ) throw new JsonException( $"Sites[{i}].{name} must be a list." );
							var j = 0;
							foreach ( var item in items.EnumerateArray() ) Known( item, $"Sites[{i}].{name}[{j++}].", siteFields );
						}
					i++;
				}
			}
		}
		return JsonSerializer.Deserialize<DrnCommsRules>( json, parseOptions ) ?? throw new JsonException( "Expected an object." );
	}

	private static void Known( JsonElement element, string where, string[] fields )
	{
		if ( element.ValueKind != JsonValueKind.Object ) throw new JsonException( $"{(where.Length == 0 ? "The file" : where.TrimEnd( '.' ))} must be an object." );
		var seen = new HashSet<string>( StringComparer.Ordinal );
		foreach ( var field in element.EnumerateObject() )
		{
			if ( !fields.Contains( field.Name ) ) throw new JsonException( $"Unknown field {where}{field.Name}." );
			if ( !seen.Add( field.Name ) ) throw new JsonException( $"Repeated field {where}{field.Name}." );
		}
	}

	/// <summary>Null when usable, else a plain-English reason.</summary>
	public string Validate()
	{
		static bool In( int v, int lo, int hi ) => v >= lo && v <= hi;
		if ( !In( RequestIntervalMs, 0, 10_000 ) ) return "RequestIntervalMs must be 0–10000.";
		if ( !In( SendIntervalMs, 0, 60_000 ) ) return "SendIntervalMs must be 0–60000.";
		if ( !In( SendsPerMinute, 1, 600 ) ) return "SendsPerMinute must be 1–600.";
		if ( !In( MaxBody, 20, 2000 ) ) return "MaxBody must be 20–2000.";
		if ( !In( MaxSubject, 10, 120 ) ) return "MaxSubject must be 10–120.";
		if ( !In( MaxMail, 10, 2000 ) ) return "MaxMail must be 10–2000.";
		if ( !In( KeepDays, 0, 3650 ) ) return "KeepDays must be 0–3650.";
		if ( !In( MaxBlocked, 1, 1000 ) ) return "MaxBlocked must be 1–1000.";
		if ( !In( LetterMinutes, 0, 1440 ) ) return "LetterMinutes must be 0–1440.";
		if ( !In( LettersInTransit, 1, 100 ) ) return "LettersInTransit must be 1–100.";
		if ( !In( UseRange, 50, 1000 ) ) return "UseRange must be 50–1000.";
		if ( !In( BoardPosts, 1, 200 ) ) return "BoardPosts must be 1–200.";
		if ( !In( BoardPostsPerPlayer, 1, 50 ) ) return "BoardPostsPerPlayer must be 1–50.";
		if ( !In( BoardHours, 1, 24 * 90 ) ) return "BoardHours must be 1–2160.";
		if ( !In( SpeechPulseSeconds, 0, 30 ) ) return "SpeechPulseSeconds must be 0–30.";
		if ( !In( ChannelHistory, 0, 200 ) ) return "ChannelHistory must be 0–200.";
		if ( VoiceRange != 0 && !In( VoiceRange, 200, 20_000 ) ) return "VoiceRange must be 0 (map-wide) or 200–20000.";
		if ( Sites is null ) return "Sites must be a list.";
		var boardIds = new HashSet<string>( StringComparer.Ordinal );
		for ( var i = 0; i < Sites.Count; i++ )
		{
			var list = Sites[i];
			if ( list is null || string.IsNullOrWhiteSpace( list.Map ) ) return $"Sites[{i}].Map is required (a map ident, or * for every map).";
			if ( (list.Mailboxes?.Count ?? 0) + (list.Boards?.Count ?? 0) > 64 ) return $"Sites[{i}] has more than 64 objects.";
			foreach ( var site in (list.Mailboxes ?? new()).Concat( list.Boards ?? new() ) )
				if ( site is null || site.Position is not { Length: 3 } p || p.Any( v => !double.IsFinite( v ) || Math.Abs( v ) > 1e6 ) || !double.IsFinite( site.Yaw ) )
					return $"Sites[{i}]: every object needs Position [x, y, z] and a Yaw.";
			foreach ( var board in list.Boards ?? new() )
				if ( !DrnCommsText.ValidBoardId( board.Id ) || !boardIds.Add( $"{list.Map}/{board.Id}" ) )
					return $"Sites[{i}]: every board needs a unique Id (a–z, 0–9, - or _, up to 32).";
		}
		return null;
	}
}

/// <summary>Why a ranged chat command does nothing on this server, so the sender is told instead of seeing silence.</summary>
internal static class DrnChatRanges
{
	/// <summary>The message for a command whose range the server owner left at zero; null when it works.</summary>
	internal static string Off( bool whisper, int whisperRange, bool yell, int yellRange ) =>
		whisper && whisperRange <= 0 ? "Whispers are off on this server."
		: yell && yellRange <= 0 ? "Yelling is off on this server." : null;
}

/// <summary>Where a map's built-in mailboxes and boards come from. The module that knows the map registers itself here,
/// so Communication never names it.</summary>
internal static class DrnCommsBuiltInSites
{
	internal static Func<string, DrnCommsSiteList> Source;

	internal static DrnCommsSiteList For( string map ) => Source?.Invoke( map );
}

public sealed class DrnCommsSiteList
{
	public string Map { get; set; } = "*";
	public List<DrnCommsSite> Mailboxes { get; set; } = new();
	public List<DrnCommsSite> Boards { get; set; } = new();
}

public sealed class DrnCommsSite
{
	/// <summary>Boards only: the stable id its notices are saved under.</summary>
	public string Id { get; set; } = "";
	public string Label { get; set; } = "";
	public double[] Position { get; set; }
	public double Yaw { get; set; }
	/// <summary>Optional model path; the default model otherwise.</summary>
	public string Model { get; set; } = "";
}

public static class DrnCommsText
{
	/// <summary>Short English reason for a refusal.</summary>
	public static string Reason( DrnCommsRefusal refusal ) => refusal switch
	{
		DrnCommsRefusal.None => "Done.",
		DrnCommsRefusal.Disabled => "This is turned off on this server.",
		DrnCommsRefusal.Busy => "Slow down a little and try again.",
		DrnCommsRefusal.Self => "You can't do that to yourself.",
		DrnCommsRefusal.PlayerOffline => "That player isn't in the city right now.",
		DrnCommsRefusal.Blocked => "That player isn't taking your messages.",
		DrnCommsRefusal.Empty => "Write something first.",
		DrnCommsRefusal.TooLong => "That's too long.",
		DrnCommsRefusal.NotFound => "It's no longer there.",
		DrnCommsRefusal.NotNear => "Move closer and try again.",
		DrnCommsRefusal.NoChannel => "You're not in that group.",
		DrnCommsRefusal.BoardFull => "This board is full. Try another board or come back later.",
		DrnCommsRefusal.PostLimit => "You already have the most notices allowed here, or letters on their way.",
		DrnCommsRefusal.NotAllowed => "You can't do that.",
		DrnCommsRefusal.ListFull => "Your list is full.",
		DrnCommsRefusal.Unknown => "Unknown player.",
		DrnCommsRefusal.StaffMuted => "You're muted by staff.",
		_ => "Not available right now. Try again soon.",
	};

	/// <summary>Trim, drop control characters except new lines, collapse runs of blank lines. Null when nothing is left.</summary>
	public static string Clean( string text, bool multiline )
	{
		if ( string.IsNullOrEmpty( text ) ) return null;
		var chars = new System.Text.StringBuilder( text.Length );
		foreach ( var c in text.Replace( "\r\n", "\n" ) )
		{
			if ( c == '\n' ) { if ( multiline ) chars.Append( c ); else chars.Append( ' ' ); continue; }
			if ( char.IsControl( c ) || c is '\u200B' or '\u200E' or '\u200F' or '\u202A' or '\u202B' or '\u202C' or '\u202D' or '\u202E' or '\u2066' or '\u2067' or '\u2068' or '\u2069' ) continue;
			chars.Append( c );
		}
		var result = chars.ToString();
		while ( result.Contains( "\n\n\n" ) ) result = result.Replace( "\n\n\n", "\n\n" );
		result = result.Trim();
		return result.Length == 0 ? null : result;
	}

	public static bool ValidBoardId( string id ) =>
		!string.IsNullOrEmpty( id ) && id.Length <= 32 && id.All( c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-' or '_' );

	public static string ChannelName( DrnChannel channel ) => channel switch
	{
		DrnChannel.Party => "Party",
		DrnChannel.Business => "Business",
		_ => "Job",
	};
}
