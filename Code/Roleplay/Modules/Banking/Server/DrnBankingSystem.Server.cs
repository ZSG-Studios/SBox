namespace DarkRPNext;

/// <summary>Routes host death and frame events to the active GameManager's banking service.</summary>
internal sealed class DrnBankingSystem : GameObjectSystem<DrnBankingSystem>, Global.IPlayerEvents
{
	public DrnBankingSystem( Scene scene ) : base( scene )
	{
		if ( Application.IsDedicatedServer ) Listen( Stage.StartUpdate, 2, Advance, "Banking" );
	}

	private GameManager Manager() => GameManager.Current is { } manager && manager.Scene == Scene ? manager : null;

	private void Advance()
	{
		try { Manager()?.AdvanceBanking(); }
		catch ( Exception e ) { Log.Warning( $"Banking update skipped: {e.Message}" ); }
	}

	void Global.IPlayerEvents.OnPlayerDied( Player player, PlayerDiedParams args )
	{
		try { Manager()?.BankingDied( player ); }
		catch ( Exception e ) { Log.Warning( $"Cash drop on death failed: {e.Message}" ); }
	}
}
