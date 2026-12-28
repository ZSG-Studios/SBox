namespace DarkRPNext.Api;

public static partial class Rp
{
	/// <summary>
	/// City government for compiled server modules and addons: permits, the current emergency and custody. Host only;
	/// elsewhere every read answers "no" (false, None, 0). Read-only: granting, declaring and arresting stay with the
	/// host's checked requests (Modules/Law/Server/GameManager.Government.Server.cs).
	/// </summary>
	public static class Government
	{
		/// <summary>
		/// True when <paramref name="player"/> holds the permit <paramref name="permitId"/> now (for example "gun" for the
		/// gun store's licence check). Permit ids come from <c>darkrp/government.json</c>.
		/// </summary>
		public static bool HasPermit( Connection player, string permitId ) =>
			player is not null && !string.IsNullOrEmpty( permitId ) && Manager( Game.ActiveScene ) is { } m
			&& m.HasPermit( player.SteamId.Value, permitId );

		/// <summary>The emergency in force now, or None.</summary>
		public static DrnEmergencyKind Emergency( Scene scene ) => Manager( scene )?.EmergencyNow ?? DrnEmergencyKind.None;

		/// <summary>Seconds <paramref name="account"/> (SteamID64) has left in custody, 0 when free.</summary>
		public static int CustodySecondsLeft( Scene scene, long account ) => Manager( scene )?.CustodySecondsLeft( account ) ?? 0;

		/// <summary>True when <paramref name="player"/> is on duty in a police business.</summary>
		public static bool IsPoliceOnDuty( Connection player ) => player is not null && Manager( Game.ActiveScene )?.IsPoliceOnDuty( player ) == true;

		/// <summary>True when <paramref name="account"/> (SteamID64) has an active warrant.</summary>
		public static bool IsWanted( Scene scene, long account ) => Manager( scene )?.IsWanted( account ) == true;

		/// <summary>
		/// A lockdown is in force and the server owner turned on <c>LockdownLocksCityDoors</c>: city-owned doors should stay
		/// locked to everyone but police on duty and the Mayor. Downtown and Property enforce it.
		/// </summary>
		public static bool LockdownLocksCityDoors( Scene scene ) => Manager( scene )?.LockdownLocksCityDoors == true;

		/// <summary>
		/// A lockdown is in force and the server owner turned on <c>LockdownBlocksSpawning</c>: prop and entity spawning
		/// should be refused for everyone but police on duty and the Mayor. Protection enforces it.
		/// </summary>
		public static bool LockdownBlocksSpawning( Scene scene ) => Manager( scene )?.LockdownBlocksSpawning == true;

		private static GameManager Manager( Scene scene )
		{
			if ( !Application.IsDedicatedServer || !Networking.IsHost || Game.IsOnMenu
				|| scene is null || !scene.IsValid() || scene.IsDestroyed || scene != Game.ActiveScene )
				return null;
			return GameManager.Get( scene );
		}
	}
}
