namespace DarkRPNext;

internal sealed partial class BuildingModels
{
	/// <summary>Inspect the same resolved scene that GameObject.Clone uses. The caller
	/// must finish loading first. Inspection alone does not reserve capacity.</summary>
	internal static bool TryPreparePrefab( Player player, PrefabFile prefab, out Func<List<GameObject>, bool> validate )
		=> PreparePrefab( player, prefab, out _, out validate );

	private static bool PreparePrefab( Player player, PrefabFile prefab, out GameObject source,
		out Func<List<GameObject>, bool> validate )
	{
		source = null;
		validate = null;
		var policy = Snapshot( player );
		if ( policy is null || prefab is not { IsValid: true, IsError: false, RootObject: not null } ) return false;
		var current = BindContext( player, policy );

		try
		{
			var resolved = SceneUtility.GetPrefabScene( prefab );
			if ( !resolved.IsValid() || resolved.IsDestroyed || resolved.Source != prefab
				|| !ResolvedHierarchy( policy, resolved, resolved ) ) return false;
			source = resolved;
		}
		catch ( Exception )
		{
			// A failed prefab load or component enumeration cannot establish model approval.
			return false;
		}

		if ( !current() ) return false;
		validate = roots => current() && ValidClone( policy, roots, player.Scene, false ) && current();
		return true;
	}

	/// <summary>Procedural builder pieces have no portable model path. Never infer
	/// approval from a recipe ID, material, preview or generated resource name.</summary>
	internal static bool TryPrepareBuilder( Player player, out Func<List<GameObject>, bool> validate )
	{
		validate = null;
		if ( Snapshot( player ) is not { HasRestrictions: false } policy ) return false;
		var current = BindContext( player, policy );
		validate = roots => current() && ValidClone( policy, roots, player.Scene, true ) && current();
		return true;
	}

	private static Func<bool> BindContext( Player player, BuildingModelPolicy policy )
	{
		var actor = player.Network.Owner;
		var scene = player.Scene;
		var system = Get( scene );
		return () => Snapshot( player ) == policy && player.Scene == scene && Get( scene ) == system
			&& player.Network.Owner == actor;
	}

	private static bool ValidClone( BuildingModelPolicy policy, List<GameObject> roots, Scene scene, bool builder )
	{
		if ( roots is not { Count: 1 } ) return false;
		var root = roots[0];
		try
		{
			return root.IsValid() && root != scene && root.Root == root && ResolvedHierarchy( policy, root, scene )
				&& (!builder || root.GetComponent<BuilderProp>( true ).IsValid());
		}
		catch ( Exception )
		{
			return false;
		}
	}

	private static bool ResolvedHierarchy( BuildingModelPolicy policy, GameObject root, Scene scene )
	{
		foreach ( var go in root.GetAllObjects( false ) )
		{
			if ( !go.IsValid() || go.IsDestroyed || go.Scene != scene ) return false;
			if ( !policy.HasRestrictions ) continue;
			// A nested instance can contain unresolved patches. The outer prefab
			// is already resolved and its complete live hierarchy is inspected.
			if ( go != root && go.IsPrefabInstanceRoot ) return false;
			foreach ( var component in go.Components.GetAll() )
			{
				if ( !component.IsValid() || component.GameObject != go || component is MissingComponent or BuilderProp )
					return false;
				if ( component is Prop prop && !Approved( policy, prop.Model ) ) return false;
			}
		}
		return true;
	}
}
