using DarkRPNext;
using DarkRPNext.Api;

public sealed partial class GameManager
{
	private readonly BuiltinJobConfig builtinJobs = new();
	private bool builtinJobsAttempted;
	private bool builtinJobsReady;

	internal bool IsBuiltinJobEnabled( JobId job )
	{
		if ( !Application.IsDedicatedServer || !Networking.IsHost ) return false;
		if ( job == JobId.Citizen ) return true;
		if ( job != JobId.Courier ) return false;
		if ( !builtinJobsAttempted ) LoadBuiltinJobs();
		return builtinJobsReady && builtinJobs.Current.CourierEnabled;
	}

	private bool LoadBuiltinJobs()
	{
		builtinJobsAttempted = true;
		if ( !builtinJobs.TryReload( out var error ) )
		{
			Log.Warning( error );
			return false;
		}
		builtinJobsReady = true;
		return true;
	}
}
