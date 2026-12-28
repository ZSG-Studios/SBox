global using Sandbox;
global using DarkRPNext;

namespace Sandbox
{
	public class Valid { public bool Gone; }
	public static class ValidExtensions { public static bool IsValid( this Valid v ) => v is not null && !v.Gone; }
	public class Scene : Valid
	{
		public bool IsDestroyed, IsLoading;
	}
	public sealed class Connection
	{
		public static Connection Local;
		public Guid Id = Guid.NewGuid();
		public bool IsActive = true, IsHost;
		public string DisplayName;
		public Connection( string name ) => DisplayName = name;
	}
	public sealed class GameObject : Valid
	{
		public bool IsDestroyed, Active = true, City, Destroyed;
		public Scene Scene;
		public Ownable Ownable;
		public GameObject Root => this;
		public T GetComponent<T>() where T : class => Ownable as T;
		public T GetComponentInParent<T>( bool includeDisabled ) where T : class => Ownable as T;
		public void Destroy() => Destroyed = true;
	}
	public sealed class Ownable : Valid { public Scene Scene; public Connection Owner; }
	public static class Game { public static Scene ActiveScene; }
	public static class Networking { public static bool IsActive = true, IsHost = true; }
	public static class Log { public static int Warnings; public static void Warning( string text ) => Warnings++; }
	public abstract class GameObjectSystem<T> { protected Scene Scene; protected GameObjectSystem( Scene scene ) => Scene = scene; }
}
public static partial class Card
{
	static bool IsCity( GameObject target ) => target.City;
}

// The copy rule's and the card's surroundings.
namespace DarkRPNext
{
	public static class DrnCityLock { public static bool IsCity( GameObject go ) => go.City; }
	public sealed class BuildLedger
	{
		public static bool Enabled = true;
		public static BuildLedger Current = new();
		public static BuildLedger Get( Scene scene ) => Current;
		public readonly HashSet<GameObject> Owned = new(), Bought = new();
		public long? OwnerAccount( GameObject root ) => Owned.Contains( root ) ? 1L : null;
		public bool IsPaid( GameObject root ) => Bought.Contains( root );
	}
}

// The end of the two building audits: admission, then the charge.
public sealed class SpawnEvent { public Connection Player; }
public static class BuildingTools { public static Func<Connection, int, bool> Charge; }
public static class BuildingModels
{
	public enum Refusal { None, ModelPolicy }
	public static List<Refusal> Reported = new();
	public static void Report( Connection to, Refusal reason ) => Reported.Add( reason );
}
public static partial class Paid
{
	public static BuildingModels.Refusal Admission;
	static BuildingModels.Refusal? Admit( object scene, Connection actor, List<GameObject> roots, object protection ) => Admission;
}
