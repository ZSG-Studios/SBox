#if !SERVER
namespace DarkRPNext.Api;

/// <summary>Explicit local activity requests. The host decides eligibility and reports the result.</summary>
public static class ActivityActions
{
	/// <summary>Ask for the current reminder status without checking in.</summary>
	public static void RequestReminderStatus() => GameManager.RoleplayCommand( "activitystatus" );

	/// <summary>Explicitly check in to acknowledge activity.</summary>
	public static void RequestCheck() => GameManager.RoleplayCommand( "activity" );

	/// <summary>Ask the host to begin resting.</summary>
	public static void RequestRest() => GameManager.RoleplayCommand( "rest" );

	/// <summary>Ask the host to stop resting.</summary>
	public static void RequestStopRest() => GameManager.RoleplayCommand( "stoprest" );

	/// <summary>Request the current rest status once.</summary>
	public static void RequestRestStatus() => GameManager.RoleplayCommand( "reststatus" );

	/// <summary>Request a private report on the optional pause in fullness drain without starting rest.</summary>
	public static void RequestRestBenefitStatus() => GameManager.RoleplayCommand( "restbenefit" );
}
#endif
