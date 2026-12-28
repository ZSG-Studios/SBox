using System;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// Turns the live palette into a stylesheet of drn-* color rules. Layout for the same
/// classes lives in DrnComponents.scss; colors live only here so every screen follows
/// the player's palette, including hover, focus, selected and disabled states.
/// Also applies the Appearance settings (reduced motion, high contrast) to bound roots.
/// </summary>
public static class DrnThemeSheet
{
	// Border widths and shadows for the palette rules below; mirror $drn-row-border, $drn-hairline and $drn-drop-glow in DrnTokens.scss.
	private const string RowBorder = "2px", Hairline = "1px", DropGlow = "12px", MenuShadow = "0 6px 18px";
	private static StyleSheet sheet;
	private static int built = -1;
	private static bool builtContrast;
	private static DrnMenuLook builtLook;
	private static DrnMenuLook look = DrnMenuLook.Normal;

	private static int sampledRevision = -1;
	private static double sampledAt = double.MinValue;
	private static bool reducedMotion, highContrast, compact;
	private static int menuScale = 100;

	/// <summary>appearance.reducedMotion: bound roots get the drn-reduced-motion class.</summary>
	public static bool ReducedMotion { get { Sample(); return reducedMotion; } }
	/// <summary>appearance.highContrast: muted text becomes full text and borders are drawn.</summary>
	public static bool HighContrast { get { Sample(); return highContrast; } }
	/// <summary>appearance.compact ("Compact layout"): bound roots get the drn-compact class (tighter cards, compact buttons and rows).</summary>
	public static bool Compact { get { Sample(); return compact; } }
	/// <summary>"Interface size" (appearance.scale) as a factor, 0.8–1.3: the one size every screen and HUD piece reads, live.
	/// Menus get it from DrnInterfaceScale; no screen adds a factor of its own.</summary>
	public static float MenuScale { get { Sample(); return menuScale / 100f; } }

	// Settings reads walk the saved record, so sample at most a few times a second
	// and immediately when the settings revision moves.
	private static void Sample()
	{
		var now = RealTime.NowDouble;
		if ( DrnPlayerSettings.Revision == sampledRevision && now - sampledAt < 0.25 ) return;
		try
		{
			reducedMotion = DrnPlayerSettings.Flag( "appearance.reducedMotion" );
			highContrast = DrnPlayerSettings.Flag( "appearance.highContrast" );
			compact = DrnPlayerSettings.Compact;
			menuScale = Math.Clamp( DrnPlayerSettings.Percent( "appearance.scale" ), 80, 130 );
			look = new( DrnPlayerSettings.Percent( "appearance.menuOpacity" ), DrnPlayerSettings.Effective( "appearance.corners" ) );
			// A setting the running game has not registered yet reads empty: keep the normal look.
			if ( string.IsNullOrEmpty( look.Corners ) ) look = DrnMenuLook.Normal;
		}
		catch ( Exception )
		{
			reducedMotion = highContrast = compact = false;
			menuScale = 100;
			look = DrnMenuLook.Normal;
		}
		sampledRevision = DrnPlayerSettings.Revision;
		sampledAt = now;
	}

	/// <summary>Menu opacity and corners (appearance.*).</summary>
	public static DrnMenuLook Look { get { Sample(); return look; } }

	/// <summary>The shared sheet for the current palette and contrast setting.</summary>
	public static StyleSheet Current
	{
		get
		{
			var contrast = HighContrast;
			var menu = Look;
			if ( sheet != null && built == DrnTheme.Revision && builtContrast == contrast && builtLook == menu ) return sheet;
			var palette = DrnTheme.Current;
			var key = "drn-theme-" + string.Join( "", palette.Values ).Replace( "#", "" ) + (contrast ? "-hc" : "") + (menu == DrnMenuLook.Normal ? "" : "-" + menu);
			sheet = StyleSheet.FromInline( Css( palette, contrast ) + menu.Rules( palette ), key: key );
			built = DrnTheme.Revision;
			builtContrast = contrast;
			builtLook = menu;
			return sheet;
		}
	}

	/// <summary>
	/// Attach the current palette sheet to <paramref name="panel"/> and its descendants, and set the
	/// drn-reduced-motion / drn-high-contrast / drn-compact root classes. Idempotent: call from Tick.
	/// Keep the returned sheet in <paramref name="applied"/> between calls.
	/// </summary>
	public static void Bind( Panel panel, ref StyleSheet applied )
	{
		if ( panel == null || !panel.IsValid() ) return;
		// Current samples all three settings together, including on a palette cache hit.
		var next = Current;
		panel.SetClass( "drn-reduced-motion", reducedMotion );
		panel.SetClass( "drn-high-contrast", highContrast );
		panel.SetClass( "drn-compact", compact );
		if ( ReferenceEquals( next, applied ) ) return;
		if ( applied != null ) panel.StyleSheet.Remove( applied );
		panel.StyleSheet.Add( next );
		applied = next;
	}

	/// <summary>The generated CSS. Public so tests and tools can inspect it.</summary>
	public static string Css( DrnTheme.Palette p, bool highContrast = false )
	{
		ArgumentNullException.ThrowIfNull( p );
		var muted = highContrast ? p.Text : p.Muted;
		var line = highContrast ? DrnTheme.Mix( p.Raised, p.Text, 55 ) : p.Line;
		var outline = highContrast ? line : "transparent";
		var cardOutline = highContrast ? ".drn-card, .drn-raised { border: " + Hairline + " solid " + line + "; }" : "";
		return $$"""
			.drn-surface { background-color: {{p.Background}}; color: {{p.Text}}; }
			.drn-scrim { background-color: {{p.Scrim}}; }
			.drn-card { background-color: {{p.Panel}}; color: {{p.Text}}; }
			.drn-raised { background-color: {{p.Raised}}; color: {{p.Text}}; }
			/* High contrast only: outline cards so their edges read against the background. Normal palettes add no border, so layouts never shift. */
			{{cardOutline}}
			.drn-divider { background-color: {{line}}; }
			.drn-title, .drn-heading, .drn-label, .drn-text { color: {{p.Text}}; }
			.drn-caption, .drn-muted { color: {{muted}}; }
			.drn-accent-text { color: {{p.Accent}}; }
			.drn-success-text { color: {{p.Success}}; }
			.drn-warning-text { color: {{p.Warning}}; }
			.drn-danger-text { color: {{p.Danger}}; }
			.drn-accent-bar { background-color: {{p.Accent}}; }

			.drn-header { border-bottom: {{Hairline}} solid {{line}}; }
			.drn-header .drn-header-mark { background-color: {{p.Accent}}; }

			.drn-btn { background-color: {{p.Raised}}; color: {{p.Text}}; border: {{RowBorder}} solid {{outline}}; }
			.drn-btn:hover { background-color: {{p.Hover}}; }
			.drn-btn:active { background-color: {{line}}; }
			.drn-btn:focus { border-color: {{p.Text}}; }
			.drn-btn.primary { background-color: {{p.Accent}}; color: {{p.AccentInk}}; }
			.drn-btn.primary:hover { background-color: {{p.AccentHover}}; }
			.drn-btn.primary:active { background-color: {{p.AccentPressed}}; }
			.drn-btn.primary:focus { border-color: {{p.AccentInk}}; }
			.drn-btn.danger { background-color: {{p.Danger}}; color: {{p.DangerInk}}; }
			.drn-btn.danger:focus { border-color: {{p.DangerInk}}; }
			.drn-btn.ghost { background-color: transparent; color: {{p.Text}}; }
			.drn-btn.ghost:hover { background-color: {{p.Raised}}; }
			.drn-btn.ghost.framed, .drn-btn.ghost.framed.disabled { border-color: {{line}}; }
			.drn-btn.ghost.framed.disabled { background-color: transparent; }
			.drn-btn.ghost.framed:focus { border-color: {{p.Text}}; }
			.drn-btn.disabled, .drn-btn:disabled { background-color: {{p.Panel}}; color: {{muted}}; border-color: {{line}}; }

			.drn-tab { background-color: transparent; color: {{muted}}; border: {{RowBorder}} solid {{outline}}; }
			.drn-tab:hover { background-color: {{p.Raised}}; color: {{p.Text}}; }
			.drn-tab:focus { border-color: {{p.Text}}; }
			.drn-tab.selected { background-color: {{p.Selected}}; color: {{p.Text}}; }
			.drn-tab.selected .drn-tab-mark { background-color: {{p.Accent}}; }
			.drn-tab.disabled { color: {{line}}; }
			.drn-tab .drn-tab-count { color: {{muted}}; }
			.drn-tabs.chips .drn-tab { border-color: {{line}}; }
			.drn-tabs.chips .drn-tab.selected { border-color: {{p.Accent}}; }
			.pay-preset.chosen { border-color: {{p.Accent}}; }
			.pay-preset > .pay-preset-mark { color: {{p.Accent}}; }
			.drn-scroll-area .drn-scroll-thumb { background-color: {{DrnTheme.Mix( p.Panel, p.Text, highContrast ? 70 : 35 )}}; }
			/* Outline for content that needs one on any palette (tint swatches, previews): a hairline in the line colour. */
			.drn-line-border { border: {{Hairline}} solid {{line}}; }

			.drn-row { background-color: {{p.Panel}}; color: {{p.Text}}; border: {{RowBorder}} solid {{outline}}; }
			.drn-row:hover { background-color: {{p.Raised}}; }
			.drn-row:focus { border-color: {{p.Text}}; }
			.drn-row.selected { background-color: {{p.Selected}}; border-color: {{p.Accent}}; }
			.drn-row .drn-row-icon { background-color: {{p.Raised}}; color: {{p.Text}}; }
			.drn-row .drn-row-mark { color: {{muted}}; }
			.drn-row.selected .drn-row-mark { color: {{p.Accent}}; }


			.drn-item .drn-item-box { background-color: {{p.Raised}}; border-color: {{line}}; }
			.drn-item.clickable:hover .drn-item-box { border-color: {{DrnTheme.Mix( line, p.Text, 45 )}}; background-color: {{p.Hover}}; }
			.drn-item:focus .drn-item-box { border-color: {{p.Text}}; }
			.drn-item.selected .drn-item-box { border-color: {{p.Accent}}; background-color: {{p.Selected}}; }
			.drn-item.selected.clickable:hover .drn-item-box { border-color: {{p.Accent}}; background-color: {{p.Selected}}; }
			.drn-item.drop-valid .drn-item-box { border-color: {{p.Accent}}; box-shadow: 0 0 {{DropGlow}} {{DrnItemTints.Alpha( p.Accent, "0.45" )}}; }
			.drn-item.ghost .drn-item-box { border-color: {{p.Accent}}; }
			.drn-item-glyph { color: {{p.Text}}; }
			.drn-item.empty .drn-item-box { background-color: {{p.Background}}; border-color: {{line}}; }
			/* The empty look would otherwise cover focus and selection (same weight, later in the sheet). */
			.drn-item.empty:focus .drn-item-box { border-color: {{p.Text}}; }
			.drn-item.empty.selected .drn-item-box { border-color: {{p.Accent}}; background-color: {{p.Selected}}; }
			.drn-item.empty .drn-item-glyph { color: {{muted}}; }
			.drn-item.empty .drn-item-empty-text { color: {{muted}}; }
			.drn-item.empty.drop-valid .drn-item-box { border-color: {{p.Accent}}; }
			.drn-item-amount { background-color: rgba(0, 0, 0, 0.6); color: #FFFFFF; }
			.drn-item .drn-item-marker { color: {{muted}}; }
			.drn-item.mini .drn-item-marker { background-color: rgba(0, 0, 0, 0.6); color: #FFFFFF; }
			.drn-item .drn-item-status.equipped { background-color: {{p.Success}}; color: {{p.SuccessInk}}; }
			.drn-item .drn-item-status.warning { background-color: {{p.Warning}}; color: {{p.WarningInk}}; }
			.drn-item .drn-item-status.blocked { background-color: {{p.Danger}}; color: {{p.DangerInk}}; }
			.drn-item .drn-item-status.locked { background-color: {{p.Background}}; color: {{muted}}; border: {{Hairline}} solid {{line}}; }
			.drn-item .drn-item-status.selected-mark { background-color: {{p.Accent}}; color: {{p.AccentInk}}; }
			.drn-item .drn-item-name { color: {{p.Text}}; }
			{{DrnItemTints.Css( p, highContrast )}}
			.drn-search { background-color: {{p.Background}}; color: {{p.Text}}; border: {{RowBorder}} solid {{line}}; }
			.drn-search.focused { border-color: {{p.Accent}}; }
			.drn-search .drn-search-icon { color: {{muted}}; }
			.textentry .placeholder { opacity: 1; color: {{muted}}; }
			.drn-field .drn-field-box { background-color: {{p.Background}}; color: {{p.Text}}; border: {{RowBorder}} solid {{line}}; }
			.drn-field.focused .drn-field-box { border-color: {{p.Accent}}; }
			.drn-field.invalid .drn-field-box { border-color: {{p.Danger}}; }
			.drn-prefs .preview { border-color: {{line}}; }
			.drn-prefs .field-row { background-color: {{p.Panel}}; border-color: {{p.Panel}}; }
			.drn-prefs .field-row.current { border-color: {{p.Accent}}; }
			.drn-prefs .hex { background-color: {{p.Background}}; color: {{p.Text}}; border-color: {{line}}; }
			.drn-prefs .hex:focus { border-color: {{p.Accent}}; }
			.drn-prefs .hex.invalid { border-color: {{p.Danger}}; }
			.drn-prefs .swatch { background-color: {{p.Raised}}; border-color: {{p.Raised}}; }
			.drn-prefs .swatch:hover { border-color: {{line}}; }
			.drn-prefs .swatch:focus { border-color: {{p.Text}}; }

			.drn-empty .drn-empty-icon { color: {{muted}}; background-color: {{p.Raised}}; }

			.drn-badge { background-color: {{p.Raised}}; color: {{p.Text}}; }
			.drn-badge.accent { background-color: {{p.Accent}}; color: {{p.AccentInk}}; }
			.drn-badge.success { background-color: {{p.Success}}; color: {{p.SuccessInk}}; }
			.drn-badge.warning { background-color: {{p.Warning}}; color: {{p.WarningInk}}; }
			.drn-badge.danger { background-color: {{p.Danger}}; color: {{p.DangerInk}}; }

			.drn-dot { background-color: {{muted}}; }
			.drn-dot.accent { background-color: {{p.Accent}}; }
			.drn-dot.success { background-color: {{p.Success}}; }
			.drn-dot.warning { background-color: {{p.Warning}}; }
			.drn-dot.danger { background-color: {{p.Danger}}; }
			.drn-swatch { border: {{RowBorder}} solid {{line}}; }
			.drn-swatch:hover { border-color: {{p.Text}}; }
			.drn-swatch.selected { border-color: {{p.Accent}}; }
			.drn-identity .drn-avatar { background-color: {{p.Raised}}; color: {{p.Text}}; }

			.drn-menu { background-color: {{p.Panel}}; color: {{p.Text}}; border: {{Hairline}} solid {{line}}; box-shadow: {{MenuShadow}} rgba(0, 0, 0, 0.35); }
			.drn-menu .drn-menu-item { color: {{p.Text}}; border: {{RowBorder}} solid transparent; }
			.drn-menu .drn-menu-item:hover { background-color: {{p.Raised}}; }
			.drn-menu .drn-menu-item:focus { border-color: {{p.Text}}; }
			.drn-menu .drn-menu-item.selected { background-color: {{p.Selected}}; }
			.drn-menu .drn-menu-item.selected .drn-menu-mark { color: {{p.Accent}}; }
			.drn-menu .drn-menu-item.danger { color: {{p.Danger}}; }
			.drn-menu .drn-menu-item.disabled { color: {{line}}; }
			.drn-menu .drn-menu-icon { color: {{muted}}; }
			.drn-menu .drn-menu-item.danger .drn-menu-icon { color: {{p.Danger}}; }
			.drn-select { background-color: {{p.Raised}}; color: {{p.Text}}; border: {{RowBorder}} solid {{outline}}; }
			.drn-select:hover { background-color: {{p.Hover}}; }
			.drn-select:focus, .drn-select.open { border-color: {{p.Accent}}; }
			.drn-select .drn-select-chevron { color: {{muted}}; }
			.drn-select.disabled { background-color: {{p.Panel}}; color: {{muted}}; border-color: {{line}}; }
			.drn-toggle .drn-toggle-track { background-color: {{p.Raised}}; border: {{RowBorder}} solid {{line}}; }
			.drn-toggle .drn-toggle-knob { background-color: {{muted}}; }
			.drn-toggle:hover .drn-toggle-track { border-color: {{p.Text}}; }
			.drn-toggle:focus .drn-toggle-track { border-color: {{p.Text}}; }
			.drn-toggle.on .drn-toggle-track { background-color: {{p.Accent}}; border-color: {{p.Accent}}; }
			.drn-toggle.on .drn-toggle-knob { background-color: {{p.AccentInk}}; }

			.drn-tooltip { background-color: {{p.Raised}}; color: {{p.Text}}; border: {{Hairline}} solid {{line}}; }
			.drn-tooltip .drn-tooltip-detail { color: {{muted}}; }
			.drn-menu .drn-menu-item.highlight { border-color: {{p.Text}}; background-color: {{p.Raised}}; }
			.drn-btn.highlight { border-color: {{p.Text}}; }
			.drn-btn.primary.highlight, .drn-btn.danger.highlight { border-color: {{p.Text}}; }

			.drn-progress { background-color: {{p.Raised}}; }
			.drn-progress .drn-progress-fill { background-color: {{p.Accent}}; }
			.drn-progress.success .drn-progress-fill { background-color: {{p.Success}}; }
			.drn-progress.warning .drn-progress-fill { background-color: {{p.Warning}}; }
			.drn-progress.danger .drn-progress-fill { background-color: {{p.Danger}}; }

			.drn-footer { border-top: {{Hairline}} solid {{line}}; }
			""";
	}
}
