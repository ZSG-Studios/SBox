using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace DarkRPNext.Client;

public enum DrnSettingGroup { Appearance, Hud, Hotbar, Notifications, Controls }
public enum DrnSettingKind { Toggle, Choice, Key }

/// <summary>Where a setting is stored. Only <see cref="Settings"/> values are edited by <see cref="DrnSettingsDraft"/>.</summary>
public enum DrnSettingStore
{
	/// <summary>drn.ui.settings.v1.&lt;account&gt;, owned by this model.</summary>
	Settings,
	/// <summary>drn.ui.v1, edited through DrnTheme.TryApply.</summary>
	Palette,
	/// <summary>drn.ui.hud.v1.&lt;account&gt;, edited through DrnHudChoices.Begin.</summary>
	HudChoices,
	/// <summary>drn.ui.hotbar.v1.&lt;account&gt;, edited through DrnPreferences.HotbarBinding.</summary>
	HotbarDisplay,
}

/// <summary>When a saved change reaches the game.</summary>
public enum DrnSettingReload
{
	/// <summary>Previewed while editing and applied on the next frame after Apply.</summary>
	Live,
	/// <summary>Saved at once; menus that are already open pick it up when reopened.</summary>
	NextOpen,
}

public sealed record DrnSettingDefinition( string Id, DrnSettingGroup Group, DrnSettingKind Kind, string Label,
	string Default, IReadOnlyList<string> Choices, DrnSettingStore Store, DrnSettingReload Reload, string WhenDisabled )
{
	public string LabelKey => "drn.settings." + Id;
	public bool Editable => Store == DrnSettingStore.Settings;

	public bool Accepts( string value )
	{
		if ( value == null ) return false;
		if ( Kind != DrnSettingKind.Key ) return Choices.Contains( value );
		return DrnChord.TryParse( value, out var chord ) && DrnControlCatalog.Accepts( DrnControlCatalog.Find( Id ), chord );
	}
}

/// <summary>Index of every player setting: one list for the settings screen, the docs and checks.</summary>
public static class DrnSettingsCatalog
{
	private static readonly string[] toggle = { "off", "on" };

	private static DrnSettingDefinition Owned( string id, DrnSettingGroup group, string label, string value,
		string disabled, DrnSettingReload reload = DrnSettingReload.Live, params string[] choices ) =>
		new( id, group, choices.Length == 0 ? DrnSettingKind.Toggle : DrnSettingKind.Choice, label, value,
			Array.AsReadOnly( choices.Length == 0 ? toggle : choices ), DrnSettingStore.Settings, reload, disabled );

	private static DrnSettingDefinition Linked( string id, DrnSettingGroup group, string label, string value,
		DrnSettingStore store, string disabled, params string[] choices ) =>
		new( id, group, choices.Length == 0 ? DrnSettingKind.Toggle : DrnSettingKind.Choice, label, value,
			Array.AsReadOnly( choices.Length == 0 ? toggle : choices ), store, DrnSettingReload.Live, disabled );

	public static IReadOnlyList<DrnSettingDefinition> All { get; } = Array.AsReadOnly( new[]
	{
		Linked( "appearance.palette", DrnSettingGroup.Appearance, "Color preset", "default", DrnSettingStore.Palette,
			"An unreadable or damaged palette falls back to the default colors without overwriting the saved one.", "default", "gray", "dawn", "custom" ),
		// The one size option (user, 2026-12-24): every screen and HUD piece reads it through DrnThemeSheet.MenuScale.
		Owned( "appearance.scale", DrnSettingGroup.Appearance, "Interface size", "100",
			"Sizes every menu and the HUD.", DrnSettingReload.Live, "80", "85", "90", "95", "100", "105", "110", "115", "120", "125", "130" ),
		Owned( "appearance.reducedMotion", DrnSettingGroup.Appearance, "Reduce motion", "off",
			"Off: menus and the HUD keep their normal transitions." ),
		Owned( "appearance.highContrast", DrnSettingGroup.Appearance, "High contrast", "off",
			"Off: the selected color preset is used as is." ),
		Owned( "appearance.compact", DrnSettingGroup.Appearance, "Compact layout", "off",
			"Off: menus use the normal spacing." ),
		// Menu looks (user, 2026-12-23): the Q and M menus, saved per player like the rest.
		Owned( "appearance.menuOpacity", DrnSettingGroup.Appearance, "Menu opacity", "100",
			"Default 100%: the normal menu background.", DrnSettingReload.Live, "75", "85", "100" ),
		Owned( "appearance.corners", DrnSettingGroup.Appearance, "Menu corners", "normal",
			"Default Normal: the usual corners.", DrnSettingReload.Live, "square", "normal", "round" ),

		Owned( "hud.background", DrnSettingGroup.Hud, "HUD background", "85", "Default 85%: the HUD's panel is slightly see-through.",
			DrnSettingReload.Live, "70", "75", "80", "85", "90", "95", "100" ),
		Linked( "hud.portrait", DrnSettingGroup.Hud, "Show job icon", "on", DrnSettingStore.HudChoices,
			"Hidden job icon leaves the job name and health visible." ),
		Linked( "hud.wallet", DrnSettingGroup.Hud, "Show wallet", "on", DrnSettingStore.HudChoices,
			"If the saved choice cannot be read, wallet and salary stay hidden rather than revealed." ),
		Linked( "hud.salary", DrnSettingGroup.Hud, "Show salary", "on", DrnSettingStore.HudChoices,
			"If the saved choice cannot be read, wallet and salary stay hidden rather than revealed." ),
		Owned( "hud.objectives", DrnSettingGroup.Hud, "Objective indicators", "on",
			"Off hides optional objective markers only. Job-critical and combat feedback stay visible." ),
		// Crosshair (design decision 2026-12-18). HUD draws it; read through DrnCrosshairPreference.
		Owned( "crosshair.style", DrnSettingGroup.Hud, "Crosshair", "dot",
			"The DarkRP Next dot is drawn.", DrnSettingReload.Live, "dot", "weapon", "none" ),
		Owned( "crosshair.color", DrnSettingGroup.Hud, "Crosshair color", "white",
			"The crosshair is white.", DrnSettingReload.Live,
			"white", "accent", "green", "yellow", "red", "cyan", "magenta" ),
		Owned( "crosshair.size", DrnSettingGroup.Hud, "Crosshair size", "100",
			"The crosshair is drawn at 100%.", DrnSettingReload.Live, "50", "75", "100", "150", "200" ),
		Owned( "crosshair.opacity", DrnSettingGroup.Hud, "Crosshair opacity", "100",
			"The crosshair is fully opaque.", DrnSettingReload.Live, "25", "50", "75", "100" ),

		Linked( "hotbar.display", DrnSettingGroup.Hotbar, "Hotbar visibility", "always", DrnSettingStore.HotbarDisplay,
			"Choices the current HUD cannot show are not offered.", "always", "selection" ),
		Linked( "hotbar.numbers", DrnSettingGroup.Hotbar, "Shortcut numbers", "on", DrnSettingStore.HotbarDisplay,
			"Shown when the HUD cannot hide them." ),
		Linked( "hotbar.indicator", DrnSettingGroup.Hotbar, "Active bar indicator", "on", DrnSettingStore.HotbarDisplay,
			"Shown when the HUD cannot hide it." ),

		Owned( "notify.level", DrnSettingGroup.Notifications, "Notifications", "all",
			"Important keeps payments, arrests, warnings, staff messages and replies to your own requests.",
			DrnSettingReload.Live, "all", "important" ),
		Owned( "notify.replyToast", DrnSettingGroup.Notifications, "Private reply alert", "on",
			"Off: no pop-up when a reply arrives. The reply is still kept and the replies key still opens it." ),
	}.Concat( DrnControlCatalog.Every.Select( c => new DrnSettingDefinition( c.SettingId, DrnSettingGroup.Controls,
		DrnSettingKind.Key, c.Label, c.Default.Encode(),
		c.Choices ?? Array.AsReadOnly( Array.Empty<string>() ), DrnSettingStore.Settings, DrnSettingReload.Live,
		c.IsEngine
			? "Off turns this action off. A key that clashes with another key here does nothing until one of them moves."
			: "Off, or any conflict with another shortcut or your game controls: the shortcut does nothing. The menu route still works." ) ) )
		.ToArray() );

	public static DrnSettingDefinition Find( string id ) => All.FirstOrDefault( d => d.Id == id );
}

/// <summary>One verified saved record. Values hold only valid, non-default owned settings.</summary>
public sealed class DrnSettingsState
{
	public const int MaxLength = 1024;
	public static readonly DrnSettingsState Empty = new( 0, new Dictionary<string, string>(), new Dictionary<string, string>() );

	public long Revision { get; }
	private readonly IReadOnlyDictionary<string, string> values;
	// Entries from a newer build. Kept on save so a downgrade never erases them.
	private readonly IReadOnlyDictionary<string, string> unknown;

	internal DrnSettingsState( long revision, IReadOnlyDictionary<string, string> values, IReadOnlyDictionary<string, string> unknown )
	{
		Revision = revision;
		this.values = values;
		this.unknown = unknown;
	}

	/// <summary>True when the player chose a value for <paramref name="id"/>; false when it is on its default.</summary>
	public bool Has( string id ) => id != null && values.ContainsKey( id );

	public string Get( string id )
	{
		var definition = DrnSettingsCatalog.Find( id );
		if ( definition == null ) return null;
		return values.TryGetValue( id, out var value ) ? value : definition.Default;
	}

	internal IReadOnlyDictionary<string, string> Values => values;

	internal static bool SafeText( string text ) => !string.IsNullOrEmpty( text ) && text.Length <= 64 &&
		text.All( c => c is (>= 'A' and <= 'Z') or (>= 'a' and <= 'z') or (>= '0' and <= '9') or '.' or '+' or '-' or '_' );

	// Size settings that no longer exist: read past and dropped, so the next save removes them.
	private static readonly string[] retired = { "hud.scale", "appearance.qWidth", "appearance.qSidebar" };

	// A saved percentage as the nearest offered Interface size, or null for 100% and for text that is no number.
	private static string Size( string text ) =>
		int.TryParse( text, NumberStyles.None, CultureInfo.InvariantCulture, out var percent ) &&
		Math.Clamp( (percent + 2) / 5 * 5, 80, 130 ) is var size && size != 100 ? size.ToString( CultureInfo.InvariantCulture ) : null;

	/// <summary>Format: 1|&lt;revision&gt;|id=value;id=value. Null input is a missing record.</summary>
	public static bool TryParse( string raw, out DrnSettingsState state )
	{
		state = null;
		if ( raw == null ) { state = Empty; return true; }
		if ( raw.Length > MaxLength ) return false;
		var parts = raw.Split( '|' );
		if ( parts.Length != 3 || parts[0] != "1" ||
			!long.TryParse( parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out var revision ) || revision < 1 ) return false;
		var known = new Dictionary<string, string>( StringComparer.Ordinal );
		var extra = new Dictionary<string, string>( StringComparer.Ordinal );
		string interfaceSize = null, hudSize = null;
		if ( parts[2].Length > 0 )
		{
			foreach ( var pair in parts[2].Split( ';' ) )
			{
				var split = pair.IndexOf( '=' );
				if ( split <= 0 ) return false;
				var id = pair.Substring( 0, split );
				var value = pair.Substring( split + 1 );
				if ( !SafeText( id ) || !SafeText( value ) || known.ContainsKey( id ) || extra.ContainsKey( id ) ) return false;
				if ( id == "hud.scale" ) hudSize = value;
				if ( id == "appearance.scale" ) interfaceSize = value;
				if ( retired.Contains( id ) ) continue;
				var definition = DrnSettingsCatalog.Find( id );
				if ( definition == null ) extra[id] = value;
				// An invalid value for a known setting falls back to its default; the rest of the record stays usable.
				else if ( definition.Editable && definition.Accepts( value ) && value != definition.Default ) known[id] = value;
			}
		}
		// An Interface size outside the range is brought into it. A changed HUD size becomes the Interface size only
		// while that one is still at its default.
		if ( !known.ContainsKey( "appearance.scale" ) && (Size( interfaceSize ) ?? Size( hudSize )) is { } carried )
			known["appearance.scale"] = carried;
		state = new DrnSettingsState( revision, known, extra );
		return true;
	}

	internal string Encode( long revision, IReadOnlyDictionary<string, string> next )
	{
		var body = new StringBuilder();
		foreach ( var pair in next.Concat( unknown ).OrderBy( p => p.Key, StringComparer.Ordinal ) )
		{
			if ( body.Length > 0 ) body.Append( ';' );
			body.Append( pair.Key ).Append( '=' ).Append( pair.Value );
		}
		return FormattableString.Invariant( $"1|{revision}|{body}" );
	}
}

/// <summary>
/// Unsaved edits for owned settings. Saved and preview values stay distinct until Apply.
/// Not thread-safe; use from the UI thread.
/// </summary>
public sealed class DrnSettingsDraft
{
	private readonly Dictionary<string, string> edits = new( StringComparer.Ordinal );
	private readonly Stack<Dictionary<string, string>> undo = new();

	public DrnSettingsState Saved { get; private set; }
	/// <summary>Advances on every edit, undo, reset and rebase. Include it in BuildHash.</summary>
	public int Revision { get; private set; }
	public bool Dirty => edits.Count > 0;
	public bool CanUndo => undo.Count > 0;

	public DrnSettingsDraft( DrnSettingsState saved ) => Saved = saved ?? DrnSettingsState.Empty;

	public string Value( string id ) => edits.TryGetValue( id, out var value ) ? value : Saved.Get( id );
	public bool Changed( string id ) => edits.ContainsKey( id );

	public bool Set( string id, string value )
	{
		var definition = DrnSettingsCatalog.Find( id );
		if ( definition is not { Editable: true } || !definition.Accepts( value ) ) return false;
		if ( Value( id ) == value ) return true;
		Remember();
		if ( Saved.Get( id ) == value ) edits.Remove( id );
		else edits[id] = value;
		Revision++;
		return true;
	}

	public bool SetChord( DrnControl control, DrnChord chord ) => Set( DrnControlCatalog.Find( control ).SettingId, chord.Encode() );

	public bool Undo()
	{
		if ( undo.Count == 0 ) return false;
		var previous = undo.Pop();
		edits.Clear();
		foreach ( var pair in previous ) edits[pair.Key] = pair.Value;
		Revision++;
		return true;
	}

	/// <summary>Sets one setting, one group or (null) every owned setting back to its default. Undoable.</summary>
	public void Reset( DrnSettingGroup? group = null, string id = null )
	{
		Remember();
		foreach ( var definition in DrnSettingsCatalog.All.Where( d => d.Editable &&
			(group == null || d.Group == group) && (id == null || d.Id == id) ) )
		{
			if ( Saved.Get( definition.Id ) == definition.Default ) edits.Remove( definition.Id );
			else edits[definition.Id] = definition.Default;
		}
		Revision++;
	}

	/// <summary>Drops all edits. The saved values were never changed.</summary>
	public void Discard()
	{
		edits.Clear();
		undo.Clear();
		Revision++;
	}

	public IReadOnlyDictionary<DrnControl, DrnChord> Bindings() => DrnControlCatalog.Every.ToDictionary( d => d.Id,
		d => DrnChord.TryParse( Value( d.SettingId ), out var chord ) ? chord : d.Default );

	public IReadOnlyList<DrnControlConflict> Conflicts( Func<DrnChord, IReadOnlyList<string>> gameActions ) =>
		DrnControlCatalog.FindConflicts( Bindings(), gameActions );

	/// <summary>The full set of owned values Apply would save, without defaults.</summary>
	internal IReadOnlyDictionary<string, string> Proposed()
	{
		var next = new Dictionary<string, string>( StringComparer.Ordinal );
		foreach ( var definition in DrnSettingsCatalog.All.Where( d => d.Editable ) )
		{
			var value = Value( definition.Id );
			if ( value != definition.Default ) next[definition.Id] = value;
		}
		return next;
	}

	/// <summary>Moves to a newer saved record and keeps only edits that still differ from it.</summary>
	internal void Rebase( DrnSettingsState newer )
	{
		Saved = newer ?? DrnSettingsState.Empty;
		foreach ( var id in edits.Keys.ToArray() )
			if ( Saved.Get( id ) == edits[id] ) edits.Remove( id );
		undo.Clear();
		Revision++;
	}

	private void Remember() => undo.Push( new Dictionary<string, string>( edits, StringComparer.Ordinal ) );
}
