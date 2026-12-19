using Sandbox;

namespace DarkRPNext;

/// <summary>
/// H1-09: before the scene loads on a dedicated host, and so before any module or journal reads or writes data, check the
/// save-format stamp and take the one pre-upgrade backup (<see cref="DataFormatGuard"/>). When the guard refuses (newer data
/// than this build, a damaged stamp, or a failed backup) the server logs why, blocks every journal and revision write through
/// <see cref="DrnWriterLock"/>, and closes, so nothing is migrated without a way back.
/// </summary>
internal sealed class DataFormatStartup : GameObjectSystem<DataFormatStartup>, ISceneStartup
{
	private static bool checkedOnce;

	public DataFormatStartup( Scene scene ) : base( scene ) { }

	void ISceneStartup.OnHostPreInitialize( SceneFile scene )
	{
		if ( !Application.IsDedicatedServer || checkedOnce ) return;
		checkedOnce = true;
		bool ok;
		try { ok = DataFormatGuard.EnsureCurrent( message => Log.Info( message ), message => Log.Error( message ) ); }
		catch ( Exception e )
		{
			Log.Error( $"Save format check failed: {e.Message}. Not starting." );
			ok = false;
		}
		if ( ok ) return;
		DrnWriterLock.Block( "The saved data could not be checked or backed up before this build used it. See the server log." );
		Game.Close();
	}
}
