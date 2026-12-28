namespace DarkRPNext;

/// <summary>
/// Placed from Q, a turret is still an instance of its prefab, which building otherwise refuses. This lets exactly that prefab
/// through; its parts are still checked one by one, and a paste with a prefab link is refused before it gets here.
/// </summary>
internal static partial class DrnBuildRules
{
	private const string TurretPrefab = "turret/kestrel.prefab";

	static partial void KnownPrefab( GameObject go, ref bool known ) =>
		known = (go == go.Root || !go.IsPrefabInstanceRoot)
			&& string.Equals( go.Root.PrefabInstanceSource, TurretPrefab, StringComparison.OrdinalIgnoreCase );
}
