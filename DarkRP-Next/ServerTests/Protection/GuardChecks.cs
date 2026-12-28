#if !ENGINE
using System.Reflection;
using DarkRPNext;

// Toolgun, inventory and refusal delivery as DrnToolSelectionGuard and DrnBuildAccess.AdmitsSelection see them.
public sealed class Toolgun : Component
{
	internal readonly List<ToolMode> Modes = [];
	internal ToolMode Current;
	public ToolMode GetCurrentMode() => Current is { Destroyed: false } ? Current : null;
	public T GetMode<T>() where T : ToolMode => Modes.OfType<T>().FirstOrDefault( x => !x.Destroyed );
	public IEnumerable<T> GetComponents<T>( bool disabled ) where T : ToolMode => Modes.OfType<T>().Where( x => !x.Destroyed );
}
public sealed class PlayerInventory : Component
{
	internal Toolgun Gun;
	public T GetWeapon<T>() where T : class => Gun as T;
}
// The operator's tool file has its own checks (Safeguard/ToolAccessChecks); here one tool can be barred by hand.
internal static class DrnToolAccess
{
	internal static readonly Dictionary<string, DrnBuildRefusal> Barred = [];
	internal static DrnBuildRefusal Check( string tool, Connection who ) => Barred.GetValueOrDefault( tool );
}
public sealed class SpawnerTool : ToolMode { public ISpawner Spawner { get; set; } }
public sealed class SelectTool : ToolMode { }
public sealed class TrailTool : ToolMode { }
public sealed class DuplicatorTool : ToolMode { }
public partial class Scene
{
	internal readonly List<Component> Held = [];
	public IEnumerable<T> GetAllComponents<T>() => Held.OfType<T>();
}
public static partial class Game
{
	public static class TypeLibrary
	{
		public static IEnumerable<global::TypeLibrary.Info> GetTypes<T>() => typeof( T ).Assembly.GetTypes()
			.Where( t => typeof( T ).IsAssignableFrom( t ) ).Select( t => new global::TypeLibrary.Info( t ) );
	}
}
namespace DarkRPNext
{
	// Wire values as in BuildAccess/Shared/DrnBuildRefusal.cs; delivery is recorded instead of sent.
	public enum DrnBuildRefusal { None = 0, BuildingOff = 1, ToolNotApproved = 2 }
	public static class DrnBuildRefusals
	{
		internal static readonly List<(Connection Actor, DrnBuildRefusal Reason)> Sent = [];
		internal static void Send( Connection actor, DrnBuildRefusal reason ) => Sent.Add( (actor, reason) );
	}
}

// DrnToolSelectionGuard (cd756ce): every frame on the host, a toolgun's enabled mode that its owner may not use is
// switched off, so Building policy holds without an edit inside Sandbox's Toolgun.
internal static class GuardChecks
{
	internal static void Run( Player builder, Action<bool, string> check )
	{
		var scene = builder.Scene;
		var owner = builder.Owner;
		var priorScene = Game.ActiveScene;
		var priorDedicated = Application.IsDedicatedServer;
		Game.ActiveScene = scene;
		Application.IsDedicatedServer = true;
		var priorPawn = Player.Current;
		Player.Current = builder;
		var guard = new DrnToolSelectionGuard( scene );
		var tick = typeof( DrnToolSelectionGuard ).GetMethod( "Check", BindingFlags.NonPublic | BindingFlags.Instance );
		var inventory = new PlayerInventory { GameObject = builder.GameObject, Owner = owner };
		builder.GameObject.Components.Add( inventory );

		Toolgun Gun( Connection holder, ToolMode mode, bool held = true )
		{
			scene.Held.Clear();
			var gun = new Toolgun { GameObject = new GameObject { Scene = scene }, Owner = holder, Current = mode };
			gun.Modes.Add( mode );
			scene.Held.Add( gun );
			if ( held ) inventory.Gun = gun;
			return gun;
		}
		// One guard frame over a gun whose current mode is mode; true when the mode is still enabled.
		bool Kept( Connection holder, ToolMode mode, bool held = true )
		{
			Gun( holder, mode, held );
			tick.Invoke( guard, null );
			return mode.Enabled;
		}
		List<DrnBuildRefusal> Told( int from ) =>
			DrnBuildRefusals.Sent.Skip( from ).Where( s => s.Actor == owner ).Select( s => s.Reason ).ToList();

		var from = DrnBuildRefusals.Sent.Count;
		check( Kept( owner, new BuilderTool() ) && Kept( owner, new RemoverTool() ) && Told( from ).Count == 0,
			"guard: an approved mode held by its active owner is left enabled" );
		RpConfig.Current.Building = false;
		from = DrnBuildRefusals.Sent.Count;
		check( !Kept( owner, new BuilderTool() ) && Told( from ).SequenceEqual( [DrnBuildRefusal.BuildingOff] ),
			"guard: Building off switches the owner's mode off and tells them why" );
		RpConfig.Current.Building = true;
		// Sandbox puts every tool on each toolgun: one outside the policy is taken off before its owner can call it.
		bool Removed( Connection holder, ToolMode mode )
		{
			Kept( holder, mode );
			return mode.Destroyed && !mode.Enabled;
		}
		check( Removed( owner, new SelectTool() ) && Removed( owner, new TrailTool() ),
			"guard: a mode outside DrnToolPolicy (SelectTool, TrailTool) is taken off the toolgun" );
		check( Removed( owner, new LightTool() ), "guard: removed LightTool is taken off" );
		check( Removed( owner, new DuplicatorTool() ), "guard: removed DuplicatorTool, which checks no owner, is taken off" );
		check( !Kept( owner, new SpawnerTool() ) && Kept( owner, new SpawnerTool { Spawner = new PropSpawner() } ),
			"guard: SpawnerTool stays only while it carries an admitted payload" );
		check( !Kept( owner, new BuilderTool(), held: false ),
			"guard: an approved mode on a toolgun that is not the owner's inventory weapon is switched off" );
		Connection.All.Remove( owner );
		check( !Kept( owner, new BuilderTool() ), "guard: an owner without an active session loses the mode" );
		Connection.All.Add( owner );

		check( !Kept( null, new BuilderTool() ), "guard: an ownerless toolgun on a dedicated host is switched off" );
		Application.IsDedicatedServer = false;
		check( Kept( null, new BuilderTool() ) && Removed( null, new SelectTool() ),
			"guard: an ownerless toolgun on a listen host keeps an approved mode, and only those" );
		Application.IsDedicatedServer = true;
		Networking.IsHost = false;
		check( Kept( owner, new SelectTool() ), "guard: only the host runs the guard" );
		Networking.IsHost = true;

		scene.Held.Clear();
		builder.GameObject.Components.Remove( inventory );
		Player.Current = priorPawn;
		Application.IsDedicatedServer = priorDedicated;
		Game.ActiveScene = priorScene;
	}
}
#endif

// The pickup event the selection guard also listens to.
public sealed class PlayerPickupEvent { public Player Player; public Component Weapon; public bool Cancelled; }
public static class NetworkRefresh { public static void Refresh( this Component network, GameObject go ) { } }
public static partial class Global { public interface IPlayerEvents { void OnPlayerPickup( PlayerPickupEvent e ); } }
