using System;
using System.Collections.Generic;
using System.Linq;
#if !SERVER
using Sandbox;
using Sandbox.UI;
#endif

namespace DarkRPNext.Client;

public enum DrnControlState
{
	/// <summary>Bound, free and usable now.</summary>
	Ready,
	/// <summary>The player turned it off.</summary>
	Off,
	/// <summary>Another DarkRP Next shortcut or a game action uses the same chord. It does nothing.</summary>
	Conflict,
	/// <summary>Set to an F-key. F1–F12 never reach game input; only a console bind works. Explain gives the bind text.</summary>
	ConsoleOnly,
	/// <summary>Keyboard shortcuts are unavailable (controller in use, no local player). Use the menu route.</summary>
	Unavailable,
}

/// <summary>
/// Runtime side of the controls settings. Every DarkRP Next shortcut reads its key here instead of
/// a fixed string, so rebinding, conflicts and Off behave the same everywhere.
/// </summary>
public static class DrnControls
{
	public static DrnChord Binding( DrnControl control ) => DrnPlayerSettings.Chord( control );

	/// <summary>Key text for prompts, for example "P" or "Alt+1". Empty unless the shortcut is Ready.</summary>
	public static string Label( DrnControl control ) => State( control ) == DrnControlState.Ready ? Binding( control ).Label : "";

	/// <summary>Labels of every Ready key for a control group, for prompts like "P or F7".</summary>
	public static string Labels( params DrnControl[] controls ) =>
		string.Join( " or ", controls.Select( Label ).Where( l => l.Length > 0 ) );

	public static DrnControlState State( DrnControl control ) => Explain( control ).State;

	/// <summary>State plus the conflict that causes it, if any, for the settings screen.</summary>
	public static (DrnControlState State, DrnControlConflict Conflict) Explain( DrnControl control )
	{
#if SERVER
		return (DrnControlState.Unavailable, null);
#else
		if ( DrnPlayerSettings.Saved == null || Input.UsingController ) return (DrnControlState.Unavailable, null);
		var chord = Binding( control );
		if ( chord.IsOff ) return (DrnControlState.Off, null);
		var conflict = Conflicts().FirstOrDefault( c => c.Control == control );
		if ( conflict == null ) return (DrnControlState.Ready, null);
		return (conflict.Kind == DrnConflictKind.ConsoleOnly ? DrnControlState.ConsoleOnly : DrnControlState.Conflict, conflict);
#endif
	}

	/// <summary>
	/// True on the frame the shortcut's chord is pressed: exact modifiers, no text field focused,
	/// no controller, no conflict, no Settings · Controls key capture (DrnKeyCapture.HoldsKeys). Callers still apply their own screen and input-priority rules.
	/// </summary>
	public static bool Pressed( DrnControl control )
	{
#if SERVER
		return false;
#else
		try
		{
			if ( DrnKeyCapture.HoldsKeys || State( control ) != DrnControlState.Ready || Typing() ) return false;
			var chord = Binding( control );
			if ( !Input.Keyboard.Pressed( chord.Key ) ) return false;
			if ( Down( "CTRL", "RCTRL" ) || Down( "SHIFT", "RSHIFT" ) ) return false;
			return chord.Alt == AltHeld;
		}
		catch ( Exception ) { return false; }
#endif
	}

	/// <summary>True while the shortcut's chord is held, with the same rules as <see cref="Pressed"/>. For hold-to-use keys.</summary>
	public static bool Held( DrnControl control )
	{
#if SERVER
		return false;
#else
		try
		{
			if ( DrnKeyCapture.HoldsKeys || State( control ) != DrnControlState.Ready || Typing() ) return false;
			var chord = Binding( control );
			return Input.Keyboard.Down( chord.Key ) && chord.Alt == AltHeld;
		}
		catch ( Exception ) { return false; }
#endif
	}

	/// <summary>
	/// For DrnEngineKeys: true while an engine key's chosen key is down. Modifiers are ignored, as the engine ignores them
	/// (Shift+W still walks forward); off, a clash, a focused text field or a Settings key capture read as up.
	/// </summary>
	internal static bool EngineDown( DrnControl control )
	{
#if SERVER
		return false;
#else
		try
		{
			if ( DrnKeyCapture.HoldsKeys || State( control ) != DrnControlState.Ready || Typing() ) return false;
			return Input.Keyboard.Down( Binding( control ).Key );
		}
		catch ( Exception ) { return false; }
#endif
	}

	/// <summary>True on the frame any DarkRP Next shortcut is pressed (engine keys such as W or E excluded). Use it instead of listing keys by hand.</summary>
	public static bool AnyPressed() => DrnControlCatalog.All.Any( d => Pressed( d.Id ) );

	/// <summary>True while any DarkRP Next shortcut is held, for "wait until keys are released" checks.</summary>
	public static bool AnyHeld() => DrnControlCatalog.All.Any( d => Held( d.Id ) );

	/// <summary>
	/// True while Alt is held. Hotbar number keys must ignore their ordinary slot activation then,
	/// so Alt+1 selects bar 1 instead of using slot 1. Alt alone keeps walking and snapping.
	/// </summary>
	public static bool AltHeld
	{
		get
		{
#if SERVER
			return false;
#else
			try { return Down( "ALT", "RALT" ); }
			catch ( Exception ) { return false; }
#endif
		}
	}

	/// <summary>Player's s&amp;box actions bound to exactly this chord. Empty when free.</summary>
	public static IReadOnlyList<string> GameActions( DrnChord chord )
	{
#if SERVER
		return Array.Empty<string>();
#else
		if ( chord.IsOff ) return Array.Empty<string>();
		var buttons = chord.Alt ? new[] { chord.Key, "ALT" } : new[] { chord.Key };
		return Input.Keyboard.GetBoundActions( buttons ).Select( a => a.Name ).ToArray();
#endif
	}

#if !SERVER
	private static IReadOnlyList<DrnControlConflict> cached;
	private static int cachedRevision = -1;
	private static RealTimeSince cachedAge;

	/// <summary>Conflicts of the effective bindings. Game bindings are rechecked every second, as the player can change them in the options menu.</summary>
	public static IReadOnlyList<DrnControlConflict> Conflicts()
	{
		if ( cached != null && cachedRevision == DrnPlayerSettings.Revision && cachedAge < 1f ) return cached;
		var bindings = DrnControlCatalog.Every.ToDictionary( d => d.Id, d => Binding( d.Id ) );
		cached = DrnControlCatalog.FindConflicts( bindings, GameActions );
		cachedRevision = DrnPlayerSettings.Revision;
		cachedAge = 0;
		return cached;
	}

	private static bool Down( string left, string right ) => Input.Keyboard.Down( left ) || Input.Keyboard.Down( right );

	private static bool Typing() => InputFocus.Current is TextEntry || InputFocus.Next is TextEntry;
#endif
}
