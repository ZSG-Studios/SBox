using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// The selected tool's settings in the Q menu, built only from Theme classes and components: one row per editable
/// setting (label left at one fixed width, control right) under its [Group] heading. Numbers with a [Range] are sliders,
/// booleans are switches, up to three choices are chips and more are a drop-down, colours and text are fields, key
/// bindings capture a key. No Sandbox editor controls.
/// Rows follow the tool's [ShowIf]/[HideIf] and [EnabledIf] conditions. Values change the local tool only; the host
/// revalidates every setting when the tool is used (DrnToolSettings).
/// </summary>
public sealed class DrnToolSheet : DrnThemedPanel
{
	private sealed record Row( Panel Panel, SerializedProperty Property, InspectorVisibilityAttribute[] Visibility, EnabledIfAttribute EnabledIf, Action Refresh, SerializedProperty Toggle );

	private ToolMode built;
	private readonly List<Row> rows = new();
	private int valuesHash;

	/// <summary>The tool whose settings are shown.</summary>
	public ToolMode Tool { get; set; }

	public DrnToolSheet()
	{
		AddClass( "drn-tool-sheet" );
	}

	/// <summary>True when the tool has at least one setting this sheet would show.</summary>
	internal static bool HasSettings( ToolMode tool ) => tool.IsValid() && Settings( tool ).Any();

	private static IEnumerable<SerializedProperty> Settings( ToolMode tool )
	{
		SerializedObject serialized;
		try { serialized = Game.TypeLibrary.GetSerializedObject( tool ); }
		catch { return Enumerable.Empty<SerializedProperty>(); }
		return serialized.Where( ToolPresetSettings.IsSetting )
			.OrderBy( p => p.Order )
			.ToList();
	}

	public override void Tick()
	{
		base.Tick();
		if ( !ReferenceEquals( built, Tool ) ) Rebuild();

		// Presets and Defaults change values behind the controls: refresh them when anything moved.
		var hash = new HashCode();
		foreach ( var row in rows ) hash.Add( SafeValue( row.Property ) );
		var next = hash.ToHashCode();
		var refresh = next != valuesHash;
		valuesHash = next;

		foreach ( var row in rows )
		{
			if ( !row.Panel.IsValid() ) continue;
			if ( refresh ) row.Refresh?.Invoke();
			var parent = row.Property.Parent;
			var hidden = row.Visibility.Length > 0 && parent != null && row.Visibility.All( v => v.TestCondition( parent ) );
			// A toggle group's settings show only while its switch is on, as in Sandbox's own sheet.
			if ( row.Toggle != null && SafeValue( row.Toggle ) is false ) hidden = true;
			row.Panel.SetClass( "hidden", hidden );
			row.Panel.SetClass( "disabled", row.EnabledIf != null && !row.EnabledIf.Test( parent ) );
		}
	}

	private static object SafeValue( SerializedProperty property )
	{
		try { return property.GetValue<object>(); }
		catch ( Exception ) { return null; }
	}

	private void Rebuild()
	{
		built = Tool;
		rows.Clear();
		valuesHash = 0;
		DeleteChildren( true );
		if ( !Tool.IsValid() ) return;

		foreach ( var group in Settings( Tool ).GroupBy( p => p.GroupName ?? "" ) )
		{
			var section = AddChild<Panel>( "drn-tool-group" );
			// A [ToggleGroup]: the property named like the group switches the rest on and off. It comes first, and the
			// heading is the group's label rather than its key.
			var toggle = group.FirstOrDefault( p => p.Name == group.Key && p.HasAttribute<ToggleGroupAttribute>() );
			var title = group.Key;
			if ( toggle != null && toggle.TryGetAttribute<ToggleGroupAttribute>( out var toggleGroup ) && !string.IsNullOrWhiteSpace( toggleGroup.Label ) )
				title = toggleGroup.Label;
			if ( !string.IsNullOrWhiteSpace( title ) )
			{
				var heading = section.AddChild<Label>( "drn-caption drn-muted drn-tool-group-title" );
				heading.Text = LocalizedText.Resolve( title );
			}
			if ( toggle != null ) AddRow( section, toggle, null );
			var switchedBy = toggle?.PropertyType == typeof( bool ) ? toggle : null;
			foreach ( var property in group )
				if ( !ReferenceEquals( property, toggle ) ) AddRow( section, property, switchedBy );
			if ( section.ChildrenCount == (string.IsNullOrWhiteSpace( title ) ? 0 : 1) ) section.Delete( true );
		}
	}

	private void AddRow( Panel section, SerializedProperty property, SerializedProperty toggle )
	{
		// Theme's setting row layout (DrnSettingRow's classes): fixed label column, control column beside it. A material
		// grid needs the pane's whole width, so its row puts the label above it instead.
		var row = new Panel( section, IsMaterial( property ) ? "drn-setting-row drn-tool-wide-row" : "drn-setting-row" );
		var labels = row.AddChild<Panel>( "drn-setting-label" );
		var label = labels.AddChild<Label>( "drn-label" );
		label.Text = LocalizedText.Resolve( property.DisplayName );
		if ( !string.IsNullOrWhiteSpace( property.Description ) ) label.Tooltip = LocalizedText.Resolve( property.Description );
		var holder = row.AddChild<Panel>( "drn-setting-control" );

		Action refresh;
		try { refresh = Build( holder, property ); }
		catch ( Exception ) { refresh = null; }
		if ( refresh == null )
		{
			row.Delete( true );
			return;
		}

		property.TryGetAttribute<EnabledIfAttribute>( out var enabledIf );
		rows.Add( new Row( row, property, property.GetAttributes<InspectorVisibilityAttribute>()?.ToArray() ?? Array.Empty<InspectorVisibilityAttribute>(), enabledIf, refresh, toggle ) );
	}

	/// <summary>Builds the Theme control for one setting and returns how to refresh it, or null when the type is not editable here.</summary>
	private static Action Build( Panel holder, SerializedProperty property )
	{
		var type = property.PropertyType;
		if ( type == typeof( bool ) )
		{
			var toggle = holder.AddChild<DrnToggle>();
			toggle.Changed = on => { property.SetValue( on ); toggle.Value = on; };
			return () => toggle.Value = property.GetValue<bool>();
		}

		if ( type.IsEnum )
		{
			var entries = Game.TypeLibrary.GetEnumDescription( type ).ToArray();
			var tabs = entries.Select( e => new DrnTabs.Tab( e.Name, LocalizedText.Resolve( e.Title ?? e.Name ) ) ).ToArray();
			return Choice( holder, property, true, tabs, () => property.GetValue<object>()?.ToString(),
				id => { if ( entries.FirstOrDefault( e => e.Name == id ) is { } e ) property.SetValue( e.ObjectValue ); } );
		}

		if ( IsNumber( type ) )
		{
			if ( property.TryGetAttribute<RangeAttribute>( out var range ) && range.Max > range.Min )
			{
				property.TryGetAttribute<StepAttribute>( out var step );
				var slider = new DrnToolSlider( holder, property, range.Min, range.Max, step?.Step ?? (IsWhole( type ) ? 1f : 0f), IsWhole( type ) );
				return slider.Refresh;
			}
			return Text( holder, property, v => Convert.ToSingle( v, CultureInfo.InvariantCulture ).ToString( "0.###", CultureInfo.InvariantCulture ),
				text => float.TryParse( text, NumberStyles.Float, CultureInfo.InvariantCulture, out var f )
					? Convert.ChangeType( IsWhole( type ) ? MathF.Round( f ) : f, type, CultureInfo.InvariantCulture ) : null );
		}

		if ( type == typeof( string ) )
		{
			if ( IsMaterial( property ) ) return Materials( holder, property );
			if ( property.TryGetAttribute<ResourceSelectAttribute>( out var select ) && !string.IsNullOrWhiteSpace( select.Extension ) )
				return Resources( holder, property, select.Extension );
			return Text( holder, property, v => v as string ?? "", text => text );
		}

		if ( type == typeof( Color ) )
		{
			var swatch = holder.AddChild<Panel>( "drn-tool-swatch drn-raised" );
			var fill = swatch.AddChild<Panel>( "drn-tool-swatch-fill" );
			var refreshText = Text( holder, property, v => v is Color c ? c.Hex : "",
				text => Color.TryParse( text?.Trim(), out var c ) ? c : null );
			return () =>
			{
				refreshText();
				// The swatch shows the player's own chosen colour (data), never a theme colour.
				var value = property.GetValue<Color>();
				fill.Style.BackgroundColor = value;
			};
		}

		if ( type == typeof( ClientInput ) ) return new DrnToolKey( holder, property ).Refresh;

		return null;
	}

	/// <summary>A material path setting: Sandbox's material picker ([ResourceSelect] of materials) or its rope looks ([RopeMaterials]).</summary>
	private static bool IsMaterial( SerializedProperty property ) => property.PropertyType == typeof( string ) &&
		(property.HasAttribute<RopeMaterialsAttribute>() ||
		 (property.TryGetAttribute<ResourceSelectAttribute>( out var select ) && string.Equals( select.Extension, "material", StringComparison.OrdinalIgnoreCase )));

	private static Action Materials( Panel holder, SerializedProperty property )
	{
		var grid = holder.AddChild<DrnToolSheetMaterials>();
		grid.Property = property;
		if ( property.TryGetAttribute<RopeMaterialsAttribute>( out var rope ) && rope.Paths is { Length: > 0 } paths )
		{
			var titles = rope.Titles;
			grid.Recommended = paths.Select( ( p, i ) => (p, titles != null && i < titles.Length && !string.IsNullOrWhiteSpace( titles[i] )
				? LocalizedText.Resolve( titles[i] ) : DrnMaterialLibrary.Title( p )) ).ToArray();
		}
		// The grid reads the value on every render, so presets and Copy show through this refresh.
		return () => grid.StateHasChanged();
	}

	/// <summary>
	/// Any other [ResourceSelect] setting (the builder's surface, the button's definition): one chip per local resource
	/// of that kind, named by its title. Workshop packages are not offered.
	/// </summary>
	private static Action Resources( Panel holder, SerializedProperty property, string extension )
	{
		var ext = "." + extension.TrimStart( '.' );
		var found = new List<DrnTabs.Tab>();
		try
		{
			foreach ( var resource in ResourceLibrary.GetAll<GameResource>() )
			{
				var path = resource?.ResourcePath;
				if ( string.IsNullOrWhiteSpace( path ) || !path.EndsWith( ext, StringComparison.OrdinalIgnoreCase ) ) continue;
				var title = (resource as IDefinitionResource)?.Title;
				found.Add( new DrnTabs.Tab( path, string.IsNullOrWhiteSpace( title ) ? DrnMaterialLibrary.Title( path ) : LocalizedText.Resolve( title ) ) );
			}
		}
		catch ( Exception ) { }
		var tabs = found.DistinctBy( t => t.Id, StringComparer.OrdinalIgnoreCase ).OrderBy( t => t.Label, StringComparer.OrdinalIgnoreCase ).ToList();
		var current = SafeValue( property ) as string;
		if ( !string.IsNullOrWhiteSpace( current ) && !tabs.Any( t => string.Equals( t.Id, current, StringComparison.OrdinalIgnoreCase ) ) )
			tabs.Insert( 0, new DrnTabs.Tab( current, DrnMaterialLibrary.Title( current ) ) );
		// Nothing local to choose from: keep the path field so the setting is still reachable.
		if ( tabs.Count == 0 ) return Text( holder, property, v => v as string ?? "", text => text );
		return Choice( holder, property, true, tabs.ToArray(), () =>
		{
			var value = SafeValue( property ) as string;
			return tabs.FirstOrDefault( t => string.Equals( t.Id, value, StringComparison.OrdinalIgnoreCase ) )?.Id ?? value;
		}, id => property.SetValue( id ) );
	}

	private static bool IsWhole( Type type ) => type == typeof( int ) || type == typeof( long ) || type == typeof( short ) || type == typeof( byte );
	private static bool IsNumber( Type type ) => IsWhole( type ) || type == typeof( float ) || type == typeof( double );

	/// <summary>Up to three choices are chips; four or more are Theme's drop-down, so a long list (builder shapes, button kinds) never wraps into rows.</summary>
	private static Action Choice( Panel holder, SerializedProperty property, bool chips, DrnTabs.Tab[] items, Func<string> read, Action<string> write )
	{
		if ( items.Length >= 4 )
		{
			var select = holder.AddChild<DrnSelect>( "drn-grow" );
			select.Options = items.Select( t => new DrnSelect.Option( t.Id, t.Label ) ).ToArray();
			select.Changed = id => { write( id ); select.Selected = read(); };
			return () => select.Selected = read();
		}
		var tabs = holder.AddChild<DrnTabs>();
		tabs.Chips = chips;
		tabs.Items = items;
		tabs.Changed = id => { write( id ); tabs.Selected = read(); };
		return () => tabs.Selected = read();
	}

	private static Action Text( Panel holder, SerializedProperty property, Func<object, string> format, Func<string, object> parse )
	{
		var field = holder.AddChild<DrnField>( "drn-grow" );
		field.MaxLength = 256;
		field.Changed = text =>
		{
			var value = parse( text );
			field.Error = value == null && !string.IsNullOrEmpty( text ) ? "Not a valid value" : null;
			if ( value != null ) property.SetValue( value );
		};
		return () =>
		{
			// Never overwrite what the player is typing.
			if ( field.Entry is { } entry && entry.HasFocus ) return;
			field.Value = format( property.GetValue<object>() );
		};
	}
}

/// <summary>A Theme slider for a ranged number: track and fill from Theme's progress classes, value at the right.</summary>
internal sealed class DrnToolSlider : Panel
{
	private readonly SerializedProperty property;
	private readonly float min, max, step;
	private readonly bool whole;
	private readonly Panel track, fill, thumb;
	private readonly Label value;
	private bool dragging;

	public DrnToolSlider( Panel parent, SerializedProperty property, float min, float max, float step, bool whole ) : base( parent, "drn-tool-slider" )
	{
		this.property = property;
		this.min = min;
		this.max = max;
		this.step = step;
		this.whole = whole;
		// Track and thumb share one rail, so the thumb's percentage is measured against the track, not the value label too.
		var rail = AddChild<Panel>( "drn-tool-rail" );
		track = rail.AddChild<Panel>( "drn-progress drn-tool-track" );
		fill = track.AddChild<Panel>( "drn-progress-fill drn-tool-fill" );
		thumb = rail.AddChild<Panel>( "drn-accent-bar drn-tool-thumb" );
		value = AddChild<Label>( "drn-label drn-tool-value" );
		AcceptsFocus = true;
	}

	private float Current
	{
		get
		{
			try { return Convert.ToSingle( property.GetValue<object>(), CultureInfo.InvariantCulture ); }
			catch ( Exception ) { return min; }
		}
	}

	internal void Refresh()
	{
		var v = Current;
		var t = Math.Clamp( (v - min) / (max - min), 0f, 1f );
		fill.Style.Width = Length.Percent( t * 100f );
		thumb.Style.Left = Length.Percent( t * 100f );
		value.Text = whole ? ((long)MathF.Round( v )).ToString( "N0", CultureInfo.CurrentCulture ) : v.ToString( step >= 1f ? "0" : step >= 0.1f ? "0.0" : "0.##", CultureInfo.CurrentCulture );
	}

	protected override void OnMouseDown( MousePanelEvent e )
	{
		base.OnMouseDown( e );
		if ( e.MouseButton != MouseButtons.Left ) return;
		dragging = true;
		e.StopPropagation();
		Follow();
	}

	protected override void OnMouseUp( MousePanelEvent e )
	{
		base.OnMouseUp( e );
		dragging = false;
	}

	public override void Tick()
	{
		base.Tick();
		if ( !dragging ) return;
		if ( !HasActive ) { dragging = false; return; }
		Follow();
	}

	private void Follow()
	{
		var rect = track.Box.Rect;
		if ( rect.Width <= 0f ) return;
		var local = MousePosition.x + Box.Rect.Left - rect.Left;
		var t = Math.Clamp( local / rect.Width, 0f, 1f );
		var next = min + t * (max - min);
		if ( step > 0f ) next = MathF.Round( (next - min) / step ) * step + min;
		if ( whole ) next = MathF.Round( next );
		next = Math.Clamp( next, min, max );
		if ( MathF.Abs( next - Current ) < 1e-5f ) return;
		try { property.SetValue( Convert.ChangeType( next, property.PropertyType, CultureInfo.InvariantCulture ) ); }
		catch ( Exception ) { return; }
		Refresh();
	}
}

/// <summary>A key binding setting: shows the bound key as a Theme key cap; click, then press a key (Esc cancels).</summary>
internal sealed class DrnToolKey : Panel, IKeepsMenuOpen
{
	bool IKeepsMenuOpen.KeepsMenuOpen => capturing;

	private readonly SerializedProperty property;
	private readonly DrnBinding cap;
	private readonly Panel capBox;
	private readonly Label text;
	private readonly DrnButton clear;
	private bool capturing;

	public DrnToolKey( Panel parent, SerializedProperty property ) : base( parent, "drn-tool-key" )
	{
		this.property = property;
		var box = AddChild<Panel>( "drn-raised drn-tool-keybox" );
		// DrnBinding sets its own root classes on render, so sizing and hiding go on this holder.
		capBox = box.AddChild<Panel>( "drn-tool-cap" );
		cap = capBox.AddChild<DrnBinding>();
		text = box.AddChild<Label>( "drn-label drn-tool-keytext" );
		clear = AddChild<DrnButton>();
		clear.Icon = "close";
		clear.Compact = true;
		clear.Variant = DrnButton.Kind.Ghost;
		clear.Tooltip = "No key";
		clear.Pressed = () => { Set( new ClientInput() ); };
		box.AddEventListener( "onclick", Begin );
		box.AcceptsFocus = true;
	}

	internal void Refresh()
	{
		if ( capturing ) return;
		ClientInput binding;
		try { binding = property.GetValue<ClientInput>(); }
		catch ( Exception ) { binding = default; }
		var action = binding.HasKey ? null : binding.Action;
		cap.Binding = action;
		capBox.SetClass( "hidden", string.IsNullOrWhiteSpace( action ) );
		text.Text = binding.HasKey ? binding.Key.ToUpperInvariant() : string.IsNullOrWhiteSpace( action ) ? "No key" : "";
		text.SetClass( "drn-muted", !binding.HasKey && string.IsNullOrWhiteSpace( action ) );
		clear.SetClass( "hidden", !binding.HasKey && string.IsNullOrWhiteSpace( action ) );
	}

	private void Begin()
	{
		if ( capturing ) return;
		capturing = true;
		capBox.SetClass( "hidden", true );
		text.Text = "Press a key · Esc cancels";
		SpawnMenuHost.KeepOpen( this );
		Input.Keyboard.Capture( Captured );
	}

	private void Captured( IReadOnlyList<string> buttons )
	{
		capturing = false;
		if ( !IsValid ) return;
		if ( buttons is not { Count: > 0 } ) { Refresh(); return; }
		var matches = Input.Keyboard.GetBoundActions( buttons );
		Set( matches.Count > 0 ? new ClientInput { Action = matches[0].Name } : new ClientInput { Key = string.Join( "+", buttons ).ToLowerInvariant() } );
	}

	private void Set( ClientInput next )
	{
		try { property.SetValue( next ); }
		catch ( Exception ) { }
		Refresh();
	}

	public override void OnDeleted()
	{
		if ( capturing ) Input.Keyboard.CancelCapture();
		base.OnDeleted();
	}
}
