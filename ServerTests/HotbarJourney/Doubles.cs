// Stand-ins for the engine and the screens around the hotbar. Keys are pressed by name; actions come from Input.config.
using System.Text.Json;
using Sandbox;
using Sandbox.UI;
using DarkRPNext;
using DarkRPNext.Client;

namespace Sandbox
{
	class Scene
	{
		public readonly List<object> Components = new();
		public T Get<T>() where T : class => Components.OfType<T>().FirstOrDefault();
		public IEnumerable<T> GetAllComponents<T>() => Components.OfType<T>();
	}
	static class Game { public static readonly Cookies Cookies = new(); public static Scene ActiveScene; public static bool IsMainMenuVisible; }
	sealed class Cookies
	{
		public readonly Dictionary<string, string> Store = new();
		public T Get<T>( string key, T fallback ) => Store.TryGetValue( key, out var value ) ? (T)(object)value : fallback;
		public void Set<T>( string key, T value ) => Store[key] = (string)(object)value;
	}
	sealed class Connection { public static Connection Local; public SteamIdValue SteamId; }
	struct SteamIdValue { public long Value; }
	static class Log { public static void Warning( string text ) { } }
	static class Application { public static ulong FrameCount; public static bool IsDedicatedServer => false; }
	struct RealTimeSince { public static implicit operator RealTimeSince( float v ) => default; public static implicit operator float( RealTimeSince v ) => 2f; }
	static class Mouse { public static bool Active; }
	sealed record ActionInfo( string Name );

	static class Input
	{
		public static readonly HashSet<string> Held = new( StringComparer.OrdinalIgnoreCase ), Fresh = new( StringComparer.OrdinalIgnoreCase );
		public static bool UsingController, Suppressed, EscapePressed;
		private static readonly Dictionary<string, string> Bound = Read();

		private static Dictionary<string, string> Read()
		{
			using var file = JsonDocument.Parse( File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "input", "Input.config" ) ) );
			return file.RootElement.GetProperty( "Actions" ).EnumerateArray().ToDictionary(
				a => a.GetProperty( "Name" ).GetString(), a => a.GetProperty( "KeyboardCode" ).GetString(), StringComparer.OrdinalIgnoreCase );
		}

		private static bool Any( HashSet<string> keys, string action ) => Bound.TryGetValue( action, out var key ) && keys.Contains( key );
		public static bool Down( string action ) => Any( Held, action );
		public static bool Pressed( string action ) => Any( Fresh, action );
		public static string GetButtonOrigin( string action, bool glyph = false ) => Bound.TryGetValue( action, out var key ) ? key : "";

		public static class Keyboard
		{
			public static bool Down( string key ) => Held.Contains( key );
			public static bool Pressed( string key ) => Fresh.Contains( key );
			public static IEnumerable<ActionInfo> GetBoundActions( string[] buttons ) => Array.Empty<ActionInfo>();
		}
	}
}

namespace Sandbox.UI
{
	class Panel { public bool IsDeleting; }
	class TextEntry : Panel { }
	static class InputFocus { public static Panel Current, Next; }
}

namespace Sandbox.Utility
{
	static class Steam { public static SteamIdValue SteamId; }
}

namespace DarkRPNext.Client
{
	static class Appearance
	{
		public const int Original = 1;
		public static bool Valid( int preset ) => preset is > 0 and < 10;
	}
	static class DrnKeyCapture { public static bool HoldsKeys; }
	static class SpawnMenuHost { public static bool IsOpen; }
	class Inventory { public static bool IsOpen; }
	class DrnScoreboard { }
	class CityOverlay
	{
		public static CityOverlay Open;
		public static CityOverlay ActiveOverlay( Scene scene ) => Open;
	}
	class PrivateReplies { public bool HandlesInput; }
	static class DrnFocus { public static bool Has = true; }
	enum HudElement { Inventory }
	static class Hud { public static bool IsVisible( HudElement element ) => true; }

	class PlayerInventory
	{
		public readonly List<BaseCombatWeapon> Weapons = new();
		public BaseCombatWeapon ActiveWeapon;
		public int Switches;
		public void SwitchWeapon( BaseCombatWeapon weapon ) { ActiveWeapon = weapon; Switches++; }
	}
	class BaseCombatWeapon { public string Key; public PlayerInventory Inventory; }
	class Toolgun : BaseCombatWeapon { }
	static class Valid
	{
		public static bool IsValid( this BaseCombatWeapon weapon ) => weapon != null;
		public static bool IsValid( this DrnScoreboard board ) => board != null;
		public static bool IsValid( this Inventory inventory ) => inventory != null;
	}
	static class DrnShortcuts
	{
		public static BaseCombatWeapon Owned( PlayerInventory inventory, string key ) => inventory.Weapons.FirstOrDefault( w => w.Key == key );
	}

	// The host's answer at once: a bar switch is DrnLayout's own edit, a slot use is recorded.
	static class DrnLoadout
	{
		public static DrnLayout Layout = new();
		public static bool Ready = true;
		public static int Generation = 1;
		public static readonly List<string> Used = new();
		public static bool Send( string action, int a = 0, int b = 0, string key = "" )
		{
			if ( action == "use" ) Used.Add( $"{a} {key}" );
			else Layout = Layout.Edit( action, a, b, key, _ => true ) ?? throw new Exception( "rejected edit " + action );
			return true;
		}
	}

	// The HUD mount's own state around the copied members.
	sealed partial class Hotbar
	{
		public Scene Scene;
		public PlayerInventory inventory;
		private BaseCombatWeapon[] sources = new BaseCombatWeapon[DrnLayout.Width];
		private BaseCombatWeapon equipped;
		private readonly List<BaseCombatWeapon> weaponHistory = new();
		private int generation;
		private bool keyboard, pointer, swapping;
		private ulong lastAction;
		private void RevealBar() { }
		private bool CurrentInventory( out PlayerInventory current ) { current = inventory; return current != null; }

		// One frame: the HUD refreshes what each slot holds, then reads the keys.
		public void Frame()
		{
			Application.FrameCount++;
			RememberActiveWeapon();
			equipped = inventory.ActiveWeapon;
			generation = DrnLoadout.Generation;
			for ( var i = 0; i < sources.Length; i++ ) sources[i] = WeaponAt( i );
			ReadShortcut();
		}
	}
}
