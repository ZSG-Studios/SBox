using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>Explicit local staff composer. Drafts never pass through commands or chat.</summary>
public sealed partial class StaffComposer : CityOverlay
{
	private StaffInbox inbox;
	private Audience draftOwner;
	private long draftAccount;
	private bool readingUpdates;
	private TextEntry suspendedDraft;
	private (TextEntry Field, Panel Tab, int Visit, int InboxRevision, (PrivateReplies, int) Replies, string Language)? draftReturn;
	private Panel UpdatesTab { get; set; }
	private Panel ComposeTab { get; set; }

	private void ShowStaffTask( int shown, bool read )
	{
		var tab = read ? UpdatesTab : ComposeTab;
		if ( shown != revision || !tab.IsValid() || LeavingFocus( tab ) || Input.EscapePressed ||
			!CanInteract() || PrivateReplies.CoversQuote( Scene ) ) return;
		draftReturn = null;
		// A fresh activation can retry an interrupted keyboard return on the active draft tab.
		var editor = readingUpdates ? suspendedDraft : Draft;
		if ( readingUpdates != read )
		{
			ClearPreview();
			// Keep the current field and deadline while retiring callbacks from the previous tab.
			var check = CurrentLimitCheck;
			revision++;
			if ( check != null ) check.Revision = revision;
			else if ( limits != null ) ClearLimits( true );
			requestedAfter = null;
			readingUpdates = read;
			suspendedDraft = read && DraftLength > 0 ? Draft : null;
		}
		if ( !read && ReferenceEquals( editor, Draft ) && DraftLength > 0 &&
			(InputFocus.Next ?? InputFocus.Current) == tab && !Input.Keyboard.Pressed( "TAB" ) )
			draftReturn = (Draft, tab, revision, inbox.Revision, PrivateReplies.DisplayState( Scene ), Game.Language?.SelectedCode);
		lastFocus = null;
		if ( Sheet.IsValid() ) Sheet.ScrollTo( Vector2.Zero );
		tab.Focus();
	}

	private Panel PreviewButton { get; set; }
	private Label PreviewBody { get; set; }
	private bool previewing;
	private int previewRevision;

	private void ClearPreview()
	{
		previewRevision++;
		previewing = false;
		if ( PreviewBody.IsValid() ) PreviewBody.Text = "";
	}

	// The inline return can scroll away. Keep the fixed compose tab on the same draft.
	private void ComposeDisplayed( int displayed, int visit, string language )
	{
		if ( visit != previewRevision || language != Game.Language?.SelectedCode ) return;
		if ( !previewing )
		{
			ShowStaffTask( displayed, false );
			return;
		}

		if ( !ComposeTab.IsValid() || LeavingFocus( ComposeTab ) ) return;
		TogglePreview( displayed, visit, language );
	}

	private void TogglePreview( int displayed, int visit, string language )
	{
		if ( !CurrentAction( displayed ) || visit != previewRevision || language != Game.Language?.SelectedCode ||
			readingUpdates || sending != Guid.Empty || !PreviewButton.IsValid() || LeavingFocus( PreviewButton ) ||
			Input.EscapePressed || Input.Keyboard.Pressed( "TAB" ) || !CanInteract() || PrivateReplies.CoversQuote( Scene ) ||
			!Draft.IsValid() || DraftLength == 0 ) return;

		lastFocus = null;
		if ( previewing )
		{
			ClearPreview();
			Draft.Focus();
			return;
		}

		if ( !StaffText.Plain( Draft.Text ) )
		{
			invalidDraft = true;
			Draft.Focus();
			return;
		}
		previewRevision++;
		previewing = true;
		PreviewButton.Focus();
	}

	private TextEntry Draft { get; set; }
	private Panel ActionRow { get; set; }
	private Panel SendButton { get; set; }
	private Panel CloseButton { get; set; }
	private Panel LimitsButton { get; set; }
	// Let Razor clear this stable slot on removal. An empty inbox can refill before redraw.
	private Label NewestUpdate { get; set; }
	private int? requestedAfter;
	private int? refusedLimitsRevision;
	private Panel LimitsFeedback { get; set; }
	private Panel Validation { get; set; }
	private Panel lastFocus;
	private string layoutLanguage;
	private Action<string> submit;
	private double expires;
	private int revision;
	private bool layoutWarning;
	private const int DraftLimit = 512;
	private int DraftLength => Draft.IsValid() ? Draft.Text?.Length ?? 0 : 0;
	private bool FinalMinute => expires - RealTime.NowDouble is > 0 and <= 60;
	private bool invalidDraft;

	private sealed class SendLimitCheck
	{
		internal Guid Request { get; } = Guid.NewGuid();
		internal double Deadline { get; } = RealTime.NowDouble + 10;
		internal int Revision { get; set; }
		internal string Language { get; init; }
		internal StaffInbox Owner { get; init; }
		internal TextEntry Field { get; init; }
		internal Action Invalidate { get; set; }
		internal (int Limit, int Wait)? Values { get; set; }
		internal double ReceivedAt { get; set; }

		// Count from receipt. Only the display rounds to seconds.
		internal double WaitUntil => ReceivedAt + Math.Max( 0, Values?.Wait ?? 0 ) / 1000d;
		internal bool Waiting => Values?.Wait > 0 && RealTime.NowDouble < WaitUntil;
		internal int WaitSeconds => Waiting ? Math.Max( 1, (int)Math.Ceiling( WaitUntil - RealTime.NowDouble ) ) : 0;
	}

	private SendLimitCheck limits;
	private bool limitsExpired;
	private Panel InlineButton { get; set; }
	private Panel CounterArea { get; set; }

	private bool CurrentLimits( SendLimitCheck check ) =>
		check != null && ReferenceEquals( limits, check ) && check.Revision == revision &&
		RealTime.NowDouble < check.Deadline && (!check.Values.HasValue || RealTime.NowDouble >= check.ReceivedAt) &&
		check.Language == Game.Language?.SelectedCode &&
		ReferenceEquals( inbox, check.Owner ) && ReferenceEquals( check.Field, Draft ) && Draft.IsValid() &&
		SessionValid() && ReferenceEquals( ActiveOverlay( Scene ), this );

	private SendLimitCheck CurrentLimitCheck => CurrentLimits( limits ) ? limits : null;

	private void ClearLimits( bool expired = false )
	{
		var old = limits;
		limits = null;
		limitsExpired = expired;
#if !SERVER
		if ( old == null ) return;
		GameManager.StaffSendLimitsReply -= ReceiveLimits;
		GameManager.StaffChoicesInvalidated -= old.Invalidate;
#endif
	}

	private void ReadInlineLimits( int displayed, string language )
	{
#if !SERVER
		if ( sending != Guid.Empty || displayed != revision || language != Game.Language?.SelectedCode || Input.EscapePressed ||
			!InlineButton.IsValid() || LeavingFocus( InlineButton ) || !CanInteract() || !Draft.IsValid() ) return;
		InvalidateActions();
		lastFocus = null;
		var check = limits = new SendLimitCheck { Revision = revision, Language = language, Owner = inbox, Field = Draft };
		if ( !CurrentLimits( check ) ) { ClearLimits(); return; }
		check.Invalidate = () =>
		{
			if ( !ReferenceEquals( limits, check ) ) return;
			ClearLimits( true );
			revision++;
		};
		GameManager.StaffChoicesInvalidated += check.Invalidate;
		GameManager.StaffSendLimitsReply += ReceiveLimits;
		GameManager.ReadStaffSendLimits( check.Request, DrnMenu.FrenchSelected() );
#endif
	}

	private void ReceiveLimits( Guid request, int maxLength, int remainingMs )
	{
#if !SERVER
		if ( limits is not { Values: null } check || request != check.Request || !CurrentLimits( check ) ||
			maxLength is < 1 or > DraftLimit || remainingMs is < -1 or > 60000 ) return;
		GameManager.StaffSendLimitsReply -= ReceiveLimits;
		check.ReceivedAt = RealTime.NowDouble;
		check.Values = (maxLength, remainingMs);
		// A reply can outlive the composing tab. Only reveal the counter for its original control.
		if ( !readingUpdates && InlineButton.IsValid() && (InputFocus.Next ?? InputFocus.Current) == InlineButton )
			lastFocus = null;
#endif
	}

	private enum SendState { Idle, Pending, Declined, Unconfirmed, Edited }
	private SendState sendState;
	private Panel SendNotice { get; set; }
	private Guid sending;
#if !SERVER
	private TextEntry submittedField;
#endif
	private string submittedText;
	// Local versions separate edits across sends without storing previous messages.
	private int draftVersion = 1, submittedVersion;
	private double sendDeadline;

	private void EndSend( SendState state )
	{
#if !SERVER
		if ( sending != Guid.Empty ) GameManager.StaffDraftResult -= ReceiveSend;
#endif
		sending = Guid.Empty;
#if !SERVER
		submittedField = null;
#endif
		if ( state != SendState.Idle && draftVersion == submittedVersion && Draft.IsValid() && Draft.Text != submittedText ) draftVersion++;
		submittedText = null;
		sendDeadline = 0;
		sendState = state;
	}

#if !SERVER
	private void SendCorrelated( string text )
	{
		AdvanceSendRevision();
		sending = Guid.NewGuid();
		submittedVersion = draftVersion;
		submittedText = text;
		submittedField = Draft;
		sendDeadline = RealTime.NowDouble + 10;
		sendState = SendState.Pending;
		lastFocus = null;
		GameManager.StaffDraftResult += ReceiveSend;
		// A local host can answer synchronously and close the form.
		GameManager.SendStaffDraft( text, DrnMenu.FrenchSelected(), sending );
	}

	private void ReceiveSend( Guid request, bool accepted )
	{
		if ( sending == Guid.Empty || sending != request ) return;
		if ( RealTime.NowDouble >= sendDeadline || !SessionValid() || !ReferenceEquals( ActiveOverlay( Scene ), this ) ||
			!ReferenceEquals( Draft, submittedField ) || !Draft.IsValid() )
		{
			FinishSend( SendState.Unconfirmed );
			return;
		}
		if ( accepted && submittedText != null && Draft.Text == submittedText )
		{
			Close();
			return;
		}
		FinishSend( accepted ? SendState.Edited : SendState.Declined );
	}
#endif

	private void AdvanceSendRevision()
	{
		ClearPreview();
		// Retire old buttons without extending or dropping a fresh cap on a refused send.
		var retained = CurrentLimitCheck;
		requestedAfter = null;
		revision++;
		if ( retained?.Values != null ) retained.Revision = revision;
		else ClearLimits();
	}

	private void FinishSend( SendState state )
	{
		EndSend( state );
		AdvanceSendRevision();
		lastFocus = null;
	}

	private void DraftEdited( string text )
	{
		if ( !Draft.IsValid() || Draft.Text != text ) return;
		ClearPreview();
		suspendedDraft = null;
		draftReturn = null;
		invalidDraft = false;
		// Editing away and back must not let an earlier acceptance erase a new draft.
		if ( draftVersion == submittedVersion && text != submittedText ) draftVersion++;
		if ( sending != Guid.Empty && text != submittedText ) submittedText = null;
	}


	internal void InvalidateActions()
	{
		ClearPreview();
		if ( sending != Guid.Empty ) EndSend( SendState.Unconfirmed );
		ClearLimits();
		requestedAfter = null;
		revision++;
	}

	private void CheckLimits( int displayed, Action<bool> request = null )
	{
		if ( sending != Guid.Empty || displayed != revision || Input.EscapePressed || !LimitsButton.IsValid() ||
			LeavingFocus( LimitsButton ) || !CanInteract() || !Draft.IsValid() ) return;
		revision++;
		ClearLimits();
		requestedAfter = inbox.Revision;
		var french = DrnMenu.FrenchSelected();
		if ( request != null && request != GameManager.ReadStaffMessageStatus )
		{
			request( french );
			return;
		}
#if !SERVER
		if ( DarkRPNext.Api.ReportActions.TryRequestStaffMessageStatus( french ) ) return;
#endif
		requestedAfter = null;
		refusedLimitsRevision = revision;
		lastFocus = null;
	}

	private bool CurrentAction( int displayed )
	{
		// A stale click may be the first observation of an audience change between frames.
		// Retire privately before checking the button revision. Never navigate on loss.
		if ( submit == null ) return false;
		if ( SessionValid() ) return displayed == revision;
		Close();
		return false;
	}

	private void SendDisplayed( int displayed )
	{
		if ( CurrentAction( displayed ) ) Send();
	}

	private void CancelDisplayed( int displayed )
	{
		if ( CurrentAction( displayed ) ) Cancel();
	}

	internal static void Open( GameManager owner, Action<string> send )
	{
		if ( send == null || Input.EscapePressed ) return;
		var updates = StaffInbox.GetOrCreate( owner );
		if ( updates == null || updates.Composer.IsValid() ) return;
		var recipient = updates.Recipient;
		var account = recipient.Local.SteamId.Value;
		var form = Switch<StaffComposer>( "Staff messages", onlyIfIdle: true );
		if ( form == null ) return;
		form.inbox = updates;
		form.draftOwner = recipient;
		form.draftAccount = account;
		form.readingUpdates = updates.Entries.Count > 0;
		updates.Composer = form;
		form.submit = send;
		form.expires = RealTime.NowDouble + 300;
	}

	private protected override bool SessionValid()
	{
		if ( submit == null || draftOwner == null || !(RealTime.NowDouble < expires) ) return false;
		if ( inbox.IsValid() && inbox.Composer == this && ReferenceEquals( draftOwner, inbox.Recipient ) &&
			inbox.IsCurrent() && draftOwner.Local.SteamId.Value == draftAccount ) return true;

		// An observed replacement stays retired even if it reverts before the next tick.
		draftOwner = null;
		return false;
	}

	// Only the explicit Return to draft tab preserves an editor. Closing never restores it.
	private bool RestoreDraftFocus( Panel focus )
	{
		if ( draftReturn is not { } saved ) return false;
		draftReturn = null;
		if ( readingUpdates || revision != saved.Visit || !SessionValid() || inbox.Revision != saved.InboxRevision ||
			saved.Language != Game.Language?.SelectedCode || !ReferenceEquals( saved.Field, Draft ) || DraftLength == 0 ||
			!ReferenceEquals( saved.Tab, ComposeTab ) || !ComposeTab.IsValid() || focus != ComposeTab ||
			Input.Keyboard.Pressed( "TAB" ) || Input.EscapePressed || PrivateReplies.CoversQuote( Scene ) ||
			saved.Replies != PrivateReplies.DisplayState( Scene ) || !Sheet.IsValid() ||
			!Draft.AncestorsAndSelf.Contains( Panel ) || !CanInteract() ) return false;

		if ( Draft.Box.Rect == default || Draft.AncestorsAndSelf.Any( ancestor => ancestor.HasClass( "hidden-task" ) ) )
		{
			draftReturn = saved;
			return false;
		}
		if ( !Draft.Focus() ) return false;
		if ( Draft.AncestorsAndSelf.Contains( Sheet ) ) Sheet.ScrollIntoView( Draft.Box.Rect );
		lastFocus = null;
		return true;
	}

	private protected override bool HandleShortcut()
	{
		var focus = InputFocus.Next ?? InputFocus.Current;
		if ( sending != Guid.Empty && RealTime.NowDouble >= sendDeadline ) FinishSend( SendState.Unconfirmed );
		if ( limits is { } check && !CurrentLimits( check ) ) ClearLimits( true );
		if ( previewing && (!Draft.IsValid() || (PreviewBody.IsValid() && PreviewBody.Text != Draft.Text)) ) ClearPreview();
		if ( RestoreDraftFocus( focus ) ) return true;
		if ( focus != LimitsButton ) requestedAfter = null;
		if ( layoutLanguage != Game.Language?.SelectedCode || layoutWarning != FinalMinute )
		{
			// Let the warning or translated text reflow before following the current focus.
			layoutWarning = FinalMinute;
			layoutLanguage = Game.Language?.SelectedCode;
			lastFocus = null;
		}
		else if ( !focus.IsValid() || focus == UpdatesTab || focus == ComposeTab || focus == CloseButton ||
			focus.AncestorsAndSelf.Any( ancestor => ancestor.HasClass( "hidden-task" ) ) )
		{
			// The fixed tabs and hidden controls do not own the scrolling task.
			lastFocus = null;
		}
		else if ( readingUpdates && focus == LimitsButton )
		{
			// Show the latest update on deliberate navigation only.
			if ( Sheet.IsValid() && focus.Box.Rect != default )
			{
				if ( refusedLimitsRevision == revision )
				{
					if ( !LimitsFeedback.IsValid() || LimitsFeedback.Box.Rect == default ) return true;
					if ( focus != lastFocus )
					{
						Sheet.ScrollIntoView( LimitsFeedback.Box.Rect );
						Sheet.ScrollIntoView( focus.Box.Rect );
					}
				}
				else if ( requestedAfter is int prior && inbox.Entries.Count > 0 && inbox.Entries[0].Sequence > prior )
				{
					// An unrelated arrival can follow a limits request. Respect manual scrolling.
					requestedAfter = null;
					if ( focus != lastFocus ) Sheet.ScrollIntoView( focus.Box.Rect );
				}
				else if ( inbox.Entries.Count > 0 && focus != lastFocus )
				{
					if ( !NewestUpdate.IsValid() || NewestUpdate.Text != inbox.Entries[0].Text ||
						NewestUpdate.Box.Rect == default ) return true;
					Sheet.ScrollIntoView( NewestUpdate.Box.Rect );
					Sheet.ScrollIntoView( focus.Box.Rect );
				}
				else if ( focus != lastFocus ) Sheet.ScrollIntoView( focus.Box.Rect );
				lastFocus = focus;
			}
		}
		else if ( focus == PreviewButton && previewing )
		{
			// Wait for the expanded text before recording the scroll target.
			if ( focus != lastFocus && Sheet.IsValid() && PreviewBody.IsValid() &&
				PreviewBody.Box.Rect != default && focus.Box.Rect != default )
			{
				Sheet.ScrollIntoView( PreviewBody.Box.Rect );
				Sheet.ScrollIntoView( focus.Box.Rect );
				lastFocus = focus;
			}
		}
		else if ( readingUpdates || focus == LimitsButton || focus.Box.Rect == default ) lastFocus = null;
		else if ( focus != lastFocus && Sheet.IsValid() && ActionRow.IsValid() &&
			(!invalidDraft || (Validation.IsValid() && Validation.Box.Rect != default)) )
		{
			lastFocus = focus;
			if ( sendState != SendState.Idle && SendNotice.IsValid() && SendNotice.Box.Rect != default )
				Sheet.ScrollIntoView( SendNotice.Box.Rect );
			if ( ActionRow.AncestorsAndSelf.Contains( Sheet ) ) Sheet.ScrollIntoView( ActionRow.Box.Rect );
			if ( (focus == InlineButton || focus == Draft) && CounterArea.IsValid() && CounterArea.Box.Rect != default )
				Sheet.ScrollIntoView( CounterArea.Box.Rect );
			if ( invalidDraft ) Sheet.ScrollIntoView( Validation.Box.Rect );
			if ( focus.AncestorsAndSelf.Contains( Sheet ) ) Sheet.ScrollIntoView( focus.Box.Rect );
		}
		return InputFocus.Current is TextEntry || InputFocus.Next is TextEntry;
	}

	private void Cancel()
	{
		if ( !CanInteract() ) return;
		if ( !Input.EscapePressed && LeavingFocus( CloseButton ) ) return;
		Input.EscapePressed = false;
		Dismiss();
	}

	private void Send()
	{
		if ( !CanInteract() || !Draft.IsValid() ) return;
		if ( Input.EscapePressed ) { Cancel(); return; }
		if ( sending != Guid.Empty || LeavingFocus( SendButton ) ) return;
		var text = Draft.Text;
		// A paste can reach Send before the visible counter updates.
		var snapshot = CurrentLimitCheck;
		var limit = snapshot?.Values?.Limit ?? DraftLimit;
		invalidDraft = text?.Length > DraftLimit || !StaffText.Plain( text );
		// A lower checked limit has its own live overage message. Never latch it after expiry.
		if ( invalidDraft || text?.Length > limit || snapshot?.Waiting == true )
		{
			lastFocus = null;
			Draft.Focus();
			return;
		}
		var send = submit;
		var recipient = draftOwner;
		var account = draftAccount;
#if !SERVER
		if ( send == recipient.Owner.SubmitStaffDraft )
		{
			SendCorrelated( text );
			return;
		}
#endif
		Close();
		if ( recipient.IsCurrent && recipient.Local.SteamId.Value == account ) send( text );
	}

	internal void Withdraw() => Close();

	private void Release()
	{
		ClearPreview();
		ClearLimits();
		EndSend( SendState.Idle );
		draftVersion = 1;
		submittedVersion = 0;
		InlineButton = CounterArea = SendNotice = null;
		submit = null;
		draftOwner = null;
		draftAccount = 0;
		expires = 0;
		invalidDraft = false;
		suspendedDraft = null;
		draftReturn = null;
		var field = Draft;
		Draft = null;
		lastFocus = Validation = ActionRow = null;
		requestedAfter = null;
		refusedLimitsRevision = null;
		LimitsFeedback = LimitsButton = NewestUpdate = null;
		SendButton = CloseButton = null;
		if ( inbox.IsValid() && inbox.Composer == this )
		{
			inbox.Composer = null;
			inbox.Clear();
		}
		inbox = null;
		if ( !field.IsValid() ) return;
		field.Text = string.Empty;
		field.ClearUndoHistory();
		// Blur also cancels pending focus, which may already belong to a new overlay.
		if ( (InputFocus.Next ?? InputFocus.Current) == field ) field.Blur();
	}

	protected override void OnDestroy()
	{
		Release();
		base.OnDestroy();
	}

	private protected override void Close()
	{
		Release();
		base.Close();
	}

	private static string StaffPhrase( string suffix, string english )
	{
#if SANDBOX
		var key = "drn.staff." + suffix;
		var phrase = Game.Language?.GetPhrase( key );
		if ( !string.IsNullOrWhiteSpace( phrase ) && phrase != key ) return phrase;
#endif
		return english;
	}

	protected override int BuildHash()
	{
#if SANDBOX
		return HashCode.Combine( HashCode.Combine( readingUpdates, revision, sendState, limits, limits?.Values, limits?.WaitSeconds, limitsExpired, ReturnsToGuide ), SessionValid(), inbox?.Revision, invalidDraft, HashCode.Combine( DraftLength, previewRevision, DrnTheme.Revision, Input.UsingController ), FinalMinute, Game.Language?.SelectedCode );
#else
		return HashCode.Combine( HashCode.Combine( readingUpdates, revision, sendState, limits, limits?.Values, limits?.WaitSeconds, limitsExpired, ReturnsToGuide ), SessionValid(), inbox?.Revision, invalidDraft, HashCode.Combine( DraftLength, previewRevision, DrnTheme.Revision ), FinalMinute );
#endif
	}
}
