global using Sandbox;
global using DarkRPNext;
using System.Collections.Generic;

// Engine stand-ins for the compiled driver rules. Nothing here decides who may drive.
namespace Sandbox
{
	public static class Application { public static bool IsDedicatedServer = true; }
	public static class Networking { public static bool IsHost = true; }
	public static class Game { public static bool IsOnMenu; public static Scene ActiveScene; }
	public sealed class TitleAttribute( string text ) : Attribute { public string Text = text; }
	public sealed class CategoryAttribute( string text ) : Attribute { public string Text = text; }
	public sealed class HideAttribute : Attribute { }
	public sealed class PropertyAttribute : Attribute { }
	public static class Valid
	{
		public static bool IsValid( this GameObject o ) => o is { IsDestroyed: false };
		public static bool IsValid( this Component c ) => c is { Destroyed: false };
		public static bool IsValid( this Scene s ) => s is { IsDestroyed: false };
	}

	/// <summary>Time since a moment; assigning resets it. The checks move the clock by hand.</summary>
	public struct TimeSince
	{
		public static float Now = 100;
		private float at;
		public static implicit operator float( TimeSince t ) => Now - t.at;
		public static implicit operator TimeSince( float ago ) => new() { at = Now - ago };
	}

	public class Scene
	{
		public bool IsEditor, IsDestroyed;
		public readonly List<Component> Components = new();
		public IEnumerable<T> GetAllComponents<T>() => Components.OfType<T>();
	}

	public sealed class Tags : HashSet<string> { public bool Has( string tag ) => Contains( tag ); }
	public sealed class GameObject
	{
		public bool IsDestroyed;
		public Tags Tags = new();
		public readonly List<Component> Parts = new();
		public GameObject Root => this;
		public T GetComponent<T>( bool disabled = false ) where T : class => Parts.OfType<T>().FirstOrDefault();
		public T Add<T>( T part ) where T : Component { part.GameObject = this; Parts.Add( part ); return part; }
	}

	public class Component
	{
		public bool Destroyed, Active = true;
		public GameObject GameObject;
		public Scene Scene;
		protected virtual void OnFixedUpdate() { }
		public void Tick() => OnFixedUpdate();
	}

	public struct SteamId { public long Value; public static explicit operator long( SteamId id ) => id.Value; }
	public sealed class Connection
	{
		public static readonly List<Connection> All = new();
		public Guid Id = Guid.NewGuid();
		public SteamId SteamId;
		public bool IsActive = true;
		public static Connection Find( Guid id ) => All.FirstOrDefault( c => c.Id == id );
	}
	public sealed class NetworkRef { public Connection Owner; }

	public sealed class BaseChair : Component
	{
		public Player Occupant;
		public int Ejected;
		public bool IsOccupied => Occupant is not null;
		public Player GetOccupant() => Occupant;
		public void Eject( Player player ) { Ejected++; Occupant = null; }
	}

	public sealed class FourWheelVehicle : Component { public BaseChair Seat; }
	public sealed class PlayerController : Component { public NetworkRef Network = new(); }
	public sealed class PlayerData : Component { }
	public sealed class Player : Component
	{
		public NetworkRef Network = new();
		public float Health = 100;
		public PlayerController Controller;
		public PlayerData PlayerData = new();
	}

	public class GameObjectSystem
	{
		public enum Stage { FinishFixedUpdate }
		protected Scene Scene;
		public Action Tick;
		public GameObjectSystem( Scene scene ) => Scene = scene;
		protected void Listen( Stage stage, int order, Action run, string name ) => Tick = run;
	}
}

namespace DarkRPNext
{
	[Flags] public enum DrnPartyPermission { None = 0, Vehicles = 1 }
	public static class DrnParties
	{
		public static readonly HashSet<(long Owner, long Actor)> Grants = new();
		public static bool Allows( long owner, long actor, DrnPartyPermission permission ) =>
			permission == DrnPartyPermission.Vehicles && Grants.Contains( (owner, actor) );
	}

	internal sealed class GarageBindings
	{
		public static GarageBindings Current = new();
		public long? Account;
		public bool Unreadable, Guest = false;
		public static GarageBindings Get( Scene scene ) => Current;
		public bool TryDriverRestriction( BaseChair seat, out long? account ) { account = Account; return !Unreadable; }
		public bool GuestMayDrive( GameManager manager, BaseChair seat, Connection caller ) => Guest;
	}
}

public sealed partial class GameManager
{
	public static GameManager Current;
	public Scene Scene;
	internal bool changingGarage = false, editingGarageGuest = false;
	public Player Live;
	public bool Ready = true;
	private bool ProfileReady( Connection caller ) => Ready;
	private Player FindLivePlayer( Connection caller ) => Live;
	private bool IsCurrentPlayerData( PlayerData data, Connection caller ) => true;
	internal static bool Admit( BaseChair seat, PlayerController controller ) => CanEnterGarageDriverSeat( seat, controller );
}

// R-56: what the copied grant methods touch. The book here only counts cars.
namespace DarkRPNext
{
	public enum OwnedVehicleResult { Applied, Refused, Full, Failed }
	public enum OwnedVehicleKind { Grant }
	internal static class OwnedVehicleModels { public static object Find( string id ) => id is "drn.buggy" or "drn.ambulance" ? id : null; }
	internal sealed class CarBook
	{
		public readonly Dictionary<Guid, string> Cars = new();
		public OwnedVehicleResult Append( OwnedVehicleKind kind, Guid car, string model, Guid receipt, long actor, int limit )
		{
			Cars[car] = model;
			return OwnedVehicleResult.Applied;
		}
	}
	internal static class RpConfig
	{
		public static Config Current = new();
		public sealed class Config
		{
			public readonly HashSet<string> Off = new();
			public bool VehicleDisabled( string id ) => Off.Contains( id );
		}
	}
}

public sealed partial class GameManager
{
	internal const int OwnedVehicleLimit = 3;
	internal readonly CarBook Garage = new();
	private CarBook OwnedBook( long account ) => Garage;
	private static Guid DerivedCarId( Guid receipt ) => receipt;
	internal static OwnedVehicleResult Grant( string model ) => GrantVehicle( 1, model, Guid.NewGuid(), 0, out _ );
	internal static OwnedVehicleResult CanGrant( string model ) => CanGrantVehicle( 1, model );
}
