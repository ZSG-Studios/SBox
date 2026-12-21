using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>One local, transient receipt list, independent of the active guide or editor.</summary>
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

	private static bool EnglishController
	{
		get
		{
			var language = Game.Language?.SelectedCode;
			return Input.UsingController && (string.Equals( language, "en", StringComparison.OrdinalIgnoreCase ) ||
				language?.StartsWith( "en-", StringComparison.OrdinalIgnoreCase ) == true);
		}
	}


	private static string ReplyText( string suffix, string english )
	{
		if ( EnglishController )
		{
			if ( suffix == "collapse" ) return "Back";
			if ( suffix == "filterKeys" ) return "Choose a category to filter replies";
			if ( suffix == "lifetime" ) return "Newest first. Replies disappear after 30 seconds.";
		}
		var key = "drn.replies." + suffix;
		var phrase = Game.Language?.GetPhrase( key );
		var text = string.IsNullOrWhiteSpace( phrase ) || phrase == key ? english : phrase;
		// Both supported Back phrases use this optional segment before localized Escape.
		return suffix == "collapse" && Shortcuts.Preferred.Length == 0
			? text.Replace( "F6 / ", "" ) : text;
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
		if ( parts[1].Length < 2 || parts[1][0] != '$' || !int.TryParse( parts[1][1..], out var balance ) ||
			balance < 0 || parts[1] != $"${balance}" ) return text;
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
		internal bool NewThisVisit { get; set; }
		internal object Anchor { get; } = new();
		// The old list clears its @refs after the replacement has captured its own.
		// Bind Razor to the slots for this exact list, even when the entry survives.
		internal sealed class RowSlots
		{
			internal int Revision { get; init; }
			internal Panel SelectButton { get; set; }
			internal Panel Row { get; set; }
			internal Panel Heading { get; set; }
			internal Panel DismissButton { get; set; }
			internal Panel CapacityButton { get; set; }
			internal Panel CopyButton { get; set; }
		}

		private RowSlots slots = new();
		internal RowSlots ControlsFor( int displayed )
		{
			if ( slots.Revision != displayed ) slots = new RowSlots { Revision = displayed };
			return slots;
		}
		internal Panel SelectButton => slots.SelectButton;
		internal Panel Row { get => slots.Row; set => slots.Row = value; }
		internal Panel Heading { get => slots.Heading; set => slots.Heading = value; }
		internal Panel DismissButton { get => slots.DismissButton; set => slots.DismissButton = value; }
		internal Panel CapacityButton { get => slots.CapacityButton; set => slots.CapacityButton = value; }
		internal Panel CopyButton { get => slots.CopyButton; set => slots.CopyButton = value; }
		internal bool Receipt { get; }

		internal Entry( string text, double expires, string confirmation, QuoteKind kind, bool receipt )
		{
			original = text;
			Expires = expires;
			Confirmation = confirmation;
			Kind = kind;
			Receipt = receipt;
		}
	}

	private readonly List<Entry> entries = [];
	private bool waitingForFocus;
	private bool retired;
	internal IReadOnlyList<Entry> Entries => waitingForFocus ? Array.Empty<Entry>() : entries;
	private CityOverlay.Audience audience;
	private long replyAccount;
	private sealed class ListSlots
	{
		internal int Revision { get; init; }
		internal Panel List { get; set; }
	}

	private ListSlots listSlots = new();
	private Panel list { get => listSlots.List; set => listSlots.List = value; }
	private ListSlots ListFor( int displayed )
	{
		if ( listSlots.Revision != displayed ) listSlots = new ListSlots { Revision = displayed };
		return listSlots;
	}
	private Panel ClearButton { get; set; }
	private Panel OpenButton { get; set; }
	private int previewGeneration;

	private (CityOverlay Overlay, int Generation, string Language, object TaskKey, bool Editing) PreviewContext
	{
		get
		{
			var overlay = CityOverlay.ActiveOverlay( Scene );
			return (overlay, previewGeneration, Game.Language?.SelectedCode, (overlay as DrnMenuShell)?.ReplyTaskKey,
				overlay is DrnMenuShell && Typing);
		}
	}

	private bool SamePreview( (CityOverlay Overlay, int Generation, string Language, object TaskKey, bool Editing) shown ) =>
		!expanded && Current() && !shown.Editing && shown.Generation == previewGeneration &&
		shown.Language == Game.Language?.SelectedCode && ReferenceEquals( shown.Overlay, CityOverlay.ActiveOverlay( Scene ) ) &&
		ReferenceEquals( shown.TaskKey, (shown.Overlay as DrnMenuShell)?.ReplyTaskKey );
	private Panel BackButton { get; set; }
	private Panel returnTarget;
	private Panel lastFocus;
	private bool focusBack;
	private double emptyUntil;
	private bool reviewExpired;
	private bool expanded;
	private int revision;
	private int capacityAttempt;
	private int copyAttempt;
	private string copyLocale = Game.Language?.SelectedCode;
	private (object Anchor, int Revision, string Language, bool Failed)? copyFeedback;
	private int? capacityUnavailableAt;
	internal int ReceiptRevision { get; private set; }

	private static bool MenuShowing() =>
		Game.ActiveScene is { } scene && DrnMenu.IsOpen( scene );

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
		view.RememberReplyFocus();
		view.emptyUntil = 0;
		var hadVisible = view.expanded && view.entries.Any( view.InGroup );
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
		if ( view.entries.Count == 4 ) view.entries.RemoveAt( 3 );
		var incoming = new Entry( text, RealTime.NowDouble + 30, command, kind, receipt ) { NewThisVisit = view.expanded, ReplacesReview = replaced };
		incoming.Unread = !view.expanded || view.detailAnchor != null || !view.InGroup( incoming ) ||
			(view.focusReply != null && !view.entries.Any( row => ReferenceEquals( row.Anchor, view.focusReply ) ));
		view.entries.Insert( 0, incoming );
		view.CheckEmptyGroup( hadVisible );
		view.revision++;
		if ( receipt ) view.ReceiptRevision++;
		return view;
	}

	// Called only by the owner-filtered cancellation receiver. Refusal text alone is never a revocation.
	internal static void RetirePayment( PrivateReplies view, GameManager owner, Guid recipient, Guid code )
	{
		if ( code == Guid.Empty || !view.IsValid() || view.audience is not { } target ||
			!ReferenceEquals( target.Owner, owner ) || target.Id != recipient || !view.Bound() ) return;

		var command = $"rp_pay_confirm {code:N}";
		var item = view.entries.FirstOrDefault( row => row.Kind == QuoteKind.Payment &&
			string.Equals( row.Confirmation, command, StringComparison.OrdinalIgnoreCase ) );
		if ( item == null ) return;

		// Remove the selectable code as well as Copy. The normal list revision retires captured actions.
		view.RememberReplyFocus();
		var wasVisible = view.expanded && view.InGroup( item );
		view.entries.Remove( item );
		if ( view.copyFeedback is { } feedback && ReferenceEquals( feedback.Anchor, item.Anchor ) )
			view.copyFeedback = null;
		if ( view.entries.Count == 0 ) view.emptyUntil = item.Expires;
		view.CheckEmptyGroup( wasVisible );
		view.revision++;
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

	// Blur retires displayed rows. Only arrivals during blur may wait for this same window.
	private bool Bound()
	{
		// An invalid session observed between ticks must stay retired even if it recovers before teardown.
		if ( retired || audience == null ) return false;
		if ( Scene == Game.ActiveScene && audience.IsBound && audience.Local.SteamId.Value == replyAccount &&
			(waitingForFocus || DrnFocus.Has) ) return true;

		retired = true;
		return false;
	}

	private bool Current() => !waitingForFocus && Bound() && !CityOverlay.ReportOpen( Scene );

	partial void CheckReplyRoot( ref bool available );

	private bool ReplyInputAvailable()
	{
		var available = true;
		CheckReplyRoot( ref available );
		return available;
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

	// CityOverlay runs at the same stage. Resolve reply keys before menu suppression.
	internal bool HandlesInput => Bound() && ReplyInputAvailable() && DrnFocus.Has && !CityOverlay.ReportOpen( Scene ) && !Typing && (expanded || ReplyPressed());

	// A field can regain focus before the next tick collapses the reader.
	internal bool CoversEditor => expanded && Current() && ReplyInputAvailable();
	internal static bool CoversQuote( Scene scene ) =>
		scene.GetAllComponents<PrivateReplies>().Any( reply => reply.CoversEditor );

	// A new private reply can replace the route ticket even when the picker stays open.
	internal static (PrivateReplies Panel, int Revision) DisplayState( Scene scene )
	{
		if ( !scene.IsValid() || scene.IsDestroyed ) return default;
		var view = scene.GetAllComponents<PrivateReplies>().FirstOrDefault( panel => panel.audience != null );
		return (view, view?.revision ?? 0);
	}

	/// <summary>Unread private replies for the local player, whether or not the menu or the reader is open
	/// (the same rows the unread chip counts). Home shows it as a notification count.</summary>
	internal static int UnreadCount( Scene scene ) =>
		DisplayState( scene ).Panel is { } view ? view.entries.Count( row => row.Unread ) : 0;

	/// <summary>Open the reader from a menu button (Home's Open), with the same guards as the reply key.
	/// Returns false when nothing opened (no replies, typing, Escape held, or the reader cannot take input).</summary>
	internal static bool OpenFromMenu( Scene scene )
	{
		var (view, displayed) = DisplayState( scene );
		if ( view == null ) return false;
		view.OpenReplies( displayed, false );
		return view.expanded;
	}

	private enum ReplyGroup { All, Results, Messages, Reviews }
	private static readonly ReplyGroup[] Groups = [ReplyGroup.All, ReplyGroup.Results, ReplyGroup.Messages, ReplyGroup.Reviews];
	private readonly Panel[] filterButtons = new Panel[Groups.Length];
	private ReplyGroup group;
	private bool newOnly;
	private Panel NewFilter { get; set; }
	private Panel ResetFilters { get; set; }
	private string FilterLabel => newOnly
		? $"{GroupLabel( group )} · {ReplyText( "newGroup", "New only" )}"
		: GroupLabel( group );
	private (int Revision, ReplyGroup Group, bool NewOnly, string Language, float Offset, object Anchor, int Direction, object Detail)? coveredList;
	private object focusReply;
	private (int Revision, string Language, float Offset, int Direction, bool Positioned)? restoreScroll;

	private static string GroupLabel( ReplyGroup choice ) => choice switch
	{
		ReplyGroup.Results => ReplyText( "results", "Results" ),
		ReplyGroup.Messages => ReplyText( "messages", "Messages" ),
		ReplyGroup.Reviews => ReplyText( "reviews", "Quotes and reviews" ),
		_ => ReplyText( "all", "All types" )
	};

	private bool InGroup( Entry item ) => (!newOnly || item.NewThisVisit) && (group switch
	{
		ReplyGroup.All => true,
		ReplyGroup.Results => item.Receipt && item.Confirmation == null,
		ReplyGroup.Messages => !item.Receipt,
		ReplyGroup.Reviews => item.Confirmation != null,
		_ => false
	});

	// Keep only an opaque identity. A new arrival must not redirect a visible action.
	private object detailAnchor;

	private Entry SelectedEntry() =>
		entries.FirstOrDefault( row => ReferenceEquals( row.Anchor, detailAnchor ) && InGroup( row ) )
		?? entries.FirstOrDefault( InGroup );

	private void ReconcileDetail()
	{
		if ( !expanded ) return;
		var next = SelectedEntry();
		detailAnchor = next?.Anchor;
		if ( next != null && !waitingForFocus && !CityOverlay.ReportOpen( Scene ) ) next.Unread = false;
	}

	private bool OwnsControl( Panel control ) =>
		control.IsValid() && !control.IsDeleting && control.IsVisible &&
		control.AncestorsAndSelf.Contains( Panel ) && !CityOverlay.LeavingFocus( control );

	private bool DetailControl( Entry item, Panel control ) =>
		ReferenceEquals( item, SelectedEntry() ) && item.Row.IsValid() && !item.Row.IsDeleting &&
		list.IsValid() && item.Row.Parent == list && OwnsControl( control ) &&
		control.AncestorsAndSelf.Contains( item.Row );

	private void SelectEntry( Entry item, int displayed, string language )
	{
		if ( !CanUse( displayed ) || language != Game.Language?.SelectedCode ||
			!entries.Contains( item ) || !InGroup( item ) || !OwnsControl( item.SelectButton ) ) return;
		detailAnchor = item.Anchor;
		item.Unread = false;
		restoreScroll = null;
		focusReply = item.Anchor;
		focusBack = true;
		lastFocus = null;
		list = null;
		revision++;
	}


	private void ChangeFilter( int displayed, string language, ReplyGroup? choice, bool reset = false )
	{
		if ( !CanUse( displayed ) || language != Game.Language?.SelectedCode ||
			(choice is { } value && (uint)value >= filterButtons.Length) ) return;
		var source = reset ? ResetFilters : choice.HasValue ? filterButtons[(int)choice.Value] : NewFilter;
		if ( !OwnsControl( source ) ) return;
		if ( reset )
		{
			if ( entries.Any( InGroup ) ) return;
			group = ReplyGroup.All;
			newOnly = false;
		}
		else if ( choice is { } category )
		{
			if ( category == group ) return;
			group = category;
		}
		else newOnly = !newOnly;
		ReconcileDetail();
		restoreScroll = null;
		focusReply = null;
		focusBack = false;
		lastFocus = null;
		revision++;
		if ( reset && OwnsControl( filterButtons[0] ) ) filterButtons[0].Focus();
	}

	private static string Category( Entry item ) => item.Kind switch
	{
		QuoteKind.Payment => ReplyText( "payment", "Payment quote" ),
		QuoteKind.Purchase => ReplyText( "purchase", "Purchase quote" ),
		_ when item.Confirmation != null => ReplyText( "review", "Confirmation request" ),
		_ when item.Receipt => ReplyText( "result", "Result" ),
		_ => ReplyText( "message", "Message" )
	};

	private void OpenReplies( int displayed, bool button )
	{
		if ( expanded || displayed != revision || !Current() || !ReplyInputAvailable() || Typing || Input.EscapePressed ||
			entries.Count == 0 || !(RealTime.NowDouble < entries[^1].Expires) ||
			(button && (!OpenButton.IsValid() || CityOverlay.LeavingFocus( OpenButton ))) ) return;

		DrnMenu.RememberPageFocus( Scene );
		var target = InputFocus.Next ?? InputFocus.Current;
		returnTarget = target.IsValid() && CityOverlay.OwnsOverlayFocus( Scene, target ) ? target : null;
		var covered = coveredList;
		coveredList = null;
		focusReply = covered?.Anchor;
		group = covered?.Group ?? ReplyGroup.All;
		newOnly = covered?.NewOnly ?? false;
		foreach ( var item in entries )
		{
			item.NewThisVisit = item.Unread || (covered.HasValue && item.NewThisVisit);
		}
		detailAnchor = covered?.Detail ?? covered?.Anchor;
		var opening = SelectedEntry();
		detailAnchor = opening?.Anchor;
		if ( opening != null && (covered == null || covered.Value.Revision == displayed) ) opening.Unread = false;
		if ( focusReply == null && covered is { } prior && prior.Revision == displayed && prior.Language == Game.Language?.SelectedCode &&
			(prior.Offset > 0 || prior.Direction != 0) && entries.Any( InGroup ) )
			restoreScroll = (revision + 1, prior.Language, prior.Offset, prior.Direction, false);
		expanded = true;
		focusBack = true;
		revision++;
	}

	private void Back( int displayed )
	{
		if ( expanded && displayed == revision && Current() && ReplyInputAvailable() && !Typing && !Input.EscapePressed &&
			OwnsControl( BackButton ) ) Collapse( returnFocus: true );
	}

	private void Dismiss( Entry item, int displayed )
	{
		if ( !CanUse( displayed ) || !DetailControl( item, item.DismissButton ) ||
			!entries.Remove( item ) ) return;
		// Keep only the empty view up to the last row's original deadline.
		focusReply = null;
		emptyUntil = entries.Count == 0 ? item.Expires : 0;
		CheckEmptyGroup( true );
		focusBack = true;
		revision++;
	}

	private object FocusedReply()
	{
		var focus = InputFocus.Next ?? InputFocus.Current;
		if ( !expanded || !list.IsValid() || !focus.IsValid() || !focus.AncestorsAndSelf.Contains( list ) ) return null;
		return entries.FirstOrDefault( item => InGroup( item ) && item.Row.IsValid() &&
			focus.AncestorsAndSelf.Contains( item.Row ) )?.Anchor;
	}

	private (Entry Item, Panel Button, Panel Root, int Revision, string Language)? pendingPicker;

	// Only passive changes carry a focused picker forward. Selection still opens the detail.
	private void RememberPickerFocus()
	{
		var button = InputFocus.Current;
		var prior = pendingPicker;
		pendingPicker = null;
		if ( !expanded || Typing || !Current() ) return;
		if ( InputFocus.Next.IsValid() && InputFocus.Next != button ) return;
		var item = button.IsValid() && OwnsControl( button )
			? entries.FirstOrDefault( row => ReferenceEquals( row.SelectButton, button ) && InGroup( row ) )
			: null;
		if ( item != null )
			pendingPicker = (item, button, Panel, revision + 1, Game.Language?.SelectedCode);
		else if ( prior is { } saved && saved.Revision == revision && !button.IsValid() &&
			saved.Language == Game.Language?.SelectedCode && ReferenceEquals( saved.Root, Panel ) )
			pendingPicker = (saved.Item, saved.Button, saved.Root, revision + 1, saved.Language);
	}

	private void RestorePickerFocus()
	{
		if ( pendingPicker is not { } saved ) return;
		pendingPicker = null;
		var focus = InputFocus.Current;
		if ( saved.Revision != revision || saved.Language != Game.Language?.SelectedCode ||
			!ReferenceEquals( saved.Root, Panel ) || !Current() || !expanded || Typing ||
			(focus.IsValid() && !ReferenceEquals( focus, saved.Button )) ||
			(InputFocus.Next.IsValid() && !ReferenceEquals( InputFocus.Next, saved.Button )) ||
			!entries.Contains( saved.Item ) || !InGroup( saved.Item ) || entries.Count( InGroup ) < 2 ) return;
		if ( listSlots.Revision != revision )
		{
			pendingPicker = saved;
			return;
		}
		var target = saved.Item.SelectButton;
		if ( !ReferenceEquals( target, saved.Button ) && OwnsControl( target ) && CanUse( revision ) )
			target.Focus();
	}

	private void RememberReplyFocus()
	{
		if ( !expanded ) return;
		RememberPickerFocus();
		focusReply ??= FocusedReply();
		if ( focusReply != null ) list = null;
	}

	// The list is keyed by revision. Resolve the original row only after the new tree is mounted.
	private void RestoreReplyFocus()
	{
		if ( focusReply == null || !list.IsValid() || !BackButton.IsValid() ) return;
		var focus = InputFocus.Next ?? InputFocus.Current;
		if ( focus.IsValid() && focus != BackButton )
		{
			focusReply = null;
			return;
		}
		var item = entries.FirstOrDefault( row => ReferenceEquals( row.Anchor, focusReply ) && InGroup( row ) );
		if ( item == null || !(RealTime.NowDouble < item.Expires) )
		{
			focusReply = null;
			BackButton.Focus();
			return;
		}
		var heading = item.Heading;
		if ( !MeasuredList ) return;
		focusReply = null;
		if ( !heading.IsValid() || !heading.AncestorsAndSelf.Contains( list ) ||
			heading.Box.Rect == default || !heading.Focus() ) BackButton.Focus();
	}

	internal bool HasCoveredList => coveredList.HasValue && Bound();

	internal void CollapseForReport()
	{
		previewGeneration++;
		if ( !expanded ) return;
		// Keep an opaque identity, never a detached panel, message or confirmation code.
		var offset = ReaderOffset;
		coveredList = (revision + 1, group, newOnly, Game.Language?.SelectedCode, offset, FocusedReply() ?? focusReply, NavigationDirection(), detailAnchor);
		list = null;
		Collapse();
	}

	internal void Collapse( bool returnFocus = false )
	{
		if ( !expanded ) return;
		expanded = false;
		pendingPicker = null;
		detailAnchor = null;
		focusReply = null;
		restoreScroll = null;
		group = ReplyGroup.All;
		newOnly = false;
		reviewExpired = false;
		revision++;
		focusBack = false;
		lastFocus = null;
		// An overlay can hide or retire the opener while the reader still holds focus.
		var restore = returnFocus && !Typing && Current() && returnTarget.IsValid() &&
			!returnTarget.IsDeleting && returnTarget.IsVisible && CityOverlay.OwnsOverlayFocus( Scene, returnTarget );
		DrnMenu.ResumeAfterCover( Scene, restore ? Panel : null );
		if ( restore && returnTarget.IsValid() && !DrnMenu.IsOpen( Scene ) &&
			CityOverlay.OwnsOverlayFocus( Scene, returnTarget ) &&
			(InputFocus.Next ?? InputFocus.Current)?.AncestorsAndSelf.Contains( Panel ) == true )
			returnTarget.Focus();
		CityOverlay.ReleaseOwnedFocus( Panel );
		returnTarget = null;
	}

	private void CheckEmptyGroup( bool hadVisible )
	{
		var previousDetail = detailAnchor;
		ReconcileDetail();
		if ( expanded && previousDetail != null && detailAnchor != null && !ReferenceEquals( previousDetail, detailAnchor ) )
		{
			// Expiry or eviction replaced the open message. Its scroll offset and page buttons belong to the old text.
			restoreScroll = null;
			if ( NavigationDirection() != 0 ) focusBack = true;
			list = null;
		}
		if ( !hadVisible || !expanded || entries.Any( InGroup ) ) return;
		// A disappearing row must not reveal another category or mark it read.
		var lostRowFocus = focusReply != null;
		focusReply = null;
		restoreScroll = null;
		lastFocus = null;
		var focus = InputFocus.Next ?? InputFocus.Current;
		focusBack = lostRowFocus || !focus.IsValid() || focus == PreviousButton || focus == NextButton ||
			(list.IsValid() && focus.AncestorsAndSelf.Contains( list ));
		list = null;
	}

	private void Prune()
	{
		var now = RealTime.NowDouble;
		if ( entries.Count == 0 ) return;
		var previous = entries.Count;
		var hadVisible = expanded && entries.Any( InGroup );
		for ( var index = entries.Count - 1; index >= 0; index-- )
		{
			if ( now < entries[index].Expires ) continue;
			if ( previous == entries.Count ) RememberReplyFocus();
			if ( entries[index].Confirmation != null ) reviewExpired = true;
			entries.RemoveAt( index );
		}
		if ( previous != entries.Count )
		{
			CheckEmptyGroup( hadVisible );
			revision++;
			// Only the oldest entries expire. Clamp the old offset against the remaining results.
			var direction = NavigationDirection();
			if ( direction != 0 && MeasuredList && entries.Any( InGroup ) )
			{
				restoreScroll = (revision, Game.Language?.SelectedCode, ReaderOffset, direction, false);
				list = null;
			}
		}
	}

	private bool CanUse( int displayed )
	{
		if ( displayed != revision ) return false;
		if ( !Bound() || Typing )
		{
			Collapse();
			return false;
		}
		return !waitingForFocus && expanded && ReplyInputAvailable() && !CityOverlay.ReportOpen( Scene ) && displayed == revision &&
			entries.Count > 0 && RealTime.NowDouble < entries[^1].Expires && !Input.EscapePressed;
	}

	private static bool LiveReview( Entry item ) =>
		item is { Confirmation: not null, Kind: QuoteKind.Payment or QuoteKind.Purchase or QuoteKind.Access or QuoteKind.Builder }
		&& RealTime.NowDouble < item.Expires;

	private Entry CapacityReview
	{
		get
		{
#if !SERVER
			if ( !expanded || !Current() || Typing || Input.EscapePressed ||
				entries.Count == 0 || !(RealTime.NowDouble < entries[^1].Expires) ) return null;
			// Unrelated newer replies do not replace the retained purchase.
			var purchase = entries.FirstOrDefault( row => row.Kind == QuoteKind.Purchase );
			return LiveReview( purchase ) && ReferenceEquals( purchase, SelectedEntry() ) && DarkRPNext.Api.InventoryActions.CanReadInventory()
				? purchase : null;
#else
			return null;
#endif
		}
	}

	private void ReadCapacity( Entry item, int displayed, int attempt )
	{
		if ( attempt != capacityAttempt || !CanUse( displayed ) || !LiveReview( item ) || item.Kind != QuoteKind.Purchase ||
			!entries.Contains( item ) || !InGroup( item ) ||
			!DetailControl( item, item.CapacityButton ) || !ReferenceEquals( CapacityReview, item ) ) return;

		// Retire this click without changing the receipt revision, scroll or quote deadline.
		capacityAttempt++;
		capacityUnavailableAt = null;
#if !SERVER
		if ( !DarkRPNext.Api.InventoryActions.TryRequestCapacity( DrnMenu.FrenchSelected() ) )
			capacityUnavailableAt = displayed;
#endif
	}

	private int NavigationDirection()
	{
		var focus = InputFocus.Next ?? InputFocus.Current;
		if ( !expanded || !focus.IsValid() ) return 0;
		return focus == PreviousButton ? -1 : focus == NextButton ? 1 : 0;
	}

	private void RestoreNavigation( Panel focus )
	{
		if ( restoreScroll is not { } saved ) return;
		var button = saved.Direction < 0 ? PreviousButton : NextButton;
		if ( saved.Revision != revision || saved.Language != Game.Language?.SelectedCode ||
			Input.Keyboard.Pressed( "TAB" ) || Input.Keyboard.Pressed( "PGUP" ) || Input.Keyboard.Pressed( "PGDN" ) ||
			Input.Keyboard.Pressed( "UPARROW" ) || Input.Keyboard.Pressed( "DOWNARROW" ) ||
			(focus.IsValid() && focus != BackButton && (saved.Direction == 0 || focus != button)) )
		{
			restoreScroll = null;
			return;
		}
		if ( !MeasuredList ) return;
		restoreScroll = null;
		if ( !saved.Positioned )
		{
			RestoreOffset( saved.Offset );
			if ( saved.Direction == 0 ) return;
			// The clamped offset determines which edge buttons Razor can mount next.
			restoreScroll = (revision, saved.Language, saved.Offset, saved.Direction, true);
			return;
		}
		var pages = Pages();
		var available = saved.Direction < 0 ? pages.Previous >= 0 : pages.Next < pages.Total;
		if ( available && button.IsValid() && button.AncestorsAndSelf.Contains( Panel ) &&
			(focus == button || button.Focus()) ) return;
		if ( BackButton.IsValid() ) BackButton.Focus();
	}

	partial void ScrollPage( int direction );

	void Component.ISceneStage.Start()
	{
		if ( !Bound() ) { Close(); return; }
		Prune();
		UpdateUnreadNotice();
		// Retire old callbacks across language round trips without rebuilding the reader list.
		var language = Game.Language?.SelectedCode;
		if ( copyLocale != language )
		{
			copyLocale = language;
			copyAttempt++;
		}
		if ( copyFeedback is { } result && (result.Language != language || result.Revision != revision || !expanded ||
			!entries.Any( row => ReferenceEquals( row.Anchor, result.Anchor ) && InGroup( row ) && LiveReview( row ) )) )
			copyFeedback = null;
		if ( entries.Count == 0 && !(expanded && RealTime.NowDouble < emptyUntil) ) { Close(); return; }
		if ( waitingForFocus )
		{
			if ( !DrnFocus.Has ) return;
			waitingForFocus = false;
			revision++;
		}
		if ( CityOverlay.ReportOpen( Scene ) ) { pendingPicker = null; RetireReplyRoot(); return; }
		if ( !ReplyInputAvailable() ) { pendingPicker = null; return; }
		if ( Typing || Input.EscapePressed )
		{
			if ( expanded )
			{
				Collapse( returnFocus: !Typing );
				if ( !Typing )
				{
					Input.EscapePressed = false;
					Input.Suppressed = true;
				}
			}
			return;
		}
		if ( ReplyPressed() )
		{
			if ( expanded ) Collapse( returnFocus: true );
			else OpenReplies( revision, false );
			Input.Suppressed = true;
		}
		if ( !expanded ) return;
		if ( focusBack && BackButton.IsValid() )
		{
			focusBack = false;
			BackButton.Focus();
		}
		RestoreReplyFocus();
		RestorePickerFocus();
		if ( list.IsValid() )
		{
			var focus = InputFocus.Next ?? InputFocus.Current;
			RestoreNavigation( focus );
			if ( focus != lastFocus && focus.IsValid() && focus.AncestorsAndSelf.Contains( list ) )
				list.ScrollIntoView( focus.Box.Rect );
			lastFocus = focus;
			if ( Input.Keyboard.Pressed( "PGUP" ) ) ScrollPage( -1 );
			if ( Input.Keyboard.Pressed( "PGDN" ) ) ScrollPage( 1 );
			if ( Input.Keyboard.Pressed( "UPARROW" ) )
				list.ScrollTo( list.ScrollOffset - new Vector2( 0, 72 ) );
			if ( Input.Keyboard.Pressed( "DOWNARROW" ) )
				list.ScrollTo( list.ScrollOffset + new Vector2( 0, 72 ) );
		}
		Input.Suppressed = true;
	}

	// Collapsed, the inbox is a small unread chip ("2 new replies · P") drawn by this panel, not Sandbox's
	// notices. It is never shown over the M menu or the report form, and it goes once the replies are read
	// or opened. unreadChip is the text on show, or null while hidden.
	private string unreadChip;
	private int unreadNoticeCount;

	private void UpdateUnreadNotice()
	{
		var unread = expanded ? 0 : entries.Count( row => row.Unread );
		var overlay = CityOverlay.ActiveOverlay( Scene );
		if ( unread == 0 || overlay is DrnMenuShell || CityOverlay.ReportOpen( Scene ) )
		{
			DismissUnreadNotice();
			return;
		}
		unreadNoticeCount = unread;
		// The text also follows the language and the reply key, so compare the text, not the count.
		var text = UnreadNoticeText();
		if ( unreadChip == text ) return;
		unreadChip = text;
		StateHasChanged();
	}

	private string UnreadNoticeText()
	{
		var count = unreadNoticeCount;
		var text = DrnMenu.FrenchSelected()
			? (count == 1 ? "1 nouvelle réponse" : $"{count} nouvelles réponses")
			: (count == 1 ? "1 new reply" : $"{count} new replies");
		var key = Shortcuts.Preferred;
		return string.IsNullOrEmpty( key ) ? text : $"{text} · {key}";
	}

	private void DismissUnreadNotice()
	{
		if ( unreadChip == null ) return;
		unreadChip = null;
		StateHasChanged();
	}

	partial void RetireReplyRoot();

	private void Release()
	{
		DismissUnreadNotice();
		Collapse( returnFocus: true );
		entries.Clear();
		coveredList = null;
		focusReply = null;
		restoreScroll = null;
		ClearButton = null;
		list = null;
		audience = null;
		replyAccount = 0;
		RetireReplyRoot();
		revision++;
		CityOverlay.ReleaseOwnedFocus( Panel );
	}

	private void Close()
	{
		if ( audience == null ) return;
		Release();
		GameObject.Destroy();
	}

	protected override void OnDestroy()
	{
		Release();
		base.OnDestroy();
	}
}
