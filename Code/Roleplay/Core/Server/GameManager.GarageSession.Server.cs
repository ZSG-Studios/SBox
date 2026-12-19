#if SERVER
public sealed partial class GameManager
{
	private sealed partial class Session
	{
		// Bound duplicate detection to recent correlated requests, never cache readiness.
		internal readonly Queue<Guid> RecentGarageRequests = new();
	}
}
#endif
