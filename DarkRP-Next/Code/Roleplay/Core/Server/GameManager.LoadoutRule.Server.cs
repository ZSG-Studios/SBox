using DarkRPNext;

/// <summary>Dedicated host rule for DrnLoadoutGuard: the owner's StartingLoadout, their job's loadout and weapons their owned
/// items give. Weapons of other jobs are revoked.</summary>
public sealed partial class GameManager
{
	/// <summary>Null when the server owner turned StartingLoadout off (Sandbox's own list then stays).</summary>
	internal static DrnLoadoutGuard.Rule LoadoutRuleFor( Connection owner )
	{
		if ( DrnStartingLoadout.For( RpConfig.Current ) is not { } start ) return null;
		// In custody: no weapons at all until release (GameManager.CustodyHold.Server.cs).
		if ( owner is not null && Current?.InCustodyHold( owner.SteamId.Value ) == true )
			return new( Array.Empty<string>(), new HashSet<string>( StringComparer.Ordinal ), null, true );
		var job = Current?.CurrentJobLoadout( owner ) ?? Array.Empty<string>();
		var allowed = new HashSet<string>( start.Concat( job ).Select( DrnLoadoutGuard.Key ), StringComparer.Ordinal );
		if ( owner is not null && Current?.Accounts.Get( owner.Id ) is { } profile )
			foreach ( var (product, count) in profile.Inventory )
				if ( count > 0 && AddonMetadata.ValidId( product ) && DrnItems.Resolve( product, false ).WeaponPrefab is { Length: > 0 } prefab )
					allowed.Add( DrnLoadoutGuard.Key( prefab ) );
		var revoke = AllJobLoadoutKeys();
		revoke.ExceptWith( allowed );
		var ensure = start.Concat( job ).GroupBy( DrnLoadoutGuard.Key ).Select( g => g.First() ).ToArray();
		return new( ensure, allowed, revoke );
	}
}
