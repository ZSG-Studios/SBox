namespace DarkRPNext;

public static partial class DrnWiring
{
	/// <summary>Host: the operator's per-player link limit (MaxWireLinks; 0 turns wiring off).</summary>
	internal static int MaxLinks => RpConfig.EnsureLoaded() ? Math.Max( 0, RpConfig.Current.MaxWireLinks ) : 0;

	/// <summary>Host: wiring is on (Building on and MaxWireLinks above zero).</summary>
	internal static bool WiringOn => DrnBuildAccess.BuildingEnabled() && MaxLinks > 0;

	internal static (bool Allowed, int Limit, int Used) StatusFor( Connection caller )
	{
		var scene = Game.ActiveScene;
		var used = caller is null || scene is null ? 0 : LinksOf( scene, (long)caller.SteamId );
		return (WiringOn || caller?.IsHost == true, MaxLinks, used);
	}

	/// <summary>
	/// Host: wires an account owns, one per ManualLink pair: the half on the source's root, where that root's ledger owner
	/// is <paramref name="account"/>. Links are children of both props, so they vanish with either and never need tracking.
	/// </summary>
	internal static int LinksOf( Scene scene, long account )
	{
		if ( account <= 0 || PropProtection.Get( scene ) is not { } protection ) return 0;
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
