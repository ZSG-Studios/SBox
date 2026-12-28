namespace DarkRPNext;

public static partial class DrnWiring
{
	// Player wiring is retired. Preserve the settings format and the status RPC for older clients.
	internal static int MaxLinks => 0;
	internal static bool WiringOn => false;

	internal static (bool Allowed, int Limit, int Used) StatusFor( Connection caller ) => (false, 0, 0);
	/// <summary>
	/// Host: wires an account owns, one per ManualLink pair: the half on the source's root, where that root's ledger owner
	/// is <paramref name="account"/>. Links are children of both props, so they vanish with either and never need tracking.
	/// </summary>
	internal static int LinksOf( Scene scene, long account )
	{
		if ( account <= 0 || BuildLedger.Get( scene ) is not { } protection ) return 0;
		var count = 0;
		foreach ( var link in scene.GetAllComponents<ManualLink>() )
		{
			if ( !link.IsValid() || !link.HasWire || link.SignalSource is not { } source || !source.IsValid() ) continue;
			var root = source.GameObject.Root;
			if ( link.GameObject.Root != root ) continue;
			if ( protection.OwnerAccount( root ) == account ) count++;
		}
		return count;
	}
}
