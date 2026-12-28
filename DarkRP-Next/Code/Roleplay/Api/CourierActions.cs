#if !SERVER
namespace DarkRPNext.Api;

/// <summary>Client requests for the local player. Check the host reply for the outcome.</summary>
public static partial class CourierActions
{
	/// <summary>Read the local route's current world position. Hide the indicator when unavailable.</summary>
	public static bool TryGetDestination( out Vector3 destination ) =>
		GameManager.TryGetCourierDestination( out destination );

	/// <summary>Request a route at the current aim point.</summary>
	public static void RequestStart() => GameManager.RoleplayCommand( "start" );

	/// <summary>Ask the host to check delivery at the current aim point.</summary>
	public static void RequestDelivery() => GameManager.RoleplayCommand( "deliver" );

	/// <summary>Request cancellation of the current route.</summary>
	public static void RequestCancel() => GameManager.RoleplayCommand( "cancel" );

	/// <summary>Request a private status reply without changing the route.</summary>
	public static void RequestStatus() => GameManager.RoleplayCommand( "status" );

	/// <summary>Ask for an opening alert without reserving a seat or applying for Courier.</summary>
	public static void RequestOpeningAlert( bool french = false ) =>
		GameManager.RoleplayCommand( french ? "courierwatch fr" : "courierwatch" );

	/// <summary>Read the caller's opening alert status without changing it.</summary>
	public static void RequestOpeningAlertStatus( bool french = false ) =>
		GameManager.RoleplayCommand( french ? "courierwatchstatus fr" : "courierwatchstatus" );

	/// <summary>Cancel only the caller's Courier opening alert.</summary>
	public static void CancelOpeningAlert( bool french = false ) =>
		GameManager.RoleplayCommand( french ? "courierunwatch fr" : "courierunwatch" );

	/// <summary>Read the configured distance ranges without joining a run.</summary>
	public static void RequestRunRules( bool french ) =>
		GameManager.RoleplayCommand( french ? "runrules fr" : "runrules" );

	/// <summary>Ask for the caller's personal distance run record without starting a run.</summary>
	public static void RequestRunBest( bool french ) =>
		GameManager.RoleplayCommand( french ? "runbest fr" : "runbest" );

	/// <summary>Request a distance run without picking up a parcel or starting a timed challenge.</summary>
	public static void StartRun( bool french ) =>
		GameManager.RoleplayCommand( french ? "runstart fr" : "runstart" );

	/// <summary>Request the caller's distance run progress.</summary>
	public static void RequestRunStatus( bool french ) =>
		GameManager.RoleplayCommand( french ? "runstatus fr" : "runstatus" );

	/// <summary>Ask the host to cancel only the distance run.</summary>
	public static void CancelRun( bool french ) =>
		GameManager.RoleplayCommand( french ? "runcancel fr" : "runcancel" );

	/// <summary>Request public challenge rules without selecting a role or starting a challenge.</summary>
	public static void RequestChallengeRules( bool french = false ) =>
		GameManager.RoleplayCommand( french ? "challengerules fr" : "challengerules" );

	/// <summary>Ask for challenge progress without starting a challenge or a route.</summary>
	public static void RequestChallengeStatus( bool french = false ) =>
		GameManager.RoleplayCommand( french ? "challenge fr" : "challenge" );

	/// <summary>Request a timed challenge before pickup. This does not request a route.</summary>
	public static void RequestChallengeStart( bool french = false ) =>
		GameManager.RoleplayCommand( french ? "challengestart fr" : "challengestart" );

	/// <summary>Request cancellation of the challenge only. The current delivery stays separate.</summary>
	public static void RequestChallengeCancel( bool french = false ) =>
		GameManager.RoleplayCommand( french ? "challengecancel fr" : "challengecancel" );

	/// <summary>Request the local player's private shift summary for this session.</summary>
	public static void RequestShiftSummary() => GameManager.RoleplayCommand( "shift" );
}
#endif
