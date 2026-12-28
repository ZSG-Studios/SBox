namespace DarkRPNext.Api;

public static partial class Rp
{
	/// <summary>Read public Needs settings without reading player state.</summary>
	public static class Needs
	{
		/// <summary>Return the configured low-fullness reminder threshold, or false and zero when unavailable.</summary>
		public static bool TryGetReminderThreshold( Scene scene, out int threshold )
		{
			threshold = 0;
			if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu
				|| scene is null || !scene.IsValid() || scene.IsDestroyed || scene != Game.ActiveScene )
				return false;

			var manager = GameManager.Get( scene );
			return manager is not null && manager.TryReadReminderThreshold( out threshold );
		}
	}
}
