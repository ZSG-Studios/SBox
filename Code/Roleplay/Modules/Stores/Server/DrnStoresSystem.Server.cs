namespace DarkRPNext;

/// <summary>Routes host frames to the active GameManager's store service (sites, clerks, handover).</summary>
internal sealed partial class DrnStoresSystem : GameObjectSystem<DrnStoresSystem>
{
	public DrnStoresSystem( Scene scene ) : base( scene )
	{
		if ( Application.IsDedicatedServer ) Listen( Stage.StartUpdate, 3, Advance, "Stores" );
	}

	private void Advance()
	{
		try { if ( GameManager.Current is { } manager && manager.Scene == Scene ) manager.AdvanceStores(); }
		catch ( Exception e ) { Log.Warning( $"Stores update skipped: {e.Message}" ); }
	}
}
