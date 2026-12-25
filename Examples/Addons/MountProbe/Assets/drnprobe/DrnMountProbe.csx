using Sandbox;

// H2-21 probe: if the engine compiled and loaded this public script, a game scene gets one marker object.
public sealed class DrnMountProbe : GameObjectSystem
{
	private bool marked;

	public DrnMountProbe( Scene scene ) : base( scene )
	{
		if ( scene == null || scene.IsEditor ) return;
		Listen( GameObjectSystem.Stage.StartUpdate, 0, Mark, "DarkRP Next mount probe" );
	}

	private void Mark()
	{
		if ( marked ) return;
		marked = true;
		new GameObject( true, "drn-mount-probe-csx" );
	}
}
