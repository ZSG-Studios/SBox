namespace DarkRPNext.Client;

public partial class DrnCityPage
{
	internal static void CheckEventPicker( Action<bool, string> check )
	{
		NoticeboardCatalog.Error = null;
		NoticeboardCatalog.Mounted = [];
		var page = Fresh();
		page.SelectTab( NoticesTab );
		check( !page.ShowLocalNotices, "no notice packs, no empty card" );
		NoticeboardCatalog.Mounted = [new( 1, "yard.swap", "Read", "Book swap", "Sunday" )];
		page.SelectTab( Overview );
		page.SelectTab( NoticesTab );
		check( page.ShowLocalNotices && page.shownNotices.Count == 1, "coming back reads packs that mounted late" );
		NoticeboardCatalog.Error = "Duplicate id.";
		page.RetryNotices();
		check( page.ShowLocalNotices && page.NoticesCanRetry, "a broken pack still shows, with Retry" );
		NoticeboardCatalog.Error = null;

		Sent.All.Clear();
		foreach ( var action in EventActions.Where( a => a.Id is not ("read" or "volunteer" or "withdraw") ) )
		{
			page.ChooseEventAction( action.Id );
			page.SendEventAction( Viewer() );
		}
		check( new[] { "venue", "attendance", "join", "waitlist", "leave", "volunteer-status" }.All( x => Sent.Count( x ) == 1 ),
			"each choice sends its own request" );
		page.ChooseEventAction( "read" );
		page.SendEventAction( Viewer() );
		check( Sent.Count( "event" ) == 1, "reading the event is a choice" );
		page.ChooseEventAction( "nonsense" );
		check( page.eventAction == "read", "an unknown choice is ignored" );
		page.ChooseEventAction( "volunteer" );
		check( Sent.Count( "rp" ) == 0 && !page.confirmVolunteer, "choosing sends nothing" );
		page.SendEventAction( Viewer() );
		check( page.confirmVolunteer && Sent.Count( "rp" ) == 0, "volunteering still asks to confirm" );
		page.FinishVolunteer( page.volunteerViewer, false );
		page.ChooseEventAction( "withdraw" );
		page.SendEventAction( Viewer() );
		check( Sent.Count( "rp" ) == 1 && (string)Sent.Last( "rp" )[0] == "unvolunteer", "withdraw leaves the draw" );
		check( EventActions.Length == 9, "all nine requests are still offered" );
	}
}
