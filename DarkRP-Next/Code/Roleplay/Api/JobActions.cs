#if !SERVER
using System.Globalization;
using Sandbox;

namespace DarkRPNext.Api;

/// <summary>Explicit client job requests. The host decides job assignments and seat availability.</summary>
public static partial class JobActions
{
	/// <summary>Browse the approved optional job catalog in English, including full roles.
	/// Use TryRequestOpenings for jobs with free seats.</summary>
	/// <returns>True if the client dispatched the request. Browsing never applies or reserves a seat.</returns>
	public static bool TryRequestPage( int page )
	{
		if ( !ValidPage( page ) || !CanReadJobInfo() ) return false;
		GameManager.RequestJob( page.ToString( CultureInfo.InvariantCulture ) );
		return true;
	}

	/// <summary>Browse the approved optional job catalog in English or French, including full roles.
	/// Use TryRequestOpenings for jobs with free seats.</summary>
	/// <returns>True if the client dispatched the request. Browsing never applies or reserves a seat.</returns>
	public static bool TryRequestPage( int page, bool french )
	{
		if ( !ValidPage( page ) || !CanReadJobInfo() ) return false;
		GameManager.BrowseJobsLocalized( page, french );
		return true;
	}

	/// <summary>Request a private salary preview for your current job in English or French.
	/// True means local dispatch only. The preview never issues a payment.</summary>
	public static bool TryPreviewSalary( bool french )
	{
		if ( !CanReadJobInfo() ) return false;
		GameManager.PreviewSalaryLocalized( french );
		return true;
	}

	/// <summary>Request the approved agenda for the local player's current job.</summary>
	public static void ReadJobAgenda() => TryRequestAgenda( false );

	/// <summary>Request approved instructions for the current role in English or French without switching jobs.</summary>
	public static void ReadLocalizedJobAgenda( bool french ) => TryRequestAgenda( french );

	private static bool CanReadJobInfo() => DrnFocus.Has && CaptureCurrentJobVisit()();

	/// <summary>Request the current role's agenda in English or French. True means local dispatch only.</summary>
	public static bool TryRequestAgenda( bool french )
	{
		if ( !CanReadJobInfo() ) return false;
		GameManager.ReadLocalizedJobAgenda( french );
		return true;
	}

	/// <summary>Request a page of optional jobs with open seats.</summary>
	/// <returns>True if the client dispatched the request. The snapshot reserves no seat.</returns>
	public static bool TryRequestOpenings( int page )
	{
		if ( !ValidPage( page ) || !CanReadJobInfo() ) return false;
		GameManager.BrowseOpenJobs( page );
		return true;
	}

	/// <summary>Request a page of optional jobs with open seats in English or French.</summary>
	/// <returns>True if the client dispatched the request. The snapshot reserves no seat.</returns>
	public static bool TryRequestOpenings( int page, bool french )
	{
		if ( !ValidPage( page ) || !CanReadJobInfo() ) return false;
		GameManager.BrowseOpenJobsLocalized( page, french );
		return true;
	}

	/// <summary>Request the host's alert options for an exact optional job ID without changing the current watch.</summary>
	public static bool TryRequestWatchOptions( string id )
	{
		if ( !ValidOptionalId( id ) || !CanReadJobInfo() ) return false;

		GameManager.RoleplayCommand( "watchoptions " + id );
		return true;
	}

	/// <summary>Ask for one opening alert this session. An accepted watch replaces the previous one.
	/// This never reserves a seat or applies for a job.</summary>
	public static bool TryWatchOpening( string id )
	{
		if ( !ValidOptionalId( id ) || !CanReadJobInfo() ) return false;
		GameManager.RoleplayCommand( "watchjob " + id );
		return true;
	}

	/// <summary>Request a one-time opening alert for 1–3600 seconds. The host may impose a shorter limit.</summary>
	public static bool TryWatchFor( string id, int seconds )
	{
		if ( seconds is < 1 or > 3600 || !ValidOptionalId( id ) || !CanReadJobInfo() ) return false;

		GameManager.RoleplayCommand( "timedwatch " + seconds.ToString( CultureInfo.InvariantCulture ) + " " + id );
		return true;
	}

	/// <summary>Ask for the caller's current opening alert without changing it.</summary>
	public static void RequestOpeningWatch()
	{
		if ( !CanReadJobInfo() ) return;
		GameManager.RoleplayCommand( "jobwatch" );
	}

	/// <summary>Ask the host to cancel the caller's current session alert without a job ID.</summary>
	public static void CancelOpeningWatch()
	{
		if ( !CanReadJobInfo() ) return;
		GameManager.RoleplayCommand( "unwatchjob" );
	}

	private static bool ValidOptionalId( string id )
	{
		if ( !AddonMetadata.ValidId( id ) ) return false;
		foreach ( var job in Rp.Jobs.GetAll() )
		{
			if ( id == Rp.Jobs.GetCanonicalId( job.Id ) ) return false;
		}
		return true;
	}

	private static bool ValidPage( int page ) => page is >= 1 and <= int.MaxValue / 4;
}
#endif
