namespace DarkRPNext.Api;

public static partial class Rp
{
	public static partial class Server
	{
		/// <summary>Check a single explicit staff capability for the currently connected actor.
		/// Recheck immediately before use and again after any asynchronous work.</summary>
		public static bool HasStaffCapability( Connection actor, string capability )
		{
			if ( !Application.IsDedicatedServer || !Networking.IsHost || !Game.ActiveScene.IsValid() ) return false;
			return StaffAccess.Get( Game.ActiveScene )?.Has( actor, capability ) == true;
		}
	}
}
