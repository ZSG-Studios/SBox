using DarkRPNext.Client;

namespace DarkRPNext.Client
{
	public sealed partial class PrivateReplies
	{
		internal static readonly List<string> Copies = [];
		internal static bool CopyFails;
		private static class Clipboard
		{
			internal static void SetText( string value )
			{
				if ( CopyFails ) throw new InvalidOperationException( "fixture clipboard unavailable" );
				Copies.Add( value );
			}
		}

		internal void TickFixture() => ((Component.ISceneStage)this).Start();

		// The list has no window (the Messages page shows it): these pin what it keeps, when it forgets, and its cards.
		internal static void CheckList( Action<bool,string> check, GameManager manager, Guid owner )
		{
			var scene = Game.ActiveScene;
			var savedLocale = Game.Language;
			PrivateReplies view = null;
			try
			{
				Game.Language = new( LocaleChecks.Read( "en" ) ) { SelectedCode = "en" };
				DrnNotify.Shown.Clear();
				view = Deliver( null, manager, owner, "First private update", false );
				check( For( scene ) == view && view.Entries.Single().Text == "First private update" && UnreadCount( scene ) == 1,
					"a delivered reply is kept and counted unread" );
				check( DrnNotify.Shown.Single() is { Title: "First private update", Icon: "mail" }, "a new reply raises one card" );
				view = Deliver( view, manager, owner, "Second private update", false );
				view.TickFixture();
				check( DrnNotify.Shown.Count == 2 && DrnNotify.Shown[1].Title == "Second private update", "each new reply raises its own card" );
				view.MarkRead();
				view.TickFixture();
				check( UnreadCount( scene ) == 0 && view.Entries.Count == 2, "replies seen on the page stay listed" );

				for ( var i = 3; i <= 6; i++ ) view = Deliver( view, manager, owner, "Update " + i, false );
				check( view.Entries.Count == 4 && view.Entries[0].Text == "Update 6" && view.Entries[3].Text == "Update 3",
					"only the newest four replies are kept, newest first" );

				var first = Guid.NewGuid();
				var second = Guid.NewGuid();
				view = Deliver( view, manager, owner, $"Pay $5? rp_pay_confirm {first:N}", true );
				var quote = view.Entries[0];
				check( quote.Kind == QuoteKind.Payment && quote.Live && quote.Confirmation == $"rp_pay_confirm {first:N}" && !quote.ReplacesReview,
					"a payment quote keeps only its exact command" );
				view = Deliver( view, manager, owner, $"Pay $6? rp_pay_confirm {second:N}", true );
				check( view.Entries.Count( e => e.Kind == QuoteKind.Payment ) == 1 && view.Entries[0].ReplacesReview,
					"a newer quote of the same kind replaces the old one and says so" );
				quote = view.Entries[0];
				var copies = Copies.Count;
				check( view.Copy( quote ) && Copies.Count == copies + 1 && Copies[^1] == quote.Confirmation,
					"copying a live review puts its command on the clipboard and runs nothing" );
				CopyFails = true;
				check( !view.Copy( quote ), "a clipboard failure is reported" );
				CopyFails = false;
				RetirePayment( view, manager, owner, Guid.NewGuid() );
				check( view.Entries.Contains( quote ), "another payment's cancellation keeps this quote" );
				RetirePayment( view, manager, owner, second );
				check( !view.Entries.Contains( quote ) && !view.Copy( quote ), "a cancelled payment quote is removed and cannot be copied" );

				var revision = view.Revision;
				view.Dismiss( view.Entries[0] );
				check( view.Entries.Count == 2 && view.Revision > revision, "Dismiss removes one reply and redraws the page" );
				view.Clear();
				check( view.Entries.Count == 0, "Clear all empties the list" );
				view.TickFixture();
				check( For( scene ) == null, "an empty list retires itself" );

				view = Deliver( null, manager, owner, "Short lived", false );
				var expiring = view.Entries[0];
				RealTime.NowDouble += 30;
				view.TickFixture();
				check( For( scene ) == null && !view.Copy( expiring ), "replies are forgotten after 30 seconds" );

				view = Deliver( null, manager, owner, "Waiting", false );
				DrnControls.Overrides.Clear();
				Input.Suppressed = false;
				Input.Keyboard.Keys = ["P"];
				check( view.HandlesInput && !view.CoversEditor, "the reply key belongs to the list, which covers nothing" );
				view.TickFixture();
				check( Input.Suppressed && !RepliesRequested, "the reply key is taken on its frame and the page opens later" );
				Input.Keyboard.Keys = [];
				Input.Suppressed = false;
				var markup = File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "PrivateReplies.razor" ) );
				check( !markup.Contains( "class=\"unread" ) && !markup.Contains( "class=\"window" ),
					"the list draws nothing of its own: no chip and no window" );
			}
			finally
			{
				CopyFails = false;
				Input.Keyboard.Keys = [];
				Input.Suppressed = false;
				view?.ForceDestroy();
				RepliesRequested = false;
				Game.Language = savedLocale;
				InputFocus.Clear();
			}
		}
	}
}

public sealed partial class GameManager
{
	internal static void CheckReplyList( Action<bool,string> check )
	{
		Game.ActiveScene = new();
		var manager = Current = new();
		var local = Connection.Local = new( 951 );
		Connection.All = [local];
		RealTime.NowDouble = 100;
		InputFocus.Current = InputFocus.Next = null;
		Input.EscapePressed = false;
		PrivateReplies.CheckList( check, manager, local.Id );
	}
}
