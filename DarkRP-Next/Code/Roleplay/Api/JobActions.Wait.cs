#if !SERVER
namespace DarkRPNext.Api;

public static partial class JobActions
{
	/// <summary>Request the current job switch cooldown without applying or reserving a seat.</summary>
	public static void RequestSwitchWait() => TryRequestSwitchWait();

	/// <summary>Check the switch cooldown without applying. True means local dispatch only.</summary>
	public static bool TryRequestSwitchWait()
	{
		if ( !CanReadJobInfo() ) return false;
		GameManager.ReadJobWait();
		return true;
	}
}
#endif
