global using Sandbox;
global using DarkRPNext;

namespace Sandbox
{
	public struct Transform { public float Position; }
	public static class Application { public static bool IsDedicatedServer = true; }
	public static class Networking { public static bool IsHost = true; }
	public static class RealTime { public static double NowDouble = 10; }
	public static class Log { public static List<string> Warnings = new(); public static void Warning( string m ) => Warnings.Add( m ); }
	public static class Json { public static T Deserialize<T>( string s ) => System.Text.Json.JsonSerializer.Deserialize<T>( s ); }
	public class Scene { }
	public class GameObjectSystem<T> { public GameObjectSystem( Scene scene ) { } }
	public class GameObject
	{
		public bool IsDestroyed, IsPrefabInstanceRoot = true;
		public string PrefabInstanceSource;
		public static GameObject GetPrefab( string path ) => new() { PrefabInstanceSource = path };
	}
	public struct SteamId { public long Value; public static implicit operator long( SteamId id ) => id.Value; }
	public sealed class Connection { public Guid Id = Guid.NewGuid(); public SteamId SteamId; }
	public static class Global { public interface IPlayerEvents { void OnPlayerLoadout( PlayerLoadoutEvent e ) { } void OnPlayerSpawned( Player player ) { } void OnPlayerDrop( PlayerDropEvent e ) { } } }
	public class PlayerLoadoutEvent { }
	public static class PlayerLoadout { public record LoadoutEntry( string PrefabPath ); }
	public class BaseCombatWeapon { public GameObject GameObject; public bool IsValid() => true; }
	public class PlayerDropEvent { public Player Player; public BaseCombatWeapon Weapon; public bool Cancelled; }
	public class PlayerInventory
	{
		public List<BaseCombatWeapon> Weapons = new();
		public bool IsValid() => true;
		public void Remove( BaseCombatWeapon weapon ) => Weapons.Remove( weapon );
		public bool Pickup( string path, bool notice ) { Weapons.Add( new BaseCombatWeapon { GameObject = new GameObject { PrefabInstanceSource = path } } ); return true; }
	}
	public class Player
	{
		public Connection Owner;
		public Player Network => this;
		public GameObject GameObject = new();
		public PlayerData PlayerData = new();
		public int Health = 100;
		public PlayerInventory Bag = new();
		public bool IsValid() => true;
		public T GetComponent<T>() where T : class => Bag as T;
	}
	public class PlayerData { public string LastLoadout; }
}

namespace DarkRPNext
{
	internal class RpSettings
	{
		internal List<string> Modules = new() { "Custody" };
		internal IReadOnlyList<string> StartingLoadout = DrnStartingLoadout.Default;
		internal bool Enabled( string module ) => Modules.Contains( module );
	}
	internal static class RpConfig { internal static RpSettings Current; }
	internal static class AddonMetadata { internal static bool ValidId( string id ) => true; }
	internal static class DrnItems
	{
		internal static (string WeaponPrefab, int Unused) Resolve( string product, bool strict ) => (product == "test.pistol" ? "weapons/usp/usp.prefab" : null, 0);
	}
}

public sealed partial class GameManager
{
	internal static GameManager Current;
	internal sealed class Session { public Connection Owner; }
	internal sealed class Profile { public Dictionary<string, int> Inventory = new(); }
	internal sealed class Store { public Dictionary<Guid, Profile> Profiles = new(); public Profile Get( Guid id ) => Profiles.GetValueOrDefault( id ); }

	internal readonly Store Accounts = new();
	internal readonly Dictionary<Guid, Session> sessions = new();
	internal readonly Dictionary<long, int> CustodyLeft = new();
	internal readonly Dictionary<Connection, Player> Pawns = new();
	internal Transform Cell = new() { Position = 42 };
	internal string[] Job = Array.Empty<string>();

	private bool ProfileReady( Connection c ) => sessions.ContainsKey( c.Id );
	private int CustodySecondsLeft( long account ) => CustodyLeft.GetValueOrDefault( account );
	private Connection UniqueJobMember( long account ) => sessions.Values.Select( s => s.Owner ).SingleOrDefault( c => c.SteamId.Value == account );
	private Player FindLivePlayer( Connection c ) => Pawns.GetValueOrDefault( c );
	private bool TryCustodySpawn( Connection owner, out Transform destination )
	{
		destination = Cell;
		return CustodySecondsLeft( owner.SteamId.Value ) > 0;
	}
	private string[] CurrentJobLoadout( Connection owner ) => Job;
	private static HashSet<string> AllJobLoadoutKeys() => new( StringComparer.Ordinal );

	partial void CustodySpawnAt( Connection owner, ref bool placed, ref Transform location );
	partial void AdvanceCustodyWeapons();
	internal void Tick() { RealTime.NowDouble += 1.1; AdvanceCustodyWeapons(); }
	internal bool SpawnAt( Connection owner, out Transform at )
	{
		var placed = false;
		var location = default( Transform );
		CustodySpawnAt( owner, ref placed, ref location );
		at = location;
		return placed;
	}
}
