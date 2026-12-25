// R-63: a player with Keys dies and respawns with Re-equip Last on; Sandbox restores them from their own prefab path and
// the starting loadout guard leaves them. That the engine records a clone's prefab path is assumed, not covered.
global using Sandbox;
global using System.Threading.Tasks;
using System.Runtime.CompilerServices;

return GuardedRunner.Run( () =>
{
	var passed = 0;
	void Check( bool ok, string what )
	{
		if ( !ok ) throw new Exception( what );
		passed++;
	}
	const string keys = "darkrp/property/downtown/keys.prefab";
	var pump = new Pump();
	SynchronizationContext.SetSynchronizationContext( pump );

	var data = new PlayerData();
	Player Spawn()
	{
		var player = new Player { PlayerData = data };
		var bag = new PlayerInventory { StartingItems = DarkRPNext.DrnLoadoutGuard.BuiltIn.Select( p => GameObject.GetPrefab( p ) ).ToList() };
		player.Inventory = bag;
		player.Loadout = new PlayerLoadout { Player = player, Inventory = bag };
		bag.Owner = player;
		((Global.IPlayerEvents)player.Loadout).OnPlayerSpawned( player );
		((Global.IPlayerEvents)new DarkRPNext.DrnLoadoutGuard( new Scene() )).OnPlayerSpawned( player );
		var grant = new KeysGiver().Give( player );
		pump.Run();
		if ( !grant.IsCompletedSuccessfully ) throw grant.Exception ?? new Exception( "the grant did not finish" );
		return player;
	}
	int KeysHeld( Player p ) => p.Inventory.Weapons.Count( w => w is DowntownKeys );
	string Held( Player p ) => string.Join( ",", p.Inventory.Weapons.Select( w => Path.GetFileNameWithoutExtension( w.GameObject.PrefabInstanceSource ) ).OrderBy( n => n ) );

	ServerSettings.ReEquipLast = true;
	var first = Spawn();
	Check( KeysHeld( first ) == 1, "a new player is given Keys" );
	Check( first.Inventory.Weapons.First( w => w is DowntownKeys ).GameObject.PrefabInstanceSource == keys, "from their own prefab" );

	((Local.IPlayerEvents)first.Loadout).OnDied( default );
	Check( data.LastLoadout.Contains( keys ), "Re-equip Last remembers that path" );

	var second = Spawn();
	Check( KeysHeld( second ) == 1 && Held( second ) == "keys,physgun,toolgun", "respawn gives Keys back once, with the starting tools" );

	GameObject.Grants = 0;
	var third = Spawn();
	Check( KeysHeld( third ) == 1 && GameObject.Grants == 0, "it is Re-equip Last that restored them, not a second grant" );

	// A remembered weapon the rule does not allow still goes; Keys stay.
	data.LastLoadout = Json.Serialize( new List<PlayerLoadout.LoadoutEntry> { new() { PrefabPath = "weapons/usp/usp.prefab" }, new() { PrefabPath = keys } } );
	var fourth = Spawn();
	Check( Held( fourth ) == "keys,physgun,toolgun", "the guard strips a remembered gun and keeps Keys" );

	Check( File.ReadAllText( Path.Combine( Repo(), "Assets", keys ) ).Contains( "\"__type\": \"DowntownKeys\"" ), "the prefab carries the Keys weapon" );

	Console.WriteLine( $"KeysRespawn: {passed} checks passed" );
} );

static string Repo( [CallerFilePath] string here = "" ) => Path.GetFullPath( Path.Combine( Path.GetDirectoryName( here ), "..", ".." ) );

public sealed class Pump : SynchronizationContext
{
	private readonly Queue<(SendOrPostCallback, object)> queue = new();
	public override void Post( SendOrPostCallback callback, object state ) => queue.Enqueue( (callback, state) );
	public void Run() { while ( queue.TryDequeue( out var next ) ) next.Item1( next.Item2 ); }
}

public sealed partial class KeysGiver
{
	public object Scene = new();
	private readonly MapInstance map = new( null );
	private MapInstance CurrentMap() => map;
	public Task Give( Player player )
	{
		player.Scene = Scene;
		return GiveKeysAfterLoadout( player, map );
	}
}
