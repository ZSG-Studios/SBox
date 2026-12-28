// Small doubles for the real DrnArrival.cs: scene, connection state, one screen object and its panel. No engine.
namespace Sandbox
{
	public static class Log { public static List<string> Warnings = new(); public static void Warning( string m ) => Warnings.Add( m ); }
	public static class Application { public static bool IsDedicatedServer; }
	public static class Networking { public static bool IsClient = true; }
	public static class Game { public static Scene ActiveScene; public static bool IsOnMenu; }
	public static class LoadingScreen { public static bool IsVisible; }
	public static class Clock { public static double Now; }

	public struct RealTimeSince
	{
		private double from;
		public static implicit operator RealTimeSince( int ago ) => new() { from = Clock.Now - ago };
		public static implicit operator float( RealTimeSince t ) => (float)(Clock.Now - t.from);
	}

	public interface ISceneLoadingEvents { void AfterLoad( Scene scene ) { } }
	public enum Stage { FinishUpdate }
	public class GameObjectSystem
	{
		public readonly Scene Scene;
		public Action Tick;
		public GameObjectSystem( Scene scene ) => Scene = scene;
		protected void Listen( Stage stage, int order, Action action, string name ) => Tick = action;
		public virtual void Dispose() { }
	}

	public static class Validity
	{
		public static bool IsValid( this Scene s ) => s is not null;
		public static bool IsValid( this GameObject g ) => g is { IsDestroyed: false };
		public static bool IsValid( this Component c ) => c is not null && c.GameObject is not { IsDestroyed: true };
		public static bool IsValid( this UI.Panel p ) => p is not null && !p.Deleted;
	}

	public class Scene { public bool IsEditor, IsDestroyed; public List<GameObject> Objects = new(); }
	[Flags] public enum GameObjectFlags { None = 0, NotSaved = 1, NotNetworked = 2 }
	public class Component { public GameObject GameObject; }
	public class GameObject
	{
		public bool IsDestroyed;
		public GameObjectFlags Flags;
		public List<Component> All = new();
		public GameObject() { }
		public GameObject( bool enabled, string name ) => Game.ActiveScene.Objects.Add( this );
		public T AddComponent<T>() where T : Component, new() { var c = new T { GameObject = this }; All.Add( c ); return c; }
		public void Destroy() { IsDestroyed = true; foreach ( var p in All.OfType<ScreenPanel>() ) if ( p.Root is not null ) p.Root.Deleted = true; }
	}
	public class ScreenPanel : Component
	{
		public static bool NotReady;
		public int ZIndex;
		public UI.Panel Root;
		public UI.Panel GetPanel() => NotReady ? null : Root ??= new UI.Panel();
	}
}

namespace Sandbox.UI
{
	public enum PointerEvents { All, None }
	public class PanelStyle { public PointerEvents PointerEvents; }
	public class Sheets { public List<string> Loaded = new(); public void Load( string path ) => Loaded.Add( path ); }
	public class Panel
	{
		public bool Deleted;
		public List<Panel> Children = new();
		public PanelStyle Style = new();
		public Sheets StyleSheet = new();
		public T AddChild<T>() where T : Panel, new() { var p = new T(); Children.Add( p ); return p; }
	}
}

public class Player
{
	public static Player Local;
	public bool Active = true;
	public Sandbox.Scene Scene;
	public Sandbox.GameObject GameObject = new();
	public static Player FindLocalPlayer() => Local;
}
public static class PlayerValidity { public static bool IsValid( this Player p ) => p is not null && !p.GameObject.IsDestroyed; }

namespace DarkRPNext.Client
{
	public static class DrnHudMount { public static bool HudComplete = true; public static bool Complete( Sandbox.Scene scene ) => HudComplete; }
	public class DrnJoiningView : Sandbox.UI.Panel { public bool Arriving, UseWordmark; }
}
