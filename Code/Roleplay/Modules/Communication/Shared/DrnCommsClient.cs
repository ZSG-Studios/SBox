namespace DarkRPNext;

/// <summary>Which part of the Messages page to show.</summary>
public enum DrnCommsView { Inbox, Letters, Channels, Board, Events, Blocked }

/// <summary>
/// Communication, client side: the local player's mail, channel lines, the open board and "just spoke" marks. Read by
/// the Messages page (Client/Interface/Pages/Messages) and HUD (unread badge, letters waiting, board preview, speech
/// indicator). Every request goes to <see cref="DrnCommsHost.Act"/>; the host decides. Empty on a dedicated server.
/// </summary>
public static class DrnComms
{
	private static DrnCommsState state;
	private static DrnBoardView board;
	private static readonly List<DrnChannelLine> lines = new();
	private static readonly Dictionary<Guid, double> spoke = new();

	/// <summary>Raised after <see cref="State"/>, <see cref="Lines"/> or <see cref="Board"/> change.</summary>
	public static event Action Changed;

	/// <summary>Outcome of one request: request id, action, refusal (None = done). Show <see cref="DrnCommsText.Reason"/>.</summary>
	public static event Action<Guid, DrnCommsAction, DrnCommsRefusal> Result;

	/// <summary>Raised for each new channel line (not for history). HUD may toast it; quiet lines (muted sender) are not raised.</summary>
	public static event Action<DrnChannelLine> LineArrived;

	public static int Revision { get; private set; }

	public static DrnCommsState State => state;
	public static bool Available => state?.Enabled == true;
	public static int Unread => state?.Unread ?? 0;
	public static int LettersWaiting => state?.LettersWaiting ?? 0;

	/// <summary>Channel lines received this visit, oldest first (at most 200).</summary>
	public static IReadOnlyList<DrnChannelLine> Lines => lines;

	/// <summary>The board last opened with Use, while the player stays near it.</summary>
	public static DrnBoardView Board => board;

	/// <summary>The board last asked for with Use (<see cref="Guid.Empty"/> before any), and when; the page shows loading or a retry until it answers.</summary>
	public static Guid BoardRequested { get; private set; }
	public static double BoardRequestedAt { get; private set; }

	/// <summary>The mailbox the player last used, so the Letters view can post and collect there.</summary>
	public static Guid Mailbox { get; private set; }

	/// <summary>The view the Messages page should switch to once (set by Use on a mailbox or board). Cleared by <see cref="TakeRequestedView"/>.</summary>
	public static DrnCommsView? RequestedView { get; private set; }

	public static DrnCommsView? TakeRequestedView()
	{
		var view = RequestedView;
		RequestedView = null;
		return view;
	}

	/// <summary>True while the player with this connection id spoke in nearby text chat within the last few seconds (HUD speech indicator).</summary>
	public static bool JustSpoke( Guid connection ) =>
		spoke.TryGetValue( connection, out var until ) && RealTime.NowDouble < until;

	/// <summary>True when <paramref name="account"/> is on the local player's block list.</summary>
	public static bool IsBlocked( long account ) => state?.Blocked.Any( p => p.Account == account ) == true;
	public static bool IsMuted( long account ) => state?.Muted.Any( p => p.Account == account ) == true;

	// ------------------------------------------------------------------ requests

	public static void RequestState() => Act( DrnCommsAction.State, 0, 0, "", "", "", Guid.Empty, Guid.NewGuid() );
	public static void SendMessage( long player, string body, Guid request ) => Act( DrnCommsAction.Send, player, 0, "", "", body, Guid.Empty, request );
	public static void MarkRead( string id, Guid request ) => Act( DrnCommsAction.Read, 0, 0, id ?? "", "", "", Guid.Empty, request );
	public static void Delete( string id, Guid request ) => Act( DrnCommsAction.Delete, 0, 0, id ?? "", "", "", Guid.Empty, request );
	public static void ClearRead( Guid request ) => Act( DrnCommsAction.ClearRead, 0, 0, "", "", "", Guid.Empty, request );
	public static void SetBlocked( long player, bool on, Guid request ) =>
		Act( on ? DrnCommsAction.Block : DrnCommsAction.Unblock, player, 0, "", "", "", Guid.Empty, request );
	public static void SetMuted( long player, bool on, Guid request ) =>
		Act( on ? DrnCommsAction.Mute : DrnCommsAction.Unmute, player, 0, "", "", "", Guid.Empty, request );
	public static void Say( DrnChannel channel, string id, string body, Guid request ) =>
		Act( DrnCommsAction.Channel, 0, (int)channel, id ?? "", "", body, Guid.Empty, request );
	public static void PostLetter( long player, string subject, string body, Guid request ) =>
		Act( DrnCommsAction.LetterPost, player, 0, "", subject, body, Mailbox, request );
	public static void HandLetter( long player, string subject, string body, Guid request ) =>
		Act( DrnCommsAction.LetterHand, player, 0, "", subject, body, Guid.Empty, request );
	public static void CollectLetters( Guid request ) => Act( DrnCommsAction.LetterCollect, 0, 0, "", "", "", Mailbox, request );
	public static void PinNotice( string title, string body, Guid request ) =>
		Act( DrnCommsAction.BoardPost, 0, 0, "", title, body, board?.Board ?? Guid.Empty, request );
	public static void RemoveNotice( string id, Guid request ) =>
		Act( DrnCommsAction.BoardRemove, 0, 0, id ?? "", "", "", board?.Board ?? Guid.Empty, request );

	private static void Act( DrnCommsAction action, long player, int value, string text, string subject, string body, Guid target, Guid request )
	{
		if ( Application.IsDedicatedServer || request == Guid.Empty ) return;
		DrnCommsHost.Act( (byte)action, player, value, text ?? "", subject ?? "", body ?? "", target, request );
	}

	/// <summary>Use on a mailbox: remember it, ask the host to collect, and show the Letters view.</summary>
	public static void OpenMailbox( Guid mailbox )
	{
		Mailbox = mailbox;
		if ( LettersWaiting > 0 ) CollectLetters( Guid.NewGuid() );
		ShowView( DrnCommsView.Letters );
	}

	/// <summary>Use on a board: ask the host for its notices and show the Board view.</summary>
	public static void OpenBoard( Guid target )
	{
		if ( board?.Board != target ) board = null;
		BoardRequested = target;
		BoardRequestedAt = RealTime.NowDouble;
		Act( DrnCommsAction.BoardOpen, 0, 0, "", "", "", target, Guid.NewGuid() );
		ShowView( DrnCommsView.Board );
	}

	/// <summary>Open the Messages page on its Letters tab. Never picks a recipient or sends anything (CityGuide postcard shortcuts).</summary>
	public static void OpenLetters() => ShowView( DrnCommsView.Letters );

	private static void ShowView( DrnCommsView view )
	{
		RequestedView = view;
		Revision++;
		Changed?.Invoke();
#if !SERVER
		if ( !DarkRPNext.Client.DrnMenu.ShowPage( "messages" ) )
			DarkRPNext.Client.DrnNotify.Show( DarkRPNext.Client.DrnNotifyKind.Info, "Open Messages in the menu to continue.", icon: "mail", seconds: 4 );
#endif
	}

	/// <summary>True while the local player stands within <paramref name="range"/> of the mailbox they last used.</summary>
	public static bool AtMailbox( float range = 200 ) =>
		Game.ActiveScene is { } scene && DrnMailbox.Find( scene, Mailbox ) is { } box && Player.FindLocalPlayer() is { } me && me.IsValid()
			&& me.WorldPosition.Distance( box.WorldPosition ) <= range;

	/// <summary>True while the local player stands within <paramref name="range"/> of the open board.</summary>
	public static bool AtBoard( float range = 200 ) =>
		board is not null && Game.ActiveScene is { } scene && DrnBulletinBoard.Find( scene, board.Board ) is { } b
			&& Player.FindLocalPlayer() is { } me && me.IsValid() && me.WorldPosition.Distance( b.WorldPosition ) <= range;

	// ------------------------------------------------------------------ from the host

	internal static void Receive( DrnCommsState next )
	{
		state = next;
		Revision++;
		Changed?.Invoke();
	}

	internal static void ReceiveResult( Guid request, DrnCommsAction action, DrnCommsRefusal refusal ) =>
		Result?.Invoke( request, action, refusal );

	internal static void ReceiveLine( DrnChannelLine line, bool quiet )
	{
		if ( line is null || line.Text is null ) return;
		if ( lines.Any( l => l.Unix == line.Unix && l.From == line.From && l.Text == line.Text && l.Channel == line.Channel && l.Id == line.Id ) ) return;
		lines.Add( line );
		if ( lines.Count > 200 ) lines.RemoveRange( 0, lines.Count - 200 );
		Revision++;
		Changed?.Invoke();
		if ( !quiet ) LineArrived?.Invoke( line );
	}

	internal static void ReceiveBoard( DrnBoardView view )
	{
		board = view;
		Revision++;
		Changed?.Invoke();
	}

	internal static void MarkSpoke( Guid connection, int seconds )
	{
		spoke[connection] = RealTime.NowDouble + seconds;
		if ( spoke.Count > 256 )
			foreach ( var old in spoke.Where( p => p.Value < RealTime.NowDouble ).Select( p => p.Key ).ToArray() ) spoke.Remove( old );
	}

	// ------------------------------------------------------------------ console (bindable; the page is the main way in)

	[ConCmd( "rp_messages", Help = "Open the Messages page in the menu." )]
	public static void MessagesCommand()
	{
#if !SERVER
		if ( !Application.IsDedicatedServer ) DarkRPNext.Client.DrnMenu.ShowPage( "messages" );
#endif
	}

	[ConCmd( "rp_pm", Help = "Private message: rp_pm <SteamID64 or name> <text>." )]
	public static void PmCommand( string player = "", string text = "" )
	{
		if ( Resolve( player ) is not { } account ) { Log.Info( "rp_pm: no online player matches." ); return; }
		SendMessage( account, text, Guid.NewGuid() );
	}

	[ConCmd( "rp_p", Help = "Say on your party channel: rp_p <text>." )]
	public static void PartyCommand( string text = "" ) => Say( DrnChannel.Party, "", text, Guid.NewGuid() );

	[ConCmd( "rp_b", Help = "Say on your business channel: rp_b <text>." )]
	public static void BusinessCommand( string text = "" ) => Say( DrnChannel.Business, "", text, Guid.NewGuid() );

	[ConCmd( "rp_block", Help = "Block a player's messages, letters and channel lines: rp_block <SteamID64 or name>." )]
	public static void BlockCommand( string player = "" )
	{
		if ( Resolve( player ) is { } account ) SetBlocked( account, true, Guid.NewGuid() );
	}

	private static long? Resolve( string text )
	{
		if ( string.IsNullOrWhiteSpace( text ) ) return null;
		if ( long.TryParse( text, out var id ) && id > 0 ) return id;
		return state?.Players.FirstOrDefault( p => p.Name.Equals( text, StringComparison.OrdinalIgnoreCase ) )?.Account
			?? state?.Players.FirstOrDefault( p => p.Name.StartsWith( text, StringComparison.OrdinalIgnoreCase ) )?.Account;
	}
}
