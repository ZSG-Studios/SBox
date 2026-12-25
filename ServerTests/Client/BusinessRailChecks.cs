using DarkRPNext;


// Client UI e14e995 (was 779edc2, df8e9e8): the "Business" rail entry shows for every player once a DrnBusinessPage is compiled in
// (the page handles staff, invites, founding and "No business yet"); the list is asked for once per menu opening (the host pushes changes).
// Client UI bf9e62d / Settings a0e15f3: while Settings · Controls captures a key (DrnKeyCapture), and for the frame
// after it ends, no DarkRP Next shortcut fires: Pressed, Held, AnyPressed and AnyHeld all stay quiet.
namespace DarkRPNext.Client;

public partial class DrnMenuShell
{
	internal static void CheckBusinessRail( Action<bool, string> check )
	{
		var savedRows = GameManager.BusinessRows;
		var savedInvites = GameManager.InviteRows;
		var savedPages = DrnMenuPageHost.Compiled.ToArray();
		var asked = GameManager.BusinessRequests;
		try
		{
			GameManager.BusinessRows = new();
			GameManager.InviteRows = new();
			DrnMenuPageHost.Compiled.Clear();
			check( ShellIds.Contains( "business" ), "business is a shell id" );
			var help = new DrnMenuShell();
			var opening = new TopicVisit();
			check( !help.BusinessRail( opening ) && GameManager.BusinessRequests == asked + 1,
				"without a compiled DrnBusinessPage there is no Business rail entry; the menu opening asks for the list once" );
			check( !help.BusinessRail( opening ) && GameManager.BusinessRequests == asked + 1, "the same opening never asks again" );
			GameManager.BusinessRows.Add( new DrnMyBusiness( "gun-1", "Gun Store", "clerk", "Clerk", false, true, default ) );
			check( !help.BusinessRail( opening ), "even a role shows no entry without the compiled page" );
			DrnMenuPageHost.Compiled.Add( "business" );
			check( help.BusinessRail( opening ) && BusinessRailShown, "a role and the business page: the entry shows" );
			// U1-44: a system the server switched off leaves the rail; the others stay.
			foreach ( var id in new[] { "party", "services" } ) DrnMenuPageHost.Compiled.Add( id );
			var systems = GameManager.MenuSystemRequests;
			help.BusinessRail( new TopicVisit() );
			asked++;
			check( GameManager.MenuSystemRequests == systems + 1, "a menu opening asks which systems are off" );
			check( BusinessRailShown && ServicesRailShown && PartyRailShown, "all on: all three entries show" );
			GameManager.MenuSystemsOff = -1;
			check( !BusinessRailShown && !ServicesRailShown && !PartyRailShown, "before the server's answer none of the three shows" );
			GameManager.MenuSystemsOff = 1;
			check( !BusinessRailShown && ServicesRailShown && PartyRailShown, "Business off hides only Business" );
			GameManager.MenuSystemsOff = 6;
			check( BusinessRailShown && !ServicesRailShown && !PartyRailShown, "Services and Party off hide only those" );
			GameManager.MenuSystemsOff = 7;
			foreach ( var id in new[] { "business", "services", "party" } )
				check( !TryOpenPage( id ) && !ShowPage( id ), "a switched-off " + id + " page does not open by key or command" );
			GameManager.MenuSystemsOff = 0;
			check( help.BusinessRail( new TopicVisit() ) && GameManager.BusinessRequests == asked + 2, "a new menu opening asks again" );
			help.BusinessRail( null );
			check( GameManager.BusinessRequests == asked + 2, "no opening never asks" );
			GameManager.BusinessRows.Clear();
			check( BusinessRailShown, "with no role and no invite the entry still shows (the page offers founding a business or says No business yet)" );
			GameManager.InviteRows.Add( new DrnBusinessInvite( "gun-1", "Gun Store", "clerk", "Clerk", 76561198000000001, "Owner", 4_000_000_000 ) );
			check( BusinessRailShown, "a pending invite shows it too, so a first-time hire can accept it" );
			DrnMenuPageHost.Compiled.Clear();
			check( !BusinessRailShown, "but still only with a compiled business page" );
			GameManager.InviteRows.Clear();
		}
		finally
		{
			GameManager.BusinessRows = savedRows;
			GameManager.InviteRows = savedInvites;
			DrnMenuPageHost.Compiled.Clear();
			foreach ( var page in savedPages ) DrnMenuPageHost.Compiled.Add( page );
		}
	}

	internal static void CheckKeyCapture( Action<bool, string> check )
	{
		var keys = Input.Keyboard.Keys;
		var frame = Application.FrameCount;
		try
		{
			DrnKeyCapture.End();
			Application.FrameCount += 10;
			Input.Keyboard.Keys = ["M"];
			check( DrnControls.Pressed( DrnControl.City ) && DrnControls.AnyPressed(), "M opens the city menu when nothing captures keys" );
			var live = true;
			var stopped = 0;
			DrnKeyCapture.Begin( () => live, () => stopped++ );
			check( DrnKeyCapture.Capturing && DrnKeyCapture.HoldsKeys, "a running capture holds the keys" );
			check( !DrnControls.Pressed( DrnControl.City ) && !DrnControls.AnyPressed() && !DrnControls.Held( DrnControl.City ) && !DrnControls.AnyHeld(),
				"while Settings · Controls captures a key no shortcut fires, pressed or held" );
			check( DrnKeyCapture.Cancel() && stopped == 1 && !DrnKeyCapture.Capturing, "Escape cancels a running capture once and stops it" );
			check( !DrnControls.Pressed( DrnControl.City ) && !DrnControls.AnyPressed(), "the key that ended the capture does not also fire on that frame" );
			Application.FrameCount++;
			check( !DrnControls.Pressed( DrnControl.City ), "nor on the frame after" );
			Application.FrameCount++;
			check( DrnControls.Pressed( DrnControl.City ), "two frames later the shortcut works again" );
			check( !DrnKeyCapture.Cancel() && stopped == 1, "Cancel with nothing running does nothing" );
			DrnKeyCapture.Begin( () => live, () => stopped++ );
			live = false;
			check( !DrnKeyCapture.Capturing, "a capture whose screen is gone no longer counts as capturing" );
			DrnKeyCapture.Begin( () => throw new InvalidOperationException(), null );
			check( !DrnKeyCapture.Capturing, "a failing capture probe never blocks input" );
			DrnKeyCapture.End();
		}
		finally
		{
			DrnKeyCapture.End();
			Input.Keyboard.Keys = keys;
			Application.FrameCount = frame + 20;
		}
	}
}
