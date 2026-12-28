using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// The local, transient list of private replies. It owns no window: the M menu's Messages page lists them
/// (DrnMessagesReplies), and this component only keeps them, expires them, raises a card for a new one and answers the
/// reply key by opening that page.
/// </summary>
public sealed partial class PrivateReplies : PanelComponent, Component.ISceneStage
{
	internal enum QuoteKind { None, Payment, Purchase, Access, Builder }

	private static readonly (string Verb, QuoteKind Kind)[] ConfirmationCommands =
	[
		("rp_pay_confirm", QuoteKind.Payment),
		("rp_buy_confirm", QuoteKind.Purchase),
		("rp_access_confirm", QuoteKind.Access),
		("rp_builder_confirm", QuoteKind.Builder)
	];

	internal static string ReplyText( string suffix, string english )
	{
		var key = "drn.replies." + suffix;
		var phrase = Game.Language?.GetPhrase( key );
		return string.IsNullOrWhiteSpace( phrase ) || phrase == key ? english : phrase;
	}

	// Only ReceiveRoleplay supplies status-prefixed receipts. Reader content is always literal.
	private static string OperatorNotice( string text )
	{
		const string citizen = "An operator returned you to Citizen.";
		const string name = "An operator cleared your session RP name.";
		if ( string.IsNullOrEmpty( text ) || !DrnMenu.FrenchSelected() || !text.EndsWith( ".", StringComparison.Ordinal ) ) return text;

		var parts = text.Split( " | ", StringSplitOptions.None );
		if ( parts.Length is not (3 or 4) ) return text;
		if ( parts[0] is not ("Citizen" or "Courier") && !AddonMetadata.ValidId( parts[0] ) ) return text;
		if ( parts[1].Length < 2 || parts[1][0] != '$' || !char.IsAsciiDigit( parts[1][1] ) ) return text;
		if ( parts.Length == 4 && (parts[0] != "Courier" || !parts[2].StartsWith( "Drop at ", StringComparison.Ordinal ) ||
			!parts[2].Any( char.IsDigit ) || parts[2][8..].Any( c => !char.IsDigit( c ) && !" .,+-eE()".Contains( c ) )) ) return text;
		var body = parts[^1];
		var status = text[..^body.Length];
		const string hidden = "Following the server default. Your RP name is hidden from rp who.";
		const string visible = "Following the server default. Your RP name is visible to rp who.";
		// Server is rewording these without the console command (R-11 / U6-18). Accept both until it lands.
		const string hiddenList = "Following the server default. Your RP name is hidden from the player list.";
		const string visibleList = "Following the server default. Your RP name is visible in the player list.";
		if ( body is hidden or hiddenList ) return status + ReplyText( "defaultHidden", body );
		if ( body is visible or visibleList ) return status + ReplyText( "defaultVisible", body );
		if ( body == name ) return status + ReplyText( "operatorName", name );
		if ( body == citizen || body.StartsWith( citizen + " ", StringComparison.Ordinal ) )
		{
			if ( parts[0] != "Citizen" ) return text;
			var translated = ReplyText( "operatorCitizen", citizen );
			if ( body == citizen ) return status + translated;
			var appended = RejoinNotice( body[(citizen.Length + 1)..] );
			return appended == null ? text : status + translated + " " + appended;
		}
		const string cleared = "Return delay cleared for ";
		const string suffix = ". Other job requirements still apply.";
		if ( body.Length > cleared.Length + suffix.Length && body.StartsWith( cleared, StringComparison.Ordinal ) &&
			body.EndsWith( suffix, StringComparison.Ordinal ) )
		{
			var id = body[cleared.Length..^suffix.Length];
			if ( id == "drn.citizen" || !AddonMetadata.ValidId( id ) ) return text;
			return status + ReplyText( "rejoinCleared", "Return delay cleared for {0}. Other job requirements still apply." )
				.Replace( "{0}", id );
		}
		var notice = RejoinNotice( body );
		return notice == null ? text : status + notice;
	}

	// Match only the complete server notice, including the bounded canonical wait and destination.
	private static string RejoinNotice( string body )
	{
		const string unavailable = "Return to this job unavailable.";
		if ( body == unavailable ) return ReplyText( "rejoinUnavailable", unavailable );
		const string prefix = "Wait ";
		const string separator = "s before returning to ";
		if ( !body.StartsWith( prefix, StringComparison.Ordinal ) || !body.EndsWith( ".", StringComparison.Ordinal ) ) return null;
		var end = body.IndexOf( separator, StringComparison.Ordinal );
		if ( end <= prefix.Length || end + separator.Length >= body.Length - 1 ) return null;
		var digits = body[prefix.Length..end];
		var job = body[(end + separator.Length)..^1];
		if ( !int.TryParse( digits, out var seconds ) || seconds is < 1 or > 3600 ||
			seconds.ToString( System.Globalization.CultureInfo.InvariantCulture ) != digits ||
			job == "drn.citizen" || !AddonMetadata.ValidId( job ) ) return null;
		return ReplyText( "rejoinWait", "Wait {0}s before returning to {1}." )
			.Replace( "{0}", digits ).Replace( "{1}", job );
	}

	internal sealed class Entry
	{
		private readonly string original;
		internal string Text => Receipt ? OperatorNotice( original ) : original;
		internal double Expires { get; }
		internal string Confirmation { get; }
		internal QuoteKind Kind { get; }
		internal bool ReplacesReview { get; init; }
		internal bool Unread { get; set; }
		internal bool Receipt { get; }
		/// <summary>A quote whose command can still be used.</summary>
		internal bool Live => Confirmation != null && Kind != QuoteKind.None && RealTime.NowDouble < Expires;

		internal Entry( string text, double expires, string confirmation, QuoteKind kind, bool receipt )
		{
			original = text;
			Expires = expires;
			Confirmation = confirmation;
			Kind = kind;
			Receipt = receipt;
		}
	}

	private const int Kept = 4;
	private readonly List<Entry> entries = [];
	private bool waitingForFocus;
	private bool retired;
	private bool openRequested;
	private CityOverlay.Audience audience;
	private long replyAccount;
	internal int Revision { get; private set; }
	internal IReadOnlyList<Entry> Entries => waitingForFocus ? Array.Empty<Entry>() : entries;

	private static bool MenuShowing() =>
		Game.ActiveScene is { } scene && DrnMenu.IsOpen( scene );

	/// <summary>The reply list bound to the local session, or null.</summary>
	internal static PrivateReplies For( Scene scene ) => !scene.IsValid() || scene.IsDestroyed ? null
		: scene.GetAllComponents<PrivateReplies>().FirstOrDefault( view => view.audience != null && view.Bound() );

	internal static PrivateReplies Deliver( PrivateReplies view, GameManager owner, Guid id, string text, bool receipt )
	{
		if ( view.IsValid() && !view.Bound() ) view.Close();
		if ( !CityOverlay.HasSession( owner, id ) || string.IsNullOrWhiteSpace( text ) ||
			text.Length > 4096 || !double.IsFinite( RealTime.NowDouble ) ) return view;

		if ( !view.IsValid() || !view.Bound() )
		{
			var overlay = new GameObject( true, "Private replies" )
			{
				Flags = GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked
			};
			overlay.AddComponent<ScreenPanel>().ZIndex = 275;
			view = overlay.AddComponent<PrivateReplies>();
			view.audience = new( owner, Connection.Local, id );
			view.replyAccount = view.audience.Local.SteamId.Value;
			view.waitingForFocus = !DrnFocus.Has;
		}
		if ( !view.Bound() ) { view.Close(); return null; }

		view.Prune();
		var (command, kind) = receipt ? Confirmation( text ) : default;
		// A plain receipt that arrives while the M menu is open is that page's own result (Bought, Paid, Applied):
		// the page already shows it, so it is not a private reply. Quotes that need a review still arrive.
		if ( receipt && command == null && kind == QuoteKind.None && MenuShowing() ) return view;
		// The host keeps one quote per kind across all recipients or products.
		var replaced = kind != QuoteKind.None && view.entries.Any( row => row.Kind == kind && row.Confirmation != command );
		if ( kind != QuoteKind.None ) view.entries.RemoveAll( row => row.Kind == kind );
		// Repeat feedback replaces the adjacent identical row. Text is never evidence of another credit.
		if ( receipt && command == null && view.entries.Count > 0 && view.entries[0].Receipt && view.entries[0].Text == text )
			view.entries.RemoveAt( 0 );
		if ( view.entries.Count == Kept ) view.entries.RemoveAt( Kept - 1 );
		view.entries.Insert( 0, new Entry( text, RealTime.NowDouble + 30, command, kind, receipt ) { Unread = true, ReplacesReview = replaced } );
		view.Revision++;
		if ( !MenuShowing() ) Announce( view.entries[0] );
		return view;
	}

	// A new reply raises a card; the Messages page keeps it, with its Copy action. Settings · Notifications ·
	// Private reply alert turns these cards off.
	private static void Announce( Entry reply )
	{
		if ( DrnPlayerSettings.Effective( "notify.replyToast" ) == "off" ) return;
		var key = reply.Confirmation is null ? null : Shortcuts.Preferred;
		DrnNotify.Show( DrnNotifyKind.Info, reply.Text, string.IsNullOrEmpty( key ) ? null : $"Open replies: {key}",
			key: $"{DrnNotifyQueue.ReplyKey}:{reply.Text}", icon: "mail" );
	}

	// Called only by the owner-filtered cancellation receiver. Refusal text alone is never a revocation.
	internal static void RetirePayment( PrivateReplies view, GameManager owner, Guid recipient, Guid code )
	{
		if ( code == Guid.Empty || !view.IsValid() || view.audience is not { } target ||
			!ReferenceEquals( target.Owner, owner ) || target.Id != recipient || !view.Bound() ) return;

		var command = $"rp_pay_confirm {code:N}";
		if ( view.entries.RemoveAll( row => row.Kind == QuoteKind.Payment &&
			string.Equals( row.Confirmation, command, StringComparison.OrdinalIgnoreCase ) ) > 0 )
			view.Revision++;
	}

	// Only offer a copy shortcut for complete, known confirmation commands. Never execute them.
	private static (string Command, QuoteKind Kind) Confirmation( string text )
	{
		foreach ( var (verb, kind) in ConfirmationCommands )
		{
			var start = text.LastIndexOf( verb + " ", StringComparison.Ordinal );
			if ( start < 0 || (start > 0 && text[start - 1] != ' ') ) continue;
			var code = start + verb.Length + 1;
			if ( text.Length < code + 32 || !Guid.TryParseExact( text.Substring( code, 32 ), "N", out var id )
				|| id == Guid.Empty ) continue;
			var tail = text[(code + 32)..];
			if ( tail is "" or " within 30 seconds." or " within 30s." )
				return (text[start..(code + 32)], kind);
		}
		return default;
	}

	// A list outlives a focus loss only when it was delivered while the window had no focus.
	private bool Bound()
	{
		// An invalid session observed between ticks must stay retired even if it recovers before teardown.
		if ( retired || audience == null ) return false;
		if ( Scene == Game.ActiveScene && audience.IsBound && audience.Local.SteamId.Value == replyAccount &&
			(waitingForFocus || DrnFocus.Has) ) return true;

		retired = true;
		return false;
	}

	// Binding availability only. Help must still check the live reader and input owner.
	// P and F6 now mean "primary ready" and "alternate ready"; Keys carries the player's own bindings.
	internal readonly record struct ReplyBindings( bool P, bool F6, string Keys = null )
	{
		internal string Preferred => Keys ?? (P ? "P" : "");
	}

	internal static ReplyBindings Shortcuts => new(
		DrnControls.State( DrnControl.PrivateReplies ) == DrnControlState.Ready,
		DrnControls.State( DrnControl.PrivateRepliesAlternate ) == DrnControlState.Ready,
		DrnControls.Labels( DrnControl.PrivateReplies, DrnControl.PrivateRepliesAlternate ) );

	private static string cachedReplyKeys = "";
	private static double replyKeysReadAt = double.NegativeInfinity;

	/// <summary>
	/// Rewrites legacy "F6" mentions in guide text to the player's current reply keys, or to
	/// "Read replies" when none is bound. F-keys never reach game input, so a literal F6 is never right.
	/// </summary>
	internal static string WithReplyKeys( string text )
	{
		if ( string.IsNullOrEmpty( text ) || !text.Contains( "F6", StringComparison.Ordinal ) ) return text;
		var now = RealTime.NowDouble;
		if ( !(now - replyKeysReadAt < 0.5) )
		{
			cachedReplyKeys = Shortcuts.Preferred ?? "";
			replyKeysReadAt = now;
		}
		var keys = cachedReplyKeys;
		if ( keys.Length > 0 ) return text.Replace( "P or F6", keys ).Replace( "F6", keys );
		return text.Replace( "Use P or F6 only if unbound.", "" ).Replace( "or use P or F6 if unbound", "" )
			.Replace( " (F6)", "" ).Replace( " [F6]", "" ).Replace( "(F6, ", "(" )
			.Replace( "Press F6 or Esc", "Press Esc" ).Replace( "press F6", "choose Read replies" ).Replace( "Press F6", "Choose Read replies" )
			.Replace( "Open F6", "Open private replies" ).Replace( "open F6", "open private replies" )
			.Replace( "in F6", "in private replies" ).Replace( "with F6", "with Read replies" )
			.Replace( "F6", "private replies" ).Trim();
	}
	/// <summary>True on the frame either reply key is pressed. Menus use it to yield to Private replies.</summary>
	internal static bool KeyPressed => ReplyPressed();

	// DrnControls applies exact modifiers, conflicts, Off and text-field rules.
	private static bool ReplyPressed() =>
		DrnControls.Pressed( DrnControl.PrivateReplies ) || DrnControls.Pressed( DrnControl.PrivateRepliesAlternate );
	private static bool Typing => InputFocus.Current is TextEntry || InputFocus.Next is TextEntry ||
		Input.Pressed( "Chat" );

	// The list has no window, so nothing is ever covered. Kept until the callers are tidied.
	internal bool CoversEditor => false;
	internal static bool CoversQuote( Scene scene ) => false;

	/// <summary>The reply key belongs to this list on this frame.</summary>
	internal bool HandlesInput => Bound() && DrnFocus.Has && !Typing && ReplyPressed();

	// A new private reply can replace the route ticket even when the picker stays open.
	internal static (PrivateReplies Panel, int Revision) DisplayState( Scene scene )
	{
		var view = For( scene );
		return (view, view?.Revision ?? 0);
	}

	/// <summary>Unread private replies for the local player (the rows Messages counts).
	/// Home shows it as a notification count.</summary>
	internal static int UnreadCount( Scene scene ) => For( scene )?.entries.Count( row => row.Unread ) ?? 0;

	/// <summary>Set while the Messages page is asked to open on its Replies tab; the page clears it.</summary>
	internal static bool RepliesRequested { get; set; }

	/// <summary>Home's Open: the Messages page's reply list. False when there is nothing to show.</summary>
	internal static bool OpenFromMenu( Scene scene )
	{
		if ( For( scene ) is not { entries.Count: > 0 } || Typing || Input.EscapePressed ) return false;
		RepliesRequested = true;
		if ( DrnMenu.ShowPage( "messages" ) ) return true;
		RepliesRequested = false;
		return false;
	}

	/// <summary>The reply list is on screen: everything in it has been seen.</summary>
	internal void MarkRead()
	{
		foreach ( var row in entries ) row.Unread = false;
	}

	internal void Dismiss( Entry item )
	{
		if ( Bound() && entries.Remove( item ) ) Revision++;
	}

	internal void Clear()
	{
		if ( !Bound() || entries.Count == 0 ) return;
		entries.Clear();
		Revision++;
	}

	/// <summary>Copies a live review's command. It is never run for the player. False when it could not be copied.</summary>
	internal bool Copy( Entry item )
	{
		if ( !Bound() || !entries.Contains( item ) || !item.Live ) return false;
		try
		{
			// The engine returns void, so a normal return only confirms the attempt.
			Clipboard.SetText( item.Confirmation );
			return true;
		}
		catch ( System.Exception )
		{
			return false;
		}
	}

	private void Prune()
	{
		var now = RealTime.NowDouble;
		if ( entries.RemoveAll( row => now >= row.Expires ) > 0 ) Revision++;
	}

	void Component.ISceneStage.Start()
	{
		if ( !Bound() ) { Close(); return; }
		Prune();
		if ( entries.Count == 0 ) { Close(); return; }
		if ( waitingForFocus )
		{
			if ( !DrnFocus.Has ) return;
			waitingForFocus = false;
			Revision++;
		}
		if ( HandlesInput )
		{
			// Open on a later frame: menus stand aside for the key on the frame it is pressed.
			openRequested = true;
			Input.Suppressed = true;
			return;
		}
		if ( !openRequested ) return;
		openRequested = false;
		OpenFromMenu( Scene );
	}

	protected override void OnTreeBuilt()
	{
		base.OnTreeBuilt();
		if ( !Panel.IsValid() ) return;
		Panel.Style.PointerEvents = PointerEvents.None;
	}

	private void Close()
	{
		if ( audience == null ) return;
		Release();
		GameObject.Destroy();
	}

	private void Release()
	{
		entries.Clear();
		audience = null;
		replyAccount = 0;
		Revision++;
	}

	protected override void OnDestroy()
	{
		Release();
		base.OnDestroy();
	}
}
