using System;
using System.Collections.Generic;
using System.Linq;

namespace DarkRPNext;

/// <summary>
/// Turns new entries into Discord posts. Never private messages, votes, staff entries or reports, never chat (a muted
/// player's line is logged but not delivered, and the log can't tell them apart), never a staff-only category, and no
/// command arguments. A channel that names no category gets <see cref="Ordinary"/> only: money, commands, building
/// and suspicious entries carry balances and what staff do, and go out only when asked for by name.
/// Sends nothing itself; <see cref="Next"/> hands out one post when a channel is due.
/// </summary>
internal sealed class DrnLogForward
{
	internal const int Waiting = 200;
	internal const int PostLength = 1900;
	internal const double Gap = 3;

	private static readonly DrnLogCategory[] Ordinary =
		[DrnLogCategory.Session, DrnLogCategory.Combat, DrnLogCategory.Police, DrnLogCategory.Property, DrnLogCategory.Job];

	private sealed class Channel
	{
		public readonly Queue<string> Lines = new();
		public double Due;
		public int Dropped;
	}

	private readonly Dictionary<string, Channel> channels = new();

	internal static bool Allowed( string url ) => url is not null
		&& (url.StartsWith( "https://discord.com/api/webhooks/", StringComparison.Ordinal )
			|| url.StartsWith( "https://discordapp.com/api/webhooks/", StringComparison.Ordinal ));

	internal static bool Public( DrnLogEntry e, DrnLogPolicy policy ) =>
		DrnLogRules.Visible( e, DrnLogSight.None )
		&& !policy.StaffOnly( e.Category )
		&& e.Category != DrnLogCategory.Chat;

	internal void Offer( IReadOnlyList<DrnLogEntry> entries, DrnLogPolicy policy )
	{
		foreach ( var hook in policy.Webhooks ?? [] )
		{
			if ( hook is null || !Allowed( hook.Url ) ) continue;
			foreach ( var e in entries )
			{
				if ( !Public( e, policy ) || !(hook.Categories is { Length: > 0 } wanted
					? wanted.Any( c => string.Equals( c, e.Category.ToString(), StringComparison.OrdinalIgnoreCase ) )
					: Ordinary.Contains( e.Category )) ) continue;
				if ( !channels.TryGetValue( hook.Url, out var channel ) ) channels[hook.Url] = channel = new();
				channel.Lines.Enqueue( Line( e ) );
				while ( channel.Lines.Count > Waiting ) { channel.Lines.Dequeue(); channel.Dropped++; }
			}
		}
	}

	internal static string Line( DrnLogEntry e )
	{
		var actor = e.ActorName.Length > 0 ? $"{e.ActorName} ({e.Actor})" : e.Actor.Length > 0 ? e.Actor : "Server";
		var target = e.TargetName.Length > 0 ? $" -> {e.TargetName} ({e.Target})" : e.Target.Length > 0 ? $" -> {e.Target}" : "";
		// Arguments of a command can hold anything a player typed.
		var detail = e.Category == DrnLogCategory.Command || string.IsNullOrEmpty( e.Detail ) ? "" : $": {e.Detail}";
		var line = $"{DateTimeOffset.FromUnixTimeMilliseconds( e.Time ):HH:mm:ss} UTC [{e.Category}] {actor} {e.Action}{target}{detail}"
			.Replace( '\n', ' ' ).Replace( '\r', ' ' );
		return line.Length > PostLength ? line[..PostLength] : line;
	}

	/// <summary>The next post, if a channel has lines and its pause is over.</summary>
	internal bool Next( double now, out string url, out string content )
	{
		foreach ( var (address, channel) in channels )
		{
			if ( channel.Lines.Count == 0 || now < channel.Due ) continue;
			content = channel.Dropped > 0 ? $"({channel.Dropped} entries were skipped)\n" : "";
			channel.Dropped = 0;
			while ( channel.Lines.Count > 0 && content.Length + channel.Lines.Peek().Length + 1 <= PostLength + 60 )
				content += channel.Lines.Dequeue() + "\n";
			channel.Due = now + Gap;
			url = address;
			return true;
		}
		url = content = null;
		return false;
	}

	/// <summary>Forget channels the owner has taken out of the settings.</summary>
	internal void Keep( DrnLogPolicy policy )
	{
		var wanted = (policy.Webhooks ?? []).Where( h => h is not null ).Select( h => h.Url ).ToHashSet();
		foreach ( var url in channels.Keys.Where( k => !wanted.Contains( k ) ).ToArray() ) channels.Remove( url );
	}
}
