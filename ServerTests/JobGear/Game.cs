// Stand-ins for what the compiled files touch. BaseInventory.Drop follows the engine's order: CanBeDropped, then OnDropping.
global using System.Threading.Tasks;
using DarkRPNext;

public static class Networking { public static bool IsHost => true; }
public static class Log { public static void Warning( string s ) { } public static void Info( string s ) { } }
public static class Json { public static T Deserialize<T>( string s ) => default; }
public sealed class ConCmdAttribute( string name ) : Attribute { public string Name => name; public ConVarFlags Flags; public string Help; public ConCmdAttribute( string name, ConVarFlags flags ) : this( name ) => Flags = flags; }
[Flags] public enum ConVarFlags { Server = 1, Admin = 2 }
public static class FileSystem
{
	public static DataFiles Data = new();
	public sealed class DataFiles
	{
		public Dictionary<string, string> Files = new();
		public bool FileExists( string p ) => Files.ContainsKey( p );
		public string ReadAllText( string p ) => Files[p];
	}
}
namespace Sandbox { }
public class Scene { }
public class GameObjectSystem<T>( Scene scene ) { public Scene Scene = scene; }
public sealed class GameObject
{
	public string PrefabInstanceSource;
	public bool IsPrefabInstanceRoot => true;
	public bool IsDestroyed;
	public static GameObject GetPrefab( string path ) => new() { PrefabInstanceSource = path };
}
public sealed class BaseCombatWeapon : Sandbox.BaseInventoryItem { public GameObject GameObject; public bool CanBeDropped = true; }
public static class Validity
{
	public static bool IsValid( this BaseCombatWeapon w ) => w is not null && !w.GameObject.IsDestroyed;
}
public struct SteamId( long value ) { public long Value = value; }
public sealed class Connection( long account )
{
	public Guid Id = Guid.NewGuid();
	public SteamId SteamId = new( account );
	public bool IsHost => false;
}
public sealed class Network { public Connection Owner; }
public sealed class PlayerData { public string LastLoadout; }
public sealed class Player
{
	public PlayerData PlayerData;
	public Network Network = new();
	public GameObject GameObject = new();
	public PlayerInventory Inventory;
	public float Health = 100;
	public bool IsValid() => true;
	public T GetComponent<T>() where T : class => Inventory as T;
}
public sealed class PlayerLoadout { public struct LoadoutEntry { public string PrefabPath; } }
public sealed class PlayerDropEvent { public Player Player; public BaseCombatWeapon Weapon; public bool Cancelled; }
public sealed class PlayerLoadoutEvent { public Player Player; public List<GameObject> Items; public bool Cancelled; }
public static class Local
{
	public interface IPlayerEvents
	{
		void OnDrop( PlayerDropEvent e ) { }
		static void PostToGameObject( GameObject go, Action<IPlayerEvents> send ) { }
	}
}
internal static class Global
{
	internal static DrnLoadoutGuard Guard = new( new Scene() );
	public interface IPlayerEvents
	{
		void OnPlayerSpawned( Player player ) { }
		void OnPlayerDrop( PlayerDropEvent e ) { }
		static void Post( Action<IPlayerEvents> send ) => send( (IPlayerEvents)(object)Guard );
	}
}
public static class Rpc { public static Connection Caller; }
public class BaseInventory
{
	public List<BaseCombatWeapon> Items = new();
	public List<BaseCombatWeapon> Dropped = new();
	protected virtual bool OnDropping( Sandbox.BaseInventoryItem item ) => true;
	public void Drop( BaseCombatWeapon item )
	{
		if ( !item.IsValid() || !Items.Contains( item ) || !item.CanBeDropped ) return;
		if ( !OnDropping( item ) ) return;
		Items.Remove( item );
		Dropped.Add( item );
	}
}
public sealed partial class PlayerInventory : BaseInventory
{
	public Player Player;
	public Network Network => Player.Network;
	public BaseCombatWeapon ActiveWeapon;
	public IEnumerable<BaseCombatWeapon> Weapons => Items.ToList();
	public bool IsValid() => true;
	public void Pickup( string path, bool notice )
	{
		if ( Items.All( w => w.GameObject.PrefabInstanceSource != path ) ) Items.Add( new() { GameObject = GameObject.GetPrefab( path ) } );
	}
	public void Remove( BaseCombatWeapon weapon ) { weapon.GameObject.IsDestroyed = true; Items.Remove( weapon ); }
	public void AskToDrop( string path )
	{
		ActiveWeapon = Items.First( w => w.GameObject.PrefabInstanceSource == path );
		Rpc.Caller = Network.Owner;
		DropActiveWeapon();
	}
}
public sealed partial class RpSettings
{
	public IReadOnlyList<string> StartingLoadout = DrnStartingLoadout.Default;
}
public static class RpConfig { public static RpSettings Current = new(); }
public sealed record CityJob( string Id, IReadOnlyList<string> DefaultLoadout );
public static class CityJobs
{
	public static List<CityJob> All = new() { new( "drn.police", new[] { "weapons/police/handcuffs.prefab", "weapons/police/baton.prefab" } ) };
	public static CityJob Find( string id ) => All.FirstOrDefault( j => j.Id == id );
}
public static class AddonJobCatalog { public sealed record Job( string Id ); public static List<Job> Current = new(); }
public static class AddonMetadata { public static bool ValidId( string id ) => id.Contains( '.' ); }
public static class DrnItems
{
	public sealed record Item( string WeaponPrefab );
	public static Item Resolve( string product, bool fallback ) => new( product == "drn.pistol" ? "weapons/colt1911/colt1911.prefab" : "" );
}
public sealed class Profile { public Dictionary<string, int> Inventory = new(); }
public sealed class AccountBook { public Dictionary<Guid, Profile> All = new(); public Profile Get( Guid id ) => All.GetValueOrDefault( id ); }
public sealed partial class GameManager
{
	public static GameManager Current = new();
	public AccountBook Accounts = new();
	public Connection Member;
	public Player Pawn;
	public string Job = "drn.citizen";
	public bool Held;
	private bool InCustodyHold( long account ) => Held;
	private bool TryReadSessionJob( Connection owner, out string job ) { job = Job; return true; }
	private Connection UniqueJobMember( long account ) => Member;
	private Player FindLivePlayer( Connection owner ) => Pawn;
	/// What the job change does once it is committed.
	public void Becomes( string job ) { Job = job; RefreshJobLoadout( 1 ); }
}
namespace Sandbox { public class BaseInventoryItem { } }
