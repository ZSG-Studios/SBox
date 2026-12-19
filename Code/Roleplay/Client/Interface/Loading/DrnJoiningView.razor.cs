namespace DarkRPNext.Client;

public partial class DrnJoiningView
{
	// Sandbox.Razor does not keep #if blocks inside @code, so client-only calls live here.
	// DrnJoinPresentation exists only in the client build.
	private static void MarkCancelled()
	{
#if !SERVER
		DrnJoinPresentation.Cancelled = true;
#endif
	}
}
