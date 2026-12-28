using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace DarkRPNext;

// Communication storage: each player's mail, block and mute lists, and each bulletin board's notices. Pure: the caller
// passes the clock (UTC Unix seconds) and the rules and does every Sandbox-side check (actor, range, rate limit).
// Every change is written through the store before it becomes visible, so a failed write changes nothing.
// Files: drn_comms/accounts/<SteamID64>.json and drn_comms/boards/<board id>.json. Docs/Communication.md.

internal sealed record CommsAccountRecord( int Version, long Account, List<DrnMailEntry> Mail, List<DrnCommsPerson> Blocked,
	List<DrnCommsPerson> Muted )
{
	internal const int CurrentVersion = 1;

	internal static CommsAccountRecord Empty( long account ) => new( CurrentVersion, account, new(), new(), new() );

	internal bool Valid => Version == CurrentVersion && Account > 0 && Mail is not null && Blocked is not null && Muted is not null
		&& Mail.All( m => m is not null && !string.IsNullOrEmpty( m.Id ) ) && Blocked.All( p => p is not null && p.Account > 0 )
		&& Muted.All( p => p is not null && p.Account > 0 );

	internal CommsAccountRecord Copy() => this with { Mail = new( Mail ), Blocked = new( Blocked ), Muted = new( Muted ) };
}

internal sealed record CommsBoardRecord( int Version, string Id, List<DrnBoardPost> Posts )
{
	internal const int CurrentVersion = 1;
	internal bool Valid => Version == CurrentVersion && DrnCommsText.ValidBoardId( Id ) && Posts is not null
		&& Posts.All( p => p is not null && !string.IsNullOrEmpty( p.Id ) );
}

/// <summary>Reads and writes whole files. <c>read</c> returns null for a missing file; <c>write</c> replaces the file or throws.</summary>
internal sealed class CommsStore( Func<string, string> read, Action<string, string> write )
{
	internal const string Root = "drn_comms";
	internal static string AccountPath( long account ) => $"{Root}/accounts/{account}.json";
	internal static string BoardPath( string id ) => $"{Root}/boards/{id}.json";

	private static readonly JsonSerializerOptions options = new() { MaxDepth = 16 };

	internal string Read( string path ) => read( path );
	internal void Write<T>( string path, T record ) => write( path, JsonSerializer.Serialize( record, options ) );

	internal static T Decode<T>( string json ) where T : class
	{
		try { return JsonSerializer.Deserialize<T>( json, options ); }
		catch ( Exception ) { return null; }
	}
}

internal sealed class CommsBook( CommsStore store )
{
	private readonly Dictionary<long, CommsAccountRecord> accounts = new();
	private readonly Dictionary<string, CommsBoardRecord> boards = new( StringComparer.Ordinal );
	private readonly HashSet<string> broken = new( StringComparer.Ordinal );

	/// <summary>Files that could not be read. Those accounts and boards refuse changes (so nothing overwrites them) until fixed by hand.</summary>
	internal IReadOnlyCollection<string> Broken => broken;

	/// <summary>Raised after a change was written: the accounts whose view changed.</summary>
	internal event Action<IReadOnlyList<long>> Changed;

	/// <summary>Raised after a board changed: board id.</summary>
	internal event Action<string> BoardChanged;

	// ------------------------------------------------------------------ loading

	internal CommsAccountRecord Account( long account )
	{
		if ( account <= 0 ) return null;
		if ( accounts.TryGetValue( account, out var cached ) ) return cached;
		var path = CommsStore.AccountPath( account );
		var json = store.Read( path );
		CommsAccountRecord record;
		if ( json is null ) record = CommsAccountRecord.Empty( account );
		else if ( CommsStore.Decode<CommsAccountRecord>( json ) is { Valid: true } read && read.Account == account ) record = read;
		else
		{
			broken.Add( path );
			return null;
		}
		accounts[account] = record;
		return record;
	}

	internal CommsBoardRecord Board( string id )
	{
		if ( !DrnCommsText.ValidBoardId( id ) ) return null;
		if ( boards.TryGetValue( id, out var cached ) ) return cached;
		var path = CommsStore.BoardPath( id );
		var json = store.Read( path );
		CommsBoardRecord record;
		if ( json is null ) record = new( CommsBoardRecord.CurrentVersion, id, new() );
		else if ( CommsStore.Decode<CommsBoardRecord>( json ) is { Valid: true } read && read.Id == id ) record = read;
		else
		{
			broken.Add( path );
			return null;
		}
		boards[id] = record;
		return record;
	}

	/// <summary>Forget a cached account (player left). The file stays.</summary>
	internal void Release( long account ) => accounts.Remove( account );

	internal IEnumerable<long> LoadedAccounts => accounts.Keys;

	private bool Save( CommsAccountRecord record )
	{
		try
		{
			store.Write( CommsStore.AccountPath( record.Account ), record );
			accounts[record.Account] = record;
			return true;
		}
		catch ( Exception ) { return false; }
	}

	private bool Save( CommsBoardRecord record )
	{
		try
		{
			store.Write( CommsStore.BoardPath( record.Id ), record );
			boards[record.Id] = record;
			return true;
		}
		catch ( Exception ) { return false; }
	}

	// ------------------------------------------------------------------ reading

	internal bool Blocks( long owner, long other ) => Account( owner )?.Blocked.Any( p => p.Account == other ) == true;
	internal bool Mutes( long owner, long other ) => Account( owner )?.Muted.Any( p => p.Account == other ) == true;

	/// <summary>What the owner sees: everything except incoming letters not yet collected, newest first.</summary>
	internal IEnumerable<DrnMailEntry> Visible( long owner ) =>
		(Account( owner )?.Mail ?? new()).Where( m => !(m.Kind == DrnMailKind.Letter && !m.Outgoing && !m.Collected) )
			.OrderByDescending( m => m.Unix ).ThenBy( m => m.Id, StringComparer.Ordinal );

	/// <summary>Incoming letters at a mailbox, waiting to be collected.</summary>
	internal int LettersWaiting( long owner, long unix ) =>
		Account( owner )?.Mail.Count( m => m.Kind == DrnMailKind.Letter && !m.Outgoing && !m.Collected && m.DeliverAt <= unix ) ?? 0;

	/// <summary>Letters this player posted that have not arrived yet.</summary>
	internal int LettersInTransit( long owner, long unix ) =>
		Account( owner )?.Mail.Count( m => m.Kind == DrnMailKind.Letter && m.Outgoing && m.DeliverAt > unix ) ?? 0;

	/// <summary>Live notices on a board, newest first.</summary>
	internal IReadOnlyList<DrnBoardPost> Posts( string board, long unix ) =>
		(Board( board )?.Posts ?? new()).Where( p => p.Expires > unix ).OrderByDescending( p => p.Posted ).ThenBy( p => p.Id, StringComparer.Ordinal ).ToList();

	// ------------------------------------------------------------------ messages and letters

	internal DrnCommsRefusal SendMessage( long from, string fromName, long to, string toName, string body, DrnCommsRules rules, long unix, Func<string> newId )
	{
		if ( from == to ) return DrnCommsRefusal.Self;
		var text = DrnCommsText.Clean( body, true );
		if ( text is null ) return DrnCommsRefusal.Empty;
		if ( text.Length > rules.MaxBody ) return DrnCommsRefusal.TooLong;
		return Deliver( from, fromName, to, toName, DrnMailKind.Message, "", text, unix, unix, true, rules, newId );
	}

	internal DrnCommsRefusal PostLetter( long from, string fromName, long to, string toName, string subject, string body, bool handed,
		DrnCommsRules rules, long unix, Func<string> newId )
	{
		if ( from == to ) return DrnCommsRefusal.Self;
		var text = DrnCommsText.Clean( body, true );
		var title = DrnCommsText.Clean( subject, false ) ?? "Letter";
		if ( text is null ) return DrnCommsRefusal.Empty;
		if ( text.Length > rules.MaxBody || title.Length > rules.MaxSubject ) return DrnCommsRefusal.TooLong;
		if ( !handed && LettersInTransit( from, unix ) >= rules.LettersInTransit ) return DrnCommsRefusal.PostLimit;
		var arrives = handed ? unix : unix + rules.LetterMinutes * 60L;
		return Deliver( from, fromName, to, toName, DrnMailKind.Letter, title, text, unix, arrives, handed, rules, newId );
	}

	private DrnCommsRefusal Deliver( long from, string fromName, long to, string toName, DrnMailKind kind, string subject, string body,
		long unix, long arrives, bool collected, DrnCommsRules rules, Func<string> newId )
	{
		if ( Account( from ) is not { } sender || Account( to ) is not { } recipient ) return DrnCommsRefusal.Unavailable;
		if ( recipient.Blocked.Any( p => p.Account == from ) ) return DrnCommsRefusal.Blocked;
		if ( sender.Blocked.Any( p => p.Account == to ) ) return DrnCommsRefusal.Blocked;

		var incoming = new DrnMailEntry
		{
			Id = newId(), Kind = kind, Other = from, OtherName = fromName ?? "", Subject = subject, Body = body, Unix = unix,
			DeliverAt = arrives, Collected = collected,
		};
		var next = recipient.Copy();
		next.Mail.Add( incoming );
		Trim( next, rules, unix );
		if ( !Save( next ) ) return DrnCommsRefusal.Unavailable;

		var copy = sender.Copy();
		copy.Mail.Add( incoming with { Id = newId(), Other = to, OtherName = toName ?? "", Outgoing = true, Read = true, Collected = true } );
		Trim( copy, rules, unix );
		Save( copy );
		Changed?.Invoke( new[] { from, to } );
		return DrnCommsRefusal.None;
	}

	/// <summary>Collect every delivered letter. Returns how many.</summary>
	internal int Collect( long owner, long unix )
	{
		if ( Account( owner ) is not { } record ) return 0;
		var waiting = record.Mail.Count( m => m.Kind == DrnMailKind.Letter && !m.Outgoing && !m.Collected && m.DeliverAt <= unix );
		if ( waiting == 0 ) return 0;
		var next = record.Copy();
		for ( var i = 0; i < next.Mail.Count; i++ )
		{
			var m = next.Mail[i];
			if ( m.Kind == DrnMailKind.Letter && !m.Outgoing && !m.Collected && m.DeliverAt <= unix ) next.Mail[i] = m with { Collected = true, Unix = unix };
		}
		if ( !Save( next ) ) return 0;
		Changed?.Invoke( new[] { owner } );
		return waiting;
	}

	/// <summary>An event message for one player (no sender). Never blocked.</summary>
	internal bool PostEvent( long owner, string icon, string title, string body, DrnCommsRules rules, long unix, Func<string> newId )
	{
		var heading = DrnCommsText.Clean( title, false );
		var text = DrnCommsText.Clean( body, true ) ?? "";
		if ( heading is null || Account( owner ) is not { } record ) return false;
		var next = record.Copy();
		next.Mail.Add( new DrnMailEntry
		{
			Id = newId(), Kind = DrnMailKind.Event, OtherName = "City", Subject = Cut( heading, rules.MaxSubject ), Body = Cut( text, rules.MaxBody ),
			Unix = unix, Icon = Cut( DrnCommsText.Clean( icon, false ) ?? "campaign", 32 ), Collected = true, DeliverAt = unix,
		} );
		Trim( next, rules, unix );
		if ( !Save( next ) ) return false;
		Changed?.Invoke( new[] { owner } );
		return true;
	}

	internal DrnCommsRefusal MarkRead( long owner, string id )
	{
		if ( Account( owner ) is not { } record ) return DrnCommsRefusal.Unavailable;
		var all = string.IsNullOrEmpty( id );
		var visible = Visible( owner ).Select( m => m.Id ).ToHashSet( StringComparer.Ordinal );
		if ( !all && !visible.Contains( id ) ) return DrnCommsRefusal.NotFound;
		if ( !record.Mail.Any( m => !m.Read && visible.Contains( m.Id ) && (all || m.Id == id) ) ) return DrnCommsRefusal.None;
		var next = record.Copy();
		for ( var i = 0; i < next.Mail.Count; i++ )
			if ( visible.Contains( next.Mail[i].Id ) && (all || next.Mail[i].Id == id) ) next.Mail[i] = next.Mail[i] with { Read = true };
		if ( !Save( next ) ) return DrnCommsRefusal.Unavailable;
		Changed?.Invoke( new[] { owner } );
		return DrnCommsRefusal.None;
	}

	internal DrnCommsRefusal Delete( long owner, string id )
	{
		if ( Account( owner ) is not { } record ) return DrnCommsRefusal.Unavailable;
		// Only visible entries: an uncollected letter cannot be deleted unseen, and a sent letter's copy can.
		if ( string.IsNullOrEmpty( id ) || !Visible( owner ).Any( m => m.Id == id ) ) return DrnCommsRefusal.NotFound;
		var next = record.Copy();
		next.Mail.RemoveAll( m => m.Id == id );
		if ( !Save( next ) ) return DrnCommsRefusal.Unavailable;
		Changed?.Invoke( new[] { owner } );
		return DrnCommsRefusal.None;
	}

	internal DrnCommsRefusal ClearRead( long owner )
	{
		if ( Account( owner ) is not { } record ) return DrnCommsRefusal.Unavailable;
		var visible = Visible( owner ).Where( m => m.Read ).Select( m => m.Id ).ToHashSet( StringComparer.Ordinal );
		if ( visible.Count == 0 ) return DrnCommsRefusal.None;
		var next = record.Copy();
		next.Mail.RemoveAll( m => visible.Contains( m.Id ) );
		if ( !Save( next ) ) return DrnCommsRefusal.Unavailable;
		Changed?.Invoke( new[] { owner } );
		return DrnCommsRefusal.None;
	}

	// ------------------------------------------------------------------ block and mute

	internal DrnCommsRefusal SetBlocked( long owner, long other, string name, bool on, DrnCommsRules rules ) =>
		SetListed( owner, other, name, on, rules, mute: false );

	internal DrnCommsRefusal SetMuted( long owner, long other, string name, bool on, DrnCommsRules rules ) =>
		SetListed( owner, other, name, on, rules, mute: true );

	private DrnCommsRefusal SetListed( long owner, long other, string name, bool on, DrnCommsRules rules, bool mute )
	{
		if ( other <= 0 ) return DrnCommsRefusal.Unknown;
		if ( other == owner ) return DrnCommsRefusal.Self;
		if ( Account( owner ) is not { } record ) return DrnCommsRefusal.Unavailable;
		var list = mute ? record.Muted : record.Blocked;
		var has = list.Any( p => p.Account == other );
		if ( has == on ) return DrnCommsRefusal.None;
		if ( on && list.Count >= rules.MaxBlocked ) return DrnCommsRefusal.ListFull;
		if ( on && string.IsNullOrWhiteSpace( name ) ) return DrnCommsRefusal.Unknown;
		var next = record.Copy();
		var target = mute ? next.Muted : next.Blocked;
		if ( on ) target.Add( new DrnCommsPerson( other, Cut( name, 64 ) ) );
		else target.RemoveAll( p => p.Account == other );
		if ( !Save( next ) ) return DrnCommsRefusal.Unavailable;
		Changed?.Invoke( new[] { owner } );
		return DrnCommsRefusal.None;
	}

	/// <summary>Names the owner already knows for <paramref name="other"/> (blocked, muted or mail), so an offline player can still be listed.</summary>
	internal string KnownName( long owner, long other ) =>
		Account( owner ) is not { } record ? null
			: record.Blocked.FirstOrDefault( p => p.Account == other )?.Name
			?? record.Muted.FirstOrDefault( p => p.Account == other )?.Name
			?? record.Mail.Where( m => m.Other == other ).OrderByDescending( m => m.Unix ).FirstOrDefault()?.OtherName;

	// ------------------------------------------------------------------ boards

	internal DrnCommsRefusal Pin( string board, long author, string authorName, string title, string body, DrnCommsRules rules, long unix, Func<string> newId )
	{
		var heading = DrnCommsText.Clean( title, false );
		var text = DrnCommsText.Clean( body, true );
		if ( heading is null || text is null ) return DrnCommsRefusal.Empty;
		if ( heading.Length > rules.MaxSubject || text.Length > rules.MaxBody ) return DrnCommsRefusal.TooLong;
		if ( Board( board ) is not { } record ) return DrnCommsRefusal.Unavailable;
		var live = record.Posts.Where( p => p.Expires > unix ).ToList();
		if ( live.Count( p => p.Author == author ) >= rules.BoardPostsPerPlayer ) return DrnCommsRefusal.PostLimit;
		if ( live.Count >= rules.BoardPosts ) return DrnCommsRefusal.BoardFull;
		live.Add( new DrnBoardPost( newId(), author, Cut( authorName ?? "", 64 ), heading, text, unix, unix + rules.BoardHours * 3600L ) );
		if ( !Save( record with { Posts = live } ) ) return DrnCommsRefusal.Unavailable;
		BoardChanged?.Invoke( board );
		return DrnCommsRefusal.None;
	}

	internal DrnCommsRefusal Unpin( string board, string id, long actor, bool staff, long unix )
	{
		if ( Board( board ) is not { } record ) return DrnCommsRefusal.Unavailable;
		var post = record.Posts.FirstOrDefault( p => p.Id == id && p.Expires > unix );
		if ( post is null ) return DrnCommsRefusal.NotFound;
		if ( post.Author != actor && !staff ) return DrnCommsRefusal.NotAllowed;
		if ( !Save( record with { Posts = record.Posts.Where( p => p.Id != id && p.Expires > unix ).ToList() } ) ) return DrnCommsRefusal.Unavailable;
		BoardChanged?.Invoke( board );
		return DrnCommsRefusal.None;
	}

	/// <summary>Drop expired notices from loaded boards. Returns the boards that changed.</summary>
	internal IReadOnlyList<string> ExpireBoards( long unix )
	{
		var changed = new List<string>();
		foreach ( var record in boards.Values.ToArray() )
		{
			if ( !record.Posts.Any( p => p.Expires <= unix ) ) continue;
			if ( Save( record with { Posts = record.Posts.Where( p => p.Expires > unix ).ToList() } ) ) changed.Add( record.Id );
		}
		foreach ( var id in changed ) BoardChanged?.Invoke( id );
		return changed;
	}

	// ------------------------------------------------------------------ upkeep

	private static void Trim( CommsAccountRecord record, DrnCommsRules rules, long unix )
	{
		if ( rules.KeepDays > 0 )
		{
			var oldest = unix - rules.KeepDays * 86400L;
			record.Mail.RemoveAll( m => m.Unix < oldest && !(m.Kind == DrnMailKind.Letter && !m.Outgoing && !m.Collected) );
		}
		while ( record.Mail.Count > rules.MaxMail )
		{
			var drop = record.Mail.Where( m => m.Read || m.Outgoing ).OrderBy( m => m.Unix ).FirstOrDefault()
				?? record.Mail.OrderBy( m => m.Unix ).First();
			record.Mail.Remove( drop );
		}
	}

	private static string Cut( string text, int max ) => string.IsNullOrEmpty( text ) ? "" : text.Length <= max ? text : text[..max];
}
