namespace DarkRPNext.Client;

/// <summary>
/// U4-03: "Alert me" on a full job and "Stop job alerts" in the header. The host watches for a free seat (one optional
/// job, and Courier for a Citizen), reserves nothing and answers each request in a private message, including why it
/// refused. It sends no watch state back: "Alert on" only says
/// this player asked, until the seat opens or alerts are stopped. A refusal arrives as a message.
/// </summary>
public partial class DrnJobsPage
{
	private double courierStopAt;

	// What this player asked for, for as long as the session lasts: the menu builds the page anew each time it opens.
	// The host keeps one optional job and, separately, Courier.
	private static object alertSession;
	private static string alertedJob;
	private static bool courierAlerted;

	private static bool Alerted( Job job ) => ReferenceEquals( alertSession, GameManager.Current )
		&& (job.Id == "drn.courier" ? courierAlerted : job.Id == alertedJob);

	private static bool CanAlert( Job job ) => job.Full && job.Id != "drn.citizen"
		&& (job.Id != "drn.courier" || CurrentJobId == "drn.citizen");

	private void AskAlert( Job job )
	{
		if ( !Bound || !CanAlert( job ) ) return;
		if ( !SendAlert( job.Id ) )
		{
			Refuse( DrnNotifyKind.Error, "Couldn't send. Try again in a moment." );
			return;
		}
		if ( !ReferenceEquals( alertSession, GameManager.Current ) ) ForgetAlerts();
		alertSession = GameManager.Current;
		if ( job.Id == "drn.courier" ) courierAlerted = true;
		else alertedJob = job.Id;
	}

	// The host drops a second request inside 0.25 s, so the Courier cancel follows the job cancel.
	private void StopAlerts()
	{
		if ( !Bound ) return;
		ForgetAlerts();
		SendStopJobAlert();
		courierStopAt = RealTime.NowDouble + PageGap;
	}

	/// <summary>Lets go of what belongs to a removed scene (DrnSceneCleanup).</summary>
	internal static void ForgetScene()
	{
		alertSession = null;
		ForgetAlerts();
	}

	private static void ForgetAlerts()
	{
		alertedJob = null;
		courierAlerted = false;
	}

	private void TickAlerts()
	{
		// A seat came free: the host has sent its message and dropped the watch.
		foreach ( var job in jobs )
		{
			if ( job.Seats <= 0 || job.Occupied >= job.Seats ) continue;
			if ( job.Id == alertedJob ) alertedJob = null;
			if ( job.Id == "drn.courier" ) courierAlerted = false;
		}
		if ( courierStopAt == 0 || RealTime.NowDouble < courierStopAt ) return;
		courierStopAt = 0;
		SendStopCourierAlert();
	}

	private static bool SendAlert( string id )
	{
#if !SERVER
		if ( id != "drn.courier" ) return DarkRPNext.Api.JobActions.TryWatchOpening( id, false );
		DarkRPNext.Api.CourierActions.RequestOpeningAlert();
		return true;
#else
		return false;
#endif
	}

	private static void SendStopJobAlert()
	{
#if !SERVER
		DarkRPNext.Api.JobActions.TryCancelOpeningWatch( false );
#endif
	}

	private static void SendStopCourierAlert()
	{
#if !SERVER
		DarkRPNext.Api.CourierActions.CancelOpeningAlert();
#endif
	}
}
