using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// M-menu Messages page (rail id <c>messages</c>): private messages by conversation, letters (post at a mailbox, hand
/// to someone beside you, collect), party/business/job channels, the bulletin board in use, event messages and the
/// block and mute lists. Reads <see cref="DrnComms"/>, which the host pushes on every change; every action is a
/// request answered by <see cref="DrnComms.Result"/>. Design: Docs/Communication.md.
/// </summary>
public partial class DrnMessagesPage
{
	private const double ReplySeconds = 6;

	private sealed record Thread( long Account, string Name, string Preview, int Unread, long Last );

	private DrnCommsView view = DrnCommsView.Inbox;
	private long selected;
	private bool composing;
	private long recipient;
	private string draft = "";
	private string subject = "";
	private string openEntry;
	private string channelKey;
	private Guid pending;
	private double pendingSince;
	private DrnCommsAction pendingAction;
	private bool started;
	private double requestedAt;
	private int devRevision;
	private bool atMailbox, atBoard;
	private int revision;

	public DrnMessagesPage() => AddClass( "drn-messages-page" );

	// ------------------------------------------------------------------ data

	private static DrnCommsState State => DrnComms.State;
	private static long LocalAccount => Connection.Local is { } local ? (long)local.SteamId : 0;
	private bool Busy => pending != Guid.Empty;

	// Dev session only (Screen Check): rp_dev_page_state messages|messages.board loading|error|off. Always None outside it.
	private static DrnDevPageState.Forced ForcedPage => DrnDevPageState.For( "messages" );
	private static DrnDevPageState.Forced ForcedBoard => DrnDevPageState.For( "messages.board" );

	private DrnPage.Status PageState =>
		showReplies ? DrnPage.Status.Ready
		: ForcedPage == DrnDevPageState.Forced.Loading ? DrnPage.Status.Loading
		: ForcedPage == DrnDevPageState.Forced.Error ? DrnPage.Status.Error
		: Connection.Local is null ? DrnPage.Status.Error
		: State is null ? (RealTime.NowDouble - requestedAt < ReplySeconds ? DrnPage.Status.Loading : DrnPage.Status.Error)
		: !State.Enabled ? DrnPage.Status.Empty
		: DrnPage.Status.Ready;

	private string StateTitle => PageState switch
	{
		DrnPage.Status.Error => Connection.Local is null ? "Not connected" : "Messages didn't load",
		DrnPage.Status.Empty => "Messages are off",
		_ => null,
	};

	private string StateDetail => PageState switch
	{
		DrnPage.Status.Error => Connection.Local is null ? "Join a server to send messages." : "The server didn't answer. Try again.",
		DrnPage.Status.Empty => "This server has turned messages off.",
		_ => null,
	};

	private static string Subtitle => State is { } s && s.Enabled
		? s.Unread switch { 0 => "All caught up", 1 => "1 unread", var n => $"{n} unread" }
			+ (s.LettersWaiting > 0 ? $" · {s.LettersWaiting} at a mailbox" : "")
		: null;

	// The city's private replies, the "Replies" tab. They are local, so the tab works whatever messaging is doing.
	private const string RepliesId = "replies";
	private bool showReplies;
	private static PrivateReplies Replies => PrivateReplies.For( Game.ActiveScene );

	private string ViewId => showReplies ? RepliesId : view.ToString();

	private IReadOnlyList<DrnTabs.Tab> Tabs
	{
		get
		{
			var s = State;
			var list = new List<DrnTabs.Tab>();
			var replies = new DrnTabs.Tab( RepliesId, "Replies", "notifications", Replies?.Entries.Count( r => r.Unread ) is > 0 and var unread ? unread.ToString() : null );
			if ( s is null || !s.Enabled ) { list.Add( replies ); return list; }
			int Unread( DrnMailKind kind ) => s.Mail.Count( m => m.Kind == kind && !m.Outgoing && !m.Read );
			string Badge( int n ) => n > 0 ? n.ToString() : null;
			if ( s.MessagesOn ) list.Add( new DrnTabs.Tab( nameof( DrnCommsView.Inbox ), "Inbox", "forum", Badge( Unread( DrnMailKind.Message ) ) ) );
			if ( s.LettersOn ) list.Add( new DrnTabs.Tab( nameof( DrnCommsView.Letters ), "Letters", "drafts", Badge( Unread( DrnMailKind.Letter ) + s.LettersWaiting ) ) );
			if ( s.ChannelsOn ) list.Add( new DrnTabs.Tab( nameof( DrnCommsView.Channels ), "Channels", "groups" ) );
			if ( s.BoardsOn && (DrnComms.Board is not null || DrnComms.BoardRequested != Guid.Empty || ForcedBoard != DrnDevPageState.Forced.None) ) list.Add( new DrnTabs.Tab( nameof( DrnCommsView.Board ), "Board", "push_pin" ) );
			list.Add( new DrnTabs.Tab( nameof( DrnCommsView.Events ), "Events", "campaign", Badge( Unread( DrnMailKind.Event ) ) ) );
			list.Add( new DrnTabs.Tab( nameof( DrnCommsView.Blocked ), "Blocked", "block" ) );
			list.Add( replies );
			return list;
		}
	}

	private static IEnumerable<Thread> Threads => (State?.Mail ?? new())
		.Where( m => m.Kind == DrnMailKind.Message && m.Other > 0 )
		.GroupBy( m => m.Other )
		.Select( g =>
		{
			var last = g.OrderByDescending( m => m.Unix ).First();
			var preview = (last.Outgoing ? "You: " : "") + last.Body.Replace( '\n', ' ' );
			return new Thread( g.Key, last.OtherName, preview.Length > 48 ? preview[..48] + "…" : preview, g.Count( m => !m.Outgoing && !m.Read ), last.Unix );
		} )
		.OrderByDescending( t => t.Last );

	private IEnumerable<DrnMailEntry> ThreadEntries => composing && recipient <= 0 ? Enumerable.Empty<DrnMailEntry>()
		: (State?.Mail ?? new()).Where( m => m.Kind == DrnMailKind.Message && m.Other == (composing ? recipient : selected) ).OrderBy( m => m.Unix );

	private string ThreadTitle => composing ? "New message" : Threads.FirstOrDefault( t => t.Account == selected )?.Name ?? "Messages";

	private string ThreadSubtitle => composing || selected <= 0 ? null
		: DrnComms.IsBlocked( selected ) ? "Blocked. Unblock them in Blocked to write again."
		: State?.Players.Any( p => p.Account == selected ) == true ? "In the city now" : "Not in the city. They can read your message only while online.";

	private bool CanSend => !Busy && !string.IsNullOrWhiteSpace( draft ) && (composing ? recipient > 0 : selected > 0)
		&& State?.Players.Any( p => p.Account == (composing ? recipient : selected) ) == true && !DrnComms.IsBlocked( composing ? recipient : selected );

	private static IReadOnlyList<DrnSelect.Option> PlayerOptions =>
		(State?.Players ?? new()).Where( p => !DrnComms.IsBlocked( p.Account ) ).Select( p => new DrnSelect.Option( p.Account.ToString(), p.Name, "person" ) ).ToList();

	/// <summary>Online players plus anyone the player has written to before (a letter can wait for an offline player).</summary>
	private static IReadOnlyList<DrnSelect.Option> LetterOptions
	{
		get
		{
			var known = (State?.Mail ?? new()).Where( m => m.Other > 0 && m.Kind != DrnMailKind.Event ).GroupBy( m => m.Other )
				.Select( g => new DrnCommsPerson( g.Key, g.OrderByDescending( m => m.Unix ).First().OtherName ) );
			return (State?.Players ?? new()).Concat( known ).DistinctBy( p => p.Account ).Where( p => !DrnComms.IsBlocked( p.Account ) )
				.OrderBy( p => p.Name, StringComparer.OrdinalIgnoreCase )
				.Select( p => new DrnSelect.Option( p.Account.ToString(), p.Name, State.Players.Any( o => o.Account == p.Account ) ? "person" : "person_off" ) ).ToList();
		}
	}

	private bool CanWriteLetter => !Busy && recipient > 0 && !string.IsNullOrWhiteSpace( draft );

	private string LetterSubtitle => atMailbox
		? $"Posted letters arrive at their mailbox in about {Minutes( State?.LetterMinutes ?? 0 )}. Hand over works when you stand next to them."
		: "Go to a mailbox to post. Hand over works when you stand next to them.";

	private static string WaitingLine => State?.LettersWaiting switch
	{
		null or 0 => null,
		1 => "1 letter is waiting at a mailbox. Use any mailbox to collect it.",
		var n => $"{n} letters are waiting at a mailbox. Use any mailbox to collect them.",
	};

	private static IEnumerable<DrnMailEntry> Letters => (State?.Mail ?? new()).Where( m => m.Kind == DrnMailKind.Letter );
	private static IEnumerable<DrnMailEntry> Events => (State?.Mail ?? new()).Where( m => m.Kind == DrnMailKind.Event );

	private static string LetterDetail( DrnMailEntry l ) => l.Outgoing
		? $"To {l.OtherName} · {(l.DeliverAt > Unix ? $"arrives in {Minutes( (int)Math.Ceiling( (l.DeliverAt - Unix) / 60.0 ) )}" : Ago( l.Unix ))}"
		: $"From {l.OtherName} · {Ago( l.Unix )}{(l.Read ? "" : " · New")}";

	private IReadOnlyList<DrnTabs.Tab> ChannelTabs => (State?.Channels ?? new())
		.Select( c => new DrnTabs.Tab( Key( c ), c.Channel == DrnChannel.Business ? c.Name : DrnCommsText.ChannelName( c.Channel ),
			c.Channel switch { DrnChannel.Party => "group", DrnChannel.Business => "storefront", _ => "badge" } ) ).ToList();

	private DrnChannelChoice Channel => State?.Channels.FirstOrDefault( c => Key( c ) == channelKey ) ?? State?.Channels.FirstOrDefault();

	private string ChannelSubtitle => Channel is { } c
		? c.Channel switch { DrnChannel.Party => $"Your party, {c.Name}", DrnChannel.Business => "Everyone who works here", _ => "Everyone with your job" }
		: null;

	private IEnumerable<DrnChannelLine> ChannelLines => Channel is { } c
		? DrnComms.Lines.Where( l => l.Channel == c.Channel && l.Id == c.Id && !DrnComms.IsMuted( l.From ) ).TakeLast( 60 )
		: Enumerable.Empty<DrnChannelLine>();

	private static string Key( DrnChannelChoice c ) => $"{(int)c.Channel}:{c.Id}";

	private static string BoardSubtitle( DrnBoardView board ) => board.Posts.Count switch
	{
		0 => "No notices",
		1 => "1 notice",
		var n => $"{n} notices",
	};

	private static long Unix => DateTimeOffset.UtcNow.ToUnixTimeSeconds();

	private static string Minutes( int minutes ) => minutes <= 1 ? "a minute" : $"{minutes} minutes";

	private static string Ago( long unix )
	{
		var s = Math.Max( 0, Unix - unix );
		return s < 60 ? "just now" : s < 3600 ? $"{s / 60} min ago" : s < 86400 ? $"{s / 3600} h ago" : $"{s / 86400} d ago";
	}

	private static string Left( long expires )
	{
		var s = Math.Max( 0, expires - Unix );
		return s >= 3600 ? $"{s / 3600} h left" : $"{Math.Max( 1, s / 60 )} min left";
	}

	private enum BoardLoad { None, Loading, Failed, Ready }

	// The board view: Ready once the host answered for the board in reach; Loading for a few seconds after Use; then Failed with Retry.
	private BoardLoad BoardState
	{
		get
		{
			if ( ForcedBoard == DrnDevPageState.Forced.Loading ) return BoardLoad.Loading;
			if ( ForcedBoard == DrnDevPageState.Forced.Error ) return BoardLoad.Failed;
			if ( DrnComms.Board is not null && atBoard ) return BoardLoad.Ready;
			if ( DrnComms.Board is not null || DrnComms.BoardRequested == Guid.Empty ) return BoardLoad.None;
			return RealTime.NowDouble - DrnComms.BoardRequestedAt < ReplySeconds ? BoardLoad.Loading : BoardLoad.Failed;
		}
	}

	private static void RetryBoard()
	{
		if ( DrnComms.BoardRequested != Guid.Empty ) DrnComms.OpenBoard( DrnComms.BoardRequested );
	}

	private static string LineHead( DrnMailEntry e ) => $"{(e.Outgoing ? "You" : e.OtherName)} · {Ago( e.Unix )}";

	// ------------------------------------------------------------------ actions

	private void Refresh()
	{
		requestedAt = RealTime.NowDouble;
		DrnComms.RequestState();
	}

	private void SelectView( string id )
	{
		if ( id == RepliesId ) { showReplies = true; StateHasChanged(); return; }
		if ( !Enum.TryParse<DrnCommsView>( id, out var next ) ) return;
		if ( showReplies ) { showReplies = false; StateHasChanged(); }
		if ( next == view ) return;
		view = next;
		openEntry = null;
		draft = "";
		subject = "";
		if ( view != DrnCommsView.Inbox ) composing = false;
	}

	private void Request( DrnCommsAction action, Action<Guid> request )
	{
		if ( Busy ) return;
		pending = Guid.NewGuid();
		pendingSince = RealTime.NowDouble;
		pendingAction = action;
		request( pending );
	}

	private void StartNew()
	{
		composing = true;
		recipient = 0;
		draft = "";
	}

	private void Open( long account )
	{
		composing = false;
		selected = account;
		draft = "";
		// One read request per unread line in this conversation (usually one or two); the host rate-limits the rest.
		foreach ( var m in (State?.Mail ?? new()).Where( m => m.Kind == DrnMailKind.Message && m.Other == account && !m.Outgoing && !m.Read ).Take( 4 ) )
			DrnComms.MarkRead( m.Id, Guid.NewGuid() );
	}

	private void OpenEntry( DrnMailEntry e )
	{
		openEntry = openEntry == e.Id ? null : e.Id;
		if ( !e.Outgoing && !e.Read ) DrnComms.MarkRead( e.Id, Guid.NewGuid() );
	}

	private void SendMessage()
	{
		var to = composing ? recipient : selected;
		var body = draft;
		Request( DrnCommsAction.Send, id => DrnComms.SendMessage( to, body, id ) );
	}

	private void PostLetter() { var to = recipient; var s = subject; var b = draft; Request( DrnCommsAction.LetterPost, id => DrnComms.PostLetter( to, s, b, id ) ); }
	private void HandLetter() { var to = recipient; var s = subject; var b = draft; Request( DrnCommsAction.LetterHand, id => DrnComms.HandLetter( to, s, b, id ) ); }
	private void Collect() => Request( DrnCommsAction.LetterCollect, DrnComms.CollectLetters );
	private void ClearRead() => Request( DrnCommsAction.ClearRead, DrnComms.ClearRead );
	private void Delete( string entry ) => Request( DrnCommsAction.Delete, id => DrnComms.Delete( entry, id ) );
	private void Block( long account, bool on ) => Request( on ? DrnCommsAction.Block : DrnCommsAction.Unblock, id => DrnComms.SetBlocked( account, on, id ) );
	private void Mute( long account, bool on ) => Request( on ? DrnCommsAction.Mute : DrnCommsAction.Unmute, id => DrnComms.SetMuted( account, on, id ) );

	private void SayOnChannel()
	{
		if ( Channel is not { } c ) return;
		var body = draft;
		Request( DrnCommsAction.Channel, id => DrnComms.Say( c.Channel, c.Id, body, id ) );
	}

	private void Pin() { var s = subject; var b = draft; Request( DrnCommsAction.BoardPost, id => DrnComms.PinNotice( s, b, id ) ); }
	private void Unpin( string post ) => Request( DrnCommsAction.BoardRemove, id => DrnComms.RemoveNotice( post, id ) );

	private void ReceiveResult( Guid request, DrnCommsAction action, DrnCommsRefusal refusal )
	{
		if ( request != pending ) return;
		pending = Guid.Empty;
		var good = refusal == DrnCommsRefusal.None;
		// Sending, saying and deleting show in the list itself.
		if ( (good ? Done( action ) : DrnCommsText.Reason( refusal )) is { } text )
			DrnNotify.Show( good ? DrnNotifyKind.Success : DrnNotifyKind.Warning, text, key: "messages" );
		if ( !good ) return;
		if ( action is DrnCommsAction.Send or DrnCommsAction.Channel or DrnCommsAction.LetterPost or DrnCommsAction.LetterHand or DrnCommsAction.BoardPost )
		{
			draft = "";
			subject = "";
		}
		if ( action == DrnCommsAction.Send && composing )
		{
			selected = recipient;
			composing = false;
		}
		if ( action == DrnCommsAction.Block && view == DrnCommsView.Inbox ) selected = 0;
	}

	private static string Done( DrnCommsAction action ) => action switch
	{
		DrnCommsAction.LetterPost => "Letter posted.",
		DrnCommsAction.LetterHand => "Letter handed over.",
		DrnCommsAction.LetterCollect => "Letters collected.",
		DrnCommsAction.BoardPost => "Notice pinned.",
		DrnCommsAction.BoardRemove => "Notice taken down.",
		DrnCommsAction.Block => "Player blocked.",
		DrnCommsAction.Unblock => "Player unblocked.",
		DrnCommsAction.Mute => "Player muted.",
		DrnCommsAction.Unmute => "Player unmuted.",
		_ => null,
	};

	// ------------------------------------------------------------------ frame

	public override void Tick()
	{
		base.Tick();
		if ( !started && Connection.Local is not null )
		{
			started = true;
			Subscribe();
			Refresh();
		}
		if ( PrivateReplies.RepliesRequested )
		{
			PrivateReplies.RepliesRequested = false;
			SelectView( RepliesId );
		}
		if ( DrnComms.TakeRequestedView() is { } requested )
		{
			SelectView( requested.ToString() );
			view = requested;
		}
		if ( Busy && RealTime.NowDouble - pendingSince > ReplySeconds )
		{
			pending = Guid.Empty;
			DrnNotify.Show( DrnNotifyKind.Error, "No answer from the server. Refresh before trying again.", key: "messages" );
		}
		atMailbox = DrnComms.AtMailbox();
		atBoard = DrnComms.AtBoard();
		// Dev session: a forced state changed; reload so Retry is seen working after "off".
		if ( devRevision != DrnDevPageState.Revision )
		{
			devRevision = DrnDevPageState.Revision;
			if ( started ) { Refresh(); if ( view == DrnCommsView.Board ) RetryBoard(); }
		}
		// A tab can disappear (the server turned it off); fall back to Inbox or Events.
		if ( State is { } s && s.Enabled && !Tabs.Any( t => t.Id == ViewId ) && view != DrnCommsView.Board )
			view = s.MessagesOn ? DrnCommsView.Inbox : DrnCommsView.Events;
	}

	protected override int BuildHash()
	{
		var hash = new HashCode();
		hash.Add( PageState );
		hash.Add( view );
		hash.Add( showReplies );
		hash.Add( Replies?.Revision );
		hash.Add( Replies?.Entries.Count( r => r.Unread ) );
		hash.Add( selected );
		hash.Add( composing );
		hash.Add( recipient );
		hash.Add( draft );
		hash.Add( subject );
		hash.Add( openEntry );
		hash.Add( channelKey );
		hash.Add( pending );
		hash.Add( revision );
		hash.Add( DrnComms.Revision );
		hash.Add( atMailbox );
		hash.Add( atBoard );
		hash.Add( BoardState );
		hash.Add( DrnDevPageState.Revision );
		// "x min ago" moves.
		hash.Add( Unix / 30 );
		return hash.ToHashCode();
	}

	private void Changed() => revision++;

	public override void OnDeleted()
	{
		Unsubscribe();
		base.OnDeleted();
	}

	private bool subscribed;

	private void Subscribe()
	{
		if ( subscribed ) return;
		subscribed = true;
		DrnComms.Result += ReceiveResult;
		DrnComms.Changed += Changed;
	}

	private void Unsubscribe()
	{
		if ( !subscribed ) return;
		subscribed = false;
		DrnComms.Result -= ReceiveResult;
		DrnComms.Changed -= Changed;
	}
}
