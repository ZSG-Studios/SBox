// Just enough engine for the nameplate switch and the HUD veto.
global using Sandbox;
using DarkRPNext.Client;

namespace Sandbox
{
	public static class Application { public static bool IsDedicatedServer; }
	public enum Stage { StartUpdate }
	[Flags] public enum FindMode { EverythingInSelf = 1 }
	[Flags] public enum ComponentFlags { NotSaved = 1, NotNetworked = 2 }
	public class Scene
	{
		public bool IsEditor;
		public readonly List<object> Components = new();
		public IEnumerable<T> GetAll<T>() => Components.OfType<T>();
		public T Get<T>() where T : class => Components.OfType<T>().FirstOrDefault();
		public bool IsValid() => true;
	}
	public class GameObjectSystem
	{
		public Scene Scene;
		protected GameObjectSystem( Scene scene ) => Scene = scene;
		protected void Listen( Stage stage, int order, Action action, string name ) { }
	}
	public class Component
	{
		public Scene Scene;
		public GameObject GameObject;
		public bool Enabled = true, Active = true;
		public ComponentFlags Flags;
		public bool IsValid() => true;
	}
	public class GameObject
	{
		public bool IsDestroyed;
		public ComponentList Components = new();
	}
	public class ComponentList
	{
		public readonly List<Component> All = new();
		public T Get<T>( FindMode mode ) where T : Component => All.OfType<T>().FirstOrDefault();
		public T Create<T>( bool enabled ) where T : Component, new()
		{
			var made = new T { Enabled = enabled };
			All.Add( made );
			return made;
		}
	}
	public class Player { public bool IsValid() => true; }
	[Flags] public enum HudElement { None = 0, Crosshair = 64, OwnerLabel = 256, Notices = 512 }
	public interface IHudEvents { void OnHudVisibility( ref HudElement hidden ); }
}

namespace Sandbox.UI
{
	public class Nameplate : Component { public Player Player; }
}

namespace DarkRPNext.Client
{
	public class DrnNameplate : Component { public Player Player; }
	public static class DrnNotices { public static bool Presenting; }
	public class DrnPlayerHud : Component { }
}
