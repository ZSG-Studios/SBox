using DarkRPNext;
using DarkRPNext.Api;

public sealed partial class GameManager
{
	internal bool TryReadJobOccupancy( string jobId, out int occupied, out int maxOccupants )
	{
		occupied = maxOccupants = 0;
		// Require an existing settings snapshot so the approval lookup cannot trigger a load.
		if ( RpConfig.Current is not { } settings || !settings.Enabled( "Characters" ) || !settings.Enabled( "Jobs" )
			|| !Rp.Server.TryGetApprovedJob( Scene, jobId, out _, out var limit ) ) return false;

		occupied = Occupancy( jobId );
		maxOccupants = limit;
		return true;
	}

	internal bool TryReadSessionJob( Connection actor, out string jobId )
	{
		jobId = null;
		var settings = RpConfig.Current;
		if ( settings is null || !settings.Enabled( "Characters" ) || !settings.Enabled( "Jobs" )
			|| !ProfileReady( actor ) ) return false;

		if ( sessions[actor.Id].CustomJob is { } custom )
		{
			if ( sessions[actor.Id].ActiveCustomJob != custom
				|| !Rp.Server.TryGetApprovedJob( Scene, custom, out _, out _ ) ) return false;
			jobId = custom;
			return true;
		}

		var builtIn = Accounts.Get( actor.Id ).Job;
		if ( !IsBuiltinJobEnabled( builtIn ) ) return false;
		jobId = Rp.Jobs.GetCanonicalId( builtIn );
		return jobId != null;
	}
}
