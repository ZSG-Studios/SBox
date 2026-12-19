using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>Local, single-choice ballot. Selecting a row never submits it.</summary>
public sealed partial class CivicBallotPanel : CityOverlay
{
	private GameManager manager;
	private Participant voter;
	private CivicBallotView ballot;
	private Action<Guid, string> submit;
	// Razor captures @ref once per retained block. Keep these slots for the ballot,
	// even when the clock refreshes the event handlers.
	private sealed class BallotControls
	{
		public CivicBallotView View { get; }
		public Panel[] Choices { get; }
		public Panel Cancel { get; set; }
		public Panel Submit { get; set; }

		public BallotControls( CivicBallotView view )
		{
			View = view;
			Choices = new Panel[view.Choices.Count];
		}
	}

	private BallotControls controls;
	private int controlRevision;
	private string controlLanguage;

	private void ObserveControlLanguage()
	{
		var language = Game.Language?.SelectedCode;
		if ( controlLanguage == language ) return;
		controlLanguage = language;
		controlRevision++;
	}

	private BallotControls RenderControls()
	{
		ObserveControlLanguage();
		return controls ??= new BallotControls( ballot );
	}

	private Action BallotClick( BallotControls shown, Func<Panel> source, Action invoke )
	{
		var revision = controlRevision;
		return () =>
		{
			if ( !ReferenceEquals( shown, controls ) || !ReferenceEquals( shown.View, ballot ) ) return;
			ObserveControlLanguage();
			if ( revision != controlRevision ) return;

			var button = source();
			if ( button.IsValid() && button.AncestorsAndSelf.Contains( Panel ) &&
				ReferenceEquals( ActiveOverlay( Scene ), this ) ) invoke();
		};
	}

	private int selected = -1;
	private bool revealChoice;
	private string layoutLanguage;
	private double SecondsLeft => ballot == null ? 0 : Math.Max( 0, Math.Ceiling( ballot.ClosesAt - RealTime.NowDouble ) );

	/// <summary>
	/// Shows a ballot in the current play scene. Returns null if expired, unavailable or busy.
	/// The callback receives the ballot ID and the selected key on explicit submission.
	/// </summary>
	/// <remarks>
	/// Call on the client main thread after matching the session and deduplicating ballot deliveries.
	/// Retain the returned handle and call Cancel on withdrawal or session change.
	/// Cancellation and expiry are silent. Each open panel closes before invoking onSubmit at most once.
	/// Recheck the session in the callback. Forward only intent and wait for server confirmation.
	/// The server must enforce eligibility, membership of the choice, deadline and one vote per voter.
	/// </remarks>
	public static CivicBallotPanel TryOpen( CivicBallotView view, Action<Guid, string> onSubmit )
	{
		var owner = GameManager.Current;
		if ( view == null || onSubmit == null || Connection.Local is not { } local ||
			!HasLiveRecipient( owner, local.Id ) || RealTime.NowDouble >= view.ClosesAt ||
			InputFocus.Current != null || InputFocus.Next != null || Input.EscapePressed )
			return null;

		var sender = new Participant( local, local.Id, local.SteamId.Value );
		var panel = Switch<CivicBallotPanel>( "Civic ballot", onlyIfIdle: true );
		if ( panel == null ) return null;
		panel.manager = owner;
		panel.voter = sender;
		panel.ballot = view;
		panel.layoutLanguage = panel.controlLanguage = Game.Language?.SelectedCode;
		panel.submit = onSubmit;
		return panel;
	}

	/// <summary>Withdraw this view without submitting. Safe to call again after dismissal.</summary>
	public void Cancel()
	{
		if ( this.IsValid() ) Close();
	}

	// Checked on every frame and on each callback, even when another panel owns focus.
	private static bool CurrentVote( Scene scene, GameManager owner, Participant sender, CivicBallotView view ) =>
		view != null && RealTime.NowDouble < view.ClosesAt &&
		scene.IsValid() && !scene.IsDestroyed && ReferenceEquals( scene, Game.ActiveScene ) &&
		ReferenceEquals( owner, GameManager.Current ) && sender != null && sender.Matches( Connection.Local ) &&
		HasLiveRecipient( owner, sender.Id );

	private protected override bool SessionValid() =>
		submit != null && CurrentVote( Scene, manager, voter, ballot );

	private protected override void Close()
	{
		controls = null;
		submit = null;
		ballot = null;
		manager = null;
		voter = null;
		base.Close();
	}

	protected override void OnDestroy()
	{
		controls = null;
		submit = null;
		ballot = null;
		manager = null;
		voter = null;
		base.OnDestroy();
	}

	private protected override bool HandleShortcut()
	{
		ObserveControlLanguage();
		if ( Sheet == null ) return false;
		if ( layoutLanguage != Game.Language?.SelectedCode )
		{
			// Wait for the translated layout before reading row bounds.
			layoutLanguage = Game.Language?.SelectedCode;
			revealChoice = true;
		}
		else if ( revealChoice )
		{
			// Tab may already have scrolled to a different option or the footer.
			var focus = InputFocus.Next ?? InputFocus.Current;
			var row = focus ?? Sheet.Descendants.Where( p => p.HasClass( "option" ) ).ElementAtOrDefault( selected );
			if ( row != null && row.AncestorsAndSelf.Contains( Sheet ) )
				Sheet.ScrollIntoView( row.Box.Rect );
			revealChoice = false;
		}

		if ( Input.Keyboard.Pressed( "PGUP" ) ) base.MoveVertical( -1 );
		else if ( Input.Keyboard.Pressed( "PGDN" ) ) base.MoveVertical( 1 );
		else return false;
		return true;
	}

	private protected override void MoveVertical( int step )
	{
		var count = ballot.Choices.Count;
		var next = selected < 0 ? (step > 0 ? 0 : count - 1) : (selected + step + count) % count;
		SelectChoice( next );
	}

	private void SelectChoice( int index, Panel button = null )
	{
		if ( !CanInteract() || index < 0 || index >= ballot.Choices.Count || LeavingFocus( button ) ) return;
		if ( selected != index ) controlRevision++;
		selected = index;
		revealChoice = true;
		// After Tab navigation, return Enter handling to the overlay.
		(InputFocus.Next ?? InputFocus.Current)?.Blur();
	}

	private protected override void Activate()
	{
		if ( InputFocus.Next == null ) SubmitChoice( selected );
	}

	private void CancelClicked()
	{
		if ( !LeavingFocus( controls?.Cancel ) ) Dismiss();
	}

	private void SubmitChoice( int displayed )
	{
		if ( !CanInteract() || displayed < 0 || displayed != selected ) return;
		if ( Input.EscapePressed )
		{
			Input.EscapePressed = false;
			Cancel();
			return;
		}

		if ( LeavingFocus( controls?.Submit ) ) return;

		// Close retires the callback before any reentrant click. Keep the immutable choice snapshot.
		var scene = Scene;
		var owner = manager;
		var sender = voter;
		var view = ballot;
		var callback = submit;
		var language = Game.Language?.SelectedCode;
		var key = view.Choices[displayed].Id;
		Close();
		if ( language != Game.Language?.SelectedCode || !CurrentVote( scene, owner, sender, view ) ||
			ActiveOverlay( scene ) != null ||
			ReportOpen( scene ) || Input.EscapePressed ||
			scene.GetAllComponents<PrivateReplies>().Any( reply => reply.HandlesInput || reply.CoversEditor ) ) return;
		callback( view.Id, key );
#if !SERVER
		// The callback returns no result and can change the local audience.
		if ( language != Game.Language?.SelectedCode || !CurrentVote( scene, owner, sender, view ) ||
			ActiveOverlay( scene ) != null ) return;
		Sandbox.Platform.Chat.AddText( DrnMenu.FrenchSelected()
			? "Vote soumis localement. Vérifiez la confirmation du serveur dans « Lire les réponses » (F6)."
			: LocalSubmission );
#endif
	}

	private static bool EnglishController
	{
		get
		{
#if !SERVER
			var language = Game.Language?.SelectedCode;
			return Input.UsingController && (string.Equals( language, "en", StringComparison.OrdinalIgnoreCase ) ||
				language?.StartsWith( "en-", StringComparison.OrdinalIgnoreCase ) == true);
#else
			return false;
#endif
		}
	}

	private static string ReplyShortcut
	{
		get
		{
#if !SERVER
			return EnglishController ? "" : DrnControls.Labels( DrnControl.PrivateReplies, DrnControl.PrivateRepliesAlternate );
#else
			return "";
#endif
		}
	}

	private const string LocalSubmission = "Vote sent.";

	// English: a short "Close [Esc]" (no key on a controller); other languages keep their own phrase.
	private static string CancelText() => EnglishText
		? (EnglishController ? "Close" : "Close [Esc]")
		: BallotText( "cancel", "Close without voting [Esc]" );

	// English reads "Voting closes in 1 min 5 s"; other languages keep their own "{0} s" phrase.
	private string ClockText() => EnglishText
		? "Voting closes in " + DrnFormat.Duration( (long)SecondsLeft )
		: BallotText( "clock", "Voting closes in {0} s" ).Replace( "{0}", SecondsLeft.ToString() );

	private static bool EnglishText
	{
		get
		{
			var language = Game.Language?.SelectedCode;
			return string.IsNullOrEmpty( language ) || string.Equals( language, "en", StringComparison.OrdinalIgnoreCase ) ||
				language.StartsWith( "en-", StringComparison.OrdinalIgnoreCase );
		}
	}

	private static string BallotText( string suffix, string english )
	{
#if SANDBOX
		var key = "drn.ballot." + suffix;
		var phrase = Game.Language?.GetPhrase( key );
		if ( !string.IsNullOrWhiteSpace( phrase ) && phrase != key ) return phrase;
#endif
		return english;
	}

	protected override int BuildHash()
	{
#if SANDBOX
		return HashCode.Combine( HashCode.Combine( ballot, controlRevision, selected, SecondsLeft, Game.Language?.SelectedCode, DrnTheme.Revision, ReplyShortcut, EnglishController ), DrnThemeSheet.HighContrast );
#else
		return HashCode.Combine( ballot, controlRevision, selected, SecondsLeft, ReplyShortcut, EnglishController, DrnThemeSheet.HighContrast );
#endif
	}
}
