#if !SERVER
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>Asks the server on arrival which menu systems it switched off, so the answer is there before the M menu opens.</summary>
internal sealed class DrnMenuSystemsAsk : GameObjectSystem
{
	// The server answers a caller at most once a second.
	private const float RetrySeconds = 2f;
	private RealTimeSince asked = RetrySeconds;

	public DrnMenuSystemsAsk( Scene scene ) : base( scene )
	{
		if ( Application.IsDedicatedServer || !scene.IsValid() || scene.IsEditor ) return;
		Listen( Stage.FinishUpdate, 22, Ask, "DarkRP Next menu systems" );
	}

	private void Ask()
	{
		if ( GameManager.MenuSystemsOff >= 0 || asked < RetrySeconds || Game.IsOnMenu || !Networking.IsActive ||
			!ReferenceEquals( Scene, Game.ActiveScene ) || GameManager.Current is null || Connection.Local is null ) return;
		asked = 0;
		GameManager.RequestMenuSystems();
	}
}
#endif
