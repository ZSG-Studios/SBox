using System;
using DarkRPNext.Api;
using Sandbox;

namespace CityExamples;

/// <summary>One private directory per scene. Coalesce notifications without storing player data.</summary>
internal sealed class DirectoryRefresh : IDisposable
{
	private IDisposable subscription;
	private bool pending;

	internal bool TryAttach( Scene scene )
	{
		if ( subscription != null ) return false;
		return Rp.Server.TryObserveJobChanges( scene, "directory.job_refresh", 10,
			_ => pending = true, out subscription );
	}

	/// <summary>The owner must recheck access and read current jobs before rendering.</summary>
	internal bool TakeRefresh()
	{
		var refresh = pending;
		pending = false;
		return refresh;
	}

	public void Dispose()
	{
		subscription?.Dispose();
		subscription = null;
		pending = false;
	}
}
