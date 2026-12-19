using DarkRPNext;

// Editor dev session tick for city government (GameManager.Government.Dev.cs): releases the local player when the dev
// custody time is up. Never compiled with SERVER and inert unless DrnDevSession.Active.
#if !SERVER
internal sealed class DrnDevGovernmentSystem : GameObjectSystem
{
	public DrnDevGovernmentSystem( Scene scene ) : base( scene ) => Listen( Stage.StartUpdate, 0, Tick, "Dev government" );

	private void Tick()
	{
		if ( Scene.IsEditor || !DrnDevSession.Active ) return;
		GameManager.Current?.DevGovernmentTick();
	}
}
#endif
