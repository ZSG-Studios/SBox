// The engine and host state around a property door request. Positions are one-dimensional.
global using Sandbox;

namespace Sandbox
{
	public struct Vec
	{
		public float X;
		public Vec( float x ) => X = x;
		public float Distance( Vec other ) => Math.Abs( X - other.X );
		public static Vec operator +( Vec a, Vec b ) => new( a.X + b.X );
		public static Vec operator *( Vec a, float b ) => new( a.X * b );
	}
	public struct Eye { public Vec Position, Forward; }
	public static class Application { public static bool IsDedicatedServer = true; }
	public static class Networking { public static bool IsHost = true; }
	public static class Game { public static bool IsOnMenu; public static Scene ActiveScene; }
	public class Connection
	{
		public static readonly List<Connection> All = new();
		public static Connection Find( Guid id ) => All.FirstOrDefault( c => c.Id == id );
		public Guid Id = Guid.NewGuid();
		public bool IsActive = true;
		public (long Value, int Unused) SteamId = (76561198000000037, 0);
	}
	public class Scene
	{
		public bool IsDestroyed, IsEditor;
		public Tracer Trace = new();
		public bool IsValid() => true;
	}
	public class Tracer
	{
		public GameObject Sees;
		public float At = 60;
		public Tracer Ray( Vec from, Vec to ) => this;
		public Tracer IgnoreGameObjectHierarchy( GameObject ignored ) => this;
		public TraceHit Run() => new() { Hit = Sees != null, GameObject = Sees, HitPosition = new Vec( At ) };
		public struct TraceHit { public bool Hit, StartedSolid; public GameObject GameObject; public Vec HitPosition; }
	}
	public class GameObject
	{
		public bool Active = true, IsDestroyed;
		public Scene Scene;
		public ComponentList Components = new();
		public bool IsValid() => !IsDestroyed;
	}
	public class ComponentList
	{
		public readonly List<Component> All = new();
		public IEnumerable<T> GetAll<T>() => All.OfType<T>();
		public IEnumerable<Component> GetAll() => All;
	}
	public class Component
	{
		public interface IPressable { }
		public GameObject GameObject;
		public Scene Scene => GameObject?.Scene;
		public bool Active = true;
		public bool IsValid() => true;
	}
	public class PlayerController : Component { }
	public class Player
	{
		public bool Active = true;
		public float Health = 100;
		public PlayerController Controller = new();
		public NetworkStandin Network = new();
		public object PlayerData = new();
		public Eye EyeTransform = new() { Position = new Vec( 0 ), Forward = new Vec( 1 ) };
		public Vec WorldPosition = new( 0 );
		public GameObject GameObject = new();
		public bool IsValid() => true;
		public class NetworkStandin { public Connection Owner; }
	}
}

namespace Sandbox.Mapping
{
	public class Door : Component, Component.IPressable
	{
		public enum DoorState { Closed, Open }
		public DoorState State;
		public bool IsProxy, IsUsable, IsLocked;
		public Door LinkedDoor;
		public int Toggled;
		public void Toggle( GameObject by ) => Toggled++;
	}
}

namespace DarkRPNext
{
	public class PropertyDoorMarker : Component { public string DoorKey = "pack.house.front"; }
	public sealed partial class PropertyDoorInteraction : Component, Component.IPressable { }
}

namespace DarkRPNext.Api
{
	public static class Rp
	{
		public static class Property
		{
			public static readonly HashSet<Connection> MayUse = new(), MayLock = new();
			public static bool CanUse( Connection caller, GameObject door ) => MayUse.Contains( caller );
			public static bool CanLock( Connection caller, GameObject door ) => MayLock.Contains( caller );
		}
	}
}

public sealed partial class GameManager
{
	public static GameManager Current;
	public Scene Scene;
	public readonly Dictionary<Guid, object> sessions = new();
	public readonly Dictionary<Connection, Player> players = new();
	public readonly List<(Connection Caller, bool Locked)> Logged = new();
	private bool ProfileReady( Connection caller ) => sessions.ContainsKey( caller.Id );
	private Player FindLivePlayer( Connection caller ) => players.GetValueOrDefault( caller );
	private bool IsCurrentPlayerData( object data, Connection caller ) => players.GetValueOrDefault( caller )?.PlayerData == data;
	partial void LogDoorLock( Connection caller, GameObject door, bool locked ) => Logged.Add( (caller, locked) );
}
