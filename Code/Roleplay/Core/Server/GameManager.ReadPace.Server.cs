using DarkRPNext;

/// <summary>
/// A looser pace for read-only lookups (PauseReports ruling "Read-only report lookups"): reads that change nothing, such as
/// the reports list, one report's details or a roster refresh, get their own budget instead of sharing Session.NextRequest
/// with actions. Each connection may make up to <see cref="ReadBurst"/> reads at once, refilled at one read per
/// <see cref="ReadRefillSeconds"/>. Actions keep their 0.25 s pace.
/// </summary>
public sealed partial class GameManager
{
	internal const int ReadBurst = 6;
	internal const double ReadRefillSeconds = 0.1;

	partial void LogRateLimit( Connection actor );
	private readonly Dictionary<Guid, (double Tokens, double At)> readBudgets = new();

	/// <summary>True when <paramref name="actor"/> may make one more read now (and spends it). False: busy, retry shortly.</summary>
	internal bool TakeReadBudget( Connection actor )
	{
		if ( actor is null || actor.Id == Guid.Empty ) return false;
		var now = Time.NowDouble;
		if ( !double.IsFinite( now ) ) return false;
		var (tokens, at) = readBudgets.TryGetValue( actor.Id, out var budget ) ? budget : (ReadBurst, now);
		if ( now < at ) at = now; // clock reset
		tokens = Math.Min( ReadBurst, tokens + (now - at) / ReadRefillSeconds );
		if ( tokens < 1 )
		{
			readBudgets[actor.Id] = (tokens, now);
			LogRateLimit( actor );
			return false;
		}
		readBudgets[actor.Id] = (tokens - 1, now);
		if ( readBudgets.Count > 512 )
			foreach ( var id in readBudgets.Keys.Where( id => Connection.Find( id ) is null ).ToArray() ) readBudgets.Remove( id );
		return true;
	}
}
