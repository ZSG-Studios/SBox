using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace DarkRPNext;

// The log itself, without the engine, so ServerTests/AdminLog compiles it as it is.

/// <summary>Where log files live. Names are plain file names inside the log folder.</summary>
internal interface IDrnLogFiles
{
	IEnumerable<string> List();
	long Size( string name );
	string Read( string name );
	/// <summary>Add text to the end of a file, creating it. Throws when it can't.</summary>
	void Append( string name, string text );
	void Delete( string name );
}

/// <summary>
/// Append-only JSON lines in files named <c>yyyyMMdd-HHmmss-n.jsonl</c> (UTC). A new file starts with every run, each
/// new day and every <see cref="SegmentBytes"/>, so a line torn by a crash never merges with a later one; search
/// skips any line it can't read. Not thread safe: the owner runs one call at a time.
/// </summary>
internal sealed class DrnLogStore( IDrnLogFiles files, Func<DateTimeOffset> clock )
{
	internal const long SegmentBytes = 2 * 1024 * 1024;
	/// <summary>Most files one search reads (about 400 MB of full files).</summary>
	internal const int ScanLimit = 200;
	private const string Extension = ".jsonl";

	private string current;
	private long currentBytes;
	private string currentDay;

	internal void Append( IReadOnlyList<DrnLogEntry> batch )
	{
		if ( batch is null || batch.Count == 0 ) return;
		var now = clock().ToUniversalTime();
		var day = now.ToString( "yyyyMMdd", CultureInfo.InvariantCulture );
		var text = new StringBuilder();
		foreach ( var entry in batch )
			text.Append( JsonSerializer.Serialize( entry ) ).Append( '\n' );
		var chunk = text.ToString();
		if ( current is null || currentDay != day || currentBytes >= SegmentBytes ) Rotate( now, day );
		try { files.Append( current, chunk ); }
		catch ( Exception )
		{
			// The current file can't take more: start another and try once. A second failure reaches the caller.
			Rotate( now, day );
			files.Append( current, chunk );
		}
		currentBytes += Encoding.UTF8.GetByteCount( chunk );
	}

	private void Rotate( DateTimeOffset now, string day )
	{
		var stamp = now.ToString( "yyyyMMdd-HHmmss", CultureInfo.InvariantCulture );
		var taken = new HashSet<string>( files.List(), StringComparer.OrdinalIgnoreCase );
		var n = 0;
		while ( taken.Contains( $"{stamp}-{n:000}{Extension}" ) ) n++;
		current = $"{stamp}-{n:000}{Extension}";
		currentDay = day;
		currentBytes = 0;
	}

	/// <summary>Delete files older than <paramref name="days"/> (by the day in the name), then the oldest ones while
	/// the folder is over <paramref name="maxBytes"/>. The file being written is kept. Returns how many went.</summary>
	internal int Prune( int days, long maxBytes )
	{
		var names = Segments().OrderBy( n => n, StringComparer.Ordinal ).ToList();
		var removed = 0;
		var cutoff = clock().ToUniversalTime().AddDays( -Math.Max( 1, days ) ).ToString( "yyyyMMdd", CultureInfo.InvariantCulture );
		foreach ( var name in names.ToArray() )
		{
			if ( name == current || string.CompareOrdinal( name[..8], cutoff ) >= 0 ) continue;
			files.Delete( name );
			names.Remove( name );
			removed++;
		}
		var sizes = names.ToDictionary( n => n, files.Size );
		var total = sizes.Values.Sum();
		foreach ( var name in names )
		{
			if ( total <= maxBytes ) break;
			if ( name == current ) continue;
			files.Delete( name );
			total -= sizes[name];
			removed++;
		}
		return removed;
	}

	private IEnumerable<string> Segments() => files.List().Where( IsSegment );

	internal static bool IsSegment( string name ) =>
		name is { Length: > 16 } && name.EndsWith( Extension, StringComparison.Ordinal ) && name.Take( 8 ).All( char.IsAsciiDigit ) && name[8] == '-';

	/// <summary>Newest first. Entries the reader may not see are left out: <paramref name="sight"/>.</summary>
	internal DrnLogPage Search( DrnLogQuery query, DrnLogSight sight )
	{
		var page = Math.Clamp( query.Page, 0, 1000 );
		var player = (query.Player ?? "").Trim();
		var account = player.Length == 17 && player.All( char.IsAsciiDigit );
		var needle = (query.Text ?? "").Trim();
		var other = (query.With ?? "").Trim();
		var otherAccount = other.Length == 17 && other.All( char.IsAsciiDigit );
		// Alone, the second name is simply the player.
		if ( player.Length == 0 && other.Length > 0 )
		{
			(player, account) = (other, otherAccount);
			other = "";
		}
		var fromDay = query.From > 0 && query.From < 253402300799
			? DateTimeOffset.FromUnixTimeSeconds( query.From ).ToString( "yyyyMMdd", CultureInfo.InvariantCulture ) : null;
		// A file is named when it is started, and can take entries queued just before that midnight.
		var lastDay = query.To > 0 && query.To < 253402300799 - 86400
			? DateTimeOffset.FromUnixTimeSeconds( query.To + 86400 ).ToString( "yyyyMMdd", CultureInfo.InvariantCulture ) : null;
		// A file started before the window holds the last entries that can be in it: older files were closed by then.
		var fromStamp = query.From > 60 && query.From < 253402300799
			? DateTimeOffset.FromUnixTimeSeconds( query.From - 60 ).ToString( "yyyyMMdd-HHmmss", CultureInfo.InvariantCulture ) : null;
		// Most lines can be ruled out without parsing them. Letters, digits and spaces are written to JSON as they are.
		var categories = query.Categories == 0 ? null : Enum.GetValues<DrnLogCategory>()
			.Where( c => (query.Categories & (1 << (int)c)) != 0 ).Select( c => $"\"c\":{(int)c}," ).ToArray();
		var plainText = Plain( needle ) ? needle : null;
		var plainName = !account && Plain( player ) ? player : null;
		var skip = page * DrnLogQuery.PageSize;
		var rows = new List<DrnLogEntry>();
		var more = false;
		var truncated = false;
		var scanned = 0;
		foreach ( var name in Segments().OrderByDescending( n => n, StringComparer.Ordinal ) )
		{
			if ( fromDay is not null && string.CompareOrdinal( name[..8], fromDay ) < 0 ) break;
			// Files newer than that hold nothing in the window: they must not use up the scan.
			if ( lastDay is not null && string.CompareOrdinal( name[..8], lastDay ) > 0 ) continue;
			if ( scanned++ >= ScanLimit ) { truncated = true; break; }
			string text;
			try { text = files.Read( name ); }
			catch ( Exception ) { continue; }
			// Newest line first, without splitting the file: a string and an entry only for lines that pass.
			var rest = (text ?? "").AsSpan();
			while ( !rest.IsEmpty && !more )
			{
				var cut = rest.LastIndexOf( '\n' );
				var line = rest.Slice( cut + 1 );
				rest = cut < 0 ? default : rest.Slice( 0, cut );
				if ( line.Length < 2 || (account && !line.Contains( player.AsSpan(), StringComparison.Ordinal ))
					|| (categories is not null && !HasAny( line, categories ))
					|| (plainText is not null && !line.Contains( plainText.AsSpan(), StringComparison.OrdinalIgnoreCase ))
					|| (plainName is not null && !line.Contains( plainName.AsSpan(), StringComparison.OrdinalIgnoreCase ))
					|| (other.Length > 0 && Plain( other ) && !line.Contains( other.AsSpan(), StringComparison.OrdinalIgnoreCase )) ) continue;
				DrnLogEntry entry;
				try { entry = JsonSerializer.Deserialize<DrnLogEntry>( line ); }
				catch ( JsonException ) { continue; }
				if ( entry is null || !Matches( entry, query, player, account, needle, sight )
					|| (other.Length > 0 && !Between( entry, player, account, other, otherAccount )) ) continue;
				if ( skip > 0 ) { skip--; continue; }
				if ( rows.Count == DrnLogQuery.PageSize ) more = true;
				else rows.Add( entry );
			}
			if ( more || (fromStamp is not null && string.CompareOrdinal( name[..15], fromStamp ) < 0) ) break;
		}
		return new DrnLogPage( rows.ToArray(), page, more, truncated, (sight & DrnLogSight.Messages) == 0 );
	}

	private static bool HasAny( ReadOnlySpan<char> line, string[] parts )
	{
		foreach ( var part in parts )
			if ( line.Contains( part.AsSpan(), StringComparison.Ordinal ) ) return true;
		return false;
	}

	private static bool Matches( DrnLogEntry e, DrnLogQuery query, string player, bool account, string needle, DrnLogSight sight )
	{
		if ( !DrnLogRules.Visible( e, sight ) ) return false;
		if ( query.Categories != 0 && (query.Categories & (1 << (int)e.Category)) == 0 ) return false;
		var seconds = e.Time / 1000;
		if ( query.From > 0 && seconds < query.From ) return false;
		if ( query.To > 0 && seconds > query.To ) return false;
		if ( player.Length > 0 )
		{
			if ( account ) { if ( e.Actor != player && e.Target != player ) return false; }
			else if ( !Has( e.ActorName, player ) && !Has( e.TargetName, player ) ) return false;
		}
		return needle.Length == 0 || Has( e.Detail, needle ) || Has( e.Action, needle ) || Has( e.ActorName, needle ) || Has( e.TargetName, needle );
	}

	// One of them did it and the other had it done to them.
	private static bool Between( DrnLogEntry e, string player, bool account, string other, bool otherAccount )
	{
		static bool Is( string id, string name, string who, bool exact ) => exact ? id == who : Has( name, who );
		return (Is( e.Actor, e.ActorName, player, account ) && Is( e.Target, e.TargetName, other, otherAccount ))
			|| (Is( e.Actor, e.ActorName, other, otherAccount ) && Is( e.Target, e.TargetName, player, account ));
	}

	private static bool Plain( string part ) => part.Length > 0 && part.All( c => char.IsAsciiLetterOrDigit( c ) || c == ' ' );

	private static bool Has( string text, string part ) => text?.Contains( part, StringComparison.OrdinalIgnoreCase ) == true;
}

/// <summary>
/// Entries waiting to be written. Clips long text, and stops one player flooding the log: past
/// <see cref="BurstLimit"/> entries of one category in <see cref="BurstSeconds"/> the rest of the window are counted, then noted in
/// one entry. Money and staff entries are never dropped.
/// </summary>
internal sealed class DrnLogQueue( Func<DateTimeOffset> clock )
{
	internal const int DetailLimit = 600;
	internal const int NameLimit = 64;
	internal const int ActionLimit = 48;
	internal const int BurstLimit = 80;
	internal const int BurstSeconds = 10;
	internal const int Capacity = 20000;

	private List<DrnLogEntry> waiting = new();
	private readonly Dictionary<(string Actor, DrnLogCategory Category), (long Window, int Count, int Dropped, string Name)> bursts = new();
	private int overflow;

	internal int Count => waiting.Count;

	internal void Add( DrnLogCategory category, string action, long actor, string actorName, long target, string targetName,
		string position, string detail, string actorState = null, string targetState = null )
	{
		var now = clock();
		var actorText = actor > 0 ? actor.ToString( CultureInfo.InvariantCulture ) : "";
		// A refused staff request can come from anyone, so it has a budget like the rest.
		var kept = category == DrnLogCategory.Money
			|| (category == DrnLogCategory.Staff && detail?.StartsWith( "(refused)", StringComparison.Ordinal ) != true);
		if ( !kept && actor > 0 )
		{
			var seconds = now.ToUnixTimeSeconds();
			var key = (actorText, category);
			var burst = bursts.GetValueOrDefault( key );
			if ( seconds - burst.Window >= BurstSeconds || seconds < burst.Window )
			{
				Note( actorText, burst );
				burst = (seconds, 0, 0, Clip( actorName, NameLimit ));
			}
			burst.Count++;
			if ( burst.Count > BurstLimit ) burst.Dropped++;
			bursts[key] = burst;
			if ( burst.Count > BurstLimit ) return;
		}
		if ( !kept && waiting.Count >= Capacity ) { overflow++; return; }
		waiting.Add( new DrnLogEntry
		{
			Time = now.ToUnixTimeMilliseconds(), Category = category, Action = Clip( action, ActionLimit ),
			Actor = actorText, ActorName = Clip( actorName, NameLimit ),
			Target = target > 0 ? target.ToString( CultureInfo.InvariantCulture ) : "", TargetName = Clip( targetName, NameLimit ),
			Position = Clip( position, 64 ), Detail = Clip( detail, DetailLimit ),
			ActorState = actorState is null ? null : Clip( actorState, 96 ), TargetState = targetState is null ? null : Clip( targetState, 96 )
		} );
	}

	private void Note( string actor, (long Window, int Count, int Dropped, string Name) burst )
	{
		if ( burst.Dropped == 0 ) return;
		waiting.Add( new DrnLogEntry
		{
			Time = clock().ToUnixTimeMilliseconds(), Category = DrnLogCategory.Suspicious, Action = "log flood",
			Actor = actor, ActorName = burst.Name, Detail = $"{burst.Dropped} more entries in {BurstSeconds}s were not kept."
		} );
	}

	/// <summary>Everything waiting, leaving the queue empty. Also notes any finished flood windows.</summary>
	internal List<DrnLogEntry> Take()
	{
		var seconds = clock().ToUnixTimeSeconds();
		foreach ( var (key, burst) in bursts.Where( b => seconds - b.Value.Window >= BurstSeconds ).ToArray() )
		{
			Note( key.Actor, burst );
			bursts.Remove( key );
		}
		if ( overflow > 0 )
		{
			waiting.Add( new DrnLogEntry
			{
				Time = clock().ToUnixTimeMilliseconds(), Category = DrnLogCategory.Suspicious, Action = "log overflow",
				Detail = $"{overflow} entries were not kept: the log could not be written fast enough."
			} );
			overflow = 0;
		}
		var batch = waiting;
		waiting = new();
		return batch;
	}

	/// <summary>One line, without control characters, at most <paramref name="max"/> characters.</summary>
	internal static string Clip( string text, int max )
	{
		if ( string.IsNullOrEmpty( text ) ) return "";
		var clipped = text.Length > max ? text[..max] : text;
		if ( !clipped.Any( char.IsControl ) ) return clipped;
		return new string( clipped.Select( c => char.IsControl( c ) ? ' ' : c ).ToArray() );
	}
}

/// <summary>Adds up damage per attacker, victim and weapon so a burst of hits is one entry.</summary>
internal sealed class DrnDamageTally( Func<DateTimeOffset> clock )
{
	internal const int IdleSeconds = 3;
	internal const int LongestSeconds = 10;

	internal sealed class Run
	{
		internal long Attacker, Victim;
		internal string AttackerName, VictimName, Weapon, Position;
		internal float Damage;
		internal int Hits;
		internal DateTimeOffset First, Last;
	}

	private readonly Dictionary<(long, long, string), Run> runs = new();

	internal void Hit( long attacker, string attackerName, long victim, string victimName, string weapon, float damage, string position )
	{
		var now = clock();
		var key = (attacker, victim, weapon ?? "");
		if ( !runs.TryGetValue( key, out var run ) )
			runs[key] = run = new Run { Attacker = attacker, AttackerName = attackerName, Victim = victim, VictimName = victimName, Weapon = weapon ?? "", First = now };
		run.Damage += float.IsFinite( damage ) ? damage : 0;
		run.Hits++;
		run.Last = now;
		run.Position = position;
	}

	/// <summary>Finished runs: quiet, old enough, involving <paramref name="victim"/>, or all of them.</summary>
	internal List<Run> Take( bool all = false, long victim = 0 )
	{
		var now = clock();
		var done = runs.Where( r => all || r.Value.Victim == victim
			|| (now - r.Value.Last).TotalSeconds >= IdleSeconds || (now - r.Value.First).TotalSeconds >= LongestSeconds ).ToArray();
		foreach ( var (key, _) in done ) runs.Remove( key );
		return done.Select( r => r.Value ).ToList();
	}
}
