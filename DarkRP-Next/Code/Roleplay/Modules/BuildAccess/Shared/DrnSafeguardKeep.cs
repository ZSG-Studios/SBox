namespace DarkRPNext;

/// <summary>
/// Safeguard makes its ledger (host) and ghost view (every peer) once per scene, so a whole-map cleanup would end prop
/// protection until the map reloads. Cleanup skips hidden objects, on the host and on clients.
/// </summary>
internal sealed class DrnSafeguardKeep : GameObjectSystem<DrnSafeguardKeep>
{
	private static readonly string[] Names = ["Safeguard", "Safeguard Ghost View"];
	private RealTimeSince sinceLook = 1000;

	public DrnSafeguardKeep( Scene scene ) : base( scene )
	{
		if ( !scene.IsEditor ) Listen( Stage.FinishUpdate, 30, Mark, "Keep Safeguard through cleanup" );
	}

	private void Mark()
	{
		if ( sinceLook < 1 ) return;
		sinceLook = 0;
		foreach ( var name in Names )
			foreach ( var go in Scene.Directory.FindByName( name ) )
				if ( go.IsValid() && go.Parent == Scene ) go.Flags |= GameObjectFlags.Hidden;
	}
}
