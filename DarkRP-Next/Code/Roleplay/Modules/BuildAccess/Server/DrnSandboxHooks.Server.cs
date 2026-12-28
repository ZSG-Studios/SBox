namespace DarkRPNext;

internal static partial class DrnSandboxHooks
{
	private static RealTimeSince sinceFailure = 60;

	private static void Failed( Exception e )
	{
		if ( sinceFailure < 5 ) return;
		sinceFailure = 0;
		Log.Warning( e, "Protection: a Sandbox check failed and was refused." );
	}

	/// <summary>
	/// What each Sandbox method that asks <c>HasAccess</c> is about to do. ServerTests/SandboxHooks compares this with
	/// Sandbox's code, so a renamed, new or moved caller fails there. Any other name is our own code or one of Buildkit's
	/// tools, which ask in general: an ordinary edit.
	/// </summary>
	internal static string ActionOf( string asking ) => asking switch
	{
		"CanTarget" or "CanEditComponent" or "ApplyPose" or "ExtinguishInspectedObject" => "edit",
		"DeleteInspectedObject" or "BreakInspectedProp" or "IgniteInspectedObject" => "remove",
		"SetAxisLocks" => "axis",
		"SetCollisions" => "collisions",
		"ChangeMaterialOverride" or "ChangeWholeMaterialOverride" or "ChangeMaterialGroup" or "ChangeBodyGroup" => "material",
		"SetPropBreakable" => "breakable",
		"CreateLinkRpc" or "SetConnectionRpc" => "wire",
		"ClearPort" or "UnlinkOnHost" or "FindEditableWire" => "unwire",
		// A signal running along a wire that is there already.
		"CanDrive" => "signal",
		_ => null
	};

	private static bool? Decide( GameObject target, Connection caller, string asking )
	{
		// Before the scene's guards exist nobody but the host changes anything.
		if ( !target.IsValid() || caller is null || DrnPropGrants.Get( target.Scene ) is not { } grants ) return false;
		switch ( ActionOf( asking ) )
		{
			case "remove":
				return grants.Removes( target, caller );
			case "axis":
			case "collisions":
				return DrnSafeguardBridge.Answer( target, caller, ActionOf( asking ) );
			case "material":
				return Restyle( grants, target, caller, "material" );
			case "breakable":
				return Restyle( grants, target, caller, "breakable" );
			case "wire":
				return DrnWiringGuard.Refuses( caller, target, asking == "CreateLinkRpc" ) ? false : grants.Edit( target, caller );
			case "unwire":
				return DrnWiringGuard.Refuses( caller, target, false ) ? false : grants.Edit( target, caller );
			default:
				if ( asking == "CanTarget" ) grants.Aimed( caller, target );
				return grants.Edit( target, caller );
		}
	}

	// Map pieces nobody owns pass Sandbox's rule, so the map is asked about first. Staff changes to city objects are logged.
	private static bool? Restyle( DrnPropGrants grants, GameObject target, Connection caller, string what )
	{
		if ( !DrnSafeguardBridge.MayRestyle( target, caller ) ) return false;
		DrnCityChanges.Watch( caller, target, what );
		return grants.Edit( target, caller );
	}

	private static bool Spawner( string type, string path, Connection caller )
	{
		var allowed = type switch
		{
			// Whoever has Blueprint out; DrnBuildAccess and the paste audit check the rest.
			"dupe" => caller is { IsHost: false } && DrnSpawnRules.HoldsBlueprint( caller ),
			"prop" or "entity" or "builder" => DrnSpawnPolicy.Allows( type, path ),
			_ => false
		};
		if ( !allowed && caller is { IsHost: false } ) DrnBuildRefusals.Send( caller, type == "dupe" ? DrnBuildRefusal.ToolNotApproved : DrnBuildRefusal.ModelPolicy );
		return allowed;
	}
}
