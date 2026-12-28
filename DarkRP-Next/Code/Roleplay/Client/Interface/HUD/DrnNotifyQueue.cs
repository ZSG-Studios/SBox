using System;
using System.Collections.Generic;

namespace DarkRPNext.Client;

/// <summary>What a notification is about; it picks the colour, the icon and how long it stays.</summary>
public enum DrnNotifyKind { Info, Success, Warning, Error, Money }

/// <summary>One card in the notification stack. <c>Seconds</c> 0 stays until it is dismissed.</summary>
public sealed record DrnNotifyCard( int Id, string Key, DrnNotifyKind Kind, string Title, string Detail, string Icon,
	double Until, double Seconds, int Count );

/// <summary>
/// The one list behind every notification: repeats merge by key, a burst is limited, and only the newest few show.
/// No engine types, so the rules are tested on their own (ServerTests/Notify).
/// </summary>
internal sealed class DrnNotifyQueue
{
	internal const int Visible = 4;
	/// <summary>At most this many new info or success cards inside <see cref="BurstSeconds"/>.</summary>
	internal const int Burst = 5;
	internal const double BurstSeconds = 3;
	internal const int TitleChars = 160, DetailChars = 240;

	private readonly List<DrnNotifyCard> cards = new();
	private readonly Queue<double> recent = new();
	private int nextId;

	/// <summary>Oldest first.</summary>
	internal IReadOnlyList<DrnNotifyCard> Cards => cards;

	/// <summary>Bumps whenever the list changes.</summary>
	internal int Revision { get; private set; }

	internal static double SecondsFor( DrnNotifyKind kind ) => kind switch
	{
		DrnNotifyKind.Success => 4,
		DrnNotifyKind.Warning => 7,
		DrnNotifyKind.Error => 8,
		_ => 5
	};

	internal static string IconFor( DrnNotifyKind kind ) => kind switch
	{
		DrnNotifyKind.Success => "check_circle",
		DrnNotifyKind.Warning => "warning",
		DrnNotifyKind.Error => "error",
		DrnNotifyKind.Money => "payments",
		_ => "info"
	};

	/// <summary>The key of the private reply alert; Settings can turn that one off.</summary>
	internal const string ReplyKey = "private-reply";

	/// <summary>Settings · Notifications. Important drops chatter (chat lines, city news, hints) and keeps payments, arrests,
	/// warnings, staff messages and replies to your own requests; the reply alert has its own switch.</summary>
	internal static bool Wanted( string key, bool chatter, string level, string replyAlert ) =>
		key is not null && key.StartsWith( ReplyKey, StringComparison.Ordinal ) ? replyAlert != "off" : !chatter || level != "important";

	/// <summary>
	/// Adds or refreshes a card. <paramref name="key"/> names what it is about: a second one with the same key replaces
	/// the first (and counts up when the words are the same). False when there is nothing to say or a burst is being held back;
	/// warnings, errors and money are never held back.
	/// </summary>
	internal bool Add( DrnNotifyKind kind, string title, string detail, string key, string icon, double seconds, double now )
	{
		// A long line with no detail runs on into the detail, so its end (a poll's outcome) is not cut off.
		title = (title ?? "").Trim();
		if ( title.Length > TitleChars && string.IsNullOrWhiteSpace( detail ) )
		{
			var cut = title.LastIndexOf( ' ', TitleChars - 1 );
			if ( cut <= 0 ) cut = TitleChars;
			detail = title[cut..];
			title = title[..cut];
		}
		title = Clean( title, TitleChars );
		detail = Clean( detail, DetailChars );
		if ( title.Length == 0 ) return false;
		if ( string.IsNullOrEmpty( key ) ) key = $"{kind}\n{title}\n{detail}";
		var stays = seconds < 0;
		var length = stays ? 0 : Math.Clamp( seconds > 0 ? seconds : SecondsFor( kind ), 2, 15 );

		var count = 1;
		var id = 0;
		var same = cards.FindIndex( c => c.Key == key );
		if ( same >= 0 )
		{
			var old = cards[same];
			id = old.Id;
			if ( old.Title == title && old.Detail == detail && !stays ) count = old.Count + 1;
			cards.RemoveAt( same );
		}
		else if ( kind is DrnNotifyKind.Info or DrnNotifyKind.Success )
		{
			while ( recent.Count > 0 && now - recent.Peek() >= BurstSeconds ) recent.Dequeue();
			if ( recent.Count >= Burst ) return false;
			recent.Enqueue( now );
		}

		cards.Add( new DrnNotifyCard( id > 0 ? id : ++nextId, key, kind, title, detail,
			string.IsNullOrEmpty( icon ) ? IconFor( kind ) : icon, stays ? double.MaxValue : now + length, length, count ) );
		while ( cards.Count > Visible )
		{
			// A held card (a tool's progress) outlasts the timed ones.
			// Never the card just added: with four held ones it would leave before it was seen.
			var oldest = cards.FindIndex( c => c.Seconds > 0 );
			cards.RemoveAt( oldest < 0 || oldest == cards.Count - 1 ? 0 : oldest );
		}
		Revision++;
		return true;
	}

	internal void Dismiss( string key )
	{
		if ( !string.IsNullOrEmpty( key ) && cards.RemoveAll( c => c.Key == key ) > 0 ) Revision++;
	}

	internal void Expire( double now )
	{
		// Runs every frame: a loop, so nothing is allocated.
		for ( var i = cards.Count - 1; i >= 0; i-- )
		{
			if ( cards[i].Until > now ) continue;
			cards.RemoveAt( i );
			Revision++;
		}
	}

	internal void Clear()
	{
		if ( cards.Count == 0 ) return;
		cards.Clear();
		Revision++;
	}

	private static string Clean( string text, int most )
	{
		text = (text ?? "").Trim();
		return text.Length <= most ? text : text[..(most - 1)].TrimEnd() + "…";
	}
}
