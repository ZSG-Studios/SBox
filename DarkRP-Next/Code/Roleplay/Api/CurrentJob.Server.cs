using DarkRPNext;
using DarkRPNext.Api;
using Sandbox;

namespace DarkRPNext.Api
{
	public static partial class Rp
	{
		public static partial class Jobs
		{
			/// <summary>Read an approved optional job's current seat count and limit on the dedicated host game thread.
			/// Occupancy may exceed a lowered limit. Failure clears both outputs. This reserves no seat.</summary>
			public static bool TryGetOccupancy( Scene scene, string jobId, out int occupied, out int maxOccupants )
			{
				occupied = maxOccupants = 0;
				if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu
					|| scene is null || !scene.IsValid() || scene.IsDestroyed || scene.IsEditor
					|| scene != Game.ActiveScene || !AddonMetadata.ValidId( jobId ) ) return false;

				var manager = GameManager.Get( scene );
				return manager != null && manager == GameManager.Current && manager.Scene == scene
					&& manager.TryReadJobOccupancy( jobId, out occupied, out maxOccupants );
			}

			/// <summary>Read the ready session's canonical job ID on the dedicated host game thread.</summary>
			public static bool TryGetCurrent( Connection actor, out string jobId )
			{
				jobId = null;
				if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu
					|| !Game.ActiveScene.IsValid() || Game.ActiveScene.IsDestroyed || actor is null
					|| Connection.Find( actor.Id ) != actor || !Connection.All.Contains( actor ) ) return false;

				var manager = GameManager.Current;
				return manager != null && manager.Scene == Game.ActiveScene && manager.TryReadSessionJob( actor, out jobId );
			}
		}
	}
}
