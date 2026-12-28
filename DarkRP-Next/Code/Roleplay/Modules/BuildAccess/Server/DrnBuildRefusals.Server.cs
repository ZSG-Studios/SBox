namespace DarkRPNext;

public static partial class DrnBuildRefusals
{
	static partial void LogRefusal( Connection actor, DrnBuildRefusal reason );
	// One message per player per window. A refused action can be refused by several layers, and a held
	// trigger repeats it; the first (most specific) reason wins and the rest are dropped.
	internal const double Window = 0.75;
	private static readonly Dictionary<Guid, double> sent = new();

	/// <summary>
	/// Host: tell <paramref name="actor"/> why their building action was refused. <paramref name="actor"/> must be
	/// the validated actor of that action (RPC caller or owner), never a client-supplied name. None is ignored.
	/// </summary>
	internal static void Send( Connection actor, DrnBuildRefusal reason )
	{
		if ( !Networking.IsHost || actor is null || !Known( reason ) || actor.Id == Guid.Empty ) return;
		if ( !Admit( actor.Id, RealTime.NowDouble ) ) return;
		LogRefusal( actor, reason );
		using ( Rpc.FilterInclude( actor ) )
		{
			RpcRefused( (int)reason );
		}
	}

	/// <summary>Throttle decision, separate so it can be tested without networking.</summary>
	internal static bool Admit( Guid actor, double now )
	{
		if ( sent.TryGetValue( actor, out var at ) && now - at >= 0 && now - at < Window ) return false;
		if ( sent.Count > 256 )
		{
			foreach ( var stale in sent.Where( x => now - x.Value >= Window ).Select( x => x.Key ).ToList() )
				sent.Remove( stale );
		}
		sent[actor] = now;
		return true;
	}
}
