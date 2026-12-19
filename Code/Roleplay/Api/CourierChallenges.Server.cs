namespace DarkRPNext.Api;

public static partial class Rp
{
	/// <summary>Public challenge rules for the current dedicated gameplay scene.</summary>
	public static class CourierChallenges
	{
		/// <summary>Read the delivery target, time limit and minimum start interval.
		/// Returns false and zeroes when unavailable. No player progress or personal wait is queried.</summary>
		public static bool TryGetRules( Scene scene, out int target, out int durationSeconds, out int minimumSecondsBetweenStarts )
		{
			target = durationSeconds = minimumSecondsBetweenStarts = 0;
			if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu
				|| scene is null || !scene.IsValid() || scene.IsDestroyed || scene != Game.ActiveScene )
				return false;

			var manager = GameManager.Get( scene );
			if ( manager is null || !manager.TryReadChallengeRules( out var count, out var duration, out var interval ) )
				return false;

			target = count;
			durationSeconds = duration;
			minimumSecondsBetweenStarts = interval;
			return true;
		}
	}
}
