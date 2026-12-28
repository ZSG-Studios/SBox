using System;
using DarkRPNext;
using DarkRPNext.Api;
using Sandbox;

namespace CityExamples;

/// <summary>Keep one registration for the scene. The operator owns approval and capacity.</summary>
public sealed class PressJobs : IDisposable
{
	private const string JobId = "press.proofreader";
	private IDisposable metadata;
	private IDisposable rule;

	private static bool Closed( JobAdmission request ) =>
		request.JobId == JobId && FileSystem.Data.FileExists( "darkrp/press-closed.txt" );

	/// <summary>Stage the role and install its veto. A failed attempt leaves no new registrations.</summary>
	public bool TryLoad( Scene scene, out string error )
	{
		if ( metadata != null )
		{
			error = "Press jobs already loaded.";
			return false;
		}

		if ( !Rp.Server.TryRegisterJob( new AddonJob( JobId, "Proofreader" ), out metadata, out error ) )
			return false;

		try
		{
			if ( Rp.Server.TryRegisterJobRule( scene, "press.maintenance", 10, Closed, out rule ) )
				return true;
			error = "Could not register the press maintenance rule.";
			return false;
		}
		finally
		{
			if ( rule is null ) Dispose();
		}
	}

	/// <summary>Call after retiring approval or during scene teardown.</summary>
	public void Dispose()
	{
		metadata?.Dispose();
		metadata = null;
		rule?.Dispose();
		rule = null;
	}
}

#if !PRESS_BINDERY_MANUAL
/// <summary>Compile this file in the parent game. The host refreshes after all scene registrations.</summary>
internal sealed class PressJobsStartup : GameObjectSystem<PressJobsStartup>, ISceneStartup
{
	private readonly PressJobs jobs = new();
	private bool loaded;

	public PressJobsStartup( Scene scene ) : base( scene ) { }

	void ISceneStartup.OnHostInitialize()
	{
		if ( loaded || !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu
			|| !Scene.IsValid() || Scene.IsEditor || Scene.IsDestroyed || Scene != Game.ActiveScene ) return;

		loaded = jobs.TryLoad( Scene, out var error );
		if ( !loaded )
		{
			Log.Warning( $"Press jobs inactive. Keep press.proofreader unapproved. {error}" );
			return;
		}

		Log.Info( "Proofreader and press maintenance rule registered. Run rp_jobs_refresh after approval." );
	}

	public override void Dispose()
	{
		jobs.Dispose();
		loaded = false;
		base.Dispose();
	}
}
#endif
