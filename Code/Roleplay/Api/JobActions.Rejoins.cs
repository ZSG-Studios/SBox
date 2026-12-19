#if !SERVER
namespace DarkRPNext.Api;

public static partial class JobActions
{
	/// <summary>Ask privately for the caller's return delay for one exact canonical role.
	/// True indicates local dispatch only. No role is selected or reserved.</summary>
	public static bool TryRequestMyJobRejoin( string jobId, bool french )
	{
		if ( !AddonMetadata.ValidId( jobId ) || !CanReadJobInfo() ) return false;
		GameManager.ReadMyJobRejoin( jobId, french );
		return true;
	}

	/// <summary>Read the first page of the caller's job return delays.</summary>
	public static bool TryRequestMyJobRejoins( bool french ) => TryRequestMyJobRejoins( 1, french );

	/// <summary>Ask privately for up to four delays on the chosen page.
	/// True indicates local dispatch only. No role is selected or reserved.</summary>
	public static bool TryRequestMyJobRejoins( int page, bool french )
	{
		if ( page is < 1 or > 9999 || !CanReadJobInfo() ) return false;
		GameManager.ReadMyJobRejoins( page, french );
		return true;
	}
}
#endif
