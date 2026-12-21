using DarkRPNext.Client;
using Sandbox.UI;

namespace Sandbox.UI
{
	public partial class Panel
	{
		internal Vector2 ScrollSize { get; set; }
	}
}

namespace DarkRPNext.Client
{
	public sealed partial class PrivateReplies
	{
		internal static readonly List<string> Copies = [];
		private static class Clipboard
		{
			internal static Action DuringCopy;
			internal static void SetText( string value )
			{
				var during = DuringCopy;
				DuringCopy = null;
				during?.Invoke();
				Copies.Add( value );
			}
		}
		private int? clearFixtureRevision;

		private void BindFixtureClear()
		{
			if ( !expanded || !Current() || entries.Count == 0 || newOnly || group != ReplyGroup.All )
			{
				ClearButton = null;
				clearFixtureRevision = null;
				return;
			}
			if ( clearFixtureRevision == revision ) return;
			var window = new Panel { Parent = Panel };
			var bar = new Panel { Parent = window };
			ClearButton = new Button { Parent = bar };
			clearFixtureRevision = revision;
		}

		// Model the explicit picker click only where the scenario asks to read another row.
		internal void PickFixtureDetail( Entry item )
		{
			if ( !expanded || !Current() || !entries.Contains( item ) || !InGroup( item ) ||
				entries.Count( InGroup ) < 2 || ReferenceEquals( SelectedEntry(), item ) ) return;
			var picker = new Panel { Parent = Panel };
			var slots = item.ControlsFor( revision );
			slots.SelectButton ??= new Button { Parent = picker };
			SelectEntry( item, revision, Game.Language?.SelectedCode );
		}

		private void BindFixtureDetail( Entry item )
		{
			if ( !expanded || !Current() || item == null || !ReferenceEquals( SelectedEntry(), item ) ) return;
			var shown = ListFor( revision );
			shown.List ??= new Panel { Parent = Panel, Box = (12,200) };
			var slots = item.ControlsFor( revision );
			slots.Row ??= new Panel { Parent = shown.List };
			slots.Heading ??= new Panel { Parent = slots.Row, Box = (24,36) };
			slots.DismissButton ??= new Button { Parent = slots.Heading, Box = (702,36) };
			if ( !LiveReview( item ) ) return;
			var actions = new Panel { Parent = slots.Row };
			slots.CopyButton ??= new Button { Parent = actions };
			if ( ReferenceEquals( item, CapacityReview ) )
				slots.CapacityButton ??= new Button { Parent = actions };
		}

		internal (Action Copy, Action Clear) CaptureActions( Entry item )
		{
			var displayed = revision;
			var attempt = copyAttempt;
			var language = Game.Language?.SelectedCode;
			BindFixtureClear();
			BindFixtureDetail( item );
			return (() => { if ( attempt == copyAttempt && language == Game.Language?.SelectedCode && item.CopyButton.IsValid() && item.Row.IsValid() &&
				item.CopyButton.AncestorsAndSelf.Contains( item.Row ) ) CopyCommand( item, displayed ); }, () => ClearDisplayed( displayed ));
		}
		internal bool? CopyNotice( Entry item ) =>
			expanded && LiveReview( item ) && copyFeedback is { } result && result.Revision == revision &&
			result.Language == Game.Language?.SelectedCode && ReferenceEquals( result.Anchor, item.Anchor ) ? result.Failed : null;
		internal void CheckCopyFailure( Entry item, Action<bool,string> check )
		{
			var action = CaptureActions( item ).Copy;
			var before = Copies.Count;
			var attempts = copyAttempt;
			Clipboard.DuringCopy = () =>
			{
				CopyCommand( item, revision );
				throw new InvalidOperationException( "fixture clipboard unavailable" );
			};
			try { action(); action(); }
			finally { Clipboard.DuringCopy = null; }
			check( Copies.Count == before && copyAttempt == attempts + 1 && CopyNotice( item ) == true,
				"failed copy reports only on the current row and rejects both reentry and replay" );
		}
		internal Entry ShownCapacity => CapacityReview;
		internal Action CaptureCapacity()
		{
			var item = CapacityReview;
			var displayed = revision;
			var attempt = capacityAttempt;
			BindFixtureDetail( item );
			return () => ReadCapacity( item, displayed, attempt );
		}
		// e00956a: collapsed unread replies are this panel's own chip (unreadChip = shown text, null while hidden), not a Sandbox notice.
		internal static void CheckUnreadNotice( Action<bool,string> check, GameManager manager, Guid owner )
		{
			var scene = Game.ActiveScene;
			var savedLocale = Game.Language;
			PrivateReplies view = null;
			try
			{
				Game.Language = new( LocaleChecks.Read( "en" ) ) { SelectedCode = "en" };
				view = Deliver( null, manager, owner, "First private update", false );
				void Tick() => ((Component.ISceneStage)view).Start();
				Tick();
				var key = Shortcuts.Preferred;
				string Expected( string text ) => string.IsNullOrEmpty( key ) ? text : text + " · " + key;
				check( view.IsValid() && view.unreadChip == Expected( "1 new reply" ) && view.UnreadNoticeText() == view.unreadChip,
					"one unread reply shows the unread chip" );
				var redraws = view.Redraws;
				Tick();
				check( view.Redraws == redraws, "an unchanged unread chip does not redraw" );
				view = Deliver( view, manager, owner, "Second private update", false );
				Tick();
				check( view.unreadChip == Expected( "2 new replies" ), "a second unread reply updates the chip text" );
				Game.Language = new( LocaleChecks.Read( "fr" ) ) { SelectedCode = "fr" };
				Tick();
				check( view.unreadChip == Expected( "2 nouvelles réponses" ), "the unread chip follows the French locale" );
				Game.Language = new( LocaleChecks.Read( "en" ) ) { SelectedCode = "en" };
				// Start a new input frame before opening the guide.
				Input.Suppressed = false;
				DrnMenuShell.ToggleTopics();
				Tick();
				check( view.unreadChip == null, "the M menu hides the unread chip" );
				// b2f3168: the report form is a Reports page in the M menu (covered by the check above); the ReportPanel window
				// that can still cover the chip is a private report reply.
				DrnMenuShell.ToggleTopics();
				manager.DeliverReportReply( owner, "private example" );
				Tick();
				check( scene.Guide == null && scene.Report != null && view.unreadChip == null, "a report reply keeps the unread chip away" );
				scene.Report.ForceDestroy();
				Tick();
				check( view.unreadChip == Expected( "2 new replies" ) && !view.expanded, "closing the report reply brings the chip back" );
				view.CaptureOpen()();
				Tick();
				check( view.expanded && view.unreadChip == null, "expanding the reader hides the chip" );
				view.Collapse( returnFocus: false );
				foreach ( var row in view.Entries ) row.Unread = false;
				Tick();
				check( !view.expanded && view.unreadChip == null, "no chip once every reply is read" );
				foreach ( var row in view.Entries ) row.Unread = true;
				Tick();
				var shown = view.unreadChip;
				view.Release();
				check( shown != null && view.unreadChip == null, "Release hides the chip" );
				var markup = File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "PrivateReplies.razor" ) );
				check( markup.Contains( "@if ( Current() && !expanded && unreadChip is { } chip )" ) && markup.Contains( "<div class=\"unread drn-raised\">" ),
					"the chip is drawn only while current, collapsed and set, as a Theme raised surface" );
			}
			finally
			{
				view?.ForceDestroy();
				scene.Report?.ForceDestroy();
				scene.Guide?.ForceDestroy();
				Game.Language = savedLocale;
				InputFocus.Clear();
			}
		}
		internal Action CaptureOpen() { var displayed = revision; return () => OpenReplies( displayed, false ); }
		internal Action CaptureDismiss( Entry row )
		{
			BindFixtureDetail( row );
			var shown = revision;
			return () => Dismiss( row, shown );
		}
		internal void CheckInbox( Action<bool,string> check, Action<string> reply )
		{
			var payment = Entries.Single();
			// Retired 35b55ad: the collapsed tile and its OpenButton are gone; unread replies are a HUD notice.
			var stale = CaptureOpen();
			reply( new string( 'w', 200 ) );
			stale();
			check( !expanded && Entries.Count == 2 && Entries.All( row => row.Unread ),
				"a newer reply retires the old Open without marking replies read" );
			InputFocus.Clear();
			void CheckSummary( bool unread )
			{
				var savedLocale = Game.Language;
				try
				{
					foreach ( var french in new[] { false, true } )
					{
						var code = french ? "fr" : "en";
						Game.Language = new( LocaleChecks.Read( code ) ) { SelectedCode = code };
						if ( !unread ) continue;
						var pageText = ReplyText( "readerPage", "" ).Replace( "{0}", "2" ).Replace( "{1}", "3" );
						var noKeys = Input.Keyboard.GetBoundActions( ["P"] ).Count > 0 &&
							Input.Keyboard.GetBoundActions( ["F6"] ).Count > 0;
						var collapse = noKeys ? (french ? "Retour · Échap" : "Back · Esc")
							: (french ? "Retour · F6 / Échap" : "Back · F6 / Esc");
						check( ReplyText( "collapse", "" ) == collapse
							&& ReplyText( "clear", "" ) == (french ? "Tout effacer" : "Clear all")
							&& ReplyText( "filterKeys", "" ) == (french ? "Tab pour naviguer · Entrée pour choisir" : "Tab to move · Enter to select")
							&& ReplyText( "previous", "" ) == (french ? "Précédente" : "Previous")
							&& ReplyText( "next", "" ) == (french ? "Suivante" : "Next")
							&& ReplyText( "empty", "" ) == (french ? "Aucune réponse privée restante." : "No private replies left.")
							&& ReplyText( "filteredEmpty", "" ) == (french ? "Aucune réponse ne correspond à ces filtres." : "No replies match these filters.")
							&& ReplyText( "resetFilters", "" ) == (french ? "Afficher toutes les réponses" : "Show all replies")
							&& pageText == (french ? "Lecteur · Page 2 sur 3" : "Reader page 2 of 3"),
							"reader navigation distinguishes Back from Clear and shows the current page " + code );
					}
					check( !expanded && Entries.All( row => row.Unread == unread ), "locale changes never open or read replies " + unread );
				}
				finally
				{
					Game.Language = savedLocale;
					InputFocus.Clear();
				}
			}
			CheckSummary( true );
			// Rebind without changing the recipient, receipt or unread count.
			Input.Keyboard.Bindings = ["Other"];
			Input.Keyboard.BoundKey = null;
			CheckSummary( true );
			check( Shortcuts.Preferred == "" && ReplyText( "collapse", "Back · F6 / Esc" ) == "Back · Esc",
				"neither key is free and the localized fallback omits the separator" );
			Input.Keyboard.Bindings = [];
			var open = CaptureOpen();
			InputFocus.Next = new TextEntry();
			open();
			check( !expanded && Entries.All( row => row.Unread ), "typing keeps replies closed and unread" );
			InputFocus.Clear();
			open();
			open();
			check( expanded && ReferenceEquals( SelectedEntry(), Entries.First() ) && !Entries.First().Unread && payment.Unread,
				"opening reads the selected update without reading the older payment" );
			PickFixtureDetail( payment );
			check( expanded && Entries.All( row => !row.Unread ) && Entries.Last() == payment,
				"explicit open marks only this recipient's current rows read once" );
			list = new Panel { Parent = Panel };
			BackButton = new Button { Parent = Panel };
			void Tick() => ((Component.ISceneStage)this).Start();
			Tick();
			check( InputFocus.Current == BackButton, "expanded inbox puts keyboard focus on Back" );
			// Short measured viewport: two overlapping moves reach the bottom.
			list.Box = (12,200);
			list.ScrollSize = new Vector2( 0, 360 );
			PreviousButton = new Button { Parent = Panel };
			NextButton = new Button { Parent = Panel };
			foreach ( var choice in Groups ) filterButtons[(int)choice] = new Button { Parent = Panel };
			NewFilter = new Button { Parent = Panel };
			ResetFilters = new Button { Parent = Panel };
			var filterLanguage = Game.Language?.SelectedCode;
			var allRows = revision;
			filterButtons[(int)ReplyGroup.Results].Focus();
			InputFocus.Next = BackButton;
			ChangeFilter( allRows, filterLanguage, ReplyGroup.Results );
			check( group == ReplyGroup.All && revision == allRows, "departing filter focus leaves the private list intact" );
			InputFocus.Clear();
			ChangeFilter( allRows, filterLanguage, ReplyGroup.Results );
			ChangeFilter( allRows, filterLanguage, ReplyGroup.Reviews );
			CaptureDismiss( payment )();
			var hiddenPayment = CaptureActions( payment );
			hiddenPayment.Copy();
			hiddenPayment.Clear();
			check( group == ReplyGroup.Results && Entries.Count == 2 && Entries.Where( InGroup ).Single() == Entries.First(),
				"filtered-out reviews cannot be copied or dismissed and Clear all is unavailable" );
			ChangeFilter( revision, filterLanguage, ReplyGroup.Messages );
			MovePage( revision, 1, 1 );
			check( !Entries.Any( InGroup ) && Pages().Total == 1 && list.ScrollOffset == Vector2.Zero,
				"empty filtered pages do not borrow rows or scroll from the full list" );
			ChangeFilter( revision, filterLanguage, null );
			ChangeFilter( revision, filterLanguage, null, true );
			check( group == ReplyGroup.All && !newOnly && InputFocus.Current == filterButtons[0],
				"empty filters reset to All and return keyboard focus without exposing a quote action" );
			InputFocus.Clear();
			ChangeFilter( revision, filterLanguage, null );
			check( Entries.Count( InGroup ) == 2, "New retains the two rows opened on this visit" );
			ChangeFilter( revision, filterLanguage, ReplyGroup.Reviews );
			list.ScrollTo( new Vector2( 0, 180 ) );
			var preCover = revision;
			CollapseForReport();
			ChangeFilter( preCover, filterLanguage, ReplyGroup.All );
			check( !expanded && list == null, "report cover retires old private controls without reopening the list" );
			CaptureOpen()();
			list = new Panel { Parent = Panel, Box = (12,200), ScrollSize = new Vector2( 0, 360 ) };
			Tick();
			check( expanded && newOnly && Entries.Where( InGroup ).Single() == payment && list.ScrollOffset.Y == 180,
				"manual reopen restores the same filtered page after report cover" );
			ChangeFilter( revision, filterLanguage, ReplyGroup.All );
			ChangeFilter( revision, filterLanguage, null );
			PickFixtureDetail( Entries.First() );
			ListFor( revision ).List = new Panel { Parent = Panel, Box = (12,200), ScrollSize = new Vector2( 0, 360 ) };
			Tick();
			list.ScrollTo( Vector2.Zero );
			var shown = revision;
			NextButton.Focus();
			InputFocus.Next = PreviousButton;
			MovePage( shown, 1, 1 );
			check( list.ScrollOffset == Vector2.Zero, "displaced private page action cannot scroll" );
			InputFocus.Clear();
			MovePage( shown, 1, 1 );
			MovePage( shown, 1, 1 );
			check( Pages().Number == 2 && list.ScrollOffset.Y == 180, "stale next-page click cannot skip a screen" );
			Input.Keyboard.Keys = ["PGDN"];
			Tick();
			Tick();
			check( Pages().Number == Pages().Total && list.ScrollOffset.Y == 360, "private page down stops at measured end" );
			Input.Keyboard.Keys = ["PGUP"];
			Tick();
			Input.Keyboard.Keys = [];
			check( list.ScrollOffset.Y == 180, "Page Up returns to the middle screen" );
			list.ScrollTo( new Vector2( 0, 100 ) );
			MovePage( shown, Pages().Previous, -1 );
			check( list.ScrollOffset == Vector2.Zero && InputFocus.Current == BackButton, "return to first screen focuses Back" );
			var first = Entries.First();
			var dismiss = CaptureDismiss( first );
			first.DismissButton.Focus();
			Tick();
			Tick();
			check( list.ScrollCalls.SequenceEqual( [702] ), "a focused row is revealed once per target" );
			InputFocus.Next = BackButton;
			dismiss();
			check( Entries.Count == 2 && InputFocus.Next == BackButton, "displaced dismiss leaves both rows" );
			InputFocus.Clear();
			var before = revision;
			dismiss();
			dismiss();
			Back( before );
			check( expanded && Entries.Single() == payment, "only the selected row closes and the old Back is retired" );
			Tick();
			Back( revision );
			check( !expanded && !payment.Unread, "Back preserves the read quote" );
			CheckSummary( false );
			Input.Keyboard.Bindings = ["Other"];
			Input.Keyboard.BoundKey = null;
			CaptureOpen()();
			check( expanded && Entries.Single() == payment && !payment.Unread, "reopening shows the preserved read quote" );
			InputFocus.Clear();
			CaptureDismiss( payment )();
			Tick();
			check( expanded && Entries.Count == 0 && emptyUntil == payment.Expires && InputFocus.Current == BackButton,
				"last dismissal leaves only an empty view bounded by the original expiry" );
			Back( revision );
			Tick();
			check( Scene.Replies == null, "leaving an empty inbox releases the overlay" );
			Input.Keyboard.Bindings = [];
			InputFocus.Clear();
		}
		internal bool Expanded => expanded;
		internal bool ExpiredReview => reviewExpired;
		internal Action CaptureBack()
		{
			BackButton = new Button { Parent = Panel };
			var shown = revision;
			return () => Back( shown );
		}
		internal void CheckReaderReturnFocus( Action<bool,string> check, Panel menuRoot )
		{
			void TryClose( bool hide, bool handoff )
			{
				InputFocus.Clear();
				var opener = new Button { Parent = menuRoot };
				opener.Focus();
				CaptureOpen()();
				check( expanded && returnTarget == opener, "reader captures the live menu opener" );
				BackButton = new Button { Parent = Panel };
				BackButton.Focus();
				if ( hide ) opener.IsVisible = false;
				var other = new Button();
				if ( handoff ) InputFocus.Next = other;
				Collapse( returnFocus: true );
				check( !expanded && returnTarget == null, "reader releases its return target after close" );
				if ( handoff )
					check( InputFocus.Next == other && InputFocus.Current != opener, "queued focus outside the reader wins on close" );
				else if ( hide )
					check( InputFocus.Current == null && InputFocus.Next == null, "hidden menu opener cannot reclaim focus" );
				else
					check( InputFocus.Current == opener, "live menu opener receives focus after close" );
				InputFocus.Clear();
			}
			TryClose( false, false );
			TryClose( true, false );
			TryClose( false, true );
		}

		internal void CheckReaderRotation( Action<bool,string> check, Action<string> message )
		{
			var oldest = Entries.Single();
			RealTime.NowDouble++;
			message( "Selected long reply" );
			var selected = Entries.First();
			RealTime.NowDouble++;
			message( "Newest long reply" );
			var newest = Entries.First();
			CaptureOpen()();
			PickFixtureDetail( selected );

			void Mount()
			{
				ListFor( revision ).List = new Panel { Parent = Panel, Box = (12,200), ScrollSize = new Vector2( 0, 360 ) };
				PreviousButton = new Button { Parent = Panel };
				NextButton = new Button { Parent = Panel };
				BackButton = new Button { Parent = Panel };
			}
			void Tick() => ((Component.ISceneStage)this).Start();
			Mount();
			Tick();
			NextButton.Focus();
			MovePage( revision, 1, 1 );
			check( ReaderOffset == 180 && SelectedEntry() == selected, "reader starts on page two of the selected reply" );

			RealTime.NowDouble = oldest.Expires;
			Prune();
			InputFocus.Clear();
			Mount();
			Tick();
			Tick();
			check( SelectedEntry() == selected && ReaderOffset == 180 && InputFocus.Current == NextButton,
				"expiry of a different reply preserves the selected page and navigation focus" );

			var stale = revision;
			RealTime.NowDouble = selected.Expires;
			Prune();
			InputFocus.Clear();
			Mount();
			Tick();
			Tick();
			MovePage( stale, 1, 1 );
			check( SelectedEntry() == newest && ReaderOffset == 0 && InputFocus.Current == BackButton,
				"expiry of the selected reply starts its replacement at the top and retires the old Next click" );

			message( "Second" );
			message( "Third" );
			message( "Fourth" );
			Mount();
			NextButton.Focus();
			MovePage( revision, 1, 1 );
			check( SelectedEntry() == newest && ReaderOffset == 180, "selected oldest reply remains pageable at capacity" );
			message( "Fifth" );
			InputFocus.Clear();
			Mount();
			Tick();
			check( !Entries.Contains( newest ) && SelectedEntry() == Entries.First() && ReaderOffset == 0 && InputFocus.Current == BackButton,
				"capacity eviction retires the prior page and returns navigation focus to Back" );
			Close();
			InputFocus.Clear();
		}

		internal void CheckReplyIdentity( Action<bool,string> check, Action<string> message )
		{
			(ListSlots List, (Entry Item, Entry.RowSlots Slots)[] Rows)? mounted = null;
			void Mount()
			{
				var previous = mounted;
				InputFocus.Clear();
				BackButton = new Button { Parent = Panel };
				var shownList = ListFor( revision );
				var currentList = shownList.List = new Panel { Parent = Panel, Box = (12,200) };
				var currentRows = Entries.Select( item =>
				{
					var slots = item.ControlsFor( revision );
					slots.Row = new Panel { Parent = currentList };
					slots.Heading = new Button { Parent = slots.Row, Box = (24,36) };
					return (Item: item, Slots: slots);
				} ).ToArray();
				if ( previous is { } prior && prior.List.Revision != revision )
				{
					prior.List.List = null;
					foreach ( var (_, oldSlots) in prior.Rows )
						oldSlots.Row = oldSlots.Heading = oldSlots.DismissButton = oldSlots.CapacityButton = oldSlots.CopyButton = null;
				}
				mounted = (shownList, currentRows);
				check( ReferenceEquals( ListFor( revision ), shownList ) && list == currentList
					&& currentRows.All( row => ReferenceEquals( row.Item.ControlsFor( revision ), row.Slots )
						&& row.Item.Row == row.Slots.Row && row.Item.Heading == row.Slots.Heading ),
					"native reorder preserves current list and surviving row refs and reuses slots at the same revision" );
				((Component.ISceneStage)this).Start();
			}

			var original = Entries.Single();
			message( original.Text );
			var twin = Entries.First();
			CaptureOpen()();
			Mount();
			check( expanded && Entries.Count == 2 && twin != original && twin.Text == original.Text &&
				twin.Expires == original.Expires, "two simultaneous messages have indistinguishable text and deadlines" );
			original.Heading.Focus();
			message( "New private update" );
			Mount();
			check( Entries.Count == 3 && Entries.Last() == original && InputFocus.Current == original.Heading &&
				InputFocus.Current != twin.Heading, "a new arrival restores the exact older message on the rebuilt list" );

			message( "Fourth update" );
			Mount();
			check( Entries.Count == 4 && InputFocus.Current == original.Heading, "the oldest focused row survives at capacity" );
			message( original.Text );
			var replacement = Entries.First();
			Mount();
			((Component.ISceneStage)this).Start();
			check( expanded && Entries.Count == 4 && !Entries.Contains( original ) && Entries.Contains( twin ) &&
				replacement != twin && replacement.Text == original.Text && replacement.Unread && InputFocus.Current == BackButton,
				"eviction moves to Back without selecting either identical message or reading the replacement" );
			Back( revision );
			((Component.ISceneStage)this).Start();
			check( !expanded && replacement.Unread, "returning to the summary never reopens or reads the replacement" );
			Close();
			InputFocus.Clear();
		}
		internal void CheckSlotReorder( Action<bool,string> check, Entry survivor, Action<string> message, Func<int> capacityReads )
		{
			void ClearSlots( ListSlots oldList, Entry.RowSlots oldRow )
			{
				oldList.List = null;
				oldRow.Row = oldRow.Heading = oldRow.DismissButton = oldRow.CapacityButton = oldRow.CopyButton = null;
			}

			BackButton = new Button { Parent = Panel };
			var oldRevision = revision;
			var oldListSlots = ListFor( oldRevision );
			var oldList = oldListSlots.List = new Panel { Parent = Panel, Box = (12,200) };
			var oldRowSlots = survivor.ControlsFor( oldRevision );
			var oldRow = oldRowSlots.Row = new Panel { Parent = oldList };
			var oldHeading = oldRowSlots.Heading = new Button { Parent = oldRow, Box = (24,36) };
			var oldDismiss = oldRowSlots.DismissButton = new Button { Parent = oldHeading, Box = (702,36) };
			var oldCapacity = oldRowSlots.CapacityButton = new Button { Parent = oldRow };
			var oldCopy = oldRowSlots.CopyButton = new Button { Parent = oldRow };
			var oldAttempt = capacityAttempt;
			var oldCopyAttempt = copyAttempt;
			var oldLanguage = Game.Language?.SelectedCode;
			Action oldDismissClick = () => Dismiss( survivor, oldRevision );
			Action oldCapacityClick = () =>
			{
				if ( ReferenceEquals( oldRowSlots.CapacityButton, survivor.CapacityButton ) )
					ReadCapacity( survivor, oldRevision, oldAttempt );
			};
			Action oldCopyClick = () =>
			{
				if ( oldCopyAttempt == copyAttempt && oldLanguage == Game.Language?.SelectedCode
					&& survivor.CopyButton.IsValid() && survivor.Row.IsValid()
					&& survivor.CopyButton.AncestorsAndSelf.Contains( survivor.Row ) )
					CopyCommand( survivor, oldRevision );
			};
			check( ReferenceEquals( ListFor( oldRevision ), oldListSlots ) && ReferenceEquals( survivor.ControlsFor( oldRevision ), oldRowSlots )
				&& list == oldList && survivor.Row == oldRow && survivor.Heading == oldHeading
				&& survivor.DismissButton == oldDismiss && survivor.CapacityButton == oldCapacity && survivor.CopyButton == oldCopy,
				"repeated render at the same revision reuses list and surviving entry slots" );

			oldHeading.Focus();
			message( "reorder arrival" );
			var decoy = Entries[0];
			var arrivalRevision = revision;
			check( arrivalRevision != oldRevision && Entries.Count == 3 && !ReferenceEquals( decoy, survivor )
				&& ReferenceEquals( Entries[1], survivor ) && decoy.Confirmation == null,
				"arrival advances revision while keeping the surviving Entry object distinct from newer rows" );

			var arrivalListSlots = ListFor( arrivalRevision );
			var arrivalList = arrivalListSlots.List = new Panel { Parent = Panel, Box = (12,200) };
			var decoyArrivalSlots = decoy.ControlsFor( arrivalRevision );
			decoyArrivalSlots.Row = new Panel { Parent = arrivalList };
			decoyArrivalSlots.Heading = new Button { Parent = decoyArrivalSlots.Row, Box = (20,36) };
			var arrivalRowSlots = survivor.ControlsFor( arrivalRevision );
			var arrivalRow = arrivalRowSlots.Row = new Panel { Parent = arrivalList };
			var arrivalHeading = arrivalRowSlots.Heading = new Button { Parent = arrivalRow, Box = (24,36) };
			var arrivalDismiss = arrivalRowSlots.DismissButton = new Button { Parent = arrivalHeading, Box = (702,36) };
			var arrivalCapacity = arrivalRowSlots.CapacityButton = new Button { Parent = arrivalRow };
			var arrivalCopy = arrivalRowSlots.CopyButton = new Button { Parent = arrivalRow };
			ClearSlots( oldListSlots, oldRowSlots );
			check( !ReferenceEquals( arrivalListSlots, oldListSlots ) && !ReferenceEquals( arrivalRowSlots, oldRowSlots )
				&& oldListSlots.List == null && oldRowSlots.Row == null && oldRowSlots.Heading == null
				&& oldRowSlots.DismissButton == null && oldRowSlots.CapacityButton == null && oldRowSlots.CopyButton == null
				&& list == arrivalList && survivor.Row == arrivalRow && survivor.Heading == arrivalHeading
				&& survivor.DismissButton == arrivalDismiss && survivor.CapacityButton == arrivalCapacity && survivor.CopyButton == arrivalCopy
				&& ReferenceEquals( ListFor( arrivalRevision ), arrivalListSlots )
				&& ReferenceEquals( survivor.ControlsFor( arrivalRevision ), arrivalRowSlots ),
				"mounting new revision slots before clearing old slots preserves all surviving refs and reuses current slots" );

			InputFocus.Clear();
			((Component.ISceneStage)this).Start();
			check( InputFocus.Current == arrivalHeading && InputFocus.Current != decoy.Heading,
				"focus restores to the exact surviving Entry heading after old slot teardown" );

			var readsBefore = capacityReads();
			var copiesBefore = Copies.Count;
			oldCapacityClick();
			oldCopyClick();
			oldDismissClick();
			check( capacityReads() == readsBefore && Copies.Count == copiesBefore
				&& Entries.Count == 3 && Entries.Contains( survivor ),
				"retired slot callbacks stay inert after native reorder" );

			var arrivalAttempt = capacityAttempt;
			if ( ReferenceEquals( arrivalRowSlots.CapacityButton, survivor.CapacityButton ) )
				ReadCapacity( survivor, arrivalRevision, arrivalAttempt );
			check( capacityReads() == readsBefore + 1 && revision == arrivalRevision
				&& ReferenceEquals( ListFor( arrivalRevision ), arrivalListSlots )
				&& ReferenceEquals( survivor.ControlsFor( arrivalRevision ), arrivalRowSlots ),
				"current capacity slot stays actionable and reuses revision slots across same-revision redraws" );

			var arrivalCopyAttempt = copyAttempt;
			var arrivalLanguage = Game.Language?.SelectedCode;
			if ( arrivalCopyAttempt == copyAttempt && arrivalLanguage == Game.Language?.SelectedCode
				&& survivor.CopyButton.IsValid() && survivor.Row.IsValid()
				&& survivor.CopyButton.AncestorsAndSelf.Contains( survivor.Row ) )
				CopyCommand( survivor, arrivalRevision );
			check( Copies.Count == copiesBefore + 1 && Copies[^1] == survivor.Confirmation
				&& CopyNotice( survivor ) == false && revision == arrivalRevision
				&& ReferenceEquals( ListFor( arrivalRevision ), arrivalListSlots )
				&& ReferenceEquals( survivor.ControlsFor( arrivalRevision ), arrivalRowSlots ),
				"current copy slot copies the surviving Entry confirmation and reuses revision slots" );

			var staleArrivalCopyAttempt = copyAttempt;
			Action arrivalDismissClick = () => Dismiss( survivor, arrivalRevision );
			Action arrivalCopyClick = () =>
			{
				if ( staleArrivalCopyAttempt == copyAttempt && arrivalLanguage == Game.Language?.SelectedCode
					&& survivor.CopyButton.IsValid() && survivor.Row.IsValid()
					&& survivor.CopyButton.AncestorsAndSelf.Contains( survivor.Row ) )
					CopyCommand( survivor, arrivalRevision );
			};
			RealTime.NowDouble += 25;
			((Component.ISceneStage)this).Start();
			var expiryRevision = revision;
			check( expiryRevision != arrivalRevision && Entries.Count == 2
				&& ReferenceEquals( Entries[0], decoy ) && ReferenceEquals( Entries[1], survivor ),
				"older entry expiry advances revision while retaining the surviving Entry object" );

			var expiryListSlots = ListFor( expiryRevision );
			var expiryList = expiryListSlots.List = new Panel { Parent = Panel, Box = (12,200) };
			var decoyExpirySlots = decoy.ControlsFor( expiryRevision );
			decoyExpirySlots.Row = new Panel { Parent = expiryList };
			decoyExpirySlots.Heading = new Button { Parent = decoyExpirySlots.Row, Box = (20,36) };
			var expiryRowSlots = survivor.ControlsFor( expiryRevision );
			var expiryRow = expiryRowSlots.Row = new Panel { Parent = expiryList };
			var expiryHeading = expiryRowSlots.Heading = new Button { Parent = expiryRow, Box = (24,36) };
			var expiryDismiss = expiryRowSlots.DismissButton = new Button { Parent = expiryHeading, Box = (702,36) };
			var expiryCapacity = expiryRowSlots.CapacityButton = new Button { Parent = expiryRow };
			var expiryCopy = expiryRowSlots.CopyButton = new Button { Parent = expiryRow };
			ClearSlots( arrivalListSlots, arrivalRowSlots );
			decoyArrivalSlots.Row = decoyArrivalSlots.Heading = null;
			check( list == expiryList && survivor.Row == expiryRow && survivor.Heading == expiryHeading
				&& survivor.DismissButton == expiryDismiss && survivor.CapacityButton == expiryCapacity && survivor.CopyButton == expiryCopy
				&& ReferenceEquals( ListFor( expiryRevision ), expiryListSlots )
				&& ReferenceEquals( survivor.ControlsFor( expiryRevision ), expiryRowSlots ),
				"expiry reorder preserves surviving refs and reuses current slots after old teardown" );

			InputFocus.Clear();
			((Component.ISceneStage)this).Start();
			arrivalDismissClick();
			arrivalCopyClick();
			check( InputFocus.Current == expiryHeading && InputFocus.Current != decoy.Heading
				&& Entries.Count == 2 && Copies.Count == copiesBefore + 1,
				"expiry reorder restores surviving Entry focus and keeps prior revision actions inert" );

			Dismiss( survivor, expiryRevision );
			check( !Entries.Contains( survivor ) && ReferenceEquals( Entries.Single(), decoy ),
				"current dismiss slot removes only the surviving Entry" );
			Close();
			InputFocus.Clear();
		}
		internal void CheckClearTab( Action<bool,string> check )
		{
			var item = Entries.Single();
			var actions = CaptureActions( item );
			var copy = item.CopyButton;
			ClearButton.Focus();
			InputFocus.Next = copy;
			actions.Clear();
			check( Expanded && Entries.Single() == item && InputFocus.Next == copy, "Tab to Copy preserves reply" );
			InputFocus.Next = null;
			copy.Focus();
			Copies.Clear();
			actions.Copy();
			check( Copies.SequenceEqual( [item.Confirmation] ), "preserved confirmation still copies" );
			ClearButton.Focus();
			actions.Clear();
			check( !Expanded && Entries.Count == 0 && Scene.Replies == null, "settled Clear dismisses private reply" );
			InputFocus.Current = InputFocus.Next = null;
		}
		internal Func<bool> CaptureClick()
		{
			var displayed = revision;
			return () => CanUse( displayed );
		}
	}
}

public sealed partial class GameManager
{
	private readonly List<bool> receiptCapacityReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestInventoryCapacity( bool french, bool capture = true ) => receiptCapacityReads.Add( french );

	// Retired cb41460: CheckPickerDelivery (queued JobPicker choices across replies and teardown).
	internal static void CheckTransientReplies( Action<bool,string> check )
	{
		// The old F6 is now the optional second reply key (DrnControl.PrivateRepliesAlternate), bound to L here.
		DrnControls.Overrides[DrnControl.PrivateRepliesAlternate] = new DrnChord( "L", false );
		var scene = Game.ActiveScene = new();
		var manager = Current = new();
		var local = Connection.Local = new( 951 );
		Connection.All = [local];
		RealTime.NowDouble = 100;
		InputFocus.Current = InputFocus.Next = null;
		Input.EscapePressed = false;
		PrivateReplies.CheckUnreadNotice( check, manager, local.Id );
		var markup = File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "PrivateReplies.razor" ) );
		var summary = markup.Split( "<div class=\"window", StringSplitOptions.None ); // bddce7a: "window drn-surface", no inline frame
		check( summary.Length == 2 && summary[0].Contains( "@if ( Current() && expanded )" ) && !summary[0].Contains( "<button" )
			&& !summary[0].Contains( "item.Text" ) && summary[1].Contains( "Dismiss( item, displayed )" ) && summary[1].Contains( "Back( displayed )" ),
			"collapsed replies render nothing and keep content and row actions in the expanded reader" );
		// Retired 35b55ad: the collapsed Read replies button and its covered-reading heading.
		check( summary[1].Contains( "var shownList = ListFor( displayed );" )
			&& summary[1].Contains( "<div class=\"entries\" @key=@revision @ref=\"shownList.List\">" )
			&& summary[1].Contains( "var slots = item.ControlsFor( displayed );" )
			&& System.Text.RegularExpressions.Regex.IsMatch( summary[1], "<div class=\"receipt[^\"]*\" @key=@item @ref=\"slots.Row\">" )
			&& summary[1].Contains( "@ref=\"slots.Heading\"" )
			&& summary[1].Contains( "@ref=\"slots.DismissButton\"" )
			&& summary[1].Contains( "@ref=\"slots.CapacityButton\"" )
			&& summary[1].Contains( "if ( ReferenceEquals( slots.CapacityButton, item.CapacityButton ) ) ReadCapacity( item, displayed, shownAttempt );" )
			&& summary[1].Contains( "@ref=\"slots.CopyButton\"" ),
			"revision-keyed list and surviving entry controls bind through revision-scoped slots" );
		// bddce7a: the empty views are Theme raised panels; Back lives only in the header bar, so the empty inbox repeats no key hint.
		var emptyViews = summary[1].Split( "<div class=\"reply-empty drn-raised\">", StringSplitOptions.None );
		check( emptyViews.Length == 3 && emptyViews[1].Contains( "ReplyText( \"empty\"," )
			&& !emptyViews[1].Contains( "ReplyText( \"collapse\"," ) && !emptyViews[1].Contains( "@ref=\"ResetFilters\"" )
			&& emptyViews[2].Contains( "ReplyText( \"filteredEmpty\"," )
			&& emptyViews[2].Contains( "ChangeFilter( displayed, resetLanguage, null, reset: true ))>@ReplyText( \"resetFilters\"," ),
			"an empty inbox shows its message (Back stays in the header) while only a filter miss offers reset" );
		var readerBar = summary[1].Split( "<div class=\"entries\"", StringSplitOptions.None )[0];
		check( readerBar.Contains( "Back( displayed ))>@ReplyText( \"back\", \"Back\" )</button>" ) // bddce7a: a plain Back label, no F6 rewrite
			&& !readerBar.Contains( "ReplyKeyLabel" ) && !readerBar.Contains( "@ReplyText( \"filterKeys\"," ) // no Tab/Enter key line
			&& readerBar.Contains( "ClearDisplayed( displayed ))>@ReplyText( \"clear\"," )
			&& readerBar.Contains( "MovePage( displayed, pages.Previous, -1 ))>@ReplyText( \"previous\"," )
			&& readerBar.Contains( "MovePage( displayed, pages.Next, 1 ))>@ReplyText( \"next\"," )
			&& !readerBar.Contains( "ReplyText( \"readerPage\"," ), // f6ebcb4: no page label, only Previous and Next
			"localized navigation and distinct Back and Clear actions stay above the scrolling messages" );
		var buildHash = markup.Split( "protected override int BuildHash()", StringSplitOptions.None );
		check( buildHash.Length == 2 && buildHash[1].Contains( "revision" )
			&& buildHash[1].Contains( "Game.Language?.SelectedCode" )
			&& buildHash[1].Contains( "PreviewContext" ),
			"private replies BuildHash includes revision, locale and preview context" );
		check( !summary[0].Contains( "CapacityReview" ) && !summary[0].Contains( "ReadCapacity(" )
			&& !summary[0].Contains( "purchaseActions" ) && !summary[0].Contains( "row.Text" )
			&& !summary[0].Contains( "row.Confirmation" ) && !summary[0].Contains( "row.Kind" )
			&& summary[1].Contains( "var capacityReview = CapacityReview;" )
			&& summary[1].Contains( "live && ReferenceEquals( item, capacityReview )" )
			&& summary[1].Contains( "ReadCapacity( item, displayed, shownAttempt )" ),
			"only the expanded live purchase offers the capacity hint and button" );
		check( markup.Contains( "Tokenize=@false Selectable=@true Text=@item.Text" )
			&& markup.Contains( "CopyCommand( item, displayed )" )
			&& markup.Contains( "CanUse( displayed ) && entries.Contains( item )" )
			&& markup.Contains( "Clipboard.SetText( item.Confirmation )" ),
			"literal selectable receipt and guarded copy of confirmation only" );
		check( summary[1].Contains( "entries.Where( InGroup )" ) && summary[1].Contains( "ChangeFilter( displayed, filterLanguage, choice )" )
			&& summary[1].Contains( "FilterLabel" ) && summary[1].Contains( "entries.Count( InGroup )" )
			&& summary[1].Contains( "ReplyText( \"filteredEmpty\"" ) && !summary[0].Contains( "GroupLabel(" ),
			"categories, filtered page counts and empty guidance stay inside the private reader" );
		var direct = summary[1].Split( "Text=@item.Text", StringSplitOptions.None )[1];
		var capacityAt = direct.IndexOf( "item.CapacityButton", StringComparison.Ordinal );
		var copyAt = direct.IndexOf( "item.CopyButton", StringComparison.Ordinal );
		check( direct.IndexOf( "@if ( live )", StringComparison.Ordinal ) is var liveAt && liveAt >= 0 &&
			liveAt < capacityAt && capacityAt < copyAt && copyAt < direct.IndexOf( "deadline", StringComparison.Ordinal )
			&& direct.Contains( "shownCopy == copyAttempt" ) && direct.Contains( "ReferenceEquals( feedback.Anchor, item.Anchor )" )
			&& direct.Contains( "feedback.Revision == displayed && feedback.Language == copyLanguage" ) && !summary[0].Contains( "copyFeedback" ),
			"expanded live receipts place capacity before Copy and both before deadline help, with feedback scoped to the row" );
		var logs = Log.Messages.Count;
		var requests = Requests.Count;
		var ticket = Guid.NewGuid();
		var code = Guid.NewGuid().ToString( "N" );
		var command = "rp_pay_confirm " + code;
		var quote = "Balance $500. Enter " + command + " within 30 seconds.";
		void Reply( string text ) => manager.ReceiveRoleplay( local.Id, ticket, text );
		void Frame( PrivateReplies panel, params string[] keys )
		{
			Input.Keyboard.Keys = keys;
			((Component.ISceneStage)panel).Start();
			Input.Keyboard.Keys = [];
		}
		manager.ReceiveRoleplay( Guid.NewGuid(), ticket, quote );
		check( manager.privateReplies == null && manager.localTicket == Guid.Empty, "foreign receipt has no output or ticket" );
		Input.Suppressed = false;
		DrnMenuShell.ToggleTopics();
		var menu = scene.Guide;
		Reply( "rp help" );
		// 913483c: a plain receipt while the M menu is open is that page's own result, not a private reply.
		check( menu != null && scene.Guide == menu && (manager.privateReplies?.Entries.Count ?? 0) == 0, "a plain receipt over the M menu is not a private reply" );
		Reply( quote );
		var panel = manager.privateReplies;
		check( panel != null && scene.Guide == menu && panel.Entries.Single().Text == quote
			&& panel.GameObject.Flags == (GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked),
			"a quote that needs review still arrives as a local private reply alongside the menu" );
		check( panel.Entries[0].Text == quote && panel.Entries[0].Confirmation == command
			&& panel.Entries[0].Expires == 130 && manager.localTicket == ticket, "copyable exact payment confirmation" );
		Input.Keyboard.BoundKey = "P";
		Input.Keyboard.Bindings = ["Other"];
		Frame( panel, "P" );
		check( !panel.Expanded, "bound P stays with the assigned action" );
		check( PrivateReplies.Shortcuts.Preferred == "L", "the second reply key is offered only while free when P is reserved" );
		Input.Keyboard.BoundKey = "L";
		Frame( panel, "L" );
		check( !panel.Expanded && PrivateReplies.Shortcuts.Preferred == "P", "a reserved second key leaves the reader closed and P available" );
		Frame( panel, "P", "L" );
		check( panel.Expanded, "the free P key opens the reader even with the reserved second key held" );
		Frame( panel, "P" );
		check( !panel.Expanded, "P closes it again" );
		Input.Keyboard.BoundKey = null;
		Frame( panel, "P" );
		Frame( panel, "L" );
		check( !panel.Expanded && PrivateReplies.Shortcuts.Preferred == "", "both keys reserved leaves the reader closed" );
		Input.Keyboard.Bindings = [];
		Input.Keyboard.BoundKey = null;
		Frame( panel, "RSHIFT", "L" );
		check( !panel.Expanded, "modified second key leaves the reader closed" );
		Frame( panel, "CTRL", "P" );
		check( !panel.Expanded, "modified P leaves replies closed" );
		Frame( panel, "P" );
		check( panel.Expanded, "unassigned P opens the local receipt list" );
		Frame( panel, "P" );
		check( !panel.Expanded, "P returns to the guide" );
		panel.CheckReaderReturnFocus( check, menu.Panel );
		Frame( panel, "L" );
		Input.Keyboard.Keys = ["J"];
		((Component.ISceneStage)menu).Start();
		Input.Keyboard.Keys = [];
		check( scene.Guide == menu, "expanded private reply blocks guide shortcuts" );
		var click = panel.CaptureClick();
		check( panel.Expanded && click(), "current expanded confirmation usable" );
		Input.EscapePressed = true;
		((Component.ISceneStage)menu).Start();
		Frame( panel );
		check( !Input.EscapePressed && !panel.Expanded && scene.Guide == menu, "escape collapses reply before guide" );
		Frame( panel, "L" );
		check( !click(), "reopening does not revive an old copy callback" );
		click = panel.CaptureClick();
		Reply( quote + " extra" );
		// 913483c: a malformed suffix has no confirmation, so over the M menu it is a plain receipt and is dropped.
		check( panel.Entries.All( entry => entry.Text != quote + " extra" ) && panel.Entries[0].Confirmation == command,
			"a malformed quote over the M menu adds no row and leaves the live quote intact" );
		var field = InputFocus.Current = new TextEntry();
		Frame( panel, "L" );
		check( !panel.Expanded && InputFocus.Current == field, "private receipt cannot steal typing focus" );
		manager.ReceiveReader( local.Id, ticket, "", "Board", command );
		check( panel.Entries[0].Text == "Board\n" + command
			&& panel.Entries[0].Confirmation == null, "reader fallback never promotes text to command" );
		manager.ReceiveReader( local.Id, ticket, "", "Annonce municipale", "Market open. " + command );
		check( panel.Entries[0].Text == "Annonce municipale\nMarket open. " + command
			&& panel.Entries[0].Confirmation == null, "French bulletin cannot supply payment action" );
		InputFocus.Current = null;
		DrnMenuShell.ToggleTopics();
		RealTime.NowDouble++;
		Reply( "newest" );
		check( panel.Entries.Count == 4 && panel.Entries[0].Text == "newest"
			&& panel.Entries.All( row => row.Text != "rp help" ), "oldest reply evicted at four" );
		RealTime.NowDouble = 130;
		Frame( panel );
		check( panel.Entries.Single().Text == "newest", "individual replies expire at thirty seconds" );
		Frame( panel, "L" );
		click = panel.CaptureClick();
		RealTime.NowDouble++;
		check( !click(), "expired callback refused before tick" );
		Frame( panel );
		check( panel.Entries.Count == 0, "last reply expires" );

		Reply( quote );
		panel = manager.privateReplies;
		Frame( panel, "L" );
		click = panel.CaptureClick();
		Connection.All = [];
		Reply( "late" );
		check( !click() && panel.Entries.Single().Text == quote, "departure immediately rejects click and delivery" );
		Frame( panel );
		check( panel.Entries.Count == 0, "departed recipient cleared" );
		Connection.All = [local];
		Reply( quote );
		panel = manager.privateReplies;
		Connection.Local = new( 951 );
		Connection.All = [Connection.Local];
		Reply( "retired recipient" );
		Frame( panel );
		RoleplayCommand();
		check( panel.Entries.Count == 0 && manager.localTicket == Guid.Empty, "same manager reconnect clears replies and route" );
		local = Connection.Local;
		Reply( quote );
		panel = manager.privateReplies;
		Frame( panel, "L" );
		click = panel.CaptureClick();
		var staleDismiss = panel.CaptureDismiss( panel.Entries.Single() );
		local = Connection.Local = new( 951 ) { Id = local.Id };
		Connection.All = [local];
		staleDismiss();
		check( !click() && panel.Entries.Single().Text == quote, "same ID on replacement connection cannot reuse old confirmation" );
		Reply( "new audience" );
		check( panel.Entries.Count == 0 && manager.privateReplies != panel
			&& manager.privateReplies.Entries.Single().Text == "new audience", "replacement before tick drops prior private output" );
		foreach ( var verb in new[] { "rp_buy_confirm", "rp_access_confirm", "rp_builder_confirm" } )
		{
			var expected = verb + " " + code;
			Reply( "Enter " + expected + " within 30s." );
			check( manager.privateReplies.Entries[0].Confirmation == expected, "complete copy command " + verb );
		}
		manager.privateReplies.ForceDestroy();
		Reply( "fresh" );
		panel = manager.privateReplies;
		check( panel.Entries.Single().Text == "fresh", "reconnect does not replay prior receipts" );
		Application.IsFocused = false;
		Frame( panel );
		Reply( quote );
		Application.IsFocused = true;
		check( panel.Entries.Count == 0, "blur retires displayed rows" );
		panel = manager.privateReplies;
		Application.IsFocused = false;
		manager.ReceiveReader( local.Id, ticket, "", "Board", command );
		Frame( panel, "L" );
		check( !panel.Expanded && !panel.HandlesInput && panel.Entries.Count == 0,
			"background reader and receipt hidden and inactive" );
		Application.IsFocused = true;
		check( panel.Entries.Count == 0, "focus alone cannot expose pending text" );
		Frame( panel, "L" );
		check( panel.Expanded && panel.Entries.Count == 2 && panel.Entries[0].Text == "Board\n" + command
			&& panel.Entries[0].Confirmation == null && panel.Entries[1].Confirmation == command,
			"focused tick reveals fresh fallback and receipt only" );
		click = panel.CaptureClick();
		Application.IsFocused = false;
		Reply( "background" );
		check( !click() && panel.Entries.Count == 0, "arrival before blur tick retires visible copy callback" );
		foreach ( var change in new[] { "same ID", "new ID", "manager", "expiry" } )
		{
			Reply( quote );
			panel = manager.privateReplies;
			if ( change == "manager" ) manager = Current = new();
			else if ( change == "expiry" ) RealTime.NowDouble += 30;
			else
			{
				local = Connection.Local = change == "same ID" ? new( 951 ) { Id = local.Id } : new( 951 );
				Connection.All = [local];
			}
			Application.IsFocused = true;
			Frame( panel, "L" );
			check( panel.Entries.Count == 0 && !panel.Expanded, "background replies rejected after " + change );
			Application.IsFocused = false;
		}
		Application.IsFocused = true;
		Reply( quote );
		panel = manager.privateReplies;
		Frame( panel, "L" );
		click = panel.CaptureClick();
		panel.ForceDestroy();
		check( !click() && panel.Entries.Count == 0, "forced teardown clears pending callbacks" );
		Reply( quote );
		panel = manager.privateReplies;
		Current = new();
		Reply( "stale manager" );
		Frame( panel );
		check( panel.Entries.Count == 0 && Current.privateReplies == null, "retired manager cannot replay receipts" );
		check( Log.Messages.Count == logs && Requests.Count == requests, "no private log, retained chat or automatic submission" );

		manager = Current = new();
		Reply( quote );
		panel = manager.privateReplies;
		Frame( panel, "L" );
		click = panel.CaptureClick();
		local.IsActive = false;
		check( !click() && panel.Entries.Count == 1 && Connection.Find( local.Id ) == local
			&& scene == Game.ActiveScene && Current == manager, "inactive local rejects delivery before removal" );
		Frame( panel );
		var original = manager.ticketRecipient;
		foreach ( var host in new[] { false, true } )
		{
			Networking.IsHost = host;
			check( Connection.All.Contains( local ) && Connection.Find( local.Id ) == local,
				"inactive local still discoverable, host " + host );
			manager.ReceiveRoleplay( local.Id, Guid.NewGuid(), "inactive delivery" );
			check( manager.localTicket == ticket && ReferenceEquals( manager.ticketRecipient, original )
				&& scene.Replies == null, "inactive reply cannot replace route, host " + host );
			manager.ReceiveReader( local.Id, Guid.NewGuid(), "", "Board", command );
			check( manager.localTicket == ticket && ReferenceEquals( manager.ticketRecipient, original )
				&& scene.Replies == null, "inactive reader cannot replace route, host " + host );
			// A different local would clear the old ticket if the command reached RPC argument evaluation.
			local = Connection.Local = new( 951 ) { Id = local.Id, IsActive = false };
			Connection.All = [local];
			RoleplayCommand();
			check( manager.localTicket == ticket && ReferenceEquals( manager.ticketRecipient, original ),
				"inactive outbound command cannot bind a replacement, host " + host );
		}
		Networking.IsHost = false;
		check( panel.Entries.Count == 0 && !panel.Expanded && scene.Replies == null,
			"inactive local clears private UI with lingering scene and manager" );
		local = Connection.Local = new( 951 ) { Id = local.Id };
		Connection.All = [local];
		RoleplayCommand();
		check( manager.localTicket == Guid.Empty && manager.ticketRecipient.Local == local,
			"active outbound retry binds fresh local without old ticket" );
		var freshTicket = Guid.NewGuid();
		manager.ReceiveRoleplay( local.Id, freshTicket, "active delivery" );
		check( manager.localTicket == freshTicket && scene.Replies.Entries.Single().Text == "active delivery",
			"active reply retry displays and updates route" );
		var originalLocale = Game.Language;
		var noticeLocale = LocaleChecks.Read( "fr" );
		const string returnNotice = "An operator returned you to Citizen.";
		const string resetNotice = "An operator cleared your session RP name.";
		const string citizenPrefix = "Citizen | $500 | ";
		const string courierPrefix = "Courier | $21 | Drop at (400, 0, -2) | ";
		Game.Language = new( noticeLocale ) { SelectedCode = "fr-CA" };
		manager.ReceiveRoleplay( local.Id, freshTicket, citizenPrefix + returnNotice );
		var returned = scene.Replies.Entries[0];
		manager.ReceiveRoleplay( local.Id, freshTicket, courierPrefix + resetNotice );
		var cleared = scene.Replies.Entries[0];
		check( returned.Text == citizenPrefix + noticeLocale["drn.replies.operatorCitizen"]
			&& cleared.Text == courierPrefix + noticeLocale["drn.replies.operatorName"]
			&& returned.Confirmation == null && cleared.Confirmation == null,
			"French operator notices preserve exact status, balance and active destination" );
		Game.Language = new( LocaleChecks.Read( "en" ) ) { SelectedCode = "en" };
		check( returned.Text == citizenPrefix + returnNotice && cleared.Text == courierPrefix + resetNotice,
			"switching to English restores both original private notices" );
		foreach ( var (prefix, body, key) in new[] {
			(citizenPrefix, "Following the server default. Your RP name is hidden from rp who.", "defaultHidden"),
			(courierPrefix, "Following the server default. Your RP name is visible to rp who.", "defaultVisible") } )
		{
			manager.ReceiveRoleplay( local.Id, freshTicket, prefix + body );
			var visibilityReply = scene.Replies.Entries[0];
			check( visibilityReply.Text == prefix + body && visibilityReply.Confirmation == null, "English visibility reset receipt" );
			Game.Language = new( noticeLocale ) { SelectedCode = "fr-CA" };
			check( visibilityReply.Text == prefix + noticeLocale["drn.replies." + key], "French visibility reset preserves status and route" );
			Game.Language = new( LocaleChecks.Read( "en" ) ) { SelectedCode = "en" };
		}
		Game.Language = new( noticeLocale ) { SelectedCode = "fr-CA" };
		foreach ( var literalNotice in new[] { returnNotice, courierPrefix + returnNotice, citizenPrefix + "Staff: " + resetNotice,
			citizenPrefix + resetNotice + " extra", "Citizen | $0500 | " + returnNotice } )
		{
			manager.ReceiveRoleplay( local.Id, freshTicket, literalNotice );
			check( scene.Replies.Entries[0].Text == literalNotice, "noncanonical or authored text remains literal" );
		}
		PrivateReplies.Deliver( scene.Replies, manager, local.Id, citizenPrefix + returnNotice, false );
		check( scene.Replies.Entries[0].Text == citizenPrefix + returnNotice && Log.Messages.Count == logs,
			"reader fallback never translates operator-like content or logs private text" );
		Game.Language = originalLocale;
		manager.ReceiveReader( local.Id, ticket, "", "Board", "active read" );
		check( manager.localTicket == ticket && scene.Replies.Entries[0].Text == "Board\nactive read"
			&& Log.Messages.Count == logs, "active reader retry lands in private replies and updates route privately (7971cef)" );
		scene.Replies.ForceDestroy();

		// Fill F6 before replacing a purchase. Removing the old quote must precede capacity eviction.
		scene = Game.ActiveScene = new();
		manager = Current = new();
		Input.Suppressed = false;
		DrnMenuShell.ToggleTopics();
		scene.Guide.SelectTopic( 4 );
		var issued = RealTime.NowDouble;
		string PurchaseCode() => "rp_buy_confirm " + Guid.NewGuid().ToString( "N" );
		void Offer( string item, string confirmation ) =>
			Reply( $"Buy 1 × {item} for $7? No charge yet. Confirm within 30 seconds with {confirmation}" );
		Reply( quote );
		panel = manager.privateReplies;
		var paymentRow = panel.Entries.Single();
		RealTime.NowDouble++;
		var originalCode = PurchaseCode();
		Reply( "Acheter une unité de pommes du marché municipal pour sept dollars ? Aucun débit avant confirmation. Confirmez dans les trente secondes avec " + originalCode );
		var prior = panel.Entries[0];
		RealTime.NowDouble++;
		manager.ReceiveReader( local.Id, ticket, "", "Board", originalCode );
		var literal = panel.Entries[0];
		// 913483c: plain receipts over the M menu are dropped; this one arrives with the menu closed.
		var shopMenu = scene.Guide;
		DrnMenuShell.Toggle();
		Reply( "stock update" );
		Input.Suppressed = false;
		DrnMenuShell.ToggleTopics();
		scene.Guide.SelectTopic( 4 );
		check( !panel.Expanded && panel.ShownCapacity == null && manager.receiptCapacityReads.Count == 0,
			"an unread purchase exposes no capacity action on the collapsed HUD" );
		Frame( panel, "L" );
		check( panel.Expanded && panel.Entries.Count == 4 && literal.Text == "Board\n" + originalCode
			&& !prior.ReplacesReview && !literal.ReplacesReview && literal.Confirmation == null, "purchase-like board stays literal over Shop" );
		PrivateReplies.Copies.Clear();
		check( panel.ShownCapacity == null, "the selected stock update cannot expose another row's purchase control" );
		panel.PickFixtureDetail( prior );
		check( panel.ShownCapacity == prior && panel.Entries.First() != prior,
			"the newer stock update and literal board leave the retained purchase actionable" );
		var capacityOnly = panel.CaptureCapacity();
		var beforeRead = (Requests.Count, Quotes.Count, ShopConfirmations.Count, PaymentConfirmations.Count, prior.Expires);
		capacityOnly();
		capacityOnly();
		check( manager.receiptCapacityReads.SequenceEqual( [DrnMenuShell.FrenchSelected()] ) && panel.ShownCapacity == prior
			&& beforeRead == (Requests.Count, Quotes.Count, ShopConfirmations.Count, PaymentConfirmations.Count, prior.Expires)
			&& prior.Confirmation == originalCode && PrivateReplies.Copies.Count == 0,
			"the current capacity button sends one private read without purchasing, copying or extending the quote" );
		RealTime.NowDouble = issued + 9;
		foreach ( var product in new[] { "qa.apple", "qa.pear" } )
		{
			check( panel.ShownCapacity == prior, "only the retained purchase offers a capacity action before " + product );
			var retiredCapacity = panel.CaptureCapacity();
			var beforeCapacity = manager.receiptCapacityReads.Count;
			var retired = panel.CaptureActions( prior );
			RealTime.NowDouble++;
			var latest = PurchaseCode();
			Offer( product, latest );
			retiredCapacity();
			check( manager.receiptCapacityReads.Count == beforeCapacity && panel.ShownCapacity == panel.Entries[0]
				&& panel.ShownCapacity != prior, "replacement retires the displayed capacity action even for the same product " + product );
			retired.Copy();
			retired.Clear();
			panel.CaptureActions( prior ).Copy();
			panel.CaptureActions( literal ).Copy();
			check( panel.Entries.Count == 4 && !panel.Entries.Contains( prior ) && panel.Entries[0].Confirmation == latest && panel.Entries[0].ReplacesReview && !panel.Entries[0].Unread
				&& panel.Entries[1].Text == "stock update" && panel.Entries[2] == literal && panel.Entries[3] == paymentRow
				&& PrivateReplies.Copies.Count == 0, "purchase replacement retires only previous purchase " + product );
			prior = panel.Entries[0];
		}
		panel.PickFixtureDetail( paymentRow );
		panel.CaptureActions( paymentRow ).Copy();
		panel.PickFixtureDetail( prior );
		panel.CaptureActions( prior ).Copy();
		check( PrivateReplies.Copies.SequenceEqual( [command, prior.Confirmation] ), "independent payment and latest purchase copy" );
		check( panel.CopyNotice( prior ) == false && panel.CopyNotice( paymentRow ) == null,
			"copy requested belongs to the purchase alone" );
		var sameBody = prior;
		Reply( sameBody.Text );
		prior = panel.Entries[0];
		check( prior.Text == sameBody.Text && prior.Anchor != sameBody.Anchor && prior.Expires == sameBody.Expires
			&& panel.CopyNotice( prior ) == null && panel.CopyNotice( sameBody ) == null,
			"an identical quote at the same instant cannot inherit the old copy status" );
		panel.CheckCopyFailure( prior, check );
		RealTime.NowDouble = issued + 30;
		Frame( panel );
		check( panel.ExpiredReview && !panel.Entries.Contains( paymentRow ) && panel.Entries.Contains( literal ) && panel.Entries.Contains( prior ),
			"payment expires before purchase and board" );
		RealTime.NowDouble = issued + 40;
		Frame( panel );
		check( panel.Entries.Single() == prior, "latest purchase survives previous purchase deadline" );
		var expiringCapacity = panel.CaptureCapacity();
		var beforeExpiry = manager.receiptCapacityReads.Count;
		var late = panel.CaptureActions( prior );
		RealTime.NowDouble++;
		expiringCapacity();
		check( RealTime.NowDouble == prior.Expires && panel.Entries.Contains( prior ) && panel.ShownCapacity == null
			&& manager.receiptCapacityReads.Count == beforeExpiry, "capacity expires before the still-mounted purchase is pruned" );
		late.Copy();
		Frame( panel );
		check( PrivateReplies.Copies.Count == 2 && panel.Entries.Count == 0, "purchase expires before delayed click" );
		Input.Suppressed = false;
		DrnMenuShell.ToggleTopics();
		Reply( quote );
		Frame( manager.privateReplies, "L" );
		manager.privateReplies.CheckClearTab( check );
		var untouched = (Requests.Count, Quotes.Count, ShopConfirmations.Count, PaymentConfirmations.Count, PrivateReplies.Copies.Count);
		Reply( quote );
		manager.privateReplies.CheckInbox( check, Reply );
		void Message( string text ) => manager.privateReplies = PrivateReplies.Deliver( manager.privateReplies, manager, local.Id, text, false );
		Message( "Oldest long reply" );
		manager.privateReplies.CheckReaderRotation( check, Message );
		Message( "Same private update" );
		manager.privateReplies.CheckReplyIdentity( check, Message );
		check( untouched == (Requests.Count, Quotes.Count, ShopConfirmations.Count, PaymentConfirmations.Count, PrivateReplies.Copies.Count),
			"inbox navigation cannot quote, confirm, copy or send" );
		var reorderStart = RealTime.NowDouble;
		Message( "Expiring private update" );
		RealTime.NowDouble = reorderStart + 5;
		Offer( "qa.apple", PurchaseCode() );
		panel = manager.privateReplies;
		var survivor = panel.Entries[0];
		Frame( panel, "L" );
		panel.CheckSlotReorder( check, survivor, Message, () => manager.receiptCapacityReads.Count );

		// Retired 93261a9: the PaymentForm report-cover and replacement checks (payments are the Payments rail page now).
		// Retired (R-11 step 3, Client UI): the receipt cover over the old Shop quote draft (RenderProduct, CaptureShop): pending
		// and focused fields, a changed draft, a same-ID sender and the fresh callback. DrnShopPage owns buying.

		// Retired (Client UI, after R-11 step 7): the guide half of the covered page-click loop (CaptureFirstPage, CanRequestPage on the old
		// Voting topic). cb41460 had already retired the JobPicker half.
	}
}
