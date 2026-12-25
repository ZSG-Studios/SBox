// Stand-ins around the Inventory shortcut and the copied page members. A frame's keys are set by the test.
global using Sandbox;
using DarkRPNext.Client;

namespace Sandbox
{
	public class Scene
	{
		public bool IsLoading;
		public readonly List<object> Components = new();
		public T Get<T>() where T : class => Components.OfType<T>().FirstOrDefault();
		public IEnumerable<T> GetAllComponents<T>() => Components.OfType<T>();
	}
	public static class Application { public static ulong FrameCount; }
	public static class Mouse { public static bool Active; }
	public static class Game { public static LanguageStandin Language = new(); }
	public class LanguageStandin { public string SelectedCode = "en"; }
	public class Connection { public static Connection Local; public Guid Id = Guid.NewGuid(); public bool IsActive = true; public (long Value, int Unused) SteamId = (76561198000000015, 0); }
	public static class Input
	{
		public static bool UsingController, Suppressed;
		public static readonly HashSet<string> Held = new();
		public static bool Down( string action ) => Held.Contains( action );
		public static class Keyboard { public static bool Down( string key ) => Held.Contains( key ); }
	}
}

namespace Sandbox.UI
{
	public class Panel { }
	public class TextEntry : Panel { }
	public static class InputFocus { public static Panel Current, Next; }
}

namespace DarkRPNext.Client
{
	public enum DrnControl { Inventory, City }
	public enum DrnControlState { Off, Conflict, Ready }
	public readonly record struct DrnChord( string Key, bool Alt );
	public static class DrnControlCatalog { public static readonly (DrnControl Id, int Unused)[] All = { (DrnControl.Inventory, 0), (DrnControl.City, 0) }; }
	public static class DrnControls
	{
		public static DrnControlState Status = DrnControlState.Ready;
		public static DrnChord Chord = new( "I", false );
		public static bool Press, Hold, OtherHeld;
		public static DrnControlState State( DrnControl control ) => Status;
		public static DrnChord Binding( DrnControl control ) => Chord;
		public static bool Pressed( DrnControl control ) => Press;
		public static bool Held( DrnControl control ) => control == DrnControl.Inventory ? Hold : OtherHeld;
	}
	public static class DrnKeyCapture { public static bool HoldsKeys; }
	public static class DrnFocus { public static bool Has = true; }
	public static class DrnGuideKeys { public static bool Free = true; public static bool CityInputFree( Scene scene ) => Free; }
	public class DrnScoreboard { }
	public class DrnIntro { }
	public class PrivateReplies { public bool CoversEditor; }
	public static class CityOverlay { public static object Open; public static object ActiveOverlay( Scene scene ) => Open; }
	public static class DrnMenu
	{
		public static int Opened;
		public static bool Allow = true;
		public static List<string> Pages = new();
		public static bool ShowPage( string page ) { Pages.Add( page ); return true; }
		public static bool TryOpenInventoryShortcut() { if ( Allow ) Opened++; return Allow; }
	}
	public class Pawn { public bool IsDestroyed; public bool IsValid() => !IsDestroyed; }
	public class Player
	{
		public static Player Local;
		public static Player FindLocalPlayer() => Local;
		public bool Active = true;
		public Scene Scene;
		public Pawn GameObject = new();
		public NetworkStandin Network = new();
		public bool IsValid() => true;
		public class NetworkStandin { public Connection Owner; }
	}
	public class GameManager { public static GameManager Current; public static object LocalJobRevision = new(); }

	public static class Valid { public static bool IsValid( this DrnScoreboard board ) => board != null; }

	internal sealed partial class DrnMenuKeys
	{
		public Scene Scene;
		partial void CheckInventoryShortcut( ref bool opened );
		internal static ulong? toggledFrame;
		internal bool waitForUiPointerRelease;
		internal static void MarkToggle() => toggledFrame = Application.FrameCount;
		private bool CurrentScene( Scene scene ) => scene != null;
		private bool Available( Scene scene, object guide ) => true;
	}

	// The page's state, over the browser's public state.
	public static class DrnPage { public enum Status { Ready, Loading, Error } }
	public static class DrnInventoryFilters { public const string Favorites = "favorites"; }
	public static class DrnInventoryBrowser { public static bool Available, Busy; public static string Status = "", Query = "", Category = ""; }
	internal sealed partial class Page
	{
		internal bool itemsRequested = true;
		internal string category = "", query = "";
	}
}
