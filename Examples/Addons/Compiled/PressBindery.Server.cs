#if SERVER
using System;
using Sandbox;

namespace CityExamples;

/// <summary>Use PRESS_BINDERY_MANUAL in both standalone examples. Keep the returned handle on the scene owner.</summary>
internal sealed class PressBindery : IDisposable
{
	private readonly PressJobs jobs = new();
	private IDisposable business;

	private PressBindery() { }

	private static bool IsCurrentHost( Scene scene ) =>
		Application.IsDedicatedServer && Networking.IsHost && !Game.IsOnMenu
		&& scene is not null && scene.IsValid() && !scene.IsDestroyed && !scene.IsEditor && scene == Game.ActiveScene;

	internal static bool TryLoad( Scene scene, out IDisposable registration, out string error )
	{
		registration = null;
		error = "An active dedicated host scene is required.";
		if ( !IsCurrentHost( scene ) ) return false;

		var pair = new PressBindery();
		try
		{
			if ( !pair.jobs.TryLoad( scene, out error ) ||
				!BinderyBusiness.TryRegister( out pair.business, out error ) ) return false;

			// Resource discovery can outlive the scene that installed the veto.
			if ( !IsCurrentHost( scene ) )
			{
				error = "The dedicated scene changed during registration.";
				return false;
			}

			registration = pair;
			return true;
		}
		finally
		{
			if ( registration is null ) pair.Dispose();
		}
	}

	public void Dispose()
	{
		try
		{
			business?.Dispose();
			business = null;
		}
		finally
		{
			jobs.Dispose();
		}
	}
}
#endif
