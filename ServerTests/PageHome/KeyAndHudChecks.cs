namespace DarkRPNext.Client;

// U6-40: the HUD portrait choice is saved per account and read by the HUD.
public sealed partial class DrnPlayerHud
{
	internal static void CheckPortrait( Action<bool, string> check )
	{
		var first = new Connection { DisplayName = "a", SteamId = new( 11 ) };
		Connection.Local = first;
		Game.Cookies.Stored.Clear();
		check( !PortraitHidden(), "the portrait shows by default" );
		check( DrnHudChoices.Current.Change( DrnHudChoices.Option.HidePortrait ) && PortraitHidden(), "hiding it takes effect" );
		Connection.Local = new() { DisplayName = "b", SteamId = new( 12 ) };
		check( !PortraitHidden(), "another account keeps its own choice" );
		Connection.Local = new() { DisplayName = "a", SteamId = new( 11 ) };
		check( PortraitHidden(), "and it is restored on rejoin" );

		var draft = DrnHudChoices.Current.Begin( () => true );
		draft.Edit( DrnHudChoices.Option.HidePortrait );
		check( !PortraitHidden(), "Settings previews the change" );
		draft.Cancel();
		check( PortraitHidden(), "Cancel puts it back" );
		draft = DrnHudChoices.Current.Begin( () => true );
		draft.Edit( DrnHudChoices.Option.HidePortrait );
		check( draft.Apply() && !PortraitHidden(), "Apply keeps it" );
		check( DrnHudChoices.Current.Change( DrnHudChoices.Option.HideWallet ), "other display choices still save" );
		Economy pay = new( 5, 6, 7, 8 );
		ApplyOptions( ref pay );
		check( pay.Wallet == null && pay.Bank == null && pay.Gross == 7 && !PortraitHidden(), "hiding money leaves salary and portrait" );
	}
}

// C-09: the Messages key opens the Messages page, only when bound, only when nothing else owns input.
internal sealed partial class DrnMenuKeys
{
	internal static void CheckMessagesKey( Action<bool, string> check )
	{
		var keys = new DrnMenuKeys();
		DrnControls.Bound.Clear();
		DrnControls.Down = DrnControl.Messages;
		DrnMenuPageHost.Pages.Clear();
		DrnMenuPageHost.Pages.Add( "messages" );
		bool Press() { Application.FrameCount++; var opened = false; keys.CheckPartyShortcut( ref opened ); return opened; }

		check( !Press() && DrnMenu.Opened.Count == 0, "off by default: the key does nothing" );
		DrnControls.Bound[DrnControl.Messages] = "N";
		check( Press() && DrnMenu.Opened.SequenceEqual( new[] { "messages" } ) && Input.Suppressed && keys.Marked == 1, "bound, it opens Messages and takes the press" );
		check( !keys.TryPageShortcut(), "once a frame" );
		DrnMenu.Open = true;
		check( Press() && DrnMenu.Shown.SequenceEqual( new[] { "messages" } ), "with the menu open it switches page" );
		DrnMenu.Open = false;
		keys.Idle = false;
		check( !Press(), "not while another screen or a text field has input" );
		keys.Idle = true;
		DrnKeyCapture.HoldsKeys = true;
		check( !Press(), "not while a key is being captured in Settings" );
		DrnKeyCapture.HoldsKeys = false;
		DrnMenuPageHost.Pages.Clear();
		check( !Press(), "nothing when the page is not there" );
		check( DrnMenu.Opened.Count == 1 && DrnMenu.Shown.Count == 1, "no other opens" );
	}
}
