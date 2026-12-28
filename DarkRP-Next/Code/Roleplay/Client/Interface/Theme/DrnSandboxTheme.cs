using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace DarkRPNext.Client;

/// <summary>
/// Sandbox's own Q/C menus and popups in the DarkRP Next theme. Their colour rules are read from
/// Sandbox's stylesheets as they ship, expanded again with our palette and attached above them,
/// so no Sandbox file changes and an upstream update is picked up as is.
/// </summary>
public static class DrnSandboxTheme
{
	private const string Mixin = "@mixin component-theme";
	private const string Scope = "drn-sbx";
	private const string Scope2 = "drn-sbx-theme";

	/// <summary>Where stylesheets to restyle live: Sandbox's UI and each add-on's asset folder.</summary>
	public static readonly string[] Folders = { "UI", "Pips", "PhotoMode", "circuit", "tools", "align", "access", "blueprint", "stack", "sign" };

	/// <summary>
	/// The override sheet. <paramref name="files"/> are Sandbox stylesheets (path, text): every file
	/// contributes its variables and mixins, and each component-theme is emitted once under our classes.
	/// </summary>
	public static string Css( DrnTheme.Palette p, bool highContrast, IReadOnlyList<(string Path, string Text)> files, DrnMenuLook look = null )
	{
		var shared = new StringBuilder();
		var dark = new StringBuilder();
		var components = new StringBuilder();
		var colourMixins = new StringBuilder();
		var mixinNames = files.SelectMany( f => Definitions( f.Text ) ).Select( d => Regex.Match( d, @"^@mixin ([\w-]+)" ).Groups[1].Value )
			.Where( n => n.Length > 0 && n != "component-theme" ).ToHashSet();
		var count = 0;
		foreach ( var (path, text) in files.Append( (Path: "drn/safeguard.scss", Text: AddonColours) ).OrderBy( f => !f.Path.Replace( '\\', '/' ).EndsWith( "UI/Theme.scss", StringComparison.OrdinalIgnoreCase ) )
			.ThenBy( f => f.Path, StringComparer.OrdinalIgnoreCase ) )
		{
			var name = path.Replace( '\\', '/' ).ToLowerInvariant();
			if ( name.EndsWith( "theme/light.scss" ) || name.EndsWith( "theme/apply.scss" ) ) continue;
			var definitions = Definitions( text ).Select( d => Recolour( d, p ) ).ToList();
			if ( name.EndsWith( "theme/dark.scss" ) )
			{
				dark.Append( string.Concat( definitions ) );
				continue;
			}
			var theme = definitions.FirstOrDefault( d => d.StartsWith( Mixin, StringComparison.Ordinal ) );
			foreach ( var d in definitions.Where( d => d.StartsWith( "@mixin ", StringComparison.Ordinal ) && !d.StartsWith( Mixin, StringComparison.Ordinal ) ) )
			{
				var open = d.IndexOf( '{' );
				colourMixins.Append( "@mixin drn-c-" ).Append( d[7..open].Trim() ).Append( " { " )
					.Append( Colours( d[(open + 1)..d.LastIndexOf( '}' )], mixinNames, p, null ) ).Append( "}\n" );
			}
			// Plain rules of every sheet but the global one, whose selectors would reach DarkRP Next's own panels.
			var mirror = name.EndsWith( "ui/theme.scss" ) ? "" : Colours( Regex.Replace( text, @"/\*.*?\*/|(?<![:\w])//[^\n]*", "", RegexOptions.Singleline ), mixinNames, p,
				name.EndsWith( ".razor.scss" ) || name.EndsWith( ".cs.scss" ) ? path.Replace( '\\', '/' ).Split( '/' )[^1].Split( '.' )[0] : null );
			if ( theme is null )
			{
				shared.Append( string.Concat( definitions ) );
				if ( mirror.Length > 0 ) components.Append( '.' ).Append( Scope ).Append( '.' ).Append( Scope2 ).Append( " { " ).Append( mirror ).Append( "}\n" );
				continue;
			}
			var alias = "drn-theme-" + ++count;
			foreach ( var d in definitions )
				if ( !ReferenceEquals( d, theme ) ) components.Append( d );
			if ( mirror.Length > 0 ) components.Append( '.' ).Append( Scope ).Append( '.' ).Append( Scope2 ).Append( " { " ).Append( mirror ).Append( "}\n" );
			components.Append( "@mixin " ).Append( alias ).Append( theme.Substring( Mixin.Length ) );
			components.Append( '.' ).Append( Scope ).Append( '.' ).Append( Scope2 )
				.Append( " { @include " ).Append( alias ).Append( "; }\n" );
		}
		// Theme.scss first (mixins the rest use), then Dark's names, then ours on top of both.
		look ??= DrnMenuLook.Normal;
		return shared.ToString() + dark + Variables( p, highContrast ) + look.SandboxVariables( p ) + "." + Scope + "." + Scope2 + " { " + EngineControls + " }\n" + PanelRules( p, highContrast ) + colourMixins + components + DrnMenuLook.FullScreenRules( "." + Scope + "." + Scope2 ) + look.SandboxRules( "." + Scope + "." + Scope2, p );
	}

	// ---- colours written outside component-theme: literals become palette roles, and plain rules are repeated ----

	private static readonly Regex ColourDeclaration = new( @"(?<![-\w$])(?<prop>color|background(?:-color|-tint)?|border(?:-(?:left|right|top|bottom))?(?:-color)?|scrollbar-color|box-shadow|outline(?:-color)?|caret-color)\s*:\s*(?<value>[^;{}]+)" );
	private static readonly Regex Literal = new( @"rgba?\(\s*(?<args>[^()]*)\)|#[0-9a-fA-F]{3,8}\b|(?<![\w$-])(?<name>white|black)(?![\w-])" );
	private static readonly Regex ColourToken = new( @"rgba?\([^()]*\)|#[0-9a-fA-F]{3,8}\b|\$[\w-]+(?=\s*(?:!important)?\s*$)|(?<![\w$-])(?:white|black|transparent)(?![\w-])" );

	/// <summary>A stylesheet's own literal colours, swapped for the palette. Black shades stay black.</summary>
	public static string Recolour( string text, DrnTheme.Palette p ) => ColourDeclaration.Replace( text, m =>
	{
		var value = m.Groups["value"].Value;
		if ( value.Contains( "gradient" ) || value.Contains( "url(" ) ) return m.Value;
		var border = m.Groups["prop"].Value.StartsWith( "border", StringComparison.Ordinal );
		return $"{m.Groups["prop"].Value}: {Literal.Replace( value, x => Role( x, p, border ) )}";
	} );

	private static string Role( Match m, DrnTheme.Palette p, bool border )
	{
		int r, g, b;
		var alpha = "1";
		if ( m.Groups["name"].Success ) r = g = b = m.Value == "white" ? 255 : 0;
		else if ( m.Value[0] == '#' )
		{
			var hex = m.Value.Substring( 1 );
			if ( hex.Length is 3 or 4 ) hex = string.Concat( hex.Select( c => $"{c}{c}" ) );
			(r, g, b) = Channels( "#" + hex );
			if ( hex.Length == 8 ) alpha = (Convert.ToInt32( hex.Substring( 6, 2 ), 16 ) / 255f).ToString( "0.##", CultureInfo.InvariantCulture );
		}
		else
		{
			var args = m.Groups["args"].Value.Split( ',' ).Select( a => a.Trim() ).ToArray();
			if ( args.Length == 2 )
			{
				// rgba( white, 0.5 ) or rgba( $variable, 0.5 ); variables already follow the palette.
				if ( args[0] is not ("white" or "black") ) return m.Value;
				r = g = b = args[0] == "white" ? 255 : 0;
				alpha = args[1];
			}
			else
			{
				if ( args.Length < 3 || !int.TryParse( args[0], out r ) || !int.TryParse( args[1], out g ) || !int.TryParse( args[2], out b ) ) return m.Value;
				if ( args.Length > 3 ) alpha = args[3];
			}
		}
		var light = (0.2126f * r + 0.7152f * g + 0.0722f * b) / 255f;
		var opaque = alpha is "1" or "1.0";
		if ( light < 0.08f && !opaque ) return m.Value; // a shade over whatever is behind it
		int max = Math.Max( r, Math.Max( g, b ) ), min = Math.Min( r, Math.Min( g, b ) );
		string role;
		if ( max - min < 40 )
			role = light > 0.75f ? p.Text : light > 0.4f ? (border ? p.Line : p.Muted) : light > 0.2f ? p.Raised : light > 0.1f ? p.Panel : p.Background;
		else
		{
			var hue = max == r ? 60f * (g - b) / (max - min) : max == g ? 120f + 60f * (b - r) / (max - min) : 240f + 60f * (r - g) / (max - min);
			if ( hue < 0 ) hue += 360;
			role = hue is >= 165 and < 280 ? p.Accent : hue is >= 70 and < 165 ? p.Success : hue is >= 25 and < 70 ? p.Warning : p.Danger;
			// A dark tint of a colour is a soft fill, not the full colour.
			if ( light < 0.3f && opaque ) alpha = "0.3";
		}
		return alpha is "1" or "1.0" ? role : Alpha( role, alpha );
	}

	private static (int, int, int) Channels( string hex ) =>
		(Convert.ToInt32( hex.Substring( 1, 2 ), 16 ), Convert.ToInt32( hex.Substring( 3, 2 ), 16 ), Convert.ToInt32( hex.Substring( 5, 2 ), 16 ));

	// Top-level statements of a block: (head, body) for a nested block, (statement, null) otherwise.
	private static IEnumerable<(string Head, string Body)> Statements( string text )
	{
		int start = 0, depth = 0, open = 0;
		for ( var i = 0; i < text.Length; i++ )
		{
			var c = text[i];
			if ( c is '"' or '\'' )
			{
				var close = text.IndexOf( c, i + 1 );
				if ( close > 0 ) i = close;
				continue;
			}
			if ( c == '{' && depth++ == 0 ) open = i;
			else if ( c == '}' && --depth == 0 )
			{
				yield return (text[start..open].Trim(), text[(open + 1)..i]);
				start = i + 1;
			}
			else if ( c == ';' && depth == 0 )
			{
				yield return (text[start..i].Trim(), null);
				start = i + 1;
			}
		}
		if ( depth == 0 && text[start..].Trim() is { Length: > 0 } last ) yield return (last, null);
	}

	/// <summary>Only the colour rules of a block, with their nesting; "" when it sets none.</summary>
	private static string Colours( string block, HashSet<string> mixins, DrnTheme.Palette p, string component )
	{
		var rules = new StringBuilder();
		foreach ( var (head, body) in Statements( block ) )
		{
			if ( body is not null )
			{
				if ( head.StartsWith( '@' ) ) continue;
				var inner = Colours( body, mixins, p, null );
				if ( inner.Length > 0 ) rules.Append( Scoped( head, component ) ).Append( " { " ).Append( inner ).Append( "}\n" );
			}
			// A sheet's variables are already emitted at the top level. Inside a block the parser puts the value in place
			// of the name and skips the line as malformed.
			else if ( head.StartsWith( '$' ) ) continue;
			else if ( head.StartsWith( "@include ", StringComparison.Ordinal ) )
			{
				var call = head.Substring( 9 ).Trim();
				var name = Regex.Match( call, @"^[\w-]+" ).Value;
				if ( mixins.Contains( name ) ) rules.Append( "@include drn-c-" ).Append( call ).Append( ";\n" );
			}
			else if ( ColourDeclaration.Match( head ) is { Success: true, Index: 0 } m )
			{
				var prop = m.Groups["prop"].Value;
				var value = Literal.Replace( m.Groups["value"].Value.Trim(), x => Role( x, p, prop.StartsWith( "border", StringComparison.Ordinal ) ) );
				if ( value.Contains( "gradient" ) || value.Contains( "url(" ) ) continue;
				if ( prop == "background" ) (prop, value) = ("background-color", value == "none" ? "transparent" : value);
				if ( prop.StartsWith( "border", StringComparison.Ordinal ) && !prop.EndsWith( "color", StringComparison.Ordinal ) )
				{
					// "1px solid $line": only the colour is repeated, so widths stay the sheet's own.
					var token = ColourToken.Match( value );
					if ( !token.Success ) continue;
					(prop, value) = (prop + "-color", token.Value);
				}
				rules.Append( prop ).Append( ": " ).Append( value ).Append( ";\n" );
			}
		}
		return rules.ToString();
	}

	// A component's own sheet only reaches its component, so keep its bare selectors inside that component here too.
	private static string Scoped( string selectors, string component ) => component is null ? selectors : string.Join( ", ",
		selectors.Split( ',' ).Select( s => s.Trim() ).Select( s => s.Length == 0 || char.IsUpper( s[0] ) || s.Contains( component ) ? s : $"{component} {s}" ) );

	// Safeguard and Circuit parse their styles from strings in their own code, so there is no sheet to read: their colour
	// rules are repeated here by class name. Only the colours are used; its layout stays its own.
	private const string AddonColours = @"
		.sg-page {
			color: $ui-text;
			.sg-rule { background-color: $ui-well; }
			.sg-title { @include ui-section-header; }
			.sg-btn { @include ui-sidebar-row; background-color: $ui-well;
				&.selected { @include ui-selected( $ui-catalog-selected-bg ); .sg-caption { color: $ui-selected-text; } }
			}
			.sg-input { @include ui-text-entry; }
		}
		.circuit-tab {
			color: $ui-text;
			.ct-list, .ct-body { @include ui-scroll; scrollbar-color: $color-accent $ui-well; }
			.ct-filter { @include ui-text-entry; }
			.ct-rail { @include ui-sidebar; .ct-filter { @include ui-text-entry; } }
			.ct-pane { background-color: $ui-menu-body; color: $ui-text; }
			.ct-heading { @include ui-menu-window-header; }
			&.ct-narrow .ct-rail { border-bottom: 1px solid $ui-separator; }
			.ct-section { @include ui-sidebar-heading; background-color: $ui-blue-soft; }
			.ct-row { @include ui-sidebar-row;
				.ct-match { color: $color-accent; }
				&.voice-pending, &.voice-pending:hover { background-color: transparent; .ct-icon, .ct-name { color: $ui-text-label; } }
				&.selected { @include ui-selected( $ui-catalog-selected-bg ); .ct-name, .ct-icon, .ct-match { color: $ui-selected-text; } }
			}
		}
		.circuit-sheet-help {
			color: $ui-text;
			.wire-choice.wire-configure, .wire-choice.wire-back, .wire-choice.wire-device { color: $ui-text-strong; }
			.wire-config-hint { color: $ui-text-label; background-color: $ui-well; }
			.wire-config-status { color: $color-accent; &.wire-config-error { color: $ui-text-strong; } }
			.wire-identity {
				.wire-caption { color: $ui-text-label; }
				.wire-label { @include ui-text-entry; }
				.wire-uuid-copy { color: $ui-text-label; &:hover { color: $ui-text-strong; } }
			}
			.wire-editing, .wire-pick-hint { color: $ui-text-strong; background-color: $ui-popup-bg; }
			.wire-choice { color: $ui-text-strong; background-color: $ui-well;
				&:hover { background-color: $ui-hover-fill; }
				&.wire-selected, &.wire-save { @include ui-selected( $ui-catalog-selected-bg ); border: 1px solid $color-accent; }
			}
			.wire-endpoint { .circuit-end-part { color: $ui-text-strong; } .wire-end-id { color: $ui-text-label; } }
			.circuit-port-row { color: $ui-text; background-color: $ui-well;
				&.wire-selectable:hover { background-color: $ui-hover-fill; border-color: $color-accent; }
				&.pending, &.wire-current { border-color: $color-accent; background-color: $ui-blue-soft; }
				&.wire-compatible .port-direction { color: $ui-sidebar-heading-text; }
				&.wire-incompatible .port-direction { color: $ui-text-muted; }
				.wire-compat { color: $ui-sidebar-heading-text; }
			}
			.wire-reading, .wire-pin-title { color: $ui-text-strong; }
		}
		.wire-check { background-color: $ui-well; color: $ui-text-strong; }
		.wire-paint-heading { .wire-value { color: $ui-text; } }
		.wire-thickness { .wire-choice { color: $ui-text; background-color: $ui-well;
			&:hover { background-color: $ui-hover-fill; }
			&.wire-selected { @include ui-selected( $ui-catalog-selected-bg ); border-color: $color-accent; } } }
		.wire-batch {
			color: $ui-text;
			.batch-target { border: 1px solid $ui-well; }
			.batch-title { color: $ui-text-strong; }
			.batch-count, .batch-index { color: $ui-sidebar-heading-text; }
			.wire-choice, .batch-apply { background-color: $ui-well; &:hover { background-color: $ui-hover-fill; } }
			.batch-input.wire-selected { border-color: $color-accent; }
			.batch-apply, .batch-apply:hover { @include ui-selected( $ui-catalog-selected-bg ); border-color: $color-accent; .batch-count, .wire-toggle { color: $ui-selected-text; } }
		}
		.wire-inspector-shade { .wire-inspector-card { background-color: $ui-menu-body; color: $ui-text; } }
		.circuit-catalog {
			color: $ui-text;
			.circuit-row.voice-pending, .circuit-row.voice-pending:hover, .mode-choices .mode-option.voice-pending, .mode-choices .mode-option.voice-pending:hover { color: $ui-text-label; }
			.circuit-tv { .tv-size { @include ui-text-entry; } }
			.filter-player { background-color: $ui-well;
				.filter-pick { &:hover { background-color: $ui-hover-fill; } }
				.filter-name { color: $ui-text; }
				.filter-action { background-color: $ui-control-bg; color: $ui-text; &:hover { background-color: $ui-hover-fill; } &.selected { @include ui-selected( $ui-catalog-selected-bg ); } }
			}
			.circuit-part-settings { .part-note { color: $ui-text; } .part-reset { color: $ui-sidebar-heading-text; &:hover { background-color: $ui-hover-fill; } } }
			.mode-choices { .mode-option { background-color: $ui-well; color: $ui-text; &:hover { background-color: $ui-hover-fill; } &.selected { @include ui-selected( $ui-catalog-selected-bg ); } } }
		}
		.circuit-guide-button { background-color: $ui-well; color: $ui-text-strong; &:hover { background-color: $ui-hover-fill; } }
		.circuit-door {
			color: $ui-text;
			.door-model, .door-button { background-color: $ui-well; &:hover { background-color: $ui-hover-fill; } &.selected { border-color: $color-accent; @include ui-selected( $ui-catalog-selected-bg ); } }
			.door-check { color: $ui-sidebar-heading-text; }
			.selected .door-check { color: $ui-selected-text; }
			.door-hint { color: $ui-text-label; }
		}
		.circuit-picker {
			color: $ui-text;
			.choice-toggle, .choice-option, .sound-preview { @include ui-sidebar-row; background-color: $ui-input-bg; color: $ui-text-strong;
				&:hover { background-color: $ui-blue-soft; } &.selected { @include ui-selected( $ui-catalog-selected-bg ); } }
		}
		.placement-identity {
			background-color: $ui-well; color: $ui-text;
			.placement-caption { color: $ui-text-strong; }
			.placement-uuid, .placement-summary { color: $ui-text-label; }
			.placement-label { @include ui-text-entry; }
			.placement-clear, .placement-ports { &:hover { background-color: $ui-hover-fill; } }
		}
		.circuit-chip-editor { .row UIButton.button.delete { background-color: $ui-well; color: $ui-text-strong; IconPanel, .iconpanel { color: $ui-danger; } } }
		.align-offsets, .stack-offsets {
			color: $ui-text;
			.grid-lock.grid-locked { @include ui-selected( $ui-selected-bg ); }
			.offset-title { @include ui-section-header; }
			.step-value { color: $ui-text-strong; }
			.axis-name { color: $ui-text-muted; }
			.axis-value { background-color: $ui-row-alt; color: $ui-text-strong; &:focus { border-color: $color-accent; } }
		}
		AccessDisplay {
			.instrument { background-color: $ui-menu-body; color: $ui-text; }
			.percent { color: $color-accent; }
			.signal-track { background-color: $ui-well; }
			.signal-fill { background-color: $color-accent; }
			.cancel-hint { color: $ui-text-label; }
		}
		.circuit-camera-setup { .aim-bearing { color: $color-accent; } }";

	// The engine's controls carry their own styles (Sandbox.UI and core/styles/base), mostly in its blue. Every
	// colour rule of theirs that is not neutral is restated here; our scope class puts ours on top. SandboxTheme's
	// test reads the engine's sheets and fails when a blue rule has no line here.
	private const string EngineControls = @"
		.slidercontrol > .inner > .track { background-color: $ui-slider-track; }
		.slidercontrol > .inner > .track > .track-active { background-color: $color-accent; }
		.slidercontrol > .inner > .track > .tick { background-color: $ui-separator; }
		.slidercontrol > .inner > .track > .thumb { background-color: $color-accent; }
		.slidercontrol:hover > .inner > .track > .thumb { box-shadow: 0 0 0 4px $ui-blue-soft; }
		.slidercontrol:active > .inner > .track > .thumb { box-shadow: 0 0 0 6px $ui-hover-fill; }
		.slidercontrol .value-tooltip > .label, .slidercontrol .value-tooltip > .tail { background-color: $ui-tooltip-bg; color: $ui-tooltip-text; }
		.slidercontrol.property { background-color: $ui-control-bg; }
		.slidercontrol.property > .prefix-chip, .slidercontrol.property:hover > .prefix-chip,
		NumberEntry.is-float > .prefix-label, NumberEntry.is-float:hover > .prefix-label,
		NumberEntry.is-int > .prefix-label, NumberEntry.is-int:hover > .prefix-label,
		VectorControl NumberEntry.x > .prefix-label, VectorControl NumberEntry.x:hover > .prefix-label,
		VectorControl NumberEntry.y > .prefix-label, VectorControl NumberEntry.y:hover > .prefix-label,
		VectorControl NumberEntry.z > .prefix-label, VectorControl NumberEntry.z:hover > .prefix-label,
		VectorControl NumberEntry.w > .prefix-label, VectorControl NumberEntry.w:hover > .prefix-label { color: $ui-text-label; background-color: $ui-blue-soft; }
		.switchcontrol .switch-frame { background-color: $ui-check-bg; }
		.switchcontrol .switch-frame .switch-inner { background-color: $ui-text-muted; }
		.switchcontrol.active .switch-frame { background-color: $color-accent; }
		.switchcontrol.active .switch-inner { background-color: $drn-ink; }
		EnumControl DropDown, EnumControl ButtonGroup { background-color: $ui-control-bg; }
		EnumControl ButtonGroup Button { color: $ui-text-muted; }
		EnumControl ButtonGroup Button .icon { color: $color-accent; }
		EnumControl ButtonGroup Button:hover { color: $ui-text; }
		EnumControl ButtonGroup Button:hover .icon { color: $color-accent; }
		EnumControl ButtonGroup Button:active { background-color: $ui-hover-fill; color: $ui-text; }
		EnumControl ButtonGroup Button:active .icon { color: $color-accent; }
		EnumControl ButtonGroup Button.active { background-color: $ui-selected-bg; color: $ui-selected-text; }
		EnumControl ButtonGroup Button.active .icon { color: $ui-selected-text; }
		ColorAlphaControl, ColorHueControl, ColorSaturationValueControl { border: 1px solid $ui-control-border; }
		ColorAlphaControl:hover, ColorHueControl:hover, ColorSaturationValueControl:hover { border: 1px solid $color-accent; }
		ColorAlphaControl:active, ColorHueControl:active, ColorSaturationValueControl:active { border: 1px solid $ui-text-strong; }
		.colorcontrol { background-color: $ui-control-bg; }
		.colorpickercontrol > .header > .tabs { background-color: $ui-well; }
		.colorpickercontrol > .header > .tabs > .button.active { background-color: $ui-hover-fill; }
		.colortextentry.invalid { color: $ui-danger; }
		.textentry { caret-color: $color-accent; }
		.popup-panel { background-color: $ui-popup-bg; color: $ui-text; }
		.popup-panel button:hover { background-color: $ui-hover-fill; color: $ui-text-strong; }
		.menulist { background-color: $ui-popup-bg; border: 1px solid $ui-separator; color: $ui-text; }
		.menu.active, .menu.open, .menu:active { background-color: $ui-hover-fill; }
		.menu.separator { background-color: $ui-separator; }
		scrollbar > .thumb { background-color: $ui-scroll-thumb; }
		.filegrid .filetile.selected { background-color: $ui-selected-bg; }
		.columnview th.drop-target { background-color: $ui-blue-soft; }
		.treeview .tree-row.selected { background-color: $ui-selected-bg; }
		.treeview .tree-row .tree-checkbox.checked .checkmark, .treeview .tree-row .tree-checkbox.mixed .checkmark { background-color: $color-accent; border-color: $color-accent; color: $drn-ink; }
		.gradient-control:hover, .gradient-control:focus { border-color: $color-accent; }
		.gradient-popup { background-color: $ui-popup-bg; border: 1px solid $ui-separator; color: $ui-text; }
		.gradient-popup .preset:hover { border-color: $color-accent; }
		.gradient-popup .stop-field .textentry:focus { border-color: $color-accent; }
		.gradient-popup .gradient-toolbar .buttongroup > .button.active { background-color: $ui-selected-bg; color: $ui-selected-text; }

		ToolInfoPanel .accent { background-image: linear-gradient( to right, rgba( $color-accent, 0.6 ), rgba( $color-accent, 0 ) ) !important; }
		BuilderRadialMenu .highlight { background-image: linear-gradient( to bottom, rgba( $color-accent, 0 ) 0%, rgba( $color-accent, 0.33 ) 16.9%, rgba( $color-accent, 0 ) 16.9% ) !important; }
		Nameplate .card .speaking-glow { background: radial-gradient( rgba( $color-accent, 0.7 ) 0%, transparent 70% ) !important; }";

	/// <summary>Our values for Sandbox's palette variables. Public for the tests.</summary>
	public static string Variables( DrnTheme.Palette p, bool highContrast )
	{
		var muted = highContrast ? p.Text : p.Muted;
		var line = highContrast ? DrnTheme.Mix( p.Raised, p.Text, 55 ) : p.Line;
		var edge = DrnTheme.Mix( p.Raised, p.Text, highContrast ? 70 : 35 );
		var values = new (string Name, string Value)[]
		{
			("color-accent", p.Accent), ("hud-accent", p.Accent), ("color-text", p.Text), ("drn-ink", p.AccentInk),
			// Menu.scss: the Q and C menus' inherited text colour.
			("menu-color", p.Text), ("menu-text", Alpha( p.Text, "0.67" )), ("menu-text-strong", p.Text),
			("ui-blue", p.Accent), ("ui-hover-border", p.Accent), ("ui-blue-soft", Alpha( p.Accent, "0.14" )),
			("ui-danger", p.Danger), ("ui-hover-fill", Alpha( p.Accent, "0.22" )),
			("ui-selected-bg", p.Selected), ("ui-selected-text", p.Text),
			("ui-text", p.Text), ("ui-text-strong", p.Text), ("ui-text-muted", muted), ("ui-text-label", muted),
			("ui-text-placeholder", muted), ("ui-text-disabled", edge), ("ui-text-disabled-hover", muted),
			("ui-well", p.Background), ("ui-popup-bg", p.Panel), ("ui-popup-bg-light", p.Raised),
			("ui-popup-hover", p.Hover), ("ui-separator", line),
			("ui-menu-body", Alpha( p.Background, "0.93" )), ("ui-catalog-surface", Alpha( p.Panel, "0.93" )),
			("ui-resource-preview-bg", p.Hover), ("ui-resource-preview-hover-bg", p.Raised),
			("ui-catalog-selected-bg", p.Selected), ("ui-button-bg", p.Selected), ("ui-sidebar-heading-text", p.Accent),
			("ui-tooltip-bg", p.Raised), ("ui-tooltip-text", p.Text), ("ui-tooltip-shadow", "none"),
			("ui-control-border", line), ("ui-control-bg", p.Raised), ("ui-control-border-hover", edge),
			("ui-input-bg", p.Background), ("ui-input-border", line), ("ui-check-bg", p.Background),
			("ui-row-alt", Alpha( p.Text, "0.03" )), ("ui-row-hover-outline", p.Accent), ("ui-field-border", line),
			("ui-scroll-track", p.Background), ("ui-slider-track", edge), ("ui-scroll-thumb", edge),
			("ui-tile-bg", p.Raised), ("ui-spawn-preview-bg", Alpha( p.Text, "0.04" )),
			("ui-tile-title-bg", p.Panel), ("ui-tile-title-text", p.Text), ("ui-tile-outline", p.Accent),
			("ui-card-hover-bg", p.Hover), ("ui-card-hover-text", p.Text), ("ui-card-hover-subtext", muted)
		};
		return string.Concat( values.Select( v => $"${v.Name}: {v.Value};\n" ) );
	}

	/// <summary>
	/// Palette colours for our own panels whose stylesheets are compiled with the default colours
	/// (DrnSurface mixins and $drn-ui-* tokens). Public for the tests.
	/// </summary>
	public static string PanelRules( DrnTheme.Palette p, bool highContrast )
	{
		var muted = highContrast ? p.Text : p.Muted;
		var line = highContrast ? DrnTheme.Mix( p.Raised, p.Text, 55 ) : p.Line;
		var rules = new (string Selector, string Body)[]
		{
			("DrnDoorLabel .door-card", $"background-color: {p.Panel}; color: {p.Text}; border-color: {line};"),
			("DrnDoorLabel .door-title", $"color: {p.Text};"),
			("DrnDoorLabel .door-room", $"color: {p.Text};"),
			("DrnDoorLabel .door-status", $"color: {muted};"),
			("DrnDoorLabel .door-guide", $"color: {muted};"),
			("DrnDoorLabel .door-rent", $"color: {muted};"),
			("DrnDoorLabel .door-rent.overdue", $"color: {p.Warning};"),
			("DrnDoorLabel .door-status.for-sale", $"color: {p.Success};"),
			("DrnDoorLabel .door-status.city", $"color: {p.Accent};"),
			("DrnUsePrompt .prompt .binding", $"background-color: {p.Raised}; color: {p.Text}; border-color: {line};"),
			("DrnUsePrompt .prompt .binding.status", $"color: {p.Text};"),
			("CivicBallotPanel", $"color: {p.Text};"),
			("CivicBallotPanel .hint", $"color: {muted};"),
			("CivicBallotPanel button", $"background-color: {p.Raised}; color: {p.Text};"),
			("CivicBallotPanel button:hover", $"background-color: {p.Hover};"),
			("CivicBallotPanel button:focus", $"box-shadow: 0 0 0 2px {p.Accent} inset;"),
			("CivicBallotPanel .card", $"border-color: {line};"),
			("CivicBallotPanel .header", $"border-color: {line};"),
			("CivicBallotPanel .footer", $"border-color: {line};"),
			("CivicBallotPanel .clock", $"background-color: {p.Raised}; color: {muted};"),
			("CivicBallotPanel .option", $"border-color: {line};"),
			("CivicBallotPanel .option .number", $"background-color: {p.Background}; color: {p.Accent};"),
			("CivicBallotPanel .option .mark", $"color: {muted};"),
			("CivicBallotPanel .option.selected", $"border-color: {p.Accent}; background-color: {p.Selected};"),
			("CivicBallotPanel .option.selected:hover", $"background-color: {p.Hover};"),
			("CivicBallotPanel .option.selected .number", $"background-color: {p.Accent}; color: {p.AccentInk};"),
			("CivicBallotPanel .option.selected .mark", $"color: {p.Accent};"),
			("CivicBallotPanel .option:focus", $"box-shadow: 0 0 0 4px {p.Warning} inset;"),
			("CivicBallotPanel .option:focus .number", $"background-color: {p.Warning}; color: {p.WarningInk};"),
			("CivicBallotPanel .footer .submit", $"background-color: {p.Accent}; color: {p.AccentInk};"),
			("CivicBallotPanel .footer .submit:hover", $"background-color: {p.AccentHover};"),
			("CivicBallotPanel .footer .submit:focus", $"box-shadow: 0 0 0 2px {p.Background} inset, 0 0 0 2px {p.Accent};"),
			("CivicBallotPanel .footer .submit.disabled", $"background-color: {p.Background}; border-color: {line}; color: {muted};"),
			("CivicBallotPanel .option.disabled", $"background-color: {p.Background}; border-color: {line}; color: {muted};"),
			("DrnMenuShell .avatar-initial label", $"color: {p.Text};"),
			(".drn-msg-line", $"background-color: {p.Background};"),
			(".drn-msg-mine", $"background-color: {p.Raised};"),
			(".pay-preset.chosen", $"border-color: {p.Accent};"),
			(".pay-preset > .pay-preset-mark", $"color: {p.Accent};"),
			("DrnCrosshairSettings .field-value", $"color: {p.Text};"),
			("DrnCrosshairSettings .step", $"background-color: {p.Raised};"),
			("DrnCrosshairSettings .step:hover", $"background-color: {p.Hover};"),
			("DrnCrosshairSettings .step.filled", $"background-color: {p.Accent};"),
			("DrnCrosshairSettings .step.current", $"border-color: {p.Text};"),
			("DrnCrosshairSettings .crosshair-preview", $"background-color: {p.Background}; border-color: {line};"),
			(".drn-intro .foot button:focus", $"border-color: {p.Text};"),
			("DrnAtmStandby.idle", $"background-color: {p.Background}; color: {p.Text};"),
			("DrnAtmStandby.idle .mark", $"background-color: {p.Accent};"),
			("DrnAtmStandby.idle .rule", $"background-color: {line};"),
			("DrnAtmStandby.idle iconpanel", $"color: {p.Accent};")
		};
		// The root's two classes outrank each panel's own stylesheet.
		return string.Concat( rules.Select( r => $".{Scope}.{Scope2} {r.Selector} {{ {r.Body} }}\n" ) );
	}

	private static string Alpha( string hex, string alpha ) =>
		$"rgba( {Convert.ToInt32( hex.Substring( 1, 2 ), 16 )}, {Convert.ToInt32( hex.Substring( 3, 2 ), 16 )}, " +
		$"{Convert.ToInt32( hex.Substring( 5, 2 ), 16 )}, {alpha} )";

	/// <summary>The top-level variables and mixins of a stylesheet, without its imports and rules.</summary>
	public static List<string> Definitions( string text )
	{
		var found = new List<string>();
		var clean = System.Text.RegularExpressions.Regex.Replace( text ?? "", @"/\*.*?\*/|(?<![:\w])//[^\n]*", "",
			System.Text.RegularExpressions.RegexOptions.Singleline );
		int start = 0, depth = 0;
		for ( var i = 0; i < clean.Length; i++ )
		{
			var c = clean[i];
			if ( c == '{' ) depth++;
			var ends = c == '}' && --depth == 0 || c == ';' && depth == 0;
			if ( !ends ) continue;
			var statement = clean[start..(i + 1)].Trim();
			start = i + 1;
			if ( statement.StartsWith( '$' ) || statement.StartsWith( "@mixin ", StringComparison.Ordinal ) )
				found.Add( statement + "\n" );
		}
		return found;
	}

#if !SERVER
	private static Sandbox.UI.StyleSheet sheet;
	private static (int Revision, bool Contrast, DrnMenuLook Look, string Rules, string Engine)? built;
	private static bool failed;
	private static Sandbox.UI.Panel bound;

	/// <summary>Attach the sheet to the root that holds Sandbox's menus. Cheap to call every frame.</summary>
	public static void Bind( Sandbox.UI.Panel root, ref Sandbox.UI.StyleSheet applied )
	{
		if ( root is null || !root.IsValid() || failed ) return;
		var next = Current();
		if ( next is null ) return;
		root.SetClass( Scope, true );
		root.SetClass( Scope2, true );
		// A rebuilt root has no sheet yet, even when the sheet itself is unchanged.
		if ( !ReferenceEquals( next, applied ) || !ReferenceEquals( root, bound ) )
		{
			if ( applied is not null ) root.StyleSheet.Remove( applied );
			root.StyleSheet.Add( next );
			applied = next;
			bound = root;
		}
		Sweep( root, next );
	}

	// The add-ons also open screens of their own (keypad, wire inspector, camera setup); a tablet and ATM screens are in the world,
	// and the engine paints selected text cyan from code. Look for both a few times a second.
	private static readonly List<(System.WeakReference<Sandbox.UI.Panel> Root, Sandbox.UI.StyleSheet Sheet)> others = new();
	private static double sweptAt;

	/// <summary>Takes the sheet off the other roots and lets go of every root, so none keeps a removed scene.</summary>
	internal static void Forget()
	{
		foreach ( var (held, added) in others )
			if ( held.TryGetTarget( out var root ) && root.IsValid() ) root.StyleSheet.Remove( added );
		others.Clear();
		bound = null;
	}

	private static void Sweep( Sandbox.UI.Panel main, Sandbox.UI.StyleSheet next )
	{
		if ( RealTime.NowDouble - sweptAt < 0.25 ) return;
		sweptAt = RealTime.NowDouble;
		others.RemoveAll( entry => !entry.Root.TryGetTarget( out var root ) || !root.IsValid() );
		var scene = Game.ActiveScene;
		if ( scene is null ) return;
		var roots = scene.GetAllComponents<ScreenPanel>().Select( s => (Sandbox.UI.Panel)s.GetPanel() )
			.Concat( scene.GetAllComponents<Sandbox.WorldPanel>().Select( w => (Sandbox.UI.Panel)w.GetPanel() )
				.Where( p => p is not null && p.IsValid() && p.Children.Any( c => c.HasClass( "access-tablet" ) || c.HasClass( "drn-atm-standby" ) ) ) )
			.Where( p => p is not null && p.IsValid() )
			.ToList();
		foreach ( var root in roots )
		{
			if ( ReferenceEquals( root, main ) ) continue;
			root.SetClass( Scope, true );
			root.SetClass( Scope2, true );
			var at = others.FindIndex( entry => entry.Root.TryGetTarget( out var held ) && ReferenceEquals( held, root ) );
			if ( at >= 0 )
			{
				if ( ReferenceEquals( others[at].Sheet, next ) ) continue;
				root.StyleSheet.Remove( others[at].Sheet );
				others.RemoveAt( at );
			}
			root.StyleSheet.Add( next );
			others.Add( (new( root ), next) );
		}
		if ( Color.Parse( DrnTheme.Current.Accent ) is not { } accent ) return;
		foreach ( var entry in roots.Append( main ).Distinct().SelectMany( r => r.Descendants ).OfType<Sandbox.UI.TextEntry>() )
			entry.SelectionColor = accent.WithAlpha( 0.35f );
	}

	private static Sandbox.UI.StyleSheet Current()
	{
		var contrast = DrnThemeSheet.HighContrast;
		var look = DrnThemeSheet.Look;
		// Statics survive a hotload, so our own rules are part of the key: editing them rebuilds the sheet.
		var key = (DrnTheme.Revision, contrast, look, AddonColours, EngineControls);
		if ( built == key ) return sheet;
		try
		{
			sheet = Sandbox.UI.StyleSheet.FromInline( Css( DrnTheme.Current, contrast, Read(), look ), key: $"drn-sandbox-{key.Revision}{(contrast ? "-hc" : "")}-{look}" );
			built = key;
		}
		catch ( Exception e )
		{
			failed = true;
			Log.Warning( $"DarkRP Next could not restyle the Sandbox menus: {e.Message}" );
		}
		return sheet;
	}

	private static List<(string, string)> Read() => Folders
		.SelectMany( folder => FileSystem.Mounted.FindFile( folder, "*.scss", true ).Select( file => $"{folder}/{file}" ) )
		.Select( path => (path, FileSystem.Mounted.ReadAllText( path )) )
		.ToList();
#endif
}
