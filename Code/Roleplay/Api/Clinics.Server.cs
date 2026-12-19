namespace DarkRPNext.Api;

public static partial class Rp
{
	/// <summary>Read the public clinic location for the current map without examining a player.</summary>
	public static class Clinics
	{
		/// <summary>Read the primary clinic. Unavailable locations clear all outputs.</summary>
		public static bool TryGet( Scene scene, bool french, out string label, out Vector3 position, out int radius )
		{
			label = null;
			position = default;
			radius = 0;
			var manager = CurrentManager( scene );
			if ( manager is null || !manager.TryReadClinic( french, out var name, out var center, out var range ) )
				return false;

			label = name;
			position = center;
			radius = range;
			return true;
		}

		/// <summary>Read the closest public location to a world position. Ties favor the primary clinic.</summary>
		public static bool TryGetNearest( Scene scene, Vector3 origin, bool french, out string label, out Vector3 position, out int radius )
		{
			label = null;
			position = default;
			radius = 0;
			var manager = CurrentManager( scene );
			return manager is not null && manager.TryReadNearestClinic( origin, french, out label, out position, out radius );
		}

		/// <summary>Read optional directions for the primary clinic. Unavailable directions return false and null.</summary>
		public static bool TryGetDirections( Scene scene, bool french, out string directions )
		{
			directions = null;
			var manager = CurrentManager( scene );
			return manager is not null && manager.TryReadClinicDirections( french, out directions );
		}

		/// <summary>Read only the nearest site's directions. Missing directions return false and null.</summary>
		public static bool TryGetNearestDirections( Scene scene, Vector3 origin, bool french, out string directions )
		{
			directions = null;
			var manager = CurrentManager( scene );
			return manager is not null && manager.TryReadNearestClinicDirections( origin, french, out directions );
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
