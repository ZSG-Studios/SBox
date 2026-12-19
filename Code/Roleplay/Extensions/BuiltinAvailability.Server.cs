#if SERVER
using Sandbox;

namespace DarkRPNext.Api;

public static partial class Rp
{
	public static partial class Jobs
	{
		/// <summary>Read current dedicated host availability on the game thread. Does not check actor admission.</summary>
		public static bool IsBuiltInAvailable( Scene scene, JobId job )
		{
			if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu
				|| !scene.IsValid() || scene.IsDestroyed || scene.IsEditor || scene != Game.ActiveScene
				|| GetCanonicalId( job ) is null ) return false;

			var settings = RpConfig.Current;
			if ( settings is null || !settings.Enabled( "Jobs" ) || !settings.Enabled( "Characters" ) ) return false;

			var manager = GameManager.Current;
			return manager != null && manager.Scene == scene && manager.IsBuiltinJobEnabled( job );
		}
	}
}
#endif
