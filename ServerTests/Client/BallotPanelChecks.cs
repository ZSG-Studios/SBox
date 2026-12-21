using DarkRPNext.Client;
using Sandbox.UI;

static class RealTime { internal static double NowDouble; }
enum NetFlags { HostOnly }
static class Rpc
{
	internal static Connection Caller { get; set; }
	internal sealed class HostAttribute : Attribute { }
	internal sealed class BroadcastAttribute : Attribute { public BroadcastAttribute( NetFlags flags ) { } }
}
namespace Sandbox.Platform
{
	static class Chat { internal static void AddText( string text ) => Log.Messages.Add( text ); }
}
public sealed partial class GameManager
{
	internal readonly List<(string Code, int Choice)> Votes = [];
	private void RequestVote( string code, int choice ) => Votes.Add( (code, choice) );
	internal void Deliver( Guid recipient, Guid id, double remaining = 10 ) =>
		ReceiveBallotView( recipient, id, "Where?", "Hill\nRiver\nPark", remaining );
}
namespace DarkRPNext.Client
{
	public sealed partial class CivicBallotPanel
	{
		internal Action<Guid,string> PendingSubmit => submit;
		internal void ClickSubmit( int index ) => SubmitChoice( index );
		internal int SelectedIndex => selected;
		internal string SubmissionHint => LocalSubmission;
		internal int Hash => BuildHash();
		internal static void CheckCancelText( Action<bool,string> check )
		{
			var saved = (Game.Language, Input.UsingController);
			try
			{
				Game.Language = new( LocaleChecks.Read( "en" ) ) { SelectedCode = "en" };
				Input.UsingController = false;
				check( CancelText() == "Close [Esc]", "English cancel reads Close [Esc]" );
				Input.UsingController = true;
				check( CancelText() == "Close", "English cancel on a controller reads Close" );
				var fr = LocaleChecks.Read( "fr" );
				Game.Language = new( fr ) { SelectedCode = "fr" };
				check( CancelText() == fr["drn.ballot.cancel"], "other languages keep their drn.ballot.cancel phrase" );
			}
			finally { (Game.Language, Input.UsingController) = saved; }
		}
		internal int ReplyRenderHash => BuildHash();
		internal Panel MountedCancel { get; private set; }
		internal Panel MountedSubmit { get; private set; }
		internal double Countdown => SecondsLeft;
		internal bool RetainsButtons => controls?.Cancel == MountedCancel && controls?.Submit == MountedSubmit
			&& controls != null && controls.Choices.SequenceEqual( Sheet.Descendants );
		internal (Action Choose, Action Submit, Action Cancel) CaptureBallot( int index )
		{
			var displayed = selected;
			var rendered = RenderControls();
			var rows = rendered.Choices;
			var choose = BallotClick( rendered, () => rows[index], () => SelectChoice( index, rows[index] ) );
			Action send = displayed < 0 ? null : BallotClick( rendered, () => rendered.Submit, () => SubmitChoice( displayed ) );
			var cancel = BallotClick( rendered, () => rendered.Cancel, CancelClicked );
			// Retained blocks replace handlers, but capture each mounted control only once.
			if ( MountedCancel == null )
			{
				for ( var i = 0; i < rows.Length; i++ ) rows[i] = Sheet.Descendants[i];
				rendered.Cancel = MountedCancel = new Button { Parent = Panel };
			}
			if ( displayed >= 0 && MountedSubmit == null )
				rendered.Submit = MountedSubmit = new Button { Parent = Panel };
			return (choose, send, cancel);
		}
		internal Panel RenderSheet()
		{
			Sheet = new() { Parent = Panel };
			Sheet.Descendants = ballot.Choices.Select( (_,i) => new Button
				{ Parent = Sheet, RowClass = "option", Box = (71 + i,1) } ).ToArray();
			return Sheet;
		}
	}
}

static class BallotPanelChecks
{
	internal static void Run( Action<bool,string> check, Action<string[]> tick )
	{
		var manager = GameManager.Current = new();
		var scene = Game.ActiveScene;
		var local = Connection.Local = new( 404 );
		Connection.All = [local];
		RealTime.NowDouble = 10;
		var id = Guid.NewGuid();
		manager.Deliver( Guid.NewGuid(), id );
		check( scene.Ballot == null, "wrong ballot recipient" );
		foreach ( var invalid in new[] { 0d, double.NaN, 601 } )
		{
			manager.Deliver( local.Id, id, invalid );
			check( scene.Ballot == null, "invalid remaining duration " + invalid );
		}
		DrnMenuShell.Toggle();
		manager.Deliver( local.Id, id );
		check( scene.Guide != null && scene.Ballot == null && Log.Messages.Last().Contains( "rp_vote" ), "busy guide retained" );
		DrnMenuShell.Toggle();
		manager.Deliver( local.Id, id );
		var panel = scene.Ballot;
		var ballotMarkup = File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "CivicBallotPanel.razor" ) );
		// f8be283: one-line rows; the selected row itself shows the choice (no recap label), Vote disabled until a pick.
		check( ballotMarkup.Contains( "Tokenize=@false Text=@ballot.Choices[index].Label" )
			&& ballotMarkup.Contains( "SubmitChoice( displayed )" ) && ballotMarkup.Contains( "(displayed + 1).ToString()" )
			&& ballotMarkup.Contains( "<IconPanel class=\"mark\"" ) && ballotMarkup.Contains( "\"check_circle\" : \"radio_button_unchecked\"" )
			&& ballotMarkup.Contains( "class=\"submit @(hasSelection ? \"\" : \"disabled\")" ) && ballotMarkup.Contains( "@CancelText()" )
			&& !ballotMarkup.Contains( "Tokenize=@false Text=@ballot.Choices[displayed].Label" )
			&& !ballotMarkup.Contains( "BallotText( \"empty\"" ) && !ballotMarkup.Contains( "class=\"review\"" )
			&& !ballotMarkup.Contains( "choice-scroll" ) && !ballotMarkup.Contains( "BallotText( \"proposal\"" ),
			"each row shows its literal label with a fixed mark, Vote stays disabled until a pick, and numbered submission uses the displayed choice" );
		CivicBallotPanel.CheckCancelText( check );
		// 80903d9: the ballot redraws when high contrast changes, so its hc root class and outlines follow the setting.
		var contrastBefore = DrnThemeSheet.HighContrast;
		DrnThemeSheet.HighContrast = false;
		var plainHash = panel.Hash;
		DrnThemeSheet.HighContrast = true;
		var contrastHash = panel.Hash;
		DrnThemeSheet.HighContrast = contrastBefore;
		check( plainHash != contrastHash && ballotMarkup.Contains( "<root class=@(DrnThemeSheet.HighContrast ? \"hc\" : \"\")>" ),
			"the ballot redraws on a high contrast change and marks its root hc" );
		var proposal = ballotMarkup.IndexOf( "Tokenize=@false Text=@ballot.Question", StringComparison.Ordinal );
		check( ballotMarkup.Contains( "<label class=\"clock\">@ClockText()</label>" ) && proposal >= 0 &&
			ballotMarkup.IndexOf( "SelectChoice( index, choiceButtons[index] )", StringComparison.Ordinal ) > proposal &&
			!ballotMarkup.Contains( "BallotText( \"confirmation\"" ) && !ballotMarkup.Contains( "BallotText( \"rule\"" ),
			"ballot uses the live countdown and shows the literal proposal before selection, with no rule or confirmation text" );
		foreach ( var locale in new[] { "en", "fr" } )
		{
			var phrases = LocaleChecks.Read( locale );
			check( (locale == "fr" || phrases["drn.cityguide.voting.keys"].Contains( "Use P or F6 only if unbound." )) &&
				phrases["drn.ballot.clock"].Contains( "{0}" ) &&
				(locale == "fr" ? phrases["drn.ballot.submit"].Contains( "{0}" ) : phrases["drn.ballot.submit"] == "Vote") &&
				phrases["drn.ballot.cancel"].Contains( locale == "fr" ? "sans voter" : "without voting" ),
				"ballot submit and cancel stay distinct " + locale );
		}
		var priorLanguage = Game.Language;
		Game.Language = new( LocaleChecks.Read( "en" ) ) { SelectedCode = "en" };
		var retainedSheet = panel.RenderSheet();
		panel.CaptureBallot( 0 ).Choose();
		check( panel.SelectedIndex == 0 && manager.Votes.Count == 0, "first choice is local before switching rows" );
		var first = panel.CaptureBallot( 1 );
		// 680aaef: the panel shows no reply guidance; after a send, English chat says only "Vote sent.".
		check( panel.SubmissionHint == "Vote sent." && scene.Ballot == panel && panel.RetainsButtons &&
			panel.SelectedIndex == 0 && manager.Votes.Count == 0, "the sent notice is plain and choosing does not submit" );
		tick( [] );
		tick( [] );
		var clock = panel.Countdown;
		var reveals = retainedSheet.ScrollCalls.Count;
		var option = retainedSheet.Descendants[1];
		InputFocus.Current = option;
		RealTime.NowDouble += 1;
		tick( [] );
		var afterClock = panel.CaptureBallot( 1 );
		check( panel.Countdown == clock - 1 && panel.RetainsButtons && InputFocus.Current == option,
			"clock redraw retains the mounted choices and footer with the same focused option" );
		InputFocus.Next = panel.MountedSubmit;
		first.Choose();
		afterClock.Choose();
		check( panel.SelectedIndex == 0 && InputFocus.Current == option && InputFocus.Next == panel.MountedSubmit
			&& retainedSheet.ScrollCalls.Count == reveals && manager.Votes.Count == 0,
			"queued Tab wins over either option handler without selecting, scrolling or voting" );
		InputFocus.Current = panel.MountedSubmit;
		InputFocus.Next = null;
		RealTime.NowDouble += 1;
		tick( [] );
		var footerClock = panel.CaptureBallot( 1 );
		check( panel.Countdown == clock - 2 && panel.RetainsButtons && InputFocus.Current == panel.MountedSubmit,
			"countdown replacement retains the focused submit button" );
		InputFocus.Next = panel.MountedCancel;
		tick( ["ENTER"] );
		afterClock.Submit();
		footerClock.Submit();
		check( scene.Ballot == panel && panel.SelectedIndex == 0 && manager.Votes.Count == 0
			&& InputFocus.Current == panel.MountedSubmit && InputFocus.Next == panel.MountedCancel
			&& retainedSheet.ScrollCalls.Count == reveals,
			"Tab from Submit to Cancel beats Enter and both handlers without a vote or scroll" );
		InputFocus.Clear();
		tick( [] );
		footerClock.Choose();
		check( panel.SelectedIndex == 1 && manager.Votes.Count == 0, "a rendered row changes the local choice only" );
		panel.CaptureBallot( 0 ).Choose();
		void RejectReplay( (Action Choose, Action Submit, Action Cancel) old, string reason )
		{
			old.Submit();
			old.Choose();
			old.Cancel();
			check( scene.Ballot == panel && panel.SelectedIndex == 0 && manager.Votes.Count == 0, reason );
		}
		RejectReplay( first, "returning to the same choice cannot revive its prior controls" );
		var english = panel.CaptureBallot( 2 );
		Game.Language = new( LocaleChecks.Read( "fr" ) ) { SelectedCode = "fr" };
		RejectReplay( english, "translation retires the English ballot before redraw" );
		var translated = panel.CaptureBallot( 1 );
		Game.Language = new( LocaleChecks.Read( "en" ) ) { SelectedCode = "en" };
		tick( [] );
		Game.Language = new( LocaleChecks.Read( "fr" ) ) { SelectedCode = "fr" };
		RejectReplay( translated, "an observed language round trip cannot restore prior ballot callbacks" );
		var current = panel.CaptureBallot( 2 );
		RejectReplay( english, "translated controls keep the earlier render retired" );
		current.Cancel();
		check( scene.Ballot == null && panel.PendingSubmit == null && manager.Votes.Count == 0,
			"the current cancel control closes without voting" );
		Game.Language = priorLanguage;
		manager.Deliver( local.Id, id );
		panel = scene.Ballot;
		current.Choose();
		current.Submit();
		current.Cancel();
		check( scene.Ballot == panel && panel.SelectedIndex == -1 && manager.Votes.Count == 0,
			"retired callbacks cannot select, submit or dismiss a fresh view of the same ballot" );
		var sheet = panel.RenderSheet();
		manager.Deliver( local.Id, id );
		tick( ["ENTER"] );
		check( scene.Ballot == panel && manager.Votes.Count == 0, "duplicate delivery and Enter without choice" );
		tick( ["PGDN"] );
		check( sheet.ScrollOffset.Y > 0, "ballot scroll" );
		tick( ["UPARROW"] );
		tick( [] );
		check( sheet.ScrollCalls.SequenceEqual( [73] ), "wrapped ballot selection reveals the last option" );
		var language = Game.Language;
		InputFocus.Current = sheet.Descendants[0];
		Game.Language = new( LocaleChecks.Read( "fr" ) ) { SelectedCode = "fr" };
		tick( [] );
		check( sheet.ScrollCalls.Count == 1, "ballot skips stale layout on translation" );
		InputFocus.Next = sheet.Descendants[1];
		tick( [] );
		check( sheet.ScrollCalls.SequenceEqual( [73,72] ) && InputFocus.Next == sheet.Descendants[1],
			"newer pending ballot row wins over selection and current focus" );
		InputFocus.Next = null;
		InputFocus.Current = new Panel { Parent = panel.Panel };
		Game.Language = new( LocaleChecks.Read( "en" ) ) { SelectedCode = "en" };
		tick( [] );
		tick( [] );
		check( sheet.ScrollCalls.Count == 2 && manager.Votes.Count == 0, "ballot footer focus prevents scroll and vote on reflow" );
		InputFocus.Current = null;
		Game.Language = language;
		panel.ClickSubmit( 0 );
		check( manager.Votes.Count == 0 && scene.Ballot == panel, "stale displayed selection rejected" );
		tick( ["ENTER"] );
		panel.ClickSubmit( 2 );
		check( scene.Ballot == null && manager.Votes.Single() == (id.ToString( "N" ), 3), "wrap and forward ordinal once" );
		// Retired 9dca51c: the "reader" turnover (9dca51c, then 7971cef deleted CityReader); reader replies go to PrivateReplies.
		foreach ( var change in new[] { "connection", "account", "scene", "deadline", "language" } )
		{
			manager.Deliver( local.Id, id );
			tick( ["DOWNARROW"] );
			var pending = scene.Ballot;
			pending.RenderSheet();
			var renderedSubmit = pending.CaptureBallot( 1 ).Submit;
			var account = local.SteamId;
			var retired = false;
			pending.GameObject.DuringDestroy = () =>
			{
				retired = pending.PendingSubmit == null;
				switch ( change )
				{
					case "connection":
						Connection.Local = new Connection( 404 ) { Id = local.Id };
						Connection.All = [Connection.Local];
						break;
					case "account": local.SteamId = new( 405 ); break;
					case "scene": Game.ActiveScene = new(); break;
					case "language": Game.Language = new( LocaleChecks.Read( "fr" ) ) { SelectedCode = language?.SelectedCode == "fr" ? "en" : "fr" }; break;
					case "deadline": RealTime.NowDouble += 10; break;
				}
			};
			renderedSubmit();
			check( retired && scene.Ballot == null && manager.Votes.Count == 1,
				"ballot retires before teardown and suppresses delivery across " + change );
			Game.Language = language;
			Game.ActiveScene = scene;
			local.SteamId = account;
			Connection.Local = local;
			Connection.All = [local];
			pending.ClickSubmit( 0 );
			check( manager.Votes.Count == 1, "restoring the audience cannot replay a closed ballot " + change );
		}

		manager.Deliver( local.Id, id );
		tick( ["DOWNARROW"] );
		Input.EscapePressed = true;
		scene.Ballot.ClickSubmit( 0 );
		check( scene.Ballot == null && manager.Votes.Count == 1 && !Input.EscapePressed, "Escape wins ballot click" );
		manager.Deliver( local.Id, id );
		tick( ["DOWNARROW"] );
		RealTime.NowDouble += 10;
		InputFocus.Current = new Panel();
		tick( [] );
		InputFocus.Current = null;
		check( scene.Ballot == null && manager.Votes.Count == 1, "exclusive local expiry even outside focus" );
		manager.Deliver( local.Id, id );
		tick( ["DOWNARROW"] );
		Connection.Local = new( 404 );
		Connection.All = [Connection.Local];
		scene.Ballot.ClickSubmit( 0 );
		check( manager.Votes.Count == 1, "reconnected local cannot forward previous intent" );
		manager.Deliver( Connection.Local.Id, id );
		tick( ["DOWNARROW"] );
		Connection.All = [];
		scene.Ballot.ClickSubmit( 0 );
		check( scene.Ballot == null && manager.Votes.Count == 1, "departed local cannot submit delayed ballot" );
		Connection.All = [Connection.Local];
		manager.Deliver( Connection.Local.Id, id );
		tick( ["DOWNARROW"] );
		GameManager.Current = new();
		scene.Ballot.ClickSubmit( 0 );
		check( manager.Votes.Count == 1 && GameManager.Current.Votes.Count == 0, "replacement manager invalidates callback" );
	}
}
