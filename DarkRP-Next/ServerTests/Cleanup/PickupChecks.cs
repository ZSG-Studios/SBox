using System.Reflection;
using DarkRPNext;

// Dropped cash and items (user, 2026-12-22): a whole-map cleanup leaves them where they lie.
static class PickupChecks
{
	sealed class Drop : Component, IDrnSafePickup { }

	internal static void Run( Action<bool, string> check )
	{
		var city = new City();
		var keep = new DrnPickupKeep( city.Scene );
		GameObject cash = city.Add( "cash" ), item = city.Add( "item" ), loose = city.Add( "loose prop" ), carrier = city.Add( "prop with a drop inside" );
		cash.AddComponent<Drop>();
		item.AddComponent<Drop>();
		city.Add( "nested", carrier ).AddComponent<Drop>();
		city.Cleanup.Cleanup();
		check( cash.IsValid() && item.IsValid(), "map cleanup keeps dropped cash and items" );
		check( !loose.IsValid() && !carrier.IsValid(), "map cleanup still removes props, even one holding a drop" );
		city.Cleanup.Cleanup();
		check( cash.IsValid() && item.IsValid(), "a second cleanup keeps drops too" );

		var objects = new List<GameObject> { cash };
		((ICleanupEvents)keep).OnCleaningUp( new CleanupEvent { Client = new Connection(), Objects = objects } );
		check( objects.Count == 1, "a per-player cleanup is untouched by the drop hook" );

		// Both real drops are found by the interface the hook looks for.
		var root = typeof( PickupChecks ).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single( a => a.Key == "DrnRoot" ).Value;
		foreach ( var (file, type) in new[] { ("Banking/Shared/DrnCashDrop.cs", "DrnCashDrop"), ("Equipment/Shared/DrnItemDrop.cs", "DrnItemDrop") } )
			check( File.ReadAllText( Path.Combine( root, "Code/Roleplay/Modules", file ) )
				.Contains( $"public sealed class {type} : Component, Component.IPressable, IDrnSafePickup" ), $"{type} is a pickup the cleanup keeps" );
	}
}
