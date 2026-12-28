// The real DrnEngineKeys and DrnControls over a stand-in keyboard and action table: a rebound hotbar slot (and the drop key)
// reaches the s&box action every hotbar reads, the old key stops, Off silences it, and a typing player presses nothing (D-30, D-31).
using System.Reflection;
using Sandbox;
using Sandbox.UI;
using DarkRPNext.Client;

namespace Sandbox
{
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
		public static readonly HashSet<string> Held = new(), Actions = new(), Fresh = new();
		public static bool UsingController;
		public static Vector3 AnalogMove;
		public static class Keyboard
		{
			public static bool Down( string key ) => Held.Contains( key );
			public static bool Pressed( string key ) => Held.Contains( key );
			public static IEnumerable<ActionInfo> GetBoundActions( string[] buttons ) => Array.Empty<ActionInfo>();
		}
		public static void Clear( string action ) { Actions.Remove( action ); Fresh.Remove( action ); }
		public static void SetAction( string action, bool down ) { Actions.Add( action ); Fresh.Add( action ); }
		public static bool Down( string action ) => Actions.Contains( action );
		public static bool Pressed( string action ) => Fresh.Contains( action );
		// Input.config: slot N is on digit N, Drop on G.
		public static string GetButtonOrigin( string action, bool glyph ) => action == "Drop" ? "G" : action is "SlotNext" or "SlotPrev" ? "" : action.StartsWith( "Slot" ) ? action[4..] : "";
	}
}

namespace Sandbox.UI
{
	class Panel { }
	class TextEntry : Panel { }
	static class InputFocus { public static Panel Current, Next = null; }
}

namespace DarkRPNext.Client
{
	static class DrnKeyCapture { public static bool HoldsKeys = false; }
	// The real test lives in World/DrnUsePrompt and ServerTests/InputOrder runs it; here one switch stands for it.
	static class DrnUsePrompt { public static bool Owned; public static bool OtherUiOwnsHint( Scene scene ) => Owned; }
}

static class GameManager
{
	public static int Drops;
	public static void RequestHeldWeaponDrop( Guid request ) => Drops++;
}

static class EngineDriveChecks
{
	internal static void Run( Action<bool, string> check )
	{
		Connection.Local = new Connection { SteamId = new SteamIdValue { Value = 76561198000000003 } };
		Game.ActiveScene = new Scene();
		var type = typeof( DrnControls ).Assembly.GetType( "DarkRPNext.Client.DrnEngineKeys" );
		var system = Activator.CreateInstance( type, Game.ActiveScene );
		var apply = type.GetMethod( "Apply", BindingFlags.NonPublic | BindingFlags.Instance );
		// One frame: the engine first fills the actions from Input.config, then our system runs.
		void Frame( params string[] keys )
		{
			Input.Held.Clear(); Input.Actions.Clear(); Input.Fresh.Clear();
			foreach ( var key in keys )
			{
				// The wheel and mouse buttons are not keyboard keys: the engine only presses its action.
				if ( key.StartsWith( "MWHEEL" ) || key == "MOUSE4" ) { Input.SetAction( key == "MWHEELDOWN" ? "SlotNext" : key == "MWHEELUP" ? "SlotPrev" : "invprev", true ); continue; }
				Input.Held.Add( key );
				var own = key == "G" ? "Drop" : key.Length == 1 && char.IsDigit( key[0] ) ? "Slot" + key : null;
				if ( own != null ) Input.SetAction( own, true );
			}
			apply.Invoke( system, null );
		}

		Frame( "3" );
		check( Input.Down( "Slot3" ), "unchanged slots stay on their Input.config keys" );

		// K is free by default, so each slot in turn moves there and back.
		DrnSettingsDraft draft;
		for ( var i = 0; i < 10; i++ )
		{
			var id = (DrnControl)((int)DrnControl.HotbarSlot1 + i);
			var digit = ((i + 1) % 10).ToString();
			var action = "Slot" + digit;
			draft = DrnPlayerSettings.Begin( () => true );
			draft.Reset( DrnSettingGroup.Controls );
			draft.SetChord( id, new DrnChord( "K", false ) );
			check( DrnPlayerSettings.Apply( draft ) == DrnApplyResult.Saved, $"slot {i + 1} rebinds to K" );
			DrnPlayerSettings.Cancel( draft );
			Frame( "K" );
			check( Input.Down( action ) && Input.Actions.Count( a => a.StartsWith( "Slot" ) ) == 1, $"K drives {action} and no other slot" );
			Frame( digit );
			check( !Input.Down( action ), $"the old digit no longer drives {action}" );
		}

		draft = DrnPlayerSettings.Begin( () => true );
		draft.Reset( DrnSettingGroup.Controls );
		draft.SetChord( DrnControl.HotbarSlot1, new DrnChord( "K", false ) );
		DrnPlayerSettings.Apply( draft );
		DrnPlayerSettings.Cancel( draft );
		InputFocus.Current = new TextEntry();
		Frame( "K" );
		check( !Input.Down( "Slot1" ), "typing in a text field presses no slot" );
		InputFocus.Current = null;

		Frame( "G" );
		check( GameManager.Drops == 1, "the default drop key asks the host once" );
		draft = DrnPlayerSettings.Begin( () => true );
		draft.SetChord( DrnControl.Drop, new DrnChord( "L", false ) );
		draft.SetChord( DrnControl.HotbarSlot1, DrnChord.Off );
		check( DrnPlayerSettings.Apply( draft ) == DrnApplyResult.Saved, "drop moves to L, slot 1 off" );
		DrnPlayerSettings.Cancel( draft );
		Frame( "G" );
		check( GameManager.Drops == 1, "the old drop key no longer drops" );
		Frame( "L" );
		check( GameManager.Drops == 2, "the new drop key does" );
		DrnUsePrompt.Owned = true;
		Frame( "L" );
		check( GameManager.Drops == 2 && !Input.Pressed( "Drop" ), "with a menu open the drop key drops nothing, for Sandbox either" );
		DrnUsePrompt.Owned = false;
		Frame( "1" );
		check( !Input.Down( "Slot1" ), "Off silences the slot, its own key included" );

		// U2-26: the mouse wheel moves through the hotbar by default, and can be moved to a key or turned off.
		void Save( DrnControl id, DrnChord chord, string what )
		{
			var edit = DrnPlayerSettings.Begin( () => true );
			edit.SetChord( id, chord );
			check( DrnPlayerSettings.Apply( edit ) == DrnApplyResult.Saved, what );
			DrnPlayerSettings.Cancel( edit );
		}
		draft = DrnPlayerSettings.Begin( () => true );
		draft.Reset( DrnSettingGroup.Controls );
		DrnPlayerSettings.Apply( draft );
		DrnPlayerSettings.Cancel( draft );
		foreach ( var (id, wheel, other, action) in new[] {
			(DrnControl.HotbarNext, "MWHEELDOWN", "MWHEELUP", "SlotNext"), (DrnControl.HotbarPrevious, "MWHEELUP", "MWHEELDOWN", "SlotPrev"), (DrnControl.HotbarLast, "MOUSE4", "MWHEELUP", "invprev") } )
		{
			var definition = DrnControlCatalog.Find( id );
			check( definition.EngineAction == action && definition.Default.Key == wheel && definition.Group == "Hotbars"
				&& definition.Default.Label.StartsWith( "Mouse " ), $"{action} is listed under Hotbars with the mouse as its default" );
			check( DrnControlCatalog.Accepts( definition, definition.Default ) && DrnControlCatalog.Accepts( definition, DrnChord.Off )
				&& !DrnControlCatalog.Accepts( definition, new DrnChord( other, false ) )
				&& !DrnControlCatalog.Accepts( DrnControlCatalog.Find( DrnControl.HotbarSlot1 ), definition.Default )
				&& !DrnControlCatalog.Accepts( DrnControlCatalog.Find( DrnControl.City ), definition.Default )
				&& !DrnControlCatalog.Keys.Contains( wheel ), "only this control takes this wheel direction" );
			Frame( wheel );
			check( Input.Pressed( action ), $"the wheel drives {action} by default" );

			Save( id, new DrnChord( "K", false ), $"{action} rebinds to K" );
			Frame( "K" );
			check( Input.Pressed( action ), $"K drives {action}" );
			Frame( wheel );
			check( !Input.Pressed( action ), $"the wheel no longer drives {action}" );

			Save( id, DrnChord.Off, $"{action} turns off" );
			Frame( wheel );
			check( !Input.Pressed( action ), $"Off silences the wheel for {action}" );

			Input.UsingController = true;
			Frame( wheel );
			check( Input.Pressed( action ), "a controller keeps the engine's own bindings" );
			Input.UsingController = false;

			// Put back: a default is not stored, so the engine has the wheel again.
			Save( id, definition.Default, $"{action} goes back to the wheel" );
			Frame( wheel );
			check( Input.Pressed( action ), $"the wheel drives {action} again" );
		}
		var defaults = DrnControlCatalog.Every.ToDictionary( d => d.Id, d => d.Default );
		check( !DrnControlCatalog.FindConflicts( defaults, c => c.Key == "MWHEELDOWN" ? new[] { "SlotNext" } : c.Key == "MWHEELUP" ? new[] { "SlotPrev" } : c.Key == "MOUSE4" ? new[] { "invprev" } : Array.Empty<string>() )
			.Any( c => c.Control is DrnControl.HotbarNext or DrnControl.HotbarPrevious or DrnControl.HotbarLast ), "the defaults clash with nothing" );
		Connection.Local = null;
	}
}
