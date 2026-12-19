namespace DarkRPNext;

/// <summary>Routes host frames to the active GameManager's businesses: invites, duty upkeep, staffing changes, pushes and pay.</summary>
internal sealed class DrnBusinessSystem : GameObjectSystem<DrnBusinessSystem>
{
	public DrnBusinessSystem( Scene scene ) : base( scene )
	{
		if ( Application.IsDedicatedServer ) Listen( Stage.StartUpdate, 3, Advance, "Businesses" );
	}

	private void Advance()
	{
		try
		{
			if ( GameManager.Current is { } manager && manager.Scene == Scene ) manager.AdvanceBusinesses();
		}
		catch ( Exception e ) { Log.Warning( $"Business update skipped: {e.Message}" ); }
	}

	public override void Dispose()
	{
		if ( GameManager.Current is { } manager && manager.Scene == Scene ) manager.ReleaseBusinessHooks();
		base.Dispose();
	}
}
