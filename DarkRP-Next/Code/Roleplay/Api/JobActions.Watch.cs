#if !SERVER
namespace DarkRPNext.Api;

public static partial class JobActions
{
	/// <summary>Ask for the host's alert options without replacing an existing watch.</summary>
	public static bool TryRequestWatchOptions( string id, bool french )
	{
		if ( !ValidOptionalId( id ) || !CanReadJobInfo() ) return false;
		GameManager.RequestJobWatch( "options", id, french );
		return true;
	}

	/// <summary>Request a one-time alert using the host's default duration. Only an accepted
	/// request replaces the current optional-job alert. No seat is reserved.</summary>
	public static bool TryWatchOpening( string id, bool french )
	{
		if ( !ValidOptionalId( id ) || !CanReadJobInfo() ) return false;
		GameManager.RequestJobWatch( "start", id, french );
		return true;
	}

	/// <summary>Check the caller's current optional-job alert without changing it.</summary>
	public static void RequestOpeningWatch( bool french ) =>
		TryRequestOpeningWatch( french );

	/// <summary>Check the current watch without starting one. True means local dispatch only.</summary>
	public static bool TryRequestOpeningWatch( bool french )
	{
		if ( !CanReadJobInfo() ) return false;
		GameManager.RequestJobWatch( "status", "", french );
		return true;
	}

	/// <summary>Request cancellation of the caller's current optional-job alert, regardless of selection.</summary>
	public static void CancelOpeningWatch( bool french ) =>
		TryCancelOpeningWatch( french );

	/// <summary>Ask to stop the current watch. True means local dispatch only.</summary>
	public static bool TryCancelOpeningWatch( bool french )
	{
		if ( !CanReadJobInfo() ) return false;
		GameManager.RequestJobWatch( "stop", "", french );
		return true;
	}
}
#endif
