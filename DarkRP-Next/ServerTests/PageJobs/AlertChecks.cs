namespace DarkRPNext.Client;

public partial class DrnJobsPage
{
	private const string AlertListing = "drn.citizen\tCitizen\t3\t0\t25\t\ndrn.courier\tCourier\t4\t4\t60\t\n"
		+ "pack.baker\tBaker\t2\t2\t40\t\npack.open\tOpen\t0\t2\t40\t";

	internal static void CheckAlerts( Action<bool, string> check )
	{
		var page = Open();
		Answer( page, AlertListing );
		Job Row( string id ) => page.Visible.First( x => x.Id == id );
		Job baker = Row( "pack.baker" ), courier = Row( "drn.courier" );
		check( CanAlert( baker ) && CanAlert( courier ) && !CanAlert( Row( "pack.open" ) ) && !CanAlert( Row( "drn.citizen" ) ),
			"only a full job offers an alert" );
		var told = DrnNotify.Shown.Count;
		page.AskAlert( baker );
		check( GameManager.Sent.Last() == "watch pack.baker" && DrnNotify.Shown.Count == told, "Alert me asks the host to watch that job" );
		page.AskAlert( courier );
		check( GameManager.Sent.Last() == "courier watch", "Courier has its own alert" );

		Later( 1 );
		page.Tick();
		var sent = GameManager.Sent.Count;
		page.StopAlerts();
		check( GameManager.Sent.Count == sent + 1 && GameManager.Sent.Last() == "unwatch", "Stop job alerts cancels the job alert first" );
		page.Tick();
		check( Count( "courier unwatch" ) == 0, "the Courier cancel waits out the host's pacing" );
		Later( 0.31 );
		page.Tick();
		check( GameManager.Sent.Last() == "courier unwatch", "then it cancels the Courier alert" );
		Later( 1 );
		page.Tick();
		check( Count( "courier unwatch" ) == 1, "once" );

		Api.JobActions.Accepts = false;
		page.AskAlert( baker );
		check( DrnNotify.Shown[^1].Title == "Couldn't send. Try again in a moment." && DrnNotify.Shown[^1].Key == "job-apply", "a request that can't be sent says so" );
		Api.JobActions.Accepts = true;

		PlayerData.Data.PublicJobId = "pack.baker";
		sent = GameManager.Sent.Count;
		page.AskAlert( courier );
		check( !CanAlert( courier ) && GameManager.Sent.Count == sent, "the Courier alert is for Citizens only, as on the host" );
	}
}
