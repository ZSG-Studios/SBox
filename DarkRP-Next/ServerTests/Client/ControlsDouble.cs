// Double for the runtime side of the controls settings (Code/Roleplay/Configuration/Preferences/DrnControls.cs),
// which reads DrnPlayerSettings and conflict detection. The pure model (DrnControl, DrnChord, DrnControlCatalog)
// is compiled from DrnControls.Model.cs. Bindings are the catalog defaults (M for the city menu, P for replies)
// unless a check overrides them. Pressed follows the real rules on the suite's Input.Keyboard double:
// Ready only, no Settings · Controls key capture (DrnKeyCapture, compiled as it is), no text field focused, exact key, no Ctrl/Shift, Alt as the chord says.
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client
{
	public enum DrnControlState { Ready, Off, Conflict, ConsoleOnly, Unavailable }

	public static class DrnControls
	{
		internal static readonly Dictionary<DrnControl, DrnChord> Overrides = new();
		internal static readonly Dictionary<DrnControl, DrnControlState> States = new();

		public static DrnChord Binding( DrnControl control ) =>
			Overrides.TryGetValue( control, out var chord ) ? chord : DrnControlCatalog.Find( control ).Default;

		public static DrnControlState State( DrnControl control )
		{
			if ( States.TryGetValue( control, out var state ) ) return state;
			if ( Input.UsingController ) return DrnControlState.Unavailable;
			if ( Binding( control ).IsOff ) return DrnControlState.Off;
			// Real conflict rules (duplicates, F-keys console-only, game actions) over the keyboard double's bindings.
			var bindings = DrnControlCatalog.All.ToDictionary( d => d.Id, d => Binding( d.Id ) );
			var conflict = DrnControlCatalog.FindConflicts( bindings, GameActions ).FirstOrDefault( c => c.Control == control );
			return conflict == null ? DrnControlState.Ready
				: conflict.Kind == DrnConflictKind.ConsoleOnly ? DrnControlState.ConsoleOnly : DrnControlState.Conflict;
		}

		public static IReadOnlyList<string> GameActions( DrnChord chord ) =>
			chord.IsOff ? [] : Input.Keyboard.GetBoundActions( chord.Alt ? [chord.Key, "ALT"] : [chord.Key] );

		public static string Label( DrnControl control ) => State( control ) == DrnControlState.Ready ? Binding( control ).Label : "";

		public static string Labels( params DrnControl[] controls ) =>
			string.Join( " or ", controls.Select( Label ).Where( l => l.Length > 0 ) );

		public static bool AltHeld => Down( "ALT", "RALT" );

		public static bool Pressed( DrnControl control )
		{
			if ( DrnKeyCapture.HoldsKeys || State( control ) != DrnControlState.Ready || Typing ) return false;
			var chord = Binding( control );
			if ( !Input.Keyboard.Pressed( chord.Key ) ) return false;
			if ( Down( "CTRL", "RCTRL" ) || Down( "SHIFT", "RSHIFT" ) ) return false;
			return chord.Alt == AltHeld;
		}

		// Settings a0e15f3: hold-to-use keys and "any shortcut" reads, same rules as Pressed (no Ctrl/Shift test, as the real one).
		public static bool Held( DrnControl control )
		{
			if ( DrnKeyCapture.HoldsKeys || State( control ) != DrnControlState.Ready || Typing ) return false;
			var chord = Binding( control );
			return Input.Keyboard.Down( chord.Key ) && chord.Alt == AltHeld;
		}

		public static bool AnyPressed() => DrnControlCatalog.All.Any( d => Pressed( d.Id ) );
		public static bool AnyHeld() => DrnControlCatalog.All.Any( d => Held( d.Id ) );

		private static bool Typing => InputFocus.Current is TextEntry || InputFocus.Next is TextEntry;

		private static bool Down( string left, string right ) => Input.Keyboard.Down( left ) || Input.Keyboard.Down( right );
	}

	// Same as DrnMenuShell.Navigation.cs, which the suite doesn't compile (it overrides engine focus navigation).
	public partial class DrnMenuShell
	{
		private static bool CityKeyPressed => DrnControls.Pressed( DrnControl.City ) || DrnControls.Pressed( DrnControl.CityAlternate );
	}
}
