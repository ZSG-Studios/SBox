using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>
/// The local player's undo history for Q · Utilities, read from Sandbox's <see cref="UndoSystem"/> without editing it.
/// The host sends the history after every spawn and undo; undoing one entry is <see cref="UndoSystem.UndoEntry"/>,
/// which the host runs only on the caller's own stack (and Protection may still veto through IUndoEvents).
/// This class keeps presentation extras only: when each entry first arrived, and which catalogue item made it,
/// so a row can show a thumbnail. Nothing here decides anything.
/// </summary>
internal static class DrnSpawnUndo
{
	internal sealed record Row( Guid Id, string Title, string Detail, string Icon, int Objects, string Ident, float? At );

	private sealed record Pending( string Ident, string Title, float At );
	private sealed record Stamp( float? At, string Ident );

	private const float MatchWindow = 8f;

	private static readonly Dictionary<Guid, Stamp> stamps = new();
	private static readonly List<Pending> pending = new();
	private static List<UndoSystem.HistoryItem> history;
	private static bool subscribed;
	private static float requestedAt = float.NegativeInfinity;

	/// <summary>Bumps when the history or a stamp changes.</summary>
	internal static int Revision { get; private set; }

	/// <summary>True once the host has sent the history at least once.</summary>
	internal static bool Loaded => history != null;

	/// <summary>Listen for history replies. Called from the router at scene start, so spawn times are known from the first spawn.</summary>
	internal static void Subscribe()
	{
		if ( subscribed ) return;
		subscribed = true;
		UndoSystem.HistoryUpdated += OnHistory;
	}

	/// <summary>Ask the host for the current history (the reply arrives through <see cref="UndoSystem.HistoryUpdated"/>).</summary>
	internal static void Request()
	{
		Subscribe();
		requestedAt = RealTime.Now;
		try { UndoSystem.RequestHistory(); }
		catch ( Exception ) { Log.Warning( "DarkRP Next could not ask for the undo history." ); }
	}

	/// <summary>Remember a catalogue placement so the entry it creates can show that item's thumbnail.</summary>
	internal static void Placed( string ident, string title )
	{
		if ( string.IsNullOrWhiteSpace( ident ) ) return;
		var now = RealTime.Now;
		pending.RemoveAll( p => now - p.At > MatchWindow );
		pending.Add( new Pending( ident, title ?? "", now ) );
	}

	/// <summary>Newest first.</summary>
	internal static IReadOnlyList<Row> Rows()
	{
		if ( history == null ) return Array.Empty<Row>();
		var rows = new List<Row>( history.Count );
		foreach ( var item in history )
		{
			if ( item == null || item.Id == Guid.Empty ) continue;
			stamps.TryGetValue( item.Id, out var stamp );
			var spawned = item.Name == "#undo.spawn";
			var name = spawned ? Resolve( item.NameTokens?.GetValueOrDefault( "name" ) ) : Resolve( item.Name, item.NameTokens );
			if ( string.IsNullOrWhiteSpace( name ) ) name = spawned ? "Spawned object" : "Action";
			var count = Math.Max( 0, item.ObjectCount );
			var detail = count == 1 ? (spawned ? "Spawned" : "1 object") : DrnFormat.Count( count, "object" );
			rows.Add( new Row( item.Id, name, detail, string.IsNullOrWhiteSpace( item.Icon ) ? (spawned ? "view_in_ar" : "build") : item.Icon,
				count, stamp?.Ident, stamp?.At ) );
		}
		return rows;
	}

	/// <summary>"just now", "45 s ago", "5 min ago"; null when the arrival time is unknown (entries older than this session's view).</summary>
	internal static string Ago( float? at )
	{
		if ( at is not { } when ) return null;
		var seconds = (long)Math.Max( 0f, RealTime.Now - when );
		if ( seconds < 5 ) return "just now";
		if ( seconds < 60 ) return $"{seconds} s ago";
		if ( seconds < 3600 ) return $"{seconds / 60} min ago";
		return $"{DrnFormat.Duration( seconds / 3600 * 3600 )} ago";
	}

	/// <summary>Undo one entry. The row leaves at once; the host's reply corrects the list if it refused.</summary>
	internal static void Undo( Guid id )
	{
		if ( id == Guid.Empty ) return;
		try { UndoSystem.UndoEntry( id ); }
		catch ( Exception ) { Log.Warning( "DarkRP Next could not send an undo." ); return; }
		if ( history != null && history.RemoveAll( h => h?.Id == id ) > 0 ) Revision++;
	}

	/// <summary>Undo every entry, newest first, one request each so every entry is checked on its own.</summary>
	internal static void UndoAll()
	{
		if ( history == null || history.Count == 0 ) return;
		foreach ( var id in history.Where( h => h != null ).Select( h => h.Id ).ToList() )
		{
			try { UndoSystem.UndoEntry( id ); }
			catch ( Exception ) { Log.Warning( "DarkRP Next could not send an undo." ); break; }
		}
		history.Clear();
		Revision++;
		Request();
	}

	private static void OnHistory( IReadOnlyList<UndoSystem.HistoryItem> items )
	{
		var now = RealTime.Now;
		// The first reply this session can list entries made before we listened: only a reply to a spawn
		// (not to our own request) dates its newest entry.
		var first = history == null;
		var answering = now - requestedAt < 2f;
		var list = (items ?? Array.Empty<UndoSystem.HistoryItem>()).Where( i => i != null && i.Id != Guid.Empty ).ToList();

		pending.RemoveAll( p => now - p.At > MatchWindow );
		// Oldest first, so several quick placements pair up in order.
		for ( int i = list.Count - 1; i >= 0; i-- )
		{
			var item = list[i];
			if ( stamps.ContainsKey( item.Id ) ) continue;
			float? at = first && (answering || i > 0) ? null : now;
			stamps[item.Id] = new Stamp( at, at == null ? null : Match( item ) );
		}

		var live = list.Select( i => i.Id ).ToHashSet();
		foreach ( var gone in stamps.Keys.Where( k => !live.Contains( k ) ).ToList() ) stamps.Remove( gone );
		history = list;
		Revision++;
	}

	// Pair a new spawn entry with the catalogue placement that made it: same name first, else the only recent placement.
	private static string Match( UndoSystem.HistoryItem item )
	{
		if ( item.Name != "#undo.spawn" || pending.Count == 0 ) return null;
		var name = Resolve( item.NameTokens?.GetValueOrDefault( "name" ) ) ?? "";
		var hit = pending.FirstOrDefault( p => Same( p.Title, name ) || Same( FileName( p.Ident ), name ) );
		if ( hit == null && pending.Count == 1 ) hit = pending[0];
		if ( hit == null ) return null;
		pending.Remove( hit );
		return hit.Ident;
	}

	private static bool Same( string a, string b ) =>
		!string.IsNullOrWhiteSpace( a ) && !string.IsNullOrWhiteSpace( b ) &&
		string.Equals( a.Trim().Replace( '_', ' ' ), b.Trim().Replace( '_', ' ' ), StringComparison.OrdinalIgnoreCase );

	private static string FileName( string ident )
	{
		try { return System.IO.Path.GetFileNameWithoutExtension( SpawnlistItem.ParseIdent( ident ).Path ?? "" ); }
		catch { return null; }
	}

	private static string Resolve( string text, Dictionary<string, string> tokens = null )
	{
		if ( string.IsNullOrWhiteSpace( text ) ) return null;
		try { return LocalizedText.Resolve( text, tokens ); }
		catch { return text.TrimStart( '#' ); }
	}
}
