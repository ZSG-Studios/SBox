using DarkRPNext.Client;
using Sandbox.UI;

namespace DarkRPNext.Client
{
	public sealed partial class StaffComposer
	{
		internal void Compose()
		{
			UpdatesTab = new Button { Parent = Panel };
			ComposeTab = new Button { Parent = Panel };
			if ( readingUpdates ) ShowStaffTask( revision, false );
		}
		internal void CheckStaffTabs( Action<bool,string> check )
		{
			var displayed = revision;
			var originalDraft = Draft;
			var language = Game.Language?.SelectedCode;
			var visit = previewRevision;
			PreviewButton = new Button { Parent = Panel };
			void OpenPreview() => TogglePreview( displayed, visit, language );
			check( !previewing && !PreviewBody.IsValid(), "a new staff draft starts without a private preview" );
			OpenPreview();
			PreviewBody = new Label { Parent = Panel, Tokenize = false, Text = Draft.Text };
			OpenPreview();
			check( previewing && InputFocus.Current == PreviewButton && PreviewBody.Text == "private draft",
				"replaying the original preview click cannot toggle the current preview off" );
			var returnVisit = previewRevision;
			var send = CaptureActions().Send;
			UpdatesTab.Focus();
			InputFocus.Next = ComposeTab;
			ShowStaffTask( displayed, true );
			check( !readingUpdates && InputFocus.Next == ComposeTab, "departing updates tab preserves pending focus" );
			InputFocus.Clear();
			ShowStaffTask( displayed, true );
			send();
			check( !previewing && PreviewBody.Text == "" && ReferenceEquals( Draft, originalDraft ),
				"updates clear the old preview body and retain the same private editor" );
			check( readingUpdates && InputFocus.Current == UpdatesTab && Draft.Text == "private draft",
				"hidden composition cannot send and retains draft on updates" );
			ShowStaffTask( revision, false );
			TogglePreview( displayed, returnVisit, language );
			OpenPreview();
			check( !previewing && PreviewBody.Text == "" && Draft.Text == "private draft",
				"neither retained preview action can reveal the draft after a task round trip" );
			check( !readingUpdates && InputFocus.Current == ComposeTab, "explicit compose restores the draft task" );
			TogglePreview( revision, previewRevision, language );
			check( previewing && InputFocus.Current == PreviewButton, "a fresh preview still opens on the restored task" );
			PreviewBody.Text = Draft.Text;
			ComposeTab.Focus();
			InputFocus.Next = UpdatesTab;
			ComposeDisplayed( revision, previewRevision, language );
			check( previewing && InputFocus.Next == UpdatesTab, "the fixed return tab respects a queued move to updates" );
			InputFocus.Next = null;
			ComposeDisplayed( revision, previewRevision, language );
			check( !previewing && PreviewBody.Text == "" && InputFocus.Current == originalDraft && Draft.Text == "private draft",
				"return to draft clears the preview and focuses the unchanged editor" );
			Draft.Focus();
		}
		internal void CheckLateInlineReply( Action<bool,string> check, Action receive )
		{
			var editor = Draft;
			var text = editor.Text;
			RenderStaffLayout();
			ShowStaffTask( revision, true );
			LimitsButton = new Button { Parent = Sheet, Box = (42,1) };
			if ( inbox.Entries.Count > 0 )
				NewestUpdate = new Label { Parent = Sheet, Box = (41,1), Text = inbox.Entries[0].Text, Tokenize = false };
			LimitsButton.Focus();
			HandleShortcut();
			HandleShortcut();
			check( readingUpdates && lastFocus == LimitsButton && Sheet.ScrollCalls.Last() == 42,
				"the updates action has already been revealed before inline feedback arrives" );
			Sheet.ScrollCalls.Clear();
			receive();
			HandleShortcut();
			check( readingUpdates && InputFocus.Current == LimitsButton && Sheet.ScrollCalls.Count == 0
				&& EffectiveLimits == (120,-1) && Draft == editor && Draft.Text == text,
				"late inline feedback updates the limits without scrolling private updates or moving focus" );
			ComposeTab.Focus();
			ComposeDisplayed( revision, previewRevision, Game.Language?.SelectedCode );
			HandleShortcut();
			check( !readingUpdates && InputFocus.Current == editor && Draft == editor && Draft.Text == text
				&& EffectiveLimits == (120,-1), "explicit return restores the measured draft with its received limits" );
		}
		internal void CheckUpdateNavigation( Action<bool,string> check )
		{
			var draft = Draft;
			var text = draft.Text;
			RenderStaffLayout();
			ShowStaffTask( revision, true );
			LimitsButton.Box = (42, 1);
			LimitsButton.Focus();
			NewestUpdate = new Label { Parent = Sheet, Box = (41, 1), Text = "previous update", Tokenize = false };
			HandleShortcut();
			HandleShortcut();
			check( readingUpdates && Sheet.ScrollCalls.Count == 0 && DraftLength == text.Length,
				"updates wait for the current literal reply while preserving draft length" );
			NewestUpdate.Text = inbox.Entries[0].Text;
			HandleShortcut();
			HandleShortcut();
			check( Sheet.ScrollCalls.SequenceEqual( [41,42] ) && InputFocus.Current == LimitsButton,
				"the current private update and its action are revealed once in reading order" );
			ShowStaffTask( revision, false );
			check( !readingUpdates && InputFocus.Current == ComposeTab && Draft == draft && Draft.Text == text,
				"return to draft keeps the original editor and text until explicit focus" );
			Sheet.ScrollCalls.Clear();
			HandleShortcut();
			LimitsButton.Focus();
			HandleShortcut();
			check( Sheet.ScrollCalls.Count == 0 && InputFocus.Current == LimitsButton && lastFocus == null,
				"the pinned Compose tab and a retained Updates action cannot scroll the draft" );
			Draft.Focus();
			var measuredDraft = Draft.Box;
			Draft.Box = default;
			HandleShortcut();
			Draft.Box = measuredDraft;
			Draft.SetClass( "hidden-task", true );
			HandleShortcut();
			check( Sheet.ScrollCalls.Count == 0 && lastFocus == null && InputFocus.Current == Draft,
				"unmeasured and hidden draft controls leave the sheet untouched" );
			Draft.SetClass( "hidden-task", false );
			HandleShortcut();
			HandleShortcut();
			check( Sheet.ScrollCalls.SequenceEqual( [22,21] ) && InputFocus.Current == draft && Draft.Text == text,
				"the visible measured draft reveals its action row and editor once without editing" );
			ShowStaffTask( revision, true );
			ComposeTab.Focus();
			ComposeDisplayed( revision, previewRevision, Game.Language?.SelectedCode );
			InputFocus.Next = UpdatesTab;
			HandleShortcut();
			check( !readingUpdates && InputFocus.Next == UpdatesTab && Draft == draft && Draft.Text == text,
				"a queued tab interrupts the return from private updates" );
			InputFocus.Next = null;
			ComposeTab.Focus();
			HandleShortcut();
			check( InputFocus.Current == ComposeTab, "focus alone never retries an interrupted draft return" );
			Sheet.ScrollCalls.Clear();
			ComposeDisplayed( revision, previewRevision, Game.Language?.SelectedCode );
			HandleShortcut();
			check( InputFocus.Current == draft && Draft == draft && Draft.Text == text && Sheet.ScrollCalls.Contains( 21 ),
				"explicit Edit draft retries the interrupted return on the active tab and reveals the same editor" );
		}
		private void RefocusAfterArrival( Action<bool,string> check, Label row )
		{
			check( Sheet.ScrollCalls.Count == 0 && requestedAfter == null && InputFocus.Current == LimitsButton
				&& ReferenceEquals( NewestUpdate, row ) && row.Text == inbox.Entries[0].Text,
				"an uncorrelated inbox arrival preserves manual scroll even after the current text renders" );
			LimitsButton.Blur();
			HandleShortcut();
			LimitsButton.Focus();
			HandleShortcut();
			HandleShortcut();
		}
		// QA-2035 · SDK-1996/1997: consecutive arrivals with focus on the limits button.
		internal void CheckConsecutiveUpdateReveal( Action<bool,string> check, Action<string> deliver )
		{
			var draft = Draft;
			var draftText = draft.Text;
			var limitChecks = 0;
			deliver( "seeded update" );
			LimitsButton = new Button { Parent = Panel };
			RenderStaffLayout();
			ShowStaffTask( revision, true );
			check( ReadingStaffUpdates && InputFocus.Current == UpdatesTab && Draft == draft && Draft.Text == draftText,
				"switching to updates keeps the draft editor, text and tab focus" );
			LimitsButton.Box = (42, 1);
			LimitsButton.Focus();
			// The unkeyed first label is mounted once; later renders retext the same element in place.
			var retained = new Label { Parent = Sheet, Box = (41, 1), Text = inbox.Entries[0].Text, Tokenize = false };
			NewestUpdate = retained;
			HandleShortcut();
			HandleShortcut();
			check( Sheet.ScrollCalls.SequenceEqual( [41, 42] ) && InputFocus.Current == LimitsButton,
				"the mounted newest update reveals once beside the focused limits button" );
			Sheet.ScrollCalls.Clear();
			// Two consecutive updates arrive after an explicit limits check while focus stays on LimitsButton.
			CheckLimits( revision, _ => limitChecks++ );
			var hashBefore = BuildHash();
			deliver( "first consecutive" );
			var hashAfterFirst = BuildHash();
			deliver( "second consecutive" );
			var hashAfterSecond = BuildHash();
			HandleShortcut();
			check( limitChecks == 1 && hashAfterFirst != hashBefore && hashAfterSecond != hashAfterFirst &&
				inbox.Entries.Count == 3 && inbox.Entries[0].Sequence > inbox.Entries[1].Sequence &&
				Sheet.ScrollCalls.Count == 0 && ReferenceEquals( NewestUpdate, retained ) &&
				InputFocus.Current == LimitsButton,
				"consecutive arrivals advance revision and wait for matching text without clearing the stable slot or moving focus" );
			NewestUpdate.Text = inbox.Entries[0].Text;
			HandleShortcut();
			HandleShortcut();
			RefocusAfterArrival( check, retained );
			check( Sheet.ScrollCalls.SequenceEqual( [41, 42] ) && ReferenceEquals( NewestUpdate, retained ) &&
				InputFocus.Current == LimitsButton && NewestUpdate.Text == inbox.Entries[0].Text &&
				Draft == draft && Draft.Text == draftText,
				"the same retained slot reveals consecutive updates once while keeping focus on limits" );
			Sheet.ScrollCalls.Clear();
			// A further unsolicited arrival with focus still parked does not clear the slot, scroll or steal focus.
			deliver( "third consecutive" );
			HandleShortcut();
			check( Sheet.ScrollCalls.Count == 0 && ReferenceEquals( NewestUpdate, retained ) &&
				InputFocus.Current == LimitsButton,
				"a parked focus cannot rescroll, clear the stable slot or steal focus" );
			NewestUpdate.Text = inbox.Entries[0].Text;
			LimitsButton.Blur();
			HandleShortcut();
			check( ReferenceEquals( NewestUpdate, retained ) && InputFocus.Current == null,
				"the departing focus tick keeps the retained label" );
			LimitsButton.Focus();
			HandleShortcut();
			check( Sheet.ScrollCalls.SequenceEqual( [41, 42] ) && ReferenceEquals( NewestUpdate, retained ) &&
				InputFocus.Current == LimitsButton && NewestUpdate.Text == inbox.Entries[0].Text,
				"refocusing limits reveals the latest consecutive update through the same retained slot" );
			Sheet.ScrollCalls.Clear();
			// A local SDK refusal has a dedicated, revision-bound target, unlike an inbox arrival.
			var onMenu = Game.IsOnMenu;
			try
			{
				Game.IsOnMenu = true;
				CheckLimits( revision );
			}
			finally { Game.IsOnMenu = onMenu; }
			LimitsFeedback = new Label { Parent = Sheet };
			HandleShortcut();
			check( refusedLimitsRevision == revision && requestedAfter == null && Sheet.ScrollCalls.Count == 0
				&& ReferenceEquals( NewestUpdate, retained ) && InputFocus.Current == LimitsButton,
				"refused limits wait for measured feedback without revealing the unrelated newest message" );
			LimitsFeedback.Box = (44, 1);
			HandleShortcut();
			HandleShortcut();
			check( Sheet.ScrollCalls.SequenceEqual( [44, 42] ) && InputFocus.Current == LimitsButton
				&& ReferenceEquals( NewestUpdate, retained ) && retained.Text == inbox.Entries[0].Text
				&& Draft == draft && Draft.Text == draftText && limitChecks == 1,
				"limits refusal reveals its own feedback and action once without editing or retrying" );
			Sheet.ScrollCalls.Clear();
		}
		// QA-2035 · SDK-1996/1997: an empty tick cannot clear the retained slot before actual removal.
		internal void CheckEmptyRefillRetention( Action<bool,string> check, Action<string> deliver )
		{
			var limitChecks = 0;
			deliver( "before empty" );
			LimitsButton = new Button { Parent = Panel };
			RenderStaffLayout();
			ShowStaffTask( revision, true );
			LimitsButton.Box = (42, 1);
			LimitsButton.Focus();
			var retained = new Label { Parent = Sheet, Box = (41, 1), Text = inbox.Entries[0].Text, Tokenize = false };
			NewestUpdate = retained;
			HandleShortcut();
			HandleShortcut();
			check( Sheet.ScrollCalls.SequenceEqual( [41, 42] ) && ReferenceEquals( NewestUpdate, retained ),
				"the pre-empty update reveals through the mounted slot" );
			Sheet.ScrollCalls.Clear();
			// Drain the inbox by expiry, then run the composer tick while it is momentarily empty.
			RealTime.NowDouble += 61;
			((Component.ISceneStage)inbox).Start();
			check( inbox.Entries.Count == 0 && ReferenceEquals( NewestUpdate, retained ) && ReadingStaffUpdates,
				"the empty inbox tick retains the update label and the reading tab" );
			HandleShortcut();
			check( inbox.Entries.Count == 0 && ReferenceEquals( NewestUpdate, retained ) &&
				Sheet.ScrollCalls.Count == 0 && InputFocus.Current == LimitsButton,
				"the composer tick cannot clear the retained label or scroll stale text while empty" );
			// Refill before any redraw removes the label, keeping focus continuously on LimitsButton.
			CheckLimits( revision, _ => limitChecks++ );
			deliver( "refill arrival" );
			HandleShortcut();
			check( limitChecks == 1 && inbox.Entries.Count == 1 && Sheet.ScrollCalls.Count == 0 &&
				ReferenceEquals( NewestUpdate, retained ) && InputFocus.Current == LimitsButton,
				"refill before redraw keeps the retained slot and waits for matching text without losing focus" );
			NewestUpdate.Text = inbox.Entries[0].Text;
			HandleShortcut();
			HandleShortcut();
			RefocusAfterArrival( check, retained );
			check( Sheet.ScrollCalls.SequenceEqual( [41, 42] ) && ReferenceEquals( NewestUpdate, retained ) &&
				InputFocus.Current == LimitsButton && NewestUpdate.Text == inbox.Entries[0].Text,
				"the retained slot reveals the refilled update once without losing ref or focus" );
			Sheet.ScrollCalls.Clear();
			// Model actual removal on an empty render, followed by a later remount.
			RealTime.NowDouble += 61;
			((Component.ISceneStage)inbox).Start();
			NewestUpdate = null;
			HandleShortcut();
			check( inbox.Entries.Count == 0 && NewestUpdate == null && Sheet.ScrollCalls.Count == 0 &&
				InputFocus.Current == LimitsButton,
				"actual removal clears NewestUpdate cleanly without moving focus" );
			CheckLimits( revision, _ => limitChecks++ );
			deliver( "after removal" );
			HandleShortcut();
			check( limitChecks == 2 && Sheet.ScrollCalls.Count == 0 && NewestUpdate == null &&
				InputFocus.Current == LimitsButton,
				"after actual removal, reveal waits until Razor mounts a fresh label" );
			var remounted = NewestUpdate = new Label { Parent = Sheet, Box = (43, 1), Text = inbox.Entries[0].Text, Tokenize = false };
			HandleShortcut();
			HandleShortcut();
			RefocusAfterArrival( check, remounted );
			check( Sheet.ScrollCalls.SequenceEqual( [43, 42] ) && ReferenceEquals( NewestUpdate, remounted ) &&
				!ReferenceEquals( remounted, retained ) && InputFocus.Current == LimitsButton,
				"remounting after actual removal reveals the new label once beside limits" );
			Sheet.ScrollCalls.Clear();
		}
		// QA-2035 · SDK-1996/1997: arrivals during draft editing keep the retained draft private.
		internal void CheckDraftArrivalRetention( Action<bool,string> check, Action<string> deliver, Action<string> deliverForeign )
		{
			var draft = Draft;
			var draftText = draft.Text;
			RenderStaffLayout();
			draft.Focus();
			HandleShortcut();
			check( !ReadingStaffUpdates && InputFocus.Current == draft && Draft.Text == draftText,
				"the compose tab owns the focused draft before arrivals" );
			deliverForeign( "foreign during editing" );
			HandleShortcut();
			check( inbox.Entries.Count == 0 && ReferenceEquals( Draft, draft ) && Draft.Text == draftText &&
				InputFocus.Current == draft && !ReadingStaffUpdates,
				"foreign updates are ignored during draft editing without disturbing focus or text" );
			deliver( "while editing" );
			HandleShortcut();
			check( ReferenceEquals( Draft, draft ) && Draft.Text == draftText && !inbox.ShowsBadge &&
				InputFocus.Current == draft && InputFocus.Next == null && !ReadingStaffUpdates,
				"an arrival during editing keeps the exact editor, text and focus without auto-reading" );
			deliver( "still editing" );
			deliver( "third while editing" );
			HandleShortcut();
			ObserveRender();
			check( ReferenceEquals( Draft, draft ) && Draft.Text == draftText && !inbox.ShowsBadge &&
				InputFocus.Current == draft && InputFocus.Next == null && !ReadingStaffUpdates &&
				inbox.Entries.Count == 3 && inbox.Entries[0].Sequence > inbox.Entries[1].Sequence,
				"consecutive arrivals never switch tabs, steal focus or edit the retained draft" );
		}
		internal TextEntry RenderDraft() => Draft = new() { Parent = Panel };
		internal (Panel Sheet, Panel Error, Panel Row) RenderStaffLayout()
		{
			Sheet = new() { Parent = Panel };
			Draft.Parent = Sheet;
			Draft.Box = (21,1);
			Validation = new() { Parent = Sheet };
			ActionRow = new() { Parent = Sheet, Box = (22,1) };
			return (Sheet, Validation, ActionRow);
		}
		internal (Panel Send, Panel Close) RenderActions()
		{
			RenderStaffLayout();
			SendButton = new Button { Parent = ActionRow };
			CloseButton = new Button { Parent = Panel };
			return (SendButton, CloseButton);
		}
		internal Action CaptureLimits()
		{
			LimitsButton = new Button { Parent = Panel };
			var displayed = revision;
			return () => CheckLimits( displayed, GameManager.ReadStaffMessageStatus );
		}
		internal void ReadEffectiveLimits()
		{
			InlineButton ??= new Button { Parent = Panel };
			ReadInlineLimits(revision,Game.Language?.SelectedCode);
		}
		internal (int Limit,int Wait)? EffectiveLimits => CurrentLimits(limits) ? limits.Values : null;
		internal bool LimitsRetired => limits == null && limitsExpired;
		internal int CheckedWaitSeconds => CurrentLimitCheck?.WaitSeconds ?? 0;
		internal bool HasValidation => invalidDraft;
		internal bool HasDeclinedDraft => sendState == SendState.Declined && sending == Guid.Empty && DraftLength > 0;
		internal bool ShowsEditedAcceptance( bool french ) => sendState == SendState.Edited && sending == Guid.Empty
			&& StaffPhrase( "unsentDraft", "" ) == (french ? "Brouillon actuel · Non envoyé" : "Current draft · Unsent")
			&& StaffPhrase( "sendChanged", "" ) == (french ? "Message précédent accepté." : "Previous message accepted.");
		internal int DraftUnits => DraftLength;
		internal bool ReadingStaffUpdates => readingUpdates;
		internal bool Expiring => FinalMinute;
		internal void ObserveEdit() => DraftEdited(Draft.Text);
		internal void ClickSend() => Send();
		internal void ObserveRender() => _ = BuildHash();
		internal void ClickCancel() => Cancel();
		internal (Action Send, Action Cancel) CaptureActions()
		{
			var displayed = revision;
			return (() => { if ( !readingUpdates ) SendDisplayed( displayed ); }, () => CancelDisplayed( displayed ));
		}
	}
	public sealed partial class StaffInbox
	{
		internal bool ShowsBadge => Pending;
	}
}

public sealed partial class GameManager
{
	private readonly List<(string Text,bool French,Guid Request)> correlatedDrafts = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestStaffDraft(string text,bool french,Guid request,bool capture = true) =>
		correlatedDrafts.Add((text,french,request));
	private readonly List<(string Text,bool French)> draftRequests = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestStaffMessage(string text,bool capture = true) => draftRequests.Add((text,false));
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestFrenchStaffMessage(string text,bool capture = true) => draftRequests.Add((text,true));
	internal readonly List<bool> AccessRequests = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestMyStaffAccess(bool french,bool capture = true) => AccessRequests.Add(french);
	private readonly List<(Guid Request,bool French)> sendLimitReads = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestStaffSendLimits(Guid request,bool french,bool capture = true) => sendLimitReads.Add((request,french));
	private readonly List<bool> staffStatusRequests = [];
	[System.Runtime.CompilerServices.OverloadResolutionPriority(1)]
	private void RequestStaffMessageStatus(bool french,bool capture = true) => staffStatusRequests.Add(french);
	internal void DeliverStaffUpdate(Guid recipient, string text) => ReceiveStaffMessage(recipient, text);
	internal (int Drafts, int Legacy, int Limits, int Status) StaffTraffic =>
		(correlatedDrafts.Count, draftRequests.Count, sendLimitReads.Count, staffStatusRequests.Count);
	internal static void CheckStaffPanel( Action<bool,string> check )
	{
		var scene = Game.ActiveScene = new();
		var manager = Current = new();
		var local = Connection.Local = new( 701 );
		Connection.All = [local];
		const string text = "Staff · 702\nPrivate update";
		int logs = Log.Messages.Count, commands = Requests.Count;
		Input.EscapePressed = false;
		InputFocus.Next = null;
		var other = InputFocus.Current = new TextEntry();
		RealTime.NowDouble = 100;
		void Deliver( string message = text ) => manager.ReceiveStaffMessage( local.Id, message );
		static void Tick( Component.ISceneStage stage ) => stage.Start();
		var markup = File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "StaffInbox.razor" ) );
		// 3c83d69: the badge is a Theme card (mail glyph, #drn.staff.pending, a count only above one, a caption).
		// Retired: the frozen pre-Theme markup with the "DarkRP → Reports → Private updates" route and inline palette.
		const string expectedBadge = """
		<root>
			@if ( Pending )
			{
				<div class="badge drn-card">
					<div class="head drn-row-layout">
						<i class="glyph drn-accent-text">mail</i>
						<label class="heading drn-heading drn-grow">#drn.staff.pending</label>
						@if ( PendingCount > 1 )
						{
							<label class="count drn-caption">@DrnFormat.Number( PendingCount )</label>
						}
					</div>
					<label class="where drn-caption">Read it in Reports</label>
				</div>
			}
		</root>
		""";
		var passive = markup[markup.IndexOf( "<root>", StringComparison.Ordinal )..].ReplaceLineEndings( "\n" ).TrimEnd( '\n' );
		check( passive == expectedBadge.ReplaceLineEndings( "\n" ),
			"passive staff badge binds only Pending and its count, never sender or message data" );
		check( !passive.Contains( "style=" ) && !passive.Contains( "@onclick" ) && !passive.Contains( "item.Text" )
			&& !passive.Contains( "Entries" ) && !passive.Contains( "F4" ) && !passive.Contains( "#drn.staff.openUpdates" ),
			"the passive badge has no inline style, click or message text" );
		check( DrnFormat.Number( 2 ) == "2" && DrnFormat.Number( 1200 ) == "1,200", "the pending count uses the shared number format" );
		manager.ReceiveStaffMessage( Guid.NewGuid(), text );
		check( scene.Inbox == null, "staff update for other recipient ignored" );
    void CheckAttribution3159()
// QA insertion inside GameManager.CheckStaffPanel in ServerTests/Client/StaffChecks.cs.
// Before the invalid delivery loop at Integration 146 line 474. Calls only the actual local parser.
{
    const string maxHeader = "Staff · 9223372036854775807\n";
    var edgeBody = new string( 'a', 510 ) + "\U0001F33F";
    check( edgeBody.Length == 512 && DarkRPNext.Client.StaffText.Plain( edgeBody )
        && DarkRPNext.Client.StaffText.Delivery( maxHeader + edgeBody )
        && !DarkRPNext.Client.StaffText.Plain( maxHeader + edgeBody ),
        "one attributed update fits the full body limit but cannot be composed as a staff header" );
    foreach ( var rejectedEnvelope in new[] {
        maxHeader + edgeBody + "a", maxHeader + "\uD800", maxHeader + "\uDC00",
        maxHeader + "a\u202Eb", "Staff · 0702\nBody", "Staff · 9223372036854775808\nBody",
        "Staff · ７０２\nBody", maxHeader + "Staff · 702\nBody" } )
    {
        Deliver( rejectedEnvelope );
        check( scene.Inbox == null && !DarkRPNext.Client.StaffText.Delivery( rejectedEnvelope ),
            "staff envelope rejects overflow, invalid UTF-16, hidden formatting, ambiguous IDs and double attribution" );
    }
}
    CheckAttribution3159();
		foreach ( var invalid in new[] { "Staff · 0\nPrivate", "Staff · 2\nExtra\nLine", "<b>", "a\u202Eb", new string( 'a', 513 ) } )
		{
			Deliver( invalid );
			check( scene.Inbox == null, "invalid staff delivery ignored" );
		}
		Deliver();
		var inbox = scene.Inbox;
		check( inbox.ShowsBadge && inbox.Entries.Single().Text == text && scene.Composer == null
			&& InputFocus.Current == other && InputFocus.Next == null
			&& inbox.GameObject.Flags == (GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked),
			"passive local inbox preserves external focus" );
		var savedLayout = (Screen.Height, inbox.Panel.ScaleFromScreen, inbox.Panel.Box);
		var savedStacks = (Notices.Current, scene.ActivityFeed, Hud.ShowNotices, Hud.ShowFeed);
		var originalRevision = inbox.Revision;
		try
		{
			Screen.Height = 1440;
			inbox.Panel.ScaleFromScreen = 0.5f;
			inbox.Panel.Box = (1, 80);
			var notices = Notices.Current = new Notices();
			var feed = scene.ActivityFeed = new Sandbox.Feed();
			Hud.ShowNotices = Hud.ShowFeed = true;
			notices.Panel.AddChild<Panel>();
			feed.Panel.AddChild<Panel>();
			void CheckBadge( float expectedTop, bool obscured, string step )
			{
				Tick( inbox );
				check( MathF.Abs( inbox.Panel.Style.Top.Value - expectedTop ) < 0.001f &&
					inbox.Panel.HasClass( "stack-full" ) == obscured && inbox.Revision == originalRevision &&
					inbox.ShowsBadge && inbox.Entries.Single().Text == text && scene.Composer == null &&
					InputFocus.Current == other && InputFocus.Next == null,
					"measured stacks preserve the passive private update and focus " + step );
			}
			CheckBadge( 194.4f, false, "below the preview" );
			notices.Panel.Box = new( new Panel.LayoutRect( 2, 600 ) { Top = 24 } );
			CheckBadge( 320, false, "below the lower notice edge" );
			feed.Panel.Box = new( new Panel.LayoutRect( 3, 720 ) { Top = 624 } );
			CheckBadge( 680, false, "when the feed leaves an exact fit" );
			feed.Panel.Box = new( new Panel.LayoutRect( 3, 722 ) { Top = 624 } );
			CheckBadge( 681, true, "one panel unit past the bottom" );
			Hud.ShowFeed = false;
			feed.Panel.Opacity = 0.01f;
			CheckBadge( 681, true, "while the hidden feed is still fading" );
			feed.Panel.Opacity = 0f;
			CheckBadge( 320, false, "only after the hidden feed finishes fading" );
			feed.Panel.Opacity = 1f;
			Hud.ShowFeed = true;
			feed.Active = false;
			CheckBadge( 320, false, "while the feed is inactive" );
			feed.Active = true;
			feed.Panel.DeleteChildren();
			Hud.ShowNotices = false;
			CheckBadge( 194.4f, false, "with empty feed and hidden notices" );
			Hud.ShowNotices = true;
			notices.Panel.DeleteChildren();
			inbox.Panel.ScaleFromScreen = 0f;
			CheckBadge( 194.4f, true, "while scale is unavailable" );
			inbox.Panel.ScaleFromScreen = 0.5f;
			CheckBadge( 194.4f, false, "after scale recovers with both stacks empty" );
		}
		finally
		{
			(Screen.Height, inbox.Panel.ScaleFromScreen, inbox.Panel.Box) = savedLayout;
			(Notices.Current, scene.ActivityFeed, Hud.ShowNotices, Hud.ShowFeed) = savedStacks;
		}
		Deliver( "second" );
		RealTime.NowDouble++;
		Deliver( "third" );
		Deliver( "fourth" );
		check( inbox.Entries.Select( item => item.Text ).SequenceEqual( ["fourth","third","second"] ),
			"latest three updates newest first" );
		RealTime.NowDouble = 160;
		Tick( inbox );
		check( inbox.Entries.Count == 2 && inbox.Entries.Last().Text == "third", "individual expiry at sixty seconds" );
		RealTime.NowDouble++;
		Tick( inbox );
		check( scene.Inbox == null && inbox.Entries.Count == 0, "last expired update retires inbox" );

		InputFocus.Current = null;
		Deliver();
		ComposeStaffMessage();
		var form = scene.Composer;
		var field = form.RenderDraft();
		form.Compose();
		field.Text = "unsent";
		field.Focus();
		Deliver( "another update" );
		ComposeStaffMessage();
		check( scene.Composer == form && !scene.Inbox.ShowsBadge && scene.Inbox.Entries.Count == 2
			&& field.Text == "unsent" && InputFocus.Current == field, "inbound delivery preserves active draft and focus" );
		form.ClickCancel();
		bool Cleared() => field.Text == "" && field.UndoCleared && InputFocus.Current != field
			&& scene.Inbox == null && scene.Composer == null;
		check( Cleared(), "cancel clears inbox, draft, undo and focus" );
        manager.CheckStaffBridge150( check );

		var savedLanguage = Game.Language;
		foreach ( var french in new[] { true, false } )
		{
			ComposeStaffMessage();
			form = scene.Composer;
			field = form.RenderDraft();
			form.Compose();
			field.Focus();
			field.Text = "message privé";
			var submit = form.CaptureActions();
			Game.Language = new( LocaleChecks.Read( french ? "fr" : "en" ) ) { SelectedCode = french ? "fr-CA" : "en" };
			submit.Send();
			submit.Send();
			var pending = manager.correlatedDrafts.Single();
			check( pending.Request != Guid.Empty && (pending.Text,pending.French) == ("message privé",french)
				&& manager.draftRequests.Count == 0 && scene.Composer == form && field.Text == pending.Text,
				"one correlated send in the selected language retains the pending draft" );
			manager.ReceiveStaffDraftResult( local.Id, pending.Request, false );
			submit.Send();
			check( scene.Composer == form && form.HasDeclinedDraft && field.Text == pending.Text && manager.correlatedDrafts.Count == 1,
				"refusal preserves text without accepting the previous send action" );
			form.CaptureActions().Send();
			var retry = manager.correlatedDrafts.Skip(1).Single();
			manager.ReceiveStaffDraftResult( local.Id, pending.Request, true );
			manager.ReceiveStaffDraftResult( Guid.NewGuid(), retry.Request, true );
			check( retry.Request != pending.Request && retry.Text == pending.Text && retry.French == french
				&& scene.Composer == form && field.Text == pending.Text, "retired and foreign successes leave the retry open" );
			manager.ReceiveStaffDraftResult( local.Id, retry.Request, true );
			check( Cleared() && manager.correlatedDrafts.Count == 2 && manager.draftRequests.Count == 0,
				"matching acceptance closes and clears the exact submitted draft" );
			manager.correlatedDrafts.Clear();

			ComposeStaffMessage();
			form = scene.Composer;
			field = form.RenderDraft();
			form.Compose();
			field.Focus();
			field.Text = pending.Text;
			var originalSend = form.CaptureActions();
			originalSend.Send();
			var original = manager.correlatedDrafts.Single();
			var newerDraft = french ? "nouveau brouillon" : "new unsent draft";
			field.Text = newerDraft;
			form.ObserveEdit();
			var whilePending = form.CaptureActions();
			manager.ReceiveStaffDraftResult( local.Id, original.Request, true );
			manager.ReceiveStaffDraftResult( local.Id, original.Request, true );
			originalSend.Send();
			whilePending.Send();
			check( original.Text == pending.Text && original.French == french && original.Request != retry.Request
				&& scene.Composer == form && field.Text == newerDraft && InputFocus.Current == field
				&& form.ShowsEditedAcceptance( french ) && manager.correlatedDrafts.Count == 1 && manager.draftRequests.Count == 0,
				"only the prior message was accepted, the new draft stays unsent after duplicate delivery and stale clicks" );
			form.ClickCancel();
			check( Cleared(), "explicit cancel clears the retained unsent draft" );
			manager.correlatedDrafts.Clear();
		}
		Game.Language = savedLanguage;

		var sent = new List<string>();
		void Open()
		{
			manager.OpenStaffComposer( sent.Add );
			form = scene.Composer;
			field = form.RenderDraft();
			form.Compose();
			field.Focus();
			field.Text = "private draft";
		}
		Game.Language = new(LocaleChecks.Read("fr")) { SelectedCode = "fr-CA" };
		Open();
		var loweredDraft = new string('x',119) + "🌿";
		field.Text = loweredDraft;
		form.ObserveEdit();
		form.ReadEffectiveLimits();
		var firstLimits = manager.sendLimitReads.Single();
		manager.ReceiveStaffSendLimits(Guid.NewGuid(),firstLimits.Request,120,0);
		manager.ReceiveStaffSendLimits(local.Id,firstLimits.Request,513,0);
		check(firstLimits.French && form.EffectiveLimits == null && form.DraftUnits == 121,"invalid or foreign send limits cannot affect the counter");
		manager.ReceiveStaffSendLimits(local.Id,firstLimits.Request,120,1);
		manager.ReceiveStaffSendLimits(local.Id,firstLimits.Request,512,0);
		check(form.EffectiveLimits == (120,1) && form.DraftUnits == 121 && field.Text == loweredDraft && sent.Count == 0,
			"effective UTF-16 limit shows one excess unit without trimming or sending");
		manager.ReceiveStaffChoicesInvalidated(local.Id);
		check(form.LimitsRetired && field.Text == loweredDraft,"policy change retires displayed limits without editing the draft");
		form.ReadEffectiveLimits();
		var staleLimits = manager.sendLimitReads.Last().Request;
		Game.Language = new(LocaleChecks.Read("en")) { SelectedCode = "en" };
		Tick(form);
		manager.ReceiveStaffSendLimits(local.Id,staleLimits,120,0);
		check(form.LimitsRetired && manager.sendLimitReads.Count == 2,"locale switch retires pending limits without rereading");
		form.ReadEffectiveLimits();
		var freshLimits = manager.sendLimitReads.Last();
		manager.ReceiveStaffSendLimits(local.Id,staleLimits,240,0);
		form.CheckLateInlineReply( check, () => manager.ReceiveStaffSendLimits(local.Id,freshLimits.Request,120,-1) );
		check(!freshLimits.French && form.EffectiveLimits == (120,-1) && sent.Count == 0 && manager.draftRequests.Count == 0
			&& field.Text == loweredDraft && scene.Composer == form,"explicit retry shows unavailable wait and preserves the unsent draft");
		form.ClickCancel();
		var checkedSends = new List<string>();
		var corrected = new string('x',118) + "🌿";
		manager.OpenStaffComposer(checkedSends.Add);
		form = scene.Composer;
		field = form.RenderDraft();
		form.Compose();
		field.Text = corrected;
		field.Focus();
		form.ReadEffectiveLimits();
		RealTime.NowDouble += 0.5;
		var receivedAt = RealTime.NowDouble;
		manager.ReceiveStaffSendLimits(local.Id,manager.sendLimitReads.Last().Request,120,1250);
		var delayedSend = form.CaptureActions();
		delayedSend.Send();
		check(form.CheckedWaitSeconds == 2 && form.EffectiveLimits?.Limit == form.DraftUnits && form.DraftUnits == 120
			&& checkedSends.Count == 0 && scene.Composer == form
			&& field.Text == corrected && InputFocus.Current == field,"fresh wait keeps the full draft and focus");
		RealTime.NowDouble = receivedAt + 1.249;
		form.ClickSend();
		check(form.CheckedWaitSeconds == 1 && field.Text == corrected && checkedSends.Count == 0,
			"the final fractional second uses receipt time, not request time");
		RealTime.NowDouble = receivedAt + 1.25;
		Tick(form);
		check(form.CheckedWaitSeconds == 0 && checkedSends.Count == 0 && field.Text == corrected,
			"reaching the exact wait deadline does not submit the draft");
		form.ClickSend();
		check(Cleared() && checkedSends.Single() == corrected,"manual retry after the wait delivers the complete draft once");
		foreach (var end in new[] { "correct", "invalidate", "expire" })
		{
			manager.OpenStaffComposer(checkedSends.Add);
			form = scene.Composer;
			field = form.RenderDraft();
			form.Compose();
			field.Focus();
			field.Text = corrected;
			form.ReadEffectiveLimits();
			var request = manager.sendLimitReads.Last().Request;
			manager.ReceiveStaffSendLimits(local.Id,request,120,0);
			var checkedBefore = checkedSends.Count;
			var click = form.CaptureActions();
			field.Text = loweredDraft;
			click.Send();
			check(scene.Composer == form && field.Text == loweredDraft && InputFocus.Current == field
				&& form.EffectiveLimits == (120,0) && checkedSends.Count == checkedBefore,
				"paste before render respects the checked cap without closing or trimming the draft");
			if (end == "correct")
			{
				field.Text = corrected;
				form.ObserveEdit();
			}
			else if (end == "invalidate") manager.ReceiveStaffChoicesInvalidated(local.Id);
			else RealTime.NowDouble += 10;
			check(checkedSends.Count == checkedBefore,"correction, policy change and expiry never submit automatically");
			form.ClickSend();
			check(Cleared() && checkedSends.Skip(checkedBefore).Single() == (end == "correct" ? corrected : loweredDraft),
				"deliberate send honors the current cap only and passes the complete draft to host validation");
		}
		Game.Language = savedLanguage;
		Open();
		var initialLanguage = Game.Language;
		var previousActions = form.CaptureActions();
		var limitsClick = form.CaptureLimits();
		Game.Language = new( LocaleChecks.Read( "fr" ) ) { SelectedCode = "fr-CA" };
		check( manager.staffStatusRequests.Count == 0, "opening composer and switching locale never requests status" );
		limitsClick();
		limitsClick();
		previousActions.Send();
		previousActions.Cancel();
		Deliver( "Messagerie du personnel : activée | Maximum : 240 unités UTF-16 | Délai restant : 0 ms" );
		check( manager.staffStatusRequests is [true] && sent.Count == 0 && scene.Composer == form
			&& scene.Inbox.Entries.Single().Text.StartsWith( "Messagerie du personnel" )
			&& field.Text == "private draft" && InputFocus.Current == field,
			"explicit status retires stale actions without submitting, clearing or displacing the draft" );
		form.CheckUpdateNavigation( check );
		check( manager.staffStatusRequests is [true] && sent.Count == 0, "reading a staff reply never repeats the request or sends the draft" );
		Game.Language = initialLanguage;
		form.ClickCancel();
		Open();
		foreach ( var invalid in new[] { " padded", "a\nb", "e\u0301", new string( 'x', 513 ) } )
		{
			field.Text = invalid;
			form.ClickSend();
			check( sent.Count == 0 && scene.Composer == form, "invalid staff draft remains local" );
		}
		var language = Game.Language;
		Game.Language = new( LocaleChecks.Read( "en" ) ) { SelectedCode = "en" };
		var (sheet, error, row) = form.RenderStaffLayout();
		Tick( form );
		Tick( form );
		check( sheet.ScrollCalls.Count == 0, "staff validation waits for measured feedback" );
		error.Box = (23,1);
		Tick( form );
		Tick( form );
		check( sheet.ScrollCalls.SequenceEqual( [22,23,21] ), "staff validation reveals actions and feedback before draft once" );
		sheet.ScrollCalls.Clear();
		Game.Language = new( LocaleChecks.Read( "fr" ) ) { SelectedCode = "fr" };
		Tick( form );
		check( sheet.ScrollCalls.Count == 0, "staff translation skips stale bounds" );
		row.Box = (32,1);
		error.Box = (33,1);
		var close = InputFocus.Next = new Button { Parent = row, Box = (34,1) };
		Tick( form );
		Tick( form );
		check( sheet.ScrollCalls.SequenceEqual( [32,33,34] ) && InputFocus.Next == close && InputFocus.Current == field
			&& field.Text.Length == 513 && sent.Count == 0, "staff FR reflow follows pending Close without stealing focus or sending" );
		InputFocus.Next = null;
		Game.Language = language;
		var limit = new string( 'x', 510 ) + "🌿";
		field.Text = new string( 'x', 511 ) + "🌿";
		form.ObserveEdit();
		form.ClickSend();
		check( form.DraftUnits == 513 && form.HasValidation && sent.Count == 0 && field.Text.EndsWith( "🌿" ),
			"oversized supplementary text stays editable without sending a truncated draft" );
		field.Text = limit;
		form.ObserveEdit();
		check( form.DraftUnits == 512 && !form.HasValidation && sent.Count == 0,
			"corrected UTF-16 count clears validation without posting" );
		form.ClickSend();
		form.ClickSend();
		check( sent.SequenceEqual( [limit] ) && Cleared(), "512 units sent once and erased" );
		// QA-2035 (SDK-1996–1997) · stable newest-update slot and retained draft under arrivals.
		var trafficBefore = manager.StaffTraffic;
		var sentBefore = sent.Count;
		Open();
		form.CheckConsecutiveUpdateReveal( check, message => Deliver( "Staff · 702\n" + message ) );
		form.ClickCancel();
		check( Cleared() && manager.StaffTraffic == trafficBefore && sent.Count == sentBefore,
			"consecutive update coverage stays read-only and cancels cleanly" );
		Open();
		form.CheckEmptyRefillRetention( check, message => Deliver( "Staff · 702\n" + message ) );
		form.ClickCancel();
		check( Cleared() && manager.StaffTraffic == trafficBefore && sent.Count == sentBefore,
			"empty-refill coverage never requests status or sends and cancels cleanly" );
		Open();
		field.Text = "retained under arrivals";
		form.CheckDraftArrivalRetention( check, message => Deliver( "Staff · 702\n" + message ),
			message => manager.ReceiveStaffMessage( Guid.NewGuid(), "Staff · 702\n" + message ) );
		form.ClickCancel();
		check( Cleared() && manager.StaffTraffic == trafficBefore && sent.Count == sentBefore,
			"arrivals during editing keep the audience private with no status read or automatic send" );
		Open();
		RealTime.NowDouble += 239;
		Tick( form );
		check( !form.Expiring && sent.Count == 1, "staff timeout warning waits for the last minute" );
		RealTime.NowDouble++;
		Tick( form );
		check( form.Expiring && InputFocus.Current == field, "warning begins at 240 seconds without moving focus" );
		field.Text = "edited draft";
		form.ObserveEdit();
		var timeoutLanguage = Game.Language;
		Game.Language = new( LocaleChecks.Read( "fr" ) ) { SelectedCode = "fr" };
		form.CaptureLimits()();
		RealTime.NowDouble += 59;
		Tick( form );
		check( scene.Composer == form && field.Text == "edited draft" && form.Expiring && sent.Count == 1
			&& manager.staffStatusRequests is [true,true], "edit, translation and limits do not extend the original timeout" );
		Game.Language = timeoutLanguage;
		RealTime.NowDouble++;
		form.ClickSend();
		check( Cleared() && sent.Count == 1, "queued send rejected at five minutes" );
		Open();
		Deliver();
		Application.IsFocused = false;
		Tick( scene.Inbox );
		Tick( form );
		Deliver();
		check( Cleared(), "focus loss clears staff data and rejects delivery" );
		Application.IsFocused = true;
		Open();
		Deliver();
		Connection.Local = new( 701 );
		Connection.All = [Connection.Local];
		form.ClickSend();
		Deliver();
		check( Cleared() && sent.Count == 1, "same account new session rejects delayed click and prior delivery" );
		local = Connection.Local;
		Open();
		Current = new();
		Deliver();
		Tick( form );
		check( Cleared() && sent.Count == 1, "replaced manager loses inbox and draft" );
		manager = Current;
		Deliver();
		Open();
		var retiringInbox = scene.Inbox;
		var originalStaffAccount = local.SteamId;
		try
		{
			local.SteamId = new( 702 );
			retiringInbox.GameObject.DuringDestroy = () => local.SteamId = new( 703 );
			Deliver( "intended for 702" );
			check( local.SteamId.Value == 703 && retiringInbox.Entries.Count == 0 && Cleared() && sent.Count == 1,
				"account turnover during inbox retirement clears private edits and cannot deliver into the next account" );
		}
		finally { local.SteamId = originalStaffAccount; }
		void Replace()
		{
			local = Connection.Local = new( 701 ) { Id = local.Id };
			Connection.All = [local];
		}
		foreach ( var during in new[] { false, true } )
		{
			var previous = sent.Count;
			Deliver();
			Open();
			var old = form;
			var retained = scene.Inbox;
			if ( during ) old.GameObject.DuringDestroy = Replace;
			else Replace();
			old.ClickSend();
			Tick( old );
			check( sent.Count == previous && Cleared() && retained.Entries.Count == 0,
				"same-ID staff replacement clears inbox and draft, during destroy " + during );
			Deliver( "fresh update" );
			Open();
			old.ClickSend();
			check( scene.Inbox.Entries.Single().Text == "fresh update", "retired staff click preserves fresh inbox" );
			form.ClickSend();
			form.ClickSend();
			check( sent.Count == previous + 1 && sent.Last() == "private draft" && Cleared(), "fresh staff retry sends once" );
		}
		Deliver();
		var retired = scene.Inbox;
		Connection.All = [];
		check( !retired.ShowsBadge && retired.Entries.Count == 0, "badge render retires departed inbox immediately" );
		Connection.All = [local];
		Deliver( "new staff update" );
		check( scene.Inbox != retired && scene.Inbox.Entries.Single().Text == "new staff update",
			"restored membership cannot revive old staff updates" );
		Open();
		var staleForm = form;
		var staleField = field;
		var prior = sent.Count;
		Connection.Local = new( 701 ) { Id = local.Id };
		Connection.All = [Connection.Local];
		staleForm.ObserveRender();
		Connection.Local = local;
		Connection.All = [local];
		staleForm.ClickSend();
		check( sent.Count == prior && staleField.Text == "" && staleField.UndoCleared && Cleared(),
			"composer hash observes replacement before delayed send" );
		Deliver( "fresh after render" );
		Open();
		staleForm.ClickSend();
		staleForm.ClickCancel();
		check( scene.Composer == form && scene.Inbox.Entries.Single().Text == "fresh after render",
			"retired composer callbacks leave fresh staff session intact" );
		form.ClickSend();
		form.ClickSend();
		check( sent.Count == prior + 1 && Cleared(), "fresh staff submission after interrupted render" );
		var composer = File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "StaffComposer.razor" ) );
		// 3c83d69: StaffComposer is on Theme. Retired: the frozen guide narration, French captions, route hints,
		// audience block and inline palette pins of the pre-Theme markup (see CityHelpRetirement.md).
		var composerRefs = System.Text.RegularExpressions.Regex.Matches( composer, "@ref=\"([A-Za-z]+)\"" )
			.Select( match => match.Groups[1].Value ).ToHashSet();
		check( composerRefs.SetEquals( ["CloseButton", "UpdatesTab", "ComposeTab", "Sheet", "Draft", "CounterArea", "Validation",
				"SendNotice", "PreviewBody", "InlineButton", "NewestUpdate", "LimitsButton", "LimitsFeedback", "ActionRow",
				"PreviewButton", "SendButton"] ), "every StaffComposer @ref the code-behind restores focus and scroll with is kept" );
		check( !composer.Contains( "style=" ) && !composer.Contains( "DrnMenuShell.FrenchSelected" ) && !composer.Contains( "ReturnsToGuide" )
			&& !composer.Contains( "guideRoute" ) && composer.Contains( "<root class=\"drn-scrim\">" )
			&& composer.Contains( "<div class=\"desk drn-surface\">" ) && composer.Contains( "<div class=\"drn-tabs task-tabs\">" ),
			"the staff composer has no guide narration or inline palette and uses drn-* classes" );
		check( composer.Contains( "TogglePreview( displayed, previewVisit, language )" )
			&& composer.Contains( "@ref=\"ComposeTab\" @onclick=@(() => ComposeDisplayed( displayed, previewVisit, language ))" )
			&& composer.Contains( "if ( length > 0 && previewing )" )
			&& composer.Contains( "@ref=\"PreviewBody\" Tokenize=@false Text=@Draft.Text" ),
			"only the active preview shows the literal draft text" );
		check( composer.Contains( "snapshot?.Values?.Limit ?? DraftLimit" ) && composer.Contains( "var over = length > shownLimit;" )
			&& composer.Contains( "@($\"{length}/{shownLimit}\")" ) && composer.Contains( "MaxLength=\"@(DraftLimit + 1)\"" )
			&& composer.Contains( "@ref=\"SendButton\" @onclick=@(() => { if ( !readingUpdates ) SendDisplayed( displayed ); })" )
			&& composer.Contains( "@if ( sendState != SendState.Pending )" )
			&& composer.Contains( "Goes to all staff online, with your account ID." ),
			"Send names its audience, the counter uses the checked or local limit, and Send hides while pending" );
		var composerSkin = File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "StaffComposer.razor.scss" ) );
		check( composerSkin.Contains( "@import \"/Roleplay/Client/Interface/Theme/DrnTokens.scss\";" )
			&& !System.Text.RegularExpressions.Regex.IsMatch( composerSkin, @"#[0-9a-fA-F]{3,8}\b|rgba?\(|:\s*-?\d+(\.\d+)?px" )
			&& composerSkin.Contains( "word-break: break-word" ),
			"the staff composer stylesheet uses tokens only" );
		foreach ( var staffLanguage in new[] { "en", "fr" } )
		{
			var staffCopy = LocaleChecks.Read( staffLanguage );
			var inFrench = staffLanguage == "fr";
			var help = staffCopy["drn.cityguide.reports.staffHelp"];
			check( help.Contains( staffCopy["drn.staff.compose"] ) && help.Contains( staffCopy["drn.staff.send"] )
				&& help.Contains( inFrench ? "sans sélectionner de joueur ni saisir de numéro de signalement" : "without selecting a player or entering a report ID" )
				&& help.Contains( inFrench ? "identifiant de compte au personnel autorisé" : "account ID with authorized staff" ),
				"the guide distinguishes writing without a target from sharing the sender account with authorized staff " + staffLanguage );
			check( staffCopy["drn.staff.privacy"].Contains( inFrench ? "connecté habilité à la messagerie" : "connected staff authorized for messaging" )
				&& staffCopy["drn.staff.privacy"].Contains( inFrench ? "identifiant de compte" : "account ID" )
				&& staffCopy["drn.staff.remainingChecked"].Contains( inFrench ? "serveur" : "Server" )
				&& staffCopy["drn.staff.remainingLocal"].Contains( inFrench ? "brouillon" : "Draft" ),
				"staff audience and the source of the displayed limit are explicit " + staffLanguage );
		}
		check( composer.Contains( "@ref=\"SendButton\"" ) && composer.Contains( "@ref=\"CloseButton\"" ),
			"staff controls provide focus targets" );
		foreach ( var leavingSend in new[] { false, true } )
		{
			var count = sent.Count;
			Game.Language = new( LocaleChecks.Read( "en" ) ) { SelectedCode = "en" };
			Open();
			var controls = form.RenderActions();
			var actions = form.CaptureActions();
			var departing = leavingSend ? controls.Send : controls.Close;
			var destination = leavingSend ? controls.Close : controls.Send;
			var displaced = leavingSend ? actions.Send : actions.Cancel;
			var settled = leavingSend ? actions.Cancel : actions.Send;
			departing.Focus();
			InputFocus.Next = destination;
			field.Text = "";
			displaced();
			check( scene.Composer == form && !form.HasValidation && InputFocus.Current == departing
				&& InputFocus.Next == destination, "pending staff Tab suppresses validation and close" );
			field.Text = limit;
			Game.Language = new( LocaleChecks.Read( "fr" ) ) { SelectedCode = "fr" };
			Tick( form );
			displaced();
			check( scene.Composer == form && sent.Count == count && field.Text == limit && InputFocus.Next == destination,
				"displaced staff callback preserves full draft across language change" );
			InputFocus.Next = null;
			destination.Focus();
			settled();
			settled();
			check( Cleared() && sent.Count == count + (leavingSend ? 0 : 1) && (leavingSend || sent.Last() == limit),
				"settled staff action runs once without redirect" );
			destination.Blur();
		}
		Game.Language = language;
		Open();
		form.RenderActions();
		var beforePreview = sent.Count;
		form.CheckStaffTabs( check );
		check( sent.Count == beforePreview && scene.Composer == form && field.Text == "private draft",
			"preview and task navigation send nothing before the deliberate pointer action" );
		var pointer = form.CaptureActions();
		var beforePointer = sent.Count;
		pointer.Send();
		pointer.Send();
		check( sent.Count == beforePointer + 1 && sent.Last() == "private draft" && Cleared(),
			"direct staff pointer Send still works once with the draft focused" );
		Open();
		var escapeControls = form.RenderActions();
		var escapeActions = form.CaptureActions();
		var beforeEscape = sent.Count;
		escapeControls.Close.Focus();
		InputFocus.Next = escapeControls.Send;
		Input.EscapePressed = true;
		escapeActions.Cancel();
		escapeActions.Send();
		check( !Input.EscapePressed && sent.Count == beforeEscape && Cleared(), "Escape during staff Tab cancels without sending" );
		escapeControls.Close.Blur();
		escapeControls.Send.Blur();
		var updateRows = composer.Split( "if ( item.Sequence == inbox.Entries[0].Sequence )", StringSplitOptions.None );
		var updateBranches = updateRows.Length == 2 ? updateRows[1].Split( "else", 2, StringSplitOptions.None ) : [];
		check( updateBranches.Length == 2
			&& updateBranches[0].Contains( "<Label @ref=\"NewestUpdate\" class=\"message drn-card\" Tokenize=@false Text=@item.Text />" )
			&& !updateBranches[0].Contains( "@key" )
			&& updateBranches[1].Contains( "<Label @key=@item.Sequence class=\"message drn-raised\" Tokenize=@false Text=@item.Text />" )
			&& composer.Contains( "if ( readingUpdates ) CheckLimits( displayed );" )
			&& composer.Contains( "@if ( refusedLimitsRevision == displayed )" ),
			"the first literal update is an unkeyed stable slot, older rows keep their sequence keys, and Updates reads limits" );
		check( composer.Contains( "var displayed = revision;" ) && composer.Contains( "@onclick=@(() => { if ( !readingUpdates ) SendDisplayed( displayed ); })" )
			&& composer.Contains( "oncancel=@(() => CancelDisplayed( displayed ))" )
			&& composer.Contains( "@onclick=@(() => CancelDisplayed( displayed ))" ), "staff buttons and field capture displayed revision" );
		foreach ( var pending in new[] { false, true } )
		foreach ( var staffFirst in new[] { false, true } )
		{
			var count = sent.Count;
			Open();
			if ( pending )
			{
				InputFocus.Current = null;
				InputFocus.Next = field;
			}
			var stale = form.CaptureActions();
			var previousReads = manager.staffStatusRequests.Count;
			var coveredLimits = form.CaptureLimits();
			// b2f3168: ReportPlayer opens the Reports page form now; a private report reply is the ReportPanel window that covers.
			manager.ReceiveReportReply( local.Id, "private example" );
			coveredLimits();
			var report = scene.Report;
			manager.ReceiveReader( local.Id, Guid.NewGuid(), "", "Law", "private fallback" );
			check( scene.Replies.Entries.Single().Text == "Law\nprivate fallback",
				"staff composer keeps covered reader delivery in F6" );
			stale.Send();
			stale.Cancel();
			Input.EscapePressed = true;
			if ( staffFirst ) Tick( form );
			Tick( report );
			if ( !staffFirst ) Tick( form );
			stale.Send();
			stale.Cancel();
			coveredLimits();
			check( manager.staffStatusRequests.Count == previousReads, "covered status action stays retired after report dismissal" );
			check( scene.Report == null && !Input.EscapePressed && scene.Composer == form && sent.Count == count
				&& field.Text == "private draft" && (pending ? InputFocus.Next : InputFocus.Current) == field,
				"report retires old staff controls and preserves draft focus" );
			var retry = form.CaptureActions();
			if ( pending ) retry.Cancel();
			else { retry.Send(); retry.Send(); }
			check( Cleared() && InputFocus.Next == null && sent.Count == count + (pending ? 0 : 1),
				"fresh staff action works after report dismissal" );
			scene.Replies.ForceDestroy();
		}
		check( Log.Messages.Count == logs && Requests.Count == commands, "no staff text sent through chat, logs or commands" );
	}
}
