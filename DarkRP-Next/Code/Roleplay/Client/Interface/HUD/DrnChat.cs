using System;
using System.Collections.Generic;
using System.Linq;

namespace DarkRPNext.Client;

/// <summary>One line in the chat box. <see cref="Tag"/> is the channel chip ("" for nearby talk); <see cref="Name"/> is empty
/// for system lines and actions.</summary>
public sealed record DrnChatLine( long Id, string Tag, string Name, string Text, bool System, double At );

/// <summary>A place the chat box can send to: <see cref="Prefix"/> is the command the server already routes.</summary>
public sealed record DrnChatTarget( string Id, string Label, string Prefix );

/// <summary>What the DarkRP Next chat box shows and remembers: received lines, sent lines and the chosen channel.</summary>
public static class DrnChat
{
	public const int Kept = 100, SentKept = 20, ShownClosed = 6, ShownOpen = 60;
	public const double FadeSeconds = 12;

	public static readonly DrnChatTarget Nearby = new( "say", "Say", "" );
	public static readonly DrnChatTarget Whisper = new( "whisper", "Whisper", "/whisper " );
	public static readonly DrnChatTarget Yell = new( "yell", "Yell", "/yell " );
	public static readonly DrnChatTarget Team = new( "team", "Team", "/team " );
	public static readonly DrnChatTarget Party = new( "party", "Party", "/p " );
	public static readonly DrnChatTarget Business = new( "business", "Business", "/b " );

	private static readonly List<DrnChatLine> lines = new();
	private static readonly List<string> sent = new();
	private static long next;
	private static int recall = -1;

	public static IReadOnlyList<DrnChatLine> Lines => lines;
	public static int Revision { get; private set; }
	public static string Target { get; set; } = "say";

	/// <summary>The channels on offer: party and business only while the player is in one.</summary>
	public static List<DrnChatTarget> Targets( bool party, bool business )
	{
		var list = new List<DrnChatTarget> { Nearby, Whisper, Yell, Team };
		if ( party ) list.Add( Party );
		if ( business ) list.Add( Business );
		return list;
	}

	/// <summary>The chosen channel, or Say when it is no longer on offer.</summary>
	public static DrnChatTarget Chosen( IReadOnlyList<DrnChatTarget> targets ) =>
		targets.FirstOrDefault( t => t.Id == Target ) ?? Nearby;

	public static void Cycle( IReadOnlyList<DrnChatTarget> targets )
	{
		var at = 0;
		while ( at < targets.Count && targets[at] != Chosen( targets ) ) at++;
		Target = targets[(at + 1) % targets.Count].Id;
		Revision++;
	}

	/// <summary>What to send: the text on the chosen channel. A typed command keeps its own channel.</summary>
	public static string Compose( DrnChatTarget target, string text )
	{
		text = text?.Trim() ?? "";
		if ( text.Length == 0 ) return "";
		return text.StartsWith( '/' ) ? text : target.Prefix + text;
	}

	/// <summary>A received chat message: the server leaves the channel command in front of the words.</summary>
	public static DrnChatLine Said( string name, string message, double now )
	{
		var text = message?.Trim() ?? "";
		foreach ( var (command, tag) in new[] { ("/whisper ", "Whisper"), ("/yell ", "Yell"), ("/team ", "Team"), ("/aside ", "Aside"), ("/do ", "Scene") } )
			if ( text.StartsWith( command, StringComparison.Ordinal ) )
				return Add( tag, name, text[command.Length..].Trim(), false, now );
		if ( text.Length > 4 && text.StartsWith( "* ", StringComparison.Ordinal ) && text.EndsWith( " *", StringComparison.Ordinal ) )
			return Add( "Action", "", $"{name} {text[2..^2]}", false, now );
		return Add( "", name, text, false, now );
	}

	public static DrnChatLine Add( string tag, string name, string text, bool system, double now )
	{
		if ( string.IsNullOrWhiteSpace( text ) ) return null;
		var line = new DrnChatLine( ++next, tag ?? "", name ?? "", text.Trim().ReplaceLineEndings( " " ), system, now );
		lines.Add( line );
		if ( lines.Count > Kept ) lines.RemoveAt( 0 );
		Revision++;
		return line;
	}

	/// <summary>Open shows the history; closed shows only what arrived recently.</summary>
	public static List<DrnChatLine> Visible( bool open, double now ) => open
		? lines.TakeLast( ShownOpen ).ToList()
		: lines.Where( l => now - l.At < FadeSeconds ).TakeLast( ShownClosed ).ToList();

	public static void Remember( string text )
	{
		recall = -1;
		if ( string.IsNullOrWhiteSpace( text ) || sent.LastOrDefault() == text ) return;
		sent.Add( text );
		if ( sent.Count > SentKept ) sent.RemoveAt( 0 );
	}

	/// <summary>Up (older) or down (newer) through sent lines; past the newest gives an empty box. Null: nothing to recall.</summary>
	public static string Recall( bool older )
	{
		if ( sent.Count == 0 || !older && recall < 0 ) return null;
		if ( older ) recall = recall < 0 ? sent.Count - 1 : Math.Max( 0, recall - 1 );
		else recall = recall >= sent.Count - 1 ? -1 : recall + 1;
		return recall < 0 ? "" : sent[recall];
	}

	/// <summary>Leaving a server forgets its chat.</summary>
	public static void Clear()
	{
		lines.Clear();
		sent.Clear();
		recall = -1;
		Target = "say";
		Revision++;
	}
}
