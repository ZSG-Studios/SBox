using System;
using System.Collections.Generic;
using System.Linq;

namespace DarkRPNext.Client;

/// <summary>DarkRP Next shortcuts the player can rebind. Engine actions stay in ProjectSettings/Input.config.</summary>
public enum DrnControl
{
	City,
	CityAlternate,
	Inventory,
	PrivateReplies,
	PrivateRepliesAlternate,
	ScoreboardToggle,
	HotbarManage,
	HotbarSelect1,
	HotbarSelect2,
	HotbarSelect3,
	// Used only while the manage key is held. Append new controls at the end: the numbers are not stored, but keep them stable.
	HotbarCursorLeft,
	HotbarCursorRight,
	/// <summary>While managing hotbars: starts or cancels a swap (HUD a687f97).</summary>
	HotbarBarUp,
	/// <summary>Managing hotbars: picks the slot under the cursor.</summary>
	HotbarBarDown,
	// Engine keys (DrnControlCatalog.Engine): each drives one s&box action through DrnEngineKeys. Not in DrnControlCatalog.All.
	SpawnMenu,
	InspectMenu,
	ScoreboardHold,
	Use,
	HotbarSlot1,
	HotbarSlot2,
	HotbarSlot3,
	HotbarSlot4,
	HotbarSlot5,
	HotbarSlot6,
	HotbarSlot7,
	HotbarSlot8,
	HotbarSlot9,
	HotbarSlot10,
	MoveForward,
	MoveBackward,
	MoveLeft,
	MoveRight,
	Jump,
	Undo,
	Flashlight,
	View,
	Voice,
	Reload,
	Drop,
	Run,
	Walk,
	Duck,
	Noclip,
	Spray,
	Symmetry,
	Snap,
	Die,
	// DarkRP Next shortcuts again (in DrnControlCatalog.All): answer a doctor's care offer while it is shown.
	MedicalAccept,
	MedicalDecline,
	Emotes,
	HotbarClear,
	PartyMenu,
	Messages,
	// Engine keys for the mouse wheel over the hotbar (U2-26).
	HotbarNext,
	HotbarPrevious,
	// Engine key for the previous-item mouse button (U2-26).
	HotbarLast,
	Chat,
	// Keys an add-on reads itself (DrnControlCatalog.Addon); DrnAddonKeys hands them over.
	CircuitHelp,
	CircuitWireKeep,
	CircuitWireNext,
	CircuitWireClose,
}

/// <summary>One keyboard key, optionally with Alt. <see cref="Off"/> means no binding.</summary>
public readonly record struct DrnChord( string Key, bool Alt )
{
	public static readonly DrnChord Off = new( null, false );
	public bool IsOff => string.IsNullOrEmpty( Key );

	/// <summary>Text for prompts and the settings screen, for example "P" or "Alt+1". Empty when off.</summary>
	public string Label => IsOff ? "" : Alt ? $"Alt+{DrnControlCatalog.KeyLabel( Key )}" : DrnControlCatalog.KeyLabel( Key );

	/// <summary>Stored form: "off", "P" or "ALT+1".</summary>
	public string Encode() => IsOff ? "off" : Alt ? $"ALT+{Key}" : Key;

	public static bool TryParse( string text, out DrnChord chord )
	{
		chord = Off;
		if ( string.IsNullOrEmpty( text ) ) return false;
		if ( text == "off" ) return true;
		var alt = text.StartsWith( "ALT+", StringComparison.Ordinal );
		var key = alt ? text.Substring( 4 ) : text;
		if ( !DrnControlCatalog.Bindable( key ) || (alt && !DrnControlCatalog.IsDigit( key )) ) return false;
		chord = new DrnChord( key, alt );
		return true;
	}

	public override string ToString() => Encode();
}

/// <param name="Id">The control this row describes.</param>
/// <param name="SettingId">Setting key in the player settings record, such as <c>controls.city</c>.</param>
/// <param name="Label">English label for the settings screen.</param>
/// <param name="LabelKey">Localization key for <paramref name="Label"/>.</param>
/// <param name="Default">Chord used until the player picks another; <see cref="DrnChord.Off"/> when unbound.</param>
/// <param name="AltDigitsOnly">True when the control takes only Alt+digit chords, false when it takes only plain keys.</param>
/// <param name="Choices">The only chords allowed, encoded; null when any bindable key is allowed.</param>
/// <param name="Purpose">One sentence on what the shortcut does.</param>
/// <param name="Console">Console command that does the same thing, for <c>bind &lt;key&gt; &lt;command&gt;</c>. Null when none exists.</param>
/// <param name="EngineAction">For an engine key: the s&amp;box action (Input.config) it drives. Null for a DarkRP Next shortcut.</param>
/// <param name="Group">Settings · Controls card for an engine key (Menus, Hotbars, Building, World, Driving, Combat). Null for a shortcut.</param>
/// <param name="Shares">Engine keys with the same value may share a key without a Duplicate, as their actions did in Input.config (Spray and Symmetry on T, Walk and Snap on Alt). Null otherwise.</param>
public sealed record DrnControlDefinition( DrnControl Id, string SettingId, string Label, string LabelKey,
	DrnChord Default, bool AltDigitsOnly, IReadOnlyList<string> Choices, string Purpose, string Console = null,
	string EngineAction = null, string Group = null, string Shares = null )
{
	/// <summary>True for an engine key (Q, C, Tab, E, 1–0, driving, ...) that DrnEngineKeys applies to its s&amp;box action.</summary>
	public bool IsEngine => EngineAction != null;

	/// <summary>False for a key whose action nothing reads yet: it is not listed and raises no conflict. The key, its
	/// s&amp;box action and a saved binding stay, so the row comes back when the feature exists (Spray: nothing sprays).</summary>
	public bool Offered => Id != DrnControl.Spray;
}

public enum DrnConflictKind
{
	/// <summary>Two DarkRP Next shortcuts use the same chord. Apply is refused.</summary>
	Duplicate,
	/// <summary>The player's s&amp;box bindings already use this exact chord. The shortcut stays inactive.</summary>
	GameAction,
	/// <summary>
	/// An F-key. F1–F12 never reach game input, so the shortcut cannot fire from this setting.
	/// A warning only: Apply still saves. The player can use a console bind instead.
	/// </summary>
	ConsoleOnly,
}

public sealed record DrnControlConflict( DrnControl Control, DrnChord Chord, DrnConflictKind Kind,
	DrnControl? Other, IReadOnlyList<string> Actions )
{
	/// <summary>True when Apply is refused. Other kinds leave the shortcut inactive but still save.</summary>
	public bool Blocking => Kind == DrnConflictKind.Duplicate;

	public string Message => Kind switch
	{
		DrnConflictKind.Duplicate => $"{Chord.Label} is also set for {DrnControlCatalog.Find( Other.Value ).Label}.",
		DrnConflictKind.ConsoleOnly => DrnControlCatalog.Find( Control ).Console is { } command
			? $"{Chord.Label} never reaches the game, so this setting does nothing. To use it, open the console and run: bind {Chord.Key.ToLowerInvariant()} {command}"
			: $"{Chord.Label} never reaches the game, so this setting does nothing. Choose a letter or number key.",
		_ => $"{Chord.Label} is already bound to {string.Join( ", ", Actions )} in your game controls. This shortcut stays off until you choose another key.",
	};
}

public static class DrnControlCatalog
{
	// Letters, digits, arrows, Tab, Space, Delete, Backspace and F2–F9. Escape, the console key, F1 and F10–F12
	// belong to the platform or common overlays and are never offered. Enter only as the chat key's default.
	// F-keys never reach game input on sbox-public: they are offered only with a ConsoleOnly warning.
	private static readonly string[] functionKeys = { "F2", "F3", "F4", "F5", "F6", "F7", "F8", "F9" };

	internal static bool IsDigit( string key ) => key is { Length: 1 } && key[0] is >= '0' and <= '9';
	internal static bool IsLetter( string key ) => key is { Length: 1 } && key[0] is >= 'A' and <= 'Z';

	/// <summary>F-keys can only work through a console bind, never through game input.</summary>
	public static bool IsFunctionKey( string key ) => functionKeys.Contains( key );

	// Arrow keys, by their engine names. Offered for every plain-key control; the hotbar manage cursor defaults to them.
	private static readonly string[] arrowKeys = { "LEFTARROW", "RIGHTARROW", "UPARROW", "DOWNARROW" };

	internal static bool IsArrow( string key ) => arrowKeys.Contains( key );

	// Tab, Space, Delete and Backspace: the held scoreboard and jump/handbrake keep their usual keys, and hotbar clear defaults to Delete.
	private static readonly string[] wideKeys = { "TAB", "SPACE", "DEL", "BACKSPACE" };

	// Shift, Ctrl and Alt as plain single keys, for engine keys only (sprint, crouch, walk and the like): a DarkRP Next
	// shortcut ignores presses while Shift or Ctrl is held and uses Alt as its chord modifier, so it can't hold them.
	private static readonly string[] modifierKeys = { "SHIFT", "CTRL", "ALT" };

	/// <summary>Shift, Ctrl or Alt alone. Only engine keys accept them (<see cref="Accepts"/>).</summary>
	public static bool IsModifierKey( string key ) => modifierKeys.Contains( key );

	// The mouse wheel and the fourth mouse button, by their engine names. Never picked or captured: only the control that has one as its default may hold it.
	internal static bool IsMouse( string key ) => key is "MWHEELUP" or "MWHEELDOWN" or "MOUSE4";

	public static bool Bindable( string key ) => key == "ENTER" || IsMouse( key ) || IsDigit( key ) || IsLetter( key ) || IsArrow( key ) || wideKeys.Contains( key ) || modifierKeys.Contains( key ) || functionKeys.Contains( key );

	/// <summary>Readable key text: "Left arrow" for LEFTARROW, the key itself otherwise.</summary>
	public static string KeyLabel( string key ) => key switch
	{
		"LEFTARROW" => "Left arrow",
		"RIGHTARROW" => "Right arrow",
		"UPARROW" => "Up arrow",
		"DOWNARROW" => "Down arrow",
		"TAB" => "Tab",
		"ENTER" => "Enter",
		"SPACE" => "Space",
		"DEL" => "Delete",
		"BACKSPACE" => "Backspace",
		"SHIFT" => "Shift",
		"CTRL" => "Ctrl",
		"ALT" => "Alt",
		"MWHEELUP" => "Mouse wheel up",
		"MWHEELDOWN" => "Mouse wheel down",
		"MOUSE1" => "Left mouse",
		"MOUSE2" => "Right mouse",
		"MOUSE3" => "Middle mouse",
		"MOUSE4" => "Mouse button 4",
		"MOUSE5" => "Mouse button 5",
		_ => key,
	};

	/// <summary>Normal choices for the key picker: letters, then 1–9 and 0, then the arrow keys, Tab, Space, Delete and Backspace. No F-keys.</summary>
	public static IReadOnlyList<string> Keys { get; } = Array.AsReadOnly(
		Enumerable.Range( 'A', 26 ).Select( c => ((char)c).ToString() )
			.Concat( Enumerable.Range( 0, 10 ).Select( d => ((d + 1) % 10).ToString() ) ).Concat( arrowKeys ).Concat( wideKeys ).ToArray() );

	/// <summary>
	/// F2–F9, kept apart from <see cref="Keys"/>. A picker that shows them must label each one
	/// with <see cref="ChoiceLabel"/>, which marks it "needs console bind".
	/// </summary>
	public static IReadOnlyList<string> ConsoleBindKeys { get; } = Array.AsReadOnly( functionKeys.ToArray() );

	public const string ConsoleBindNote = "needs console bind";

	/// <summary>Picker text for a key: "P", or "F4 (needs console bind)".</summary>
	public static string ChoiceLabel( string key ) => IsFunctionKey( key ) ? $"{key} ({ConsoleBindNote})" : key;

	private static DrnControlDefinition Define( DrnControl id, string setting, string label, string defaultChord,
		string purpose, bool altDigits = false, string console = null, params string[] choices )
	{
		DrnChord.TryParse( defaultChord, out var chord );
		return new DrnControlDefinition( id, setting, label, "drn.settings." + setting, chord, altDigits,
			choices.Length == 0 ? null : Array.AsReadOnly( choices ), purpose, console );
	}

	// No default may use an F-key: F1–F12 never reach game input on sbox-public.
	public static IReadOnlyList<DrnControlDefinition> All { get; } = Array.AsReadOnly( new[]
	{
		Define( DrnControl.City, "controls.city", "City & Roleplay menu", "M", "Opens the city menu.", console: "rp_help" ),
		Define( DrnControl.CityAlternate, "controls.cityAlternate", "City menu (second key)", "off", "Second key for the city menu.", console: "rp_help" ),
		// Off by default: no silent takeover. Any plain key, like the other menu keys.
		Define( DrnControl.Inventory, "controls.inventory", "Inventory", "off", "Opens Inventory directly." ),
		Define( DrnControl.PartyMenu, "controls.party", "Party", "off", "Opens the Party page directly." ),
		Define( DrnControl.Messages, "controls.messages", "Messages", "off", "Opens the Messages page directly." ),
		Define( DrnControl.PrivateReplies, "controls.replies", "Private replies", "P", "Opens private replies when one arrives." ),
		Define( DrnControl.PrivateRepliesAlternate, "controls.repliesAlternate", "Private replies (second key)", "off",
			"Second key for private replies." ),
		Define( DrnControl.ScoreboardToggle, "controls.scoreboardToggle", "Toggle scoreboard", "O", "Opens or closes the scoreboard. Holding still works.", console: "rp_roster" ),
		Define( DrnControl.HotbarManage, "controls.hotbarManage", "Manage hotbars", "H", "Opens quick hotbar management." ),
		Define( DrnControl.HotbarSelect1, "controls.hotbar1", "Select hotbar 1", "ALT+1", "Uses hotbar 1. Alt alone still walks and snaps.", true ),
		Define( DrnControl.HotbarSelect2, "controls.hotbar2", "Select hotbar 2", "ALT+2", "Makes hotbar 2 active.", true ),
		Define( DrnControl.HotbarSelect3, "controls.hotbar3", "Select hotbar 3", "ALT+3", "Makes hotbar 3 active.", true ),
		Define( DrnControl.HotbarCursorLeft, "controls.hotbarLeft", "Hotbar cursor left", "LEFTARROW", "While managing hotbars: moves the cursor left." ),
		Define( DrnControl.HotbarCursorRight, "controls.hotbarRight", "Hotbar cursor right", "RIGHTARROW", "While managing hotbars: moves the cursor right." ),
		Define( DrnControl.HotbarBarUp, "controls.hotbarUp", "Hotbar swap", "UPARROW", "Managing hotbars: starts or cancels a slot swap." ),
		Define( DrnControl.HotbarBarDown, "controls.hotbarDown", "Hotbar pick slot", "DOWNARROW", "Managing hotbars: picks the slot under the cursor." ),
		Define( DrnControl.HotbarClear, "controls.hotbarClear", "Hotbar clear slot", "DEL", "While editing hotbars: clears the selected slot." ),
		// Y and J: free of every other default. Only act while a care offer is up (GameManager.LocalMedicalOffer).
		Define( DrnControl.MedicalAccept, "controls.medicalAccept", "Accept care offer", "Y", "Accepts a doctor's care offer while it is shown.", console: "rp_medical_accept" ),
		Define( DrnControl.MedicalDecline, "controls.medicalDecline", "Decline care offer", "J", "Declines a doctor's care offer while it is shown.", console: "rp_medical_decline" ) with { Shares = "j" },
		// I: the last letter no other default or check uses. Read with DrnControls.Held (Activities).
		Define( DrnControl.Emotes, "controls.emotes", "Emotes", "I", "Hold for the wheel. Release in the center to stop.", console: "rp_emotes" ),
	} );

	private static DrnControlDefinition EngineKey( DrnControl id, string setting, string label, string action, string defaultKey,
		string group, string purpose, string shares = null )
	{
		DrnChord.TryParse( defaultKey, out var chord );
		return new DrnControlDefinition( id, setting, label, "drn.settings." + setting, chord, false, null, purpose,
			EngineAction: action, Group: group, Shares: shares );
	}

	/// <summary>
	/// Engine keys: s&amp;box actions from ProjectSettings/Input.config that the player rebinds here like any shortcut.
	/// Each default is the action's Input.config key, so nothing changes until the player picks another. DrnEngineKeys
	/// applies a changed key every frame: it clears the action's own key and presses the action from the chosen one, so
	/// Sandbox and DarkRP Next code that reads <c>Input.Pressed( action )</c> follows the player's choice unchanged.
	/// Off turns the action off. Kept out of <see cref="All"/> so "any DarkRP Next shortcut" checks ignore walking keys.
	/// </summary>
	public static IReadOnlyList<DrnControlDefinition> Engine { get; } = Array.AsReadOnly( new[]
	{
		EngineKey( DrnControl.SpawnMenu, "controls.spawnMenu", "Spawn menu", "SpawnMenu", "Q", "Building", "Opens the Q menu: props, entities, dupes and tools." ),
		EngineKey( DrnControl.InspectMenu, "controls.inspectMenu", "Object card", "InspectMenu", "C", "Building", "Opens the C card for what you're looking at." ),
		EngineKey( DrnControl.Undo, "controls.undo", "Undo", "Undo", "Z", "Building", "Removes the last thing you built." ),
		EngineKey( DrnControl.ScoreboardHold, "controls.scoreboardHold", "Scoreboard (hold)", "Score", "TAB", "Menus", "Shows the scoreboard while held." ),
		EngineKey( DrnControl.Chat, "controls.chat", "Chat", "Chat", "ENTER", "Menus", "Opens the chat box." ),
		EngineKey( DrnControl.Voice, "controls.voice", "Voice", "Voice", "X", "Menus", "Talks while held." ),
		EngineKey( DrnControl.HotbarSlot1, "controls.slot1", "Hotbar slot 1", "Slot1", "1", "Hotbars", "Uses slot 1 of the active hotbar." ),
		EngineKey( DrnControl.HotbarSlot2, "controls.slot2", "Hotbar slot 2", "Slot2", "2", "Hotbars", "Uses slot 2 of the active hotbar." ),
		EngineKey( DrnControl.HotbarSlot3, "controls.slot3", "Hotbar slot 3", "Slot3", "3", "Hotbars", "Uses slot 3 of the active hotbar." ),
		EngineKey( DrnControl.HotbarSlot4, "controls.slot4", "Hotbar slot 4", "Slot4", "4", "Hotbars", "Uses slot 4 of the active hotbar." ),
		EngineKey( DrnControl.HotbarSlot5, "controls.slot5", "Hotbar slot 5", "Slot5", "5", "Hotbars", "Uses slot 5 of the active hotbar." ),
		EngineKey( DrnControl.HotbarSlot6, "controls.slot6", "Hotbar slot 6", "Slot6", "6", "Hotbars", "Uses slot 6 of the active hotbar." ),
		EngineKey( DrnControl.HotbarSlot7, "controls.slot7", "Hotbar slot 7", "Slot7", "7", "Hotbars", "Uses slot 7 of the active hotbar." ),
		EngineKey( DrnControl.HotbarSlot8, "controls.slot8", "Hotbar slot 8", "Slot8", "8", "Hotbars", "Uses slot 8 of the active hotbar." ),
		EngineKey( DrnControl.HotbarSlot9, "controls.slot9", "Hotbar slot 9", "Slot9", "9", "Hotbars", "Uses slot 9 of the active hotbar." ),
		EngineKey( DrnControl.HotbarSlot10, "controls.slot10", "Hotbar slot 10", "Slot0", "0", "Hotbars", "Uses slot 10 of the active hotbar." ),
		EngineKey( DrnControl.HotbarNext, "controls.slotNext", "Next hotbar item", "SlotNext", "MWHEELDOWN", "Hotbars", "Moves to the next item on the active hotbar." ),
		EngineKey( DrnControl.HotbarPrevious, "controls.slotPrev", "Previous hotbar item", "SlotPrev", "MWHEELUP", "Hotbars", "Moves to the previous item on the active hotbar." ),
		EngineKey( DrnControl.HotbarLast, "controls.slotLast", "Last used item", "invprev", "MOUSE4", "Hotbars", "Goes back to the weapon held before." ),
		EngineKey( DrnControl.Use, "controls.use", "Use", "Use", "E", "World", "Doors, ATMs, stores, NPCs and vehicles." ),
		EngineKey( DrnControl.Flashlight, "controls.flashlight", "Flashlight", "Flashlight", "F", "World", "Turns the flashlight on or off." ),
		EngineKey( DrnControl.View, "controls.view", "Third person", "View", "B", "World", "Switches between first and third person." ),
		EngineKey( DrnControl.MoveForward, "controls.forward", "Forward / accelerate", "Forward", "W", "Driving", "Walks forward; drives forward in a vehicle." ),
		EngineKey( DrnControl.MoveBackward, "controls.backward", "Back / brake and reverse", "Backward", "S", "Driving", "Walks back; brakes, then reverses in a vehicle." ),
		EngineKey( DrnControl.MoveLeft, "controls.left", "Left / steer left", "Left", "A", "Driving", "Steps left; steers left in a vehicle." ),
		EngineKey( DrnControl.MoveRight, "controls.right", "Right / steer right", "Right", "D", "Driving", "Steps right; steers right in a vehicle." ),
		EngineKey( DrnControl.Jump, "controls.jump", "Jump / handbrake", "Jump", "SPACE", "Driving", "Jumps on foot; handbrake in a vehicle." ),
		EngineKey( DrnControl.Reload, "controls.reload", "Reload", "Reload", "R", "Combat", "Reloads." ),
		EngineKey( DrnControl.Drop, "controls.drop", "Drop held weapon", "Drop", "G", "Combat", "Drops the weapon in your hands." ),
		EngineKey( DrnControl.Run, "controls.run", "Sprint", "Run", "SHIFT", "Movement", "Sprints while held, using stamina." ),
		EngineKey( DrnControl.Walk, "controls.walk", "Walk", "Walk", "ALT", "Movement", "Walks slowly while held.", "alt" ),
		EngineKey( DrnControl.Duck, "controls.duck", "Crouch", "Duck", "CTRL", "Movement", "Crouches while held." ),
		EngineKey( DrnControl.Snap, "controls.snap", "Snap (building)", "Snap", "ALT", "Building", "Snaps what you place to the grid while held.", "alt" ),
		EngineKey( DrnControl.Symmetry, "controls.symmetry", "Symmetry (building)", "Symmetry", "T", "Building", "Turns building symmetry on or off.", "t" ),
		EngineKey( DrnControl.Spray, "controls.spray", "Spray", "Spray", "T", "World", "Sprays your decal where you look.", "t" ),
		EngineKey( DrnControl.Noclip, "controls.noclip", "Noclip", "Noclip", "V", "World", "Flies through walls, for players allowed to noclip." ),
		EngineKey( DrnControl.Die, "controls.die", "Respawn (kill yourself)", "Die", "U", "World", "Kills your character so you respawn." ),
	} );

	private static DrnControlDefinition AddonKey( DrnControl id, string setting, string label, string defaultKey, string purpose,
		string shares = null ) =>
		Define( id, setting, label, defaultKey, purpose ) with { Group = "Circuit", Shares = shares };

	/// <summary>
	/// Keys an add-on reads itself; DrnAddonKeys gives it the player's choice. The wire panel's defaults are the add-on's own.
	/// The guide key is off: the add-on's H is our hotbar key. A default gives way when the player uses that key elsewhere.
	/// </summary>
	public static IReadOnlyList<DrnControlDefinition> Addon { get; } = Array.AsReadOnly( new[]
	{
		AddonKey( DrnControl.CircuitHelp, "controls.circuitHelp", "Circuit guide", "off", "Opens the Circuit guide for what you're looking at." ),
		AddonKey( DrnControl.CircuitWireKeep, "controls.circuitKeep", "Keep wire panel", "K", "While wiring: keeps the panel on this device." ),
		AddonKey( DrnControl.CircuitWireNext, "controls.circuitNext", "Next wire device", "L", "While wiring: moves the panel to the next device." ),
		AddonKey( DrnControl.CircuitWireClose, "controls.circuitClose", "Close wire panel", "J", "While wiring: closes the panel.", "j" ),
	} );

	/// <summary>Shortcuts then engine keys: every key the player can rebind, in screen order. Conflicts are checked across all of them.</summary>
	public static IReadOnlyList<DrnControlDefinition> Every { get; } = Array.AsReadOnly( All.Concat( Engine ).Concat( Addon ).ToArray() );

	private static readonly HashSet<string> engineActions =
		new( Engine.Select( d => d.EngineAction ), StringComparer.OrdinalIgnoreCase );

	/// <summary>True when the s&amp;box action is driven by an engine key here, so its own Input.config key is ours to move.</summary>
	public static bool IsEngineAction( string action ) => action != null && engineActions.Contains( action );

	public static DrnControlDefinition Find( DrnControl id ) => Every.First( d => d.Id == id );
	public static DrnControlDefinition Find( string settingId ) => Every.FirstOrDefault( d => d.SettingId == settingId );

	/// <summary>Whether this control may hold the chord. Conflicts are checked separately.</summary>
	public static bool Accepts( DrnControlDefinition definition, DrnChord chord )
	{
		if ( definition == null ) return false;
		if ( definition.Choices != null ) return definition.Choices.Contains( chord.Encode() );
		if ( chord.IsOff ) return true;
		if ( IsMouse( chord.Key ) || chord.Key == "ENTER" ) return chord == definition.Default;
		if ( IsModifierKey( chord.Key ) && !definition.IsEngine ) return false;
		return definition.AltDigitsOnly ? chord.Alt : !chord.Alt;
	}

	/// <summary>
	/// Finds every conflict in a complete set of bindings. <paramref name="gameActions"/> returns the
	/// player's s&amp;box actions bound to exactly that chord (empty when free). Pass null to skip that check.
	/// </summary>
	public static IReadOnlyList<DrnControlConflict> FindConflicts( IReadOnlyDictionary<DrnControl, DrnChord> bindings,
		Func<DrnChord, IReadOnlyList<string>> gameActions )
	{
		var found = new List<DrnControlConflict>();
		if ( bindings == null ) return found;
		foreach ( var definition in Every )
		{
			if ( !definition.Offered || !bindings.TryGetValue( definition.Id, out var chord ) || chord.IsOff ) continue;
			foreach ( var other in Every )
			{
				if ( other.Id == definition.Id || !other.Offered || !bindings.TryGetValue( other.Id, out var second ) || second != chord ) continue;
				if ( definition.Shares != null && definition.Shares == other.Shares ) continue;
				// An add-on's key still on its default is the one that goes off; the key the player chose stays.
				if ( other.Group != null && !other.IsEngine && second == other.Default ) continue;
				if ( definition.Group != null && !definition.IsEngine && chord == definition.Default )
				{
					found.Add( new DrnControlConflict( definition.Id, chord, DrnConflictKind.GameAction, null, new[] { other.Label } ) );
					continue;
				}
				found.Add( new DrnControlConflict( definition.Id, chord, DrnConflictKind.Duplicate, other.Id, Array.Empty<string>() ) );
			}
			if ( IsFunctionKey( chord.Key ) )
			{
				found.Add( new DrnControlConflict( definition.Id, chord, DrnConflictKind.ConsoleOnly, null, Array.Empty<string>() ) );
				continue;
			}
			IReadOnlyList<string> actions = null;
			try { actions = gameActions?.Invoke( chord ); }
			catch ( Exception ) { actions = new[] { "an unreadable binding" }; }
			// An action an engine key drives is ours: its own key is freed when that engine key moves, and a clash between two of
			// our keys is a Duplicate above. Only actions left on Input.config (mouse, Shift, Ctrl, Alt, Enter, ...) can conflict.
			actions = actions?.Where( a => !IsEngineAction( a ) ).ToArray();
			if ( actions is { Count: > 0 } )
				found.Add( new DrnControlConflict( definition.Id, chord, DrnConflictKind.GameAction, null, actions ) );
		}
		return found;
	}
}
