using System.Reflection;
using System.Text.RegularExpressions;
using DarkRPNext;

// Stores (Businesses, 2026-12-22): a whole-map cleanup keeps every counter, clerk, shelf and car lot object, because a dead
// store stays in GameManager's list and is never spawned again.
static class StoreChecks
{
	internal static void Run( Action<bool, string> check )
	{
		{
			var (city, placed, _) = Store();
			var loose = city.Add( "loose prop" );
			var ownedCar = city.Add( "player's car" );
			city.Cleanup.Cleanup();
			foreach ( var (name, go) in placed ) check( go.IsValid(), $"map cleanup keeps the store's {name}" );
			check( !loose.IsValid() && !ownedCar.IsValid(), "map cleanup still removes loose props and players' cars beside a store" );
			city.Cleanup.Cleanup();
			check( placed.All( p => p.Object.IsValid() ), "a second cleanup keeps the store too" );
		}
		{
			// Half-built and part-removed stores: empty slots and dead objects must not break the cleanup.
			var (city, placed, spawn) = Store();
			GameManager.Current.Stores.Insert( 0, new GameManager.StoreSpawn() );
			spawn.Shelves.Add( null );
			spawn.LotCars.Add( null );
			placed.Single( p => p.Name == "clerk" ).Object.Destroy();
			var loose = city.Add( "loose prop" );
			city.Cleanup.Cleanup();
			check( placed.Where( p => p.Name != "clerk" ).All( p => p.Object.IsValid() ) && !loose.IsValid(), "empty and dead store slots are skipped" );
		}
		{
			var (city, placed, _) = Store();
			GameManager.Current.Scene = new Scene();
			city.Cleanup.Cleanup();
			check( placed.All( p => !p.Object.IsValid() ), "a game manager from another scene keeps nothing" );
		}
		{
			var (city, placed, _) = Store();
			var objects = placed.Select( p => p.Object ).ToList();
			var hook = (ICleanupEvents)city.Scene.Systems.OfType<DrnStoresSystem>().Single();
			hook.OnCleaningUp( new CleanupEvent { Client = new Connection(), Objects = objects } );
			check( objects.Count == placed.Count, "a per-player cleanup is untouched by the store hook" );
		}
		GameManager.Current = null;

		// A new kind of store object has to be kept too, so it fails here until the hook and this suite know it.
		var root = typeof( StoreChecks ).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single( a => a.Key == "DrnRoot" ).Value;
		var source = File.ReadAllText( Path.Combine( root, "Code/Roleplay/Modules/Stores/Server/GameManager.Stores.Server.cs" ) ).ReplaceLineEndings( "\n" );
		var body = Regex.Match( source, @"private sealed class StoreSpawn\n\t\{\n([\s\S]*?)\n\t\}" ).Groups[1].Value;
		var fields = Regex.Matches( body, @"internal (?:readonly )?(?:List<)?(?:GameObject|DrnStoreSite|DrnStoreShelf)>? (\w+)" )
			.Select( m => m.Groups[1].Value ).Order( StringComparer.Ordinal ).ToArray();
		check( fields.SequenceEqual( new[] { "Clerk", "LotBollards", "LotCars", "LotSign", "Shelves", "Site" } ),
			"StoreSpawn's placed objects are the six that cleanup keeps: " + string.Join( ", ", fields ) );
	}

	static (City City, List<(string Name, GameObject Object)> Placed, GameManager.StoreSpawn Spawn) Store()
	{
		var city = new City();
		_ = new DrnStoresSystem( city.Scene );
		GameManager.Current = new GameManager { Scene = city.Scene };
		GameObject counter = city.Add( "counter" ), clerk = city.Add( "clerk" ), shelf = city.Add( "shelf" ),
			sign = city.Add( "sign" ), bollards = city.Add( "bollards" ), car = city.Add( "display car" );
		var spawn = new GameManager.StoreSpawn { Site = counter.AddComponent<DrnStoreSite>(), Clerk = clerk, LotSign = sign, LotBollards = bollards };
		spawn.Shelves.Add( shelf.AddComponent<DrnStoreShelf>() );
		spawn.LotCars.Add( car );
		GameManager.Current.Stores.Add( spawn );
		return (city, new() { ("counter", counter), ("clerk", clerk), ("shelf", shelf), ("lot sign", sign), ("bollards", bollards), ("display car", car) }, spawn);
	}
}
