namespace DarkRPNext.Api;

public static partial class Rp
{
	/// <summary>Read-only server checks for compiled integrations. No staff override is implied.</summary>
	public static class Property
	{
		/// <summary>Check the current owner or an explicit use grant on this exact marker.</summary>
		public static bool CanUse( Connection actor, GameObject door ) => Can( actor, door, PropertyAction.Use );

		/// <summary>Check the current owner or an explicit lock grant independently of use rights.</summary>
		public static bool CanLock( Connection actor, GameObject door ) => Can( actor, door, PropertyAction.Lock );

		private static bool Can( Connection actor, GameObject door, PropertyAction action )
		{
			if ( !Application.IsDedicatedServer || !Networking.IsHost || actor is null
				|| !door.IsValid() || door.Scene != Game.ActiveScene || !Connection.All.Contains( actor )
				|| !RpConfig.EnsureLoaded() || !RpConfig.Current.Enabled( "Characters" ) ) return false;

			var lookup = PropertyTitleLookup.Get( door.Scene );
			if ( lookup is null || lookup.Lookup( door, out var observation ) != PropertyLookupStatus.Found )
				return false;

			var allowed = lookup.Check( actor, door, observation, action ) is PropertyDecision.Owner or PropertyDecision.CoOwner;
			bool use = allowed, secure = allowed;
			GameManager.Current?.RoomDoorRights( actor, observation.Door.Group.GroupId, observation.Door.DoorKey, ref use, ref secure );
			return action == PropertyAction.Lock ? secure : use;
		}

		[ConCmd( "rp_property_recover", ConVarFlags.Server | ConVarFlags.Admin, Help = "Retry reading property title history after a storage failure." )]
		internal static void Recover( Connection caller )
		{
			if ( !Application.IsDedicatedServer || caller?.IsHost != true || !Game.ActiveScene.IsValid() ) return;
			if ( PropertyTitleLookup.Get( Game.ActiveScene )?.TryRecover() == true )
				Log.Info( "Property title history recovered." );
			else
				Log.Warning( "Property titles unavailable. Check the server log and storage before retrying." );
		}
	}
}
