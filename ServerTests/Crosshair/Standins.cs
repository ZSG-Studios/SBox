// Stand-ins for the engine: the cookie store and account, and the few reads the crosshair and controls make.
global using Color = Sandbox.Color;

namespace Sandbox
{
	public record struct Color( float r, float g, float b )
	{
		public string Hex => $"#{(int)(r * 255):X2}{(int)(g * 255):X2}{(int)(b * 255):X2}";
	}
	static class Game { public static readonly Cookies Cookies = new(); public static Scene ActiveScene = null; public static bool IsMainMenuVisible = false; }
	sealed class Cookies
	{
		public readonly Dictionary<string, string> Store = new();
		public T Get<T>( string key, T fallback ) => Store.TryGetValue( key, out var value ) ? (T)(object)value : fallback;
		public void Set<T>( string key, T value ) => Store[key] = (string)(object)value;
	}
	sealed class Connection { public static Connection Local; public SteamIdValue SteamId; }
	struct SteamIdValue { public long Value; }
	static class Log { public static void Warning( string text ) { } }
	static class Mouse { public static bool Active; }
	static class GamePreferences { public static bool DrawHud = true, DrawCrosshair = true; }
	[Flags] public enum HudElement { None = 0, Crosshair = 1, Vitals = 2 }
	class Scene { public bool IsEditor = false; }
	enum Stage { StartUpdate }
	class GameObjectSystem<T>
	{
		public Scene Scene { get; }
		protected GameObjectSystem( Scene scene ) => Scene = scene;
		protected void Listen( Stage stage, int order, Action action, string name ) { }
	}
	static class Application { public static bool IsDedicatedServer => false; }
	struct RealTimeSince { public static implicit operator RealTimeSince( float v ) => default; public static implicit operator float( RealTimeSince v ) => 2f; }
	record struct Vector3( float x, float y, float z );
	sealed record ActionInfo( string Name );
	static class Input
	{
		public static bool UsingController = false;
		public static Vector3 AnalogMove;
		public static class Keyboard
		{
			public static bool Down( string key ) => false;
			public static bool Pressed( string key ) => false;
			public static IEnumerable<ActionInfo> GetBoundActions( string[] buttons ) => Array.Empty<ActionInfo>();
		}
		public static void Clear( string action ) { }
		public static void SetAction( string action, bool down ) { }
		public static bool Down( string action ) => false;
		public static bool Pressed( string action ) => false;
		public static string GetButtonOrigin( string action, bool glyph ) => "";
	}

	// The pawn and weapon the HUD asks about.
	class Weapon { public bool IsValid = true; }
	static class Valid { public static bool IsValid( this Weapon w ) => w is { IsValid: true }; public static bool IsValid( this Player p ) => p is not null; }
	class IronSightsWeapon : Weapon { public bool IsAiming = false; }
	class SniperWeapon : Weapon { public bool IsScoped = false; }
	class PlayerInventory { public Weapon ActiveWeapon; }
	class Player
	{
		public static Player Local;
		public static Player FindLocalPlayer() => Local;
		public bool Active = true;
		public float Health = 100;
		public HudElement HiddenHud = default;
		public PlayerInventory Inventory = new();
		public T GetComponent<T>() where T : class => Inventory as T;
	}
}

namespace Sandbox.UI
{
	class Panel { protected virtual int BuildHash() => 0; }
	class TextEntry : Panel { }
	static class InputFocus { public static Panel Current = null, Next = null; }
}

namespace Sandbox.Utility
{
	static class Steam { public static SteamIdValue SteamId = default; }
}

namespace DarkRPNext.Client
{
	using Sandbox.UI;
	static class DrnUsePrompt { public static bool OtherUiOwnsHint( Sandbox.Scene scene ) => false; }
	static class Appearance { public const int Original = 1; public static bool Valid( int preset ) => preset is > 0 and < 10; }
	static class DrnKeyCapture { public static bool HoldsKeys = false; }
	static class DrnTheme { public static (string Accent, string Background) Current = ("#ACCENT", "#000000"); public static int Revision = 0; }
	internal sealed partial class DrnCrosshair : Panel
	{
		public bool Shown => Visible();
	}
}

static class GameManager
{
	public static void RequestHeldWeaponDrop( Guid request ) { }
}
