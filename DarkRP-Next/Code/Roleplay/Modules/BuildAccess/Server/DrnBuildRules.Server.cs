namespace DarkRPNext;

/// <summary>
/// BuildAccess's entries in Protection's building registry, and the route from Protection's refusals to the refused
/// player. Installed into BuildLedger's hooks (BuildingTools.DeniesType/DeniesObject, BuildingModels.RefusalSink)
/// when DrnBuildAccess starts for a scene, so the module dependency only runs BuildAccess → BuildLedger.
/// </summary>
internal static partial class DrnBuildRules
{
	// Kept in DrnBuildRules.Weapons.Server.cs so the isolated ServerTests/BuildAccess suite compiles without a weapon double.
	static partial void DeniesWeapon( Type type, ref bool denied );

	internal static void Install()
	{
		BuildingTools.DeniesType = DeniesType;
		BuildingTools.DeniesObject = DeniesObject;
		BuildingModels.RefusalSink = ( actor, reason ) => DrnBuildRefusals.Send( actor, Code( reason ) );
	}

	internal static bool DeniesType( Type type )
	{
		// An entity spawner places further entities on its own; volumetric fog changes the whole scene for everyone.
		// Matched by name (and base name) so this compiles whether or not the Sandbox version ships each type.
		if ( NamedEntity( type, "EntitySpawnerEntity" ) || NamedEntity( type, "VolumetricFogEntity" ) ) return true;
		// A serialized or prefab tool mode is a capability too. Only reviewed modes may appear.
		if ( typeof( ToolMode ).IsAssignableFrom( type ) && !DrnToolPolicy.Allows( type.Name ) ) return true;
		var denied = false;
		DeniesWeapon( type, ref denied );
		return denied;
	}

	private static bool NamedEntity( Type type, string name )
	{
		for ( var t = type; t is not null; t = t.BaseType ) if ( t.Name == name ) return true;
		return false;
	}

	// A pasted object must be plain serialized content. A prefab instance can bring components and
	// patches the serialized inspection never saw, so refuse it however the link was made.
	internal static bool DeniesObject( GameObject go )
	{
		if ( !go.IsPrefabInstance && string.IsNullOrEmpty( go.PrefabInstanceSource ) ) return false;
		var known = false;
		KnownPrefab( go, ref known );
		return !known;
	}

	// The turret, placed from Q (DrnBuildRules.Turret.Server.cs). A partial, so the isolated ServerTests/BuildAccess suite compiles without it.
	static partial void KnownPrefab( GameObject go, ref bool known );

	internal static DrnBuildRefusal Code( BuildingModels.Refusal reason ) => reason switch
	{
		BuildingModels.Refusal.ProhibitedPart => DrnBuildRefusal.ProhibitedPart,
		BuildingModels.Refusal.PrefabLink => DrnBuildRefusal.PrefabLink,
		BuildingModels.Refusal.ModelPolicy => DrnBuildRefusal.ModelPolicy,
		BuildingModels.Refusal.BurstLimit => DrnBuildRefusal.BurstLimit,
		BuildingModels.Refusal.SettingInvalid => DrnBuildRefusal.SettingInvalid,
		BuildingModels.Refusal.PropLimit => DrnBuildRefusal.PropLimit,
		_ => DrnBuildRefusal.None
	};
}
