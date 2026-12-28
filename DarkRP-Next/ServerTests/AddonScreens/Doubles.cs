// Small stand-ins for the engine types the startup, joining and introduction code uses. No engine, no rendering.
namespace Sandbox
{
	public static class Log { public static void Warning( string m ) { } }
	public static class Application { public static bool IsDedicatedServer; }
	public sealed class ConCmdAttribute : Attribute { public ConCmdAttribute( string name ) { } public string Help { get; set; } }
	public static class Networking
	{
		public static bool IsConnecting, IsActive;
		public static string ServerName, MapName;
		public static int Disconnects;
		public static void Disconnect() { Disconnects++; IsConnecting = false; IsActive = false; }
	}
	public sealed class Package { public string FullIdent; }
	public static class LoadingScreen
	{
		public static bool IsVisible;
		public static string Media, Title;
		public static Package Package;
		public static double? LoadFraction;
	}
	public static class Game
	{
		public static Scene ActiveScene = new();
		public static bool IsOnMenu = true;
		public static string Ident = "drn.darkrp_next";
		public static class Cookies
		{
			public static Dictionary<string, bool> Values = new();
			public static bool Get( string key, bool fallback ) => Values.TryGetValue( key, out var v ) ? v : fallback;
			public static void Set( string key, bool value ) => Values[key] = value;
		}
		public sealed class Overlay
		{
			public static bool Open;
			public static List<string> Shown = new();
			public bool IsOpen => Open;
			public static void ShowServerList( Modals.ServerListConfig c ) => Shown.Add( "servers:" + c.Ident );
			public static void ShowSettingsModal( string page ) => Shown.Add( "settings" );
			public static void ShowBinds() => Shown.Add( "controls" );
		}
	}
	public static class Input { public static string GetButtonOrigin( string action, bool ignore ) => null; }
	public struct RealTimeSince
	{
		public static implicit operator RealTimeSince( int ago ) => default;
		public static implicit operator float( RealTimeSince t ) => 0;
	}
	public class Scene { public bool IsEditor, IsDestroyed; }
	public readonly record struct SteamId( long Value );
	public class Connection { public static Connection Local; public bool IsActive = true; public Guid Id = Guid.NewGuid(); public SteamId SteamId = new( 7 ); }
	public class Component
	{
		public Scene Scene = Game.ActiveScene;
		public GameObject GameObject = new();
		public bool Active = true;
		public T GetComponent<T>() where T : class => GameObject.All.OfType<T>().FirstOrDefault();
		protected virtual void OnUpdate() { }
		protected virtual void OnDisabled() { }
		protected virtual void OnDestroy() { }
		public void Update() => OnUpdate();
		public void Disable() => OnDisabled();
	}
	public class PanelComponent : Component { public UI.Panel Panel; }
	public class GameObject { public List<object> All = new(); }
	public class Texture { public bool IsError => false; public int Width => 1; public int Height => 1; public static Texture Load( string path ) => new(); }
	public static class Validity
	{
		public static bool IsValid( this Scene s ) => s is not null;
		public static bool IsValid( this Component c ) => c is not null;
		public static bool IsValid( this UI.Panel p ) => p is not null && !p.IsDeleted;
		public static bool IsValid( this Texture t ) => t is not null;
	}
}

namespace Sandbox.Modals { public record ServerListConfig( string Ident ); }

namespace Sandbox.UI
{
	public enum PointerEvents { All, None }
	public enum DisplayMode { Flex, None }
	public struct Length { public static Length Percent( float v ) => default; }
	public class PanelStyle { public PointerEvents PointerEvents; public DisplayMode Display; public Length Width, Height; }
	public class Sheets { public List<string> Loaded = new(); public void Load( string path ) => Loaded.Add( path ); }
	public struct Rect { public float Width, Height; }
	public class Box { public Rect Rect, RectInner; }
	public record ButtonEvent( string Button ) { public bool StopPropagation { get; set; } }
	public static class InputFocus { public static Panel Current, Next; }

	public class Panel
	{
		private Panel parent;
		public bool IsDeleted, IsDeleting;
		public bool IsVisible => !IsDeleted && Style.Display != DisplayMode.None;
		public List<Panel> Children = new();
		public PanelStyle Style = new();
		public Sheets StyleSheet = new();
		public Box Box = new() { Rect = new() { Width = 1920, Height = 1080 }, RectInner = new() { Width = 1920, Height = 1080 } };
		public float ScaleFromScreen = 1;
		public Panel Parent { get => parent; set { parent?.Children.Remove( this ); parent = value; value?.Children.Add( this ); } }
		public IEnumerable<Panel> AncestorsAndSelf { get { for ( var at = this; at is not null; at = at.parent ) yield return at; } }
		public T AddChild<T>() where T : Panel, new() => new T { Parent = this };
		public void Delete( bool immediate ) { IsDeleting = IsDeleted = true; Parent = null; }
		public bool Focus() { InputFocus.Current = this; return true; }
		public void Blur() { if ( InputFocus.Current == this ) InputFocus.Current = null; if ( InputFocus.Next == this ) InputFocus.Next = null; }
		public virtual void Tick() { }
		public virtual void OnButtonTyped( ButtonEvent e ) { }
		public virtual void StateHasChanged() { }
		protected virtual int BuildHash() => 0;
		protected virtual void OnTreeFirstBuilt() { }
		public float ScrollOffset;
		public void SetClass( string name, bool on ) { }
	}
	public class Button : Panel { }
}

public class NetworkInfo { public Sandbox.Connection Owner; }
public class Player
{
	public static Player Local;
	public NetworkInfo Network = new();
	public static Player FindLocalPlayer() => Local;
}
public static class PlayerValidity { public static bool IsValid( this Player p ) => p is not null; }
public class GameManager { public static GameManager Current = new(); }

namespace DarkRPNext
{
	public static class DrnFocus { public static bool Has = true; }
}

namespace DarkRPNext.Client
{
	public static class DrnThemeSheet { public static bool ReducedMotion = false; }
	public static class DrnTheme
	{
		public record Palette( string Background = "", string Text = "", string Accent = "", string AccentInk = "", string Raised = "", string Panel = "", string Warning = "" );
		public static Palette Default = new();
		public static Palette ReadMenuPalette() => Default;
		public static int Revision;
	}
	public static class DrnPreJoinLook { public static bool HighContrast; public static float Scale = 1; public static string ScaleStyle() => ""; }
	public enum DrnControl { MoveForward, MoveLeft, MoveBackward, MoveRight, Use, City, HotbarSlot1, HotbarSlot10, HotbarSelect1, SpawnMenu, InspectMenu, Undo, ScoreboardHold }
	public static class DrnControls
	{
		public record Chord( string Label, bool IsOff );
		public static Dictionary<DrnControl, Chord> Bound = new();
		public static Chord Binding( DrnControl c ) => Bound.TryGetValue( c, out var b ) ? b : new( c.ToString(), false );
	}
	public static class DrnMenuKeys { public static bool CityPressed; }
	public static class DrnMenu { public static int Toggles; public static void Toggle() => Toggles++; }

	public class CityOverlay : Panel
	{
		public static CityOverlay Active;
		public Scene Scene = Game.ActiveScene;
		public Panel Panel = new();
		public Panel Sheet = new();
		public bool Closed, Interactive = true;
		protected static T Switch<T>( string name, bool onlyIfIdle = false ) where T : CityOverlay, new()
		{
			if ( onlyIfIdle && Active is not null ) return null;
			Active?.Close();
			var next = new T();
			Active = next;
			return next;
		}
		public static CityOverlay ActiveOverlay( Scene scene ) => Active;
		public bool CanInteract() => Interactive && !Closed;
		public void Close() { Closed = true; if ( Active == this ) Active = null; }
		private protected virtual bool SessionValid() => true;
		private protected virtual void ChangePage( int step ) { }
		private protected virtual void Activate() { }
		private protected virtual bool DismissLayer() => false;
		private protected virtual bool HandleShortcut() => false;
		protected virtual void OnUpdate() { }
	}
	public static class OverlayValidity { public static bool IsValid( this CityOverlay o ) => o is { Closed: false }; }
}
