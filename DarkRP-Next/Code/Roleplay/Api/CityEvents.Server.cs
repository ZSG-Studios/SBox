namespace DarkRPNext.Api;

/// <summary>Public city event text and time left at the moment of the read.</summary>
public sealed record CityEventInfo( string Message, int RemainingSeconds );

public static partial class Rp
{
	/// <summary>Current event details for compiled server addons.</summary>
	public static class CityEvents
	{
		/// <summary>Read the active scene's event. Returns false and null when unavailable.</summary>
		public static bool TryGet( Scene scene, bool french, out CityEventInfo info )
		{
			info = null;
			var manager = CurrentManager( scene );
			if ( manager is null || !manager.TryReadCityEvent( french, out var message, out var seconds ) )
				return false;

			info = new CityEventInfo( message, seconds );
			return true;
		}

		/// <summary>Read the current public meeting place. Missing venues return false and null.</summary>
		public static bool TryGetVenue( Scene scene, bool french, out string venue )
		{
			venue = null;
			var manager = CurrentManager( scene );
			return manager is not null && manager.TryReadEventVenue( french, out venue );
		}

		/// <summary>Whether the current event accepts volunteers. Reveals no individual eligibility or consent.</summary>
		public static bool IsVolunteerDrawOpen( Scene scene ) =>
			CurrentManager( scene )?.IsVolunteerDrawOpen() == true;

		/// <summary>Read the configured minimum for an open draw. Returns false and zero when unavailable.</summary>
		public static bool TryGetVolunteerMinimum( Scene scene, out int minimum )
		{
			minimum = 0;
			var manager = CurrentManager( scene );
			return manager is not null && manager.TryReadVolunteerMinimum( out minimum );
		}

		/// <summary>Read seconds left for new signups. True with zero means closed. False means unavailable.</summary>
		public static bool TryGetSignupRemaining( Scene scene, out int seconds )
		{
			seconds = 0;
			var manager = CurrentManager( scene );
			return manager is not null && manager.TryReadSignupRemaining( out seconds );
		}

		private static GameManager CurrentManager( Scene scene )
		{
			if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu
				|| scene is null || !scene.IsValid() || scene.IsDestroyed || scene != Game.ActiveScene )
				return null;

			return GameManager.Get( scene );
		}
	}
}
