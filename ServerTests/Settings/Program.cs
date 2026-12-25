using System.Text.Json;
using DarkRPNext.Client;

return GuardedRunner.Run( RunChecks );

void RunChecks()
{
	int checks = 0;
	void Check( bool pass, string label )
	{
		if ( !pass ) throw new Exception( label );
		checks++;
	}
	ChordChecks.Run( Check );
	EngineKeyChecks.Run( Check );
	StateChecks.Run( Check );
	SavedChecks.Run( Check );
	EngineDriveChecks.Run( Check );
	FavoriteChecks.Run( Check );
	Console.WriteLine( $"Settings passed {checks} checks" );
}

static class ChordChecks
{
	internal static void Run( Action<bool, string> check )
	{
		check( DrnChord.TryParse( "P", out var p ) && p is { Key: "P", Alt: false } && p.Label == "P" && p.Encode() == "P", "a plain key parses" );
		check( DrnChord.TryParse( "ALT+1", out var a1 ) && a1.Alt && a1.Label == "Alt+1" && a1.Encode() == "ALT+1", "Alt with a digit parses" );
		check( !DrnChord.TryParse( "ALT+P", out _ ), "Alt with a letter is refused (Alt is walk and snap)" );
		check( DrnChord.TryParse( "off", out var off ) && off.IsOff && off.Label == "" && off.Encode() == "off", "off parses" );
		check( !DrnChord.TryParse( "", out _ ) && !DrnChord.TryParse( null, out _ ) && !DrnChord.TryParse( "ESCAPE", out _ ) && !DrnChord.TryParse( "p", out _ ),
			"empty, Escape and lower-case keys are refused" );
		check( DrnChord.TryParse( "TAB", out var tab ) && !tab.Alt && DrnChord.TryParse( "SPACE", out var space ) && !space.Alt, "Tab and Space are bindable (engine keys, 89af084)" );
		check( !DrnChord.TryParse( "ALT+TAB", out _ ) && !DrnChord.TryParse( "ALT+SPACE", out _ ), "Alt+Tab and Alt+Space are not" );
		check( DrnControlCatalog.All.All( c => c.Default.IsOff || !DrnControlCatalog.IsFunctionKey( c.Default.Key ) )
			&& DrnControlCatalog.Engine.All( c => c.Default.IsOff || !DrnControlCatalog.IsFunctionKey( c.Default.Key ) ), "no default uses an F-key" );
	}
}

// Coordinator ruling 6389e78 and Settings 89af084: s&box's own actions are rebindable here, each defaulting to its Input.config key.
static class EngineKeyChecks
{
	internal static void Run( Action<bool, string> check )
	{
		var engine = DrnControlCatalog.Engine;
		check( engine.Count > 0 && engine.All( e => e.IsEngine && !string.IsNullOrEmpty( e.EngineAction ) && !string.IsNullOrEmpty( e.Group ) && e.SettingId.StartsWith( "controls." ) ),
			"every engine key names its s&box action and a group" );
		check( DrnControlCatalog.All.All( d => !d.IsEngine ) && DrnControlCatalog.Every.SequenceEqual( DrnControlCatalog.All.Concat( engine ).Concat( DrnControlCatalog.Addon ) ),
			"Every is All then Engine; All holds no engine key" );
		check( DrnControlCatalog.Every.Select( d => d.Id ).Distinct().Count() == DrnControlCatalog.Every.Count
			&& DrnControlCatalog.Every.Select( d => d.SettingId ).Distinct().Count() == DrnControlCatalog.Every.Count
			&& engine.Select( d => d.EngineAction ).Distinct( StringComparer.OrdinalIgnoreCase ).Count() == engine.Count, "ids, setting ids and engine actions are unique" );

		// Defaults match the project's Input.config, so nothing changes until a player picks another key.
		using var config = JsonDocument.Parse( File.ReadAllText( Path.Combine( AppContext.BaseDirectory, "sources", "Input.config" ) ) );
		var keys = config.RootElement.GetProperty( "Actions" ).EnumerateArray()
			.ToDictionary( a => a.GetProperty( "Name" ).GetString(), a => a.GetProperty( "KeyboardCode" ).GetString() ?? "", StringComparer.OrdinalIgnoreCase );
		var wrong = engine.Where( e => !keys.TryGetValue( e.EngineAction, out var key ) || !string.Equals( key, e.Default.Key, StringComparison.OrdinalIgnoreCase ) )
			.Select( e => $"{e.EngineAction}={e.Default.Encode()} (Input.config {(keys.TryGetValue( e.EngineAction, out var k ) ? k : "missing")})" ).ToList();
		check( wrong.Count == 0, "each engine key's default is its Input.config key: " + string.Join( ", ", wrong ) );
		var keyboard = new[] { "Forward", "Backward", "Left", "Right", "Jump", "Run", "Walk", "Duck", "Reload", "Use", "Snap", "Symmetry", "Slot1", "Slot2", "Slot3", "Slot4",
			"Slot5", "Slot6", "Slot7", "Slot8", "Slot9", "Slot0", "View", "Voice", "Drop", "Flashlight", "Score", "Die", "Spray", "InspectMenu", "Undo", "SpawnMenu", "Noclip" };
		var missing = keyboard.Where( a => !engine.Any( e => string.Equals( e.EngineAction, a, StringComparison.OrdinalIgnoreCase ) ) ).ToList();
		check( missing.Count == 0, "every keyboard action in Input.config is rebindable: " + string.Join( ", ", missing ) );
		check( engine.Single( e => e.EngineAction == "Slot0" ).Id == DrnControl.HotbarSlot10 && engine.Single( e => e.EngineAction == "Use" ).SettingId == "controls.use",
			"slot 10 drives Slot0; Use is controls.use" );

		// Conflicts across every key.
		var defaults = DrnControlCatalog.Every.ToDictionary( d => d.Id, d => d.Default );
		IReadOnlyList<string> ProjectActions( DrnChord c ) => c.Alt ? Array.Empty<string>()
			: keys.Where( k => string.Equals( k.Value, c.Key, StringComparison.OrdinalIgnoreCase ) ).Select( k => k.Key ).ToArray();
		check( DrnControlCatalog.FindConflicts( defaults, ProjectActions ).Count == 0, "the defaults have no conflicts, against each other or Input.config" );
		var useOnQ = new Dictionary<DrnControl, DrnChord>( defaults ) { [DrnControl.Use] = new DrnChord( "Q", false ) };
		var dup = DrnControlCatalog.FindConflicts( useOnQ, ProjectActions );
		check( dup.Any( c => c is { Control: DrnControl.Use, Kind: DrnConflictKind.Duplicate, Other: DrnControl.SpawnMenu, Blocking: true } )
			&& dup.Any( c => c is { Control: DrnControl.SpawnMenu, Kind: DrnConflictKind.Duplicate, Other: DrnControl.Use } )
			&& !dup.Any( c => c.Kind == DrnConflictKind.GameAction ), "Use on Q is a Duplicate of the spawn menu, never a GameAction clash with SpawnMenu" );
		check( DrnControlCatalog.FindConflicts( defaults, _ => new[] { "SpawnMenu", "Run", "Noclip" } ).All( c => c.Kind != DrnConflictKind.GameAction ),
			"actions an engine key drives are never game-action conflicts" );
		var mouse = DrnControlCatalog.FindConflicts( new Dictionary<DrnControl, DrnChord> { [DrnControl.Use] = new DrnChord( "J", false ) }, _ => new[] { "attack1" } );
		check( mouse.Count == 1 && mouse[0] is { Kind: DrnConflictKind.GameAction } && mouse[0].Actions.SequenceEqual( new[] { "attack1" } ),
			"an action left on Input.config (attack1) is still a game-action conflict" );
		var shared = DrnControlCatalog.FindConflicts( defaults, null );
		check( !shared.Any() && defaults[DrnControl.Walk] == defaults[DrnControl.Snap] && defaults[DrnControl.Spray] == defaults[DrnControl.Symmetry],
			"Walk and Snap share Alt, Spray and Symmetry share T, as in Input.config, without a Duplicate" );
		var walkOnT = new Dictionary<DrnControl, DrnChord>( defaults ) { [DrnControl.Walk] = new DrnChord( "T", false ) };
		check( DrnControlCatalog.FindConflicts( walkOnT, null ).Any( c => c is { Control: DrnControl.Walk, Kind: DrnConflictKind.Duplicate } ), "sharing is only within a pair" );
		var offKeys = DrnControlCatalog.Every.ToDictionary( d => d.Id, _ => DrnChord.Off );
		check( DrnControlCatalog.FindConflicts( offKeys, _ => new[] { "attack1" } ).Count == 0, "keys set Off never conflict" );
		check( DrnControlCatalog.FindConflicts( new Dictionary<DrnControl, DrnChord> { [DrnControl.Use] = new DrnChord( "J", false ) }, _ => throw new InvalidOperationException() ) is [{ Kind: DrnConflictKind.GameAction }],
			"an unreadable game binding is reported, not thrown" );
	}
}

static class StateChecks
{
	internal static void Run( Action<bool, string> check )
	{
		var empty = DrnSettingsState.Empty;
		check( DrnControlCatalog.Every.All( d => DrnSettingsCatalog.Find( d.SettingId ) is { Group: DrnSettingGroup.Controls, Kind: DrnSettingKind.Key, Editable: true } def
			&& def.Default == d.Default.Encode() ), "every shortcut and engine key is a Controls setting with its default" );
		check( Enumerable.Range( 1, 10 ).All( i => DrnSettingsCatalog.Find( $"controls.slot{i}" ) is not null ) && DrnSettingsCatalog.Find( "controls.use" ) is not null
			&& DrnSettingsCatalog.Find( "controls.forward" ) is not null, "the settings list has controls.slot1..slot10, controls.use and the movement keys" );
		check( DrnSettingsCatalog.Find( "appearance.compact" ) is { Group: DrnSettingGroup.Appearance, Default: "off", Editable: true } compact && compact.Accepts( "on" ) && !compact.Accepts( "yes" ),
			"appearance.compact is an Appearance toggle, off by default (0f9f03b)" );
		check( !empty.Has( "controls.use" ) && empty.Get( "controls.use" ) == "E" && empty.Get( "nope" ) is null, "a default is not stored; unknown ids read null" );
		check( DrnSettingsState.TryParse( "1|3|controls.use=J;controls.slot1=off", out var saved ) && saved.Has( "controls.use" ) && saved.Get( "controls.use" ) == "J"
			&& saved.Get( "controls.slot1" ) == "off", "a saved key is restored, Off included" );
		check( DrnSettingsState.TryParse( "1|3|controls.use=E", out var same ) && !same.Has( "controls.use" ), "a saved default is not kept as a change" );
		check( DrnSettingsState.TryParse( "1|3|controls.use=ALT+P;controls.forward=I", out var bad ) && !bad.Has( "controls.use" ) && bad.Get( "controls.forward" ) == "I",
			"an invalid key falls back to its default; the rest stays" );
		check( !DrnSettingsState.TryParse( "1|0|", out _ ) && !DrnSettingsState.TryParse( "2|3|", out _ ) && !DrnSettingsState.TryParse( "1|3|a=b;a=c", out _ )
			&& !DrnSettingsState.TryParse( new string( 'x', DrnSettingsState.MaxLength + 1 ), out _ ) && DrnSettingsState.TryParse( null, out var none ) && none == DrnSettingsState.Empty,
			"malformed records are refused; null is the empty state" );

		var draft = new DrnSettingsDraft( saved );
		check( draft.SetChord( DrnControl.MoveForward, new DrnChord( "I", false ) ) && draft.Value( "controls.forward" ) == "I" && draft.Dirty, "moving W to I is an edit" );
		check( draft.Set( "controls.scoreboardHold", "T" ) && draft.Conflicts( null ).Any( c => c.Control == DrnControl.ScoreboardHold && c.Blocking ), "Tab to T clashes with Symmetry" );
		check( !DrnControlCatalog.Find( DrnControl.Spray ).Offered && DrnControlCatalog.Every.Count( d => !d.Offered ) == 1
			&& !draft.Conflicts( null ).Any( c => c.Control == DrnControl.Spray || c.Other == DrnControl.Spray ), "Spray is not offered and raises no conflict" );
		draft.Reset( DrnSettingGroup.Controls );
		check( draft.Value( "controls.forward" ) == "W" && draft.Value( "controls.use" ) == "E" && draft.Value( "controls.slot1" ) == "1" && draft.Value( "controls.scoreboardHold" ) == "TAB"
			&& draft.Conflicts( null ).Count == 0, "Reset(Controls) puts engine keys and shortcuts back to their defaults" );
		check( draft.Undo() && draft.Value( "controls.forward" ) == "I" && draft.Value( "controls.scoreboardHold" ) == "T", "the reset can be undone" );
		draft.Reset( id: "controls.forward" );
		check( draft.Value( "controls.forward" ) == "W" && draft.Value( "controls.scoreboardHold" ) == "T", "reset one key leaves the others" );
		check( !draft.Set( "controls.use", "ALT+P" ) && !draft.Set( "nope", "on" ), "invalid keys and unknown settings are refused" );
	}
}
