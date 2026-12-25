public sealed class MapInstance( object map ) { public object Map = map; }
public static class Networking { public static bool IsHost => true; }
public static class Log { public static void Warning( string s ) { } }
public static class ServerSettings { public static bool ReEquipLast; }
public sealed class SaveSystem { public static SaveSystem Current; public void SetMetadata( string k, string v ) { } public string GetMetadata( string k ) => null; }
[Flags] public enum GameObjectFlags { NotSaved = 1 }
public sealed class CloneConfig { public bool StartEnabled; }
public sealed class GameObject
{
	public static int Grants;
	public string PrefabInstanceSource;
	public bool IsPrefabInstanceRoot => true;
	public bool IsDestroyed;
	public GameObjectFlags Flags;
	public Player Owner;
	private BaseCombatWeapon weapon;
	public static GameObject GetPrefab( string path ) => new() { PrefabInstanceSource = path };
	public static GameObject Clone( string path, CloneConfig config )
	{
		Grants++;
		return GetPrefab( path );
	}
	public bool IsValid() => !IsDestroyed;
	public BaseCombatWeapon Weapon => weapon ??= PrefabInstanceSource.EndsWith( "keys.prefab" )
		? new DowntownKeys { GameObject = this } : new BaseCombatWeapon { GameObject = this };
	public T GetComponent<T>( bool disabled = false ) where T : class => Weapon as T;
	public bool NetworkSpawn( bool enabled, Connection owner ) => true;
	public void Destroy() => IsDestroyed = true;
}
public class BaseCombatWeapon
{
	public GameObject GameObject;
	public string DisplayName;
	public int PreferredSlot;
	// IsValid is an extension, as in the engine, so it is safe on an empty slot.
	public void DestroyGameObject() { GameObject.IsDestroyed = true; GameObject.Owner?.Inventory.Items.Remove( this ); }
}
public sealed class DowntownKeys : BaseCombatWeapon { }
public sealed class Connection { public bool IsActive => true; public long SteamId => 1; }
public sealed class Network { public Connection Owner = new(); }
public sealed class PlayerData { public string LastLoadout; public bool IsValid() => true; }
public sealed class Player
{
	public PlayerData PlayerData;
	public PlayerInventory Inventory;
	public PlayerLoadout Loadout;
	public object Scene;
	public float Health = 100;
	public Network Network = new();
	public GameObject GameObject = new();
	public bool IsValid() => true;
	public T GetComponent<T>() where T : class => Inventory as T;
}
public sealed class PlayerInventory
{
	public Player Owner;
	public List<BaseCombatWeapon> Items = new();
	public List<GameObject> StartingItems;
	public IEnumerable<BaseCombatWeapon> Weapons => Items.ToList();
	public int MaxSlots => 10;
	public bool IsValid() => true;
	public BaseCombatWeapon GetSlot( int slot ) => Items.FirstOrDefault( w => w.PreferredSlot == slot && w is DowntownKeys );
	public void Add( BaseCombatWeapon weapon, int slot ) { weapon.GameObject.Owner = Owner; Items.Add( weapon ); }
	public void Pickup( string path, bool notice )
	{
		if ( Items.Any( w => w.GameObject.PrefabInstanceSource == path ) ) return;
		var weapon = GameObject.GetPrefab( path ).Weapon;
		if ( weapon is DowntownKeys ) weapon.PreferredSlot = 2;
		Add( weapon, weapon.PreferredSlot );
	}
	public void GiveLoadout() { foreach ( var item in StartingItems ) Pickup( item.PrefabInstanceSource, false ); }
	public void Remove( BaseCombatWeapon weapon ) { weapon.GameObject.IsDestroyed = true; Items.Remove( weapon ); }
	public BaseCombatWeapon GetBestWeapon() => Items.FirstOrDefault();
	public void SwitchWeapon( BaseCombatWeapon weapon ) { }
}
public struct PlayerDiedParams { }
public sealed class PlayerPickupEvent { public bool Cancelled; }
public sealed class PlayerDropEvent { public Player Player; public BaseCombatWeapon Weapon; public bool Cancelled; }
public sealed class PlayerRemoveWeaponEvent { public bool Cancelled; }
public sealed class PlayerMoveSlotEvent { public bool Cancelled; }
public sealed class PlayerLoadoutEvent { public Player Player; public List<GameObject> Items; public bool Cancelled; }
public static class Local
{
	public interface IPlayerEvents
	{
		void OnDied( PlayerDiedParams args ) { }
		void OnPickup( PlayerPickupEvent e ) { }
		void OnDrop( PlayerDropEvent e ) { }
		void OnRemoveWeapon( PlayerRemoveWeaponEvent e ) { }
		void OnMoveSlot( PlayerMoveSlotEvent e ) { }
	}
}
public static class Global
{
	public interface IPlayerEvents
	{
		void OnPlayerSpawned( Player player ) { }
		void OnPlayerDrop( PlayerDropEvent e ) { }
		void OnPlayerLoadout( PlayerLoadoutEvent e ) { }
		static void Post( Action<IPlayerEvents> send ) { }
	}
	public interface ISaveEvents
	{
		void BeforeSave( string filename ) { }
		void AfterLoad( string filename ) { }
	}
}
public sealed partial class GameManager
{
	internal static DarkRPNext.DrnLoadoutGuard.Rule LoadoutRuleFor( Connection owner ) => DarkRPNext.DrnLoadoutGuard.BuiltInRule();
}
public static class Validity { public static bool IsValid( this BaseCombatWeapon w ) => w is not null && !w.GameObject.IsDestroyed; }
