using Sandbox.UI;

namespace DarkRPNext.Client;

// The menu uses the shared drn-* classes, so the player's palette, high contrast and reduced motion
// reach it through the runtime theme sheet instead of inline colours. The legacy topic pages keep their
// own selectors; their colours come from TopicCss, built from the same palette.
public partial class DrnMenuShell
{
	private StyleSheet themeSheet;
	private StyleSheet paletteSheet;
	private Panel themedRoot;

	private static StyleSheet paletteCurrent;
	private static int paletteBuilt = -1;
	private static bool paletteContrast;

	private void BindTheme()
	{
		var root = Panel;
		if ( root == null || !root.IsValid() ) return;
		if ( !ReferenceEquals( themedRoot, root ) )
		{
			themedRoot = root;
			themeSheet = null;
			paletteSheet = null;
			root.StyleSheet.Load( DrnThemedPanel.ComponentSheet );
		}
		// The dimmed backdrop behind the menu follows the palette's scrim.
		root.SetClass( "drn-scrim", true );
		DrnThemeSheet.Bind( root, ref themeSheet );

		var next = PaletteSheet();
		if ( ReferenceEquals( next, paletteSheet ) ) return;
		if ( paletteSheet != null ) root.StyleSheet.Remove( paletteSheet );
		root.StyleSheet.Add( next );
		paletteSheet = next;
	}

	private static StyleSheet PaletteSheet()
	{
		var contrast = DrnThemeSheet.HighContrast;
		if ( paletteCurrent != null && paletteBuilt == DrnTheme.Revision && paletteContrast == contrast ) return paletteCurrent;
		var palette = DrnTheme.Current;
		var key = "drn-menu-shell-" + string.Join( "", palette.Values ).Replace( "#", "" ) + (contrast ? "-hc" : "");
		paletteCurrent = StyleSheet.FromInline( TopicCss( palette, contrast ), key: key );
		paletteBuilt = DrnTheme.Revision;
		paletteContrast = contrast;
		return paletteCurrent;
	}

	/// <summary>Palette colours for the legacy topic pages. Layout stays in DrnMenuShell.razor.scss.</summary>
	internal static string TopicCss( DrnTheme.Palette p, bool highContrast = false )
	{
		var muted = highContrast ? p.Text : p.Muted;
		var line = highContrast ? DrnTheme.Mix( p.Raised, p.Text, 55 ) : p.Line;
		return $$"""
			DrnMenuShell button { background-color: {{p.Raised}}; color: {{p.Text}}; border: 1px solid {{line}}; }
			DrnMenuShell button:hover { border-color: {{p.Accent}}; }
			DrnMenuShell button:focus { border-color: {{p.Text}}; }
			DrnMenuShell button.current, DrnMenuShell .body button.entry-primary { background-color: {{p.Accent}}; color: {{p.AccentInk}}; }
			DrnMenuShell button.current:hover, DrnMenuShell .body button.entry-primary:hover { background-color: {{p.AccentHover}}; }
			DrnMenuShell button.current:focus, DrnMenuShell .body button.entry-primary:focus { border-color: {{p.AccentInk}}; box-shadow: 0 0 0 2px {{p.Background}} inset; }

			DrnMenuShell .topic-drawer, DrnMenuShell .request-note, DrnMenuShell .task-panel, DrnMenuShell .staff-info,
			DrnMenuShell .held-results, DrnMenuShell .item-summary, DrnMenuShell .discard-review { background-color: {{p.Panel}}; color: {{p.Text}}; }
			DrnMenuShell .textentry { background-color: {{p.Background}}; color: {{p.Text}}; border: 1px solid {{line}}; }
			DrnMenuShell .textentry:hover { border-color: {{p.Accent}}; }

			DrnMenuShell .request-note { border-left: 3px solid {{p.Accent}}; }
			DrnMenuShell .task-panel .request-note { background-color: {{p.Background}}; }
			DrnMenuShell .quote-time, DrnMenuShell .guide-back, DrnMenuShell .task-title, DrnMenuShell .shop-list .held-item,
			DrnMenuShell .home-staff button iconpanel, DrnMenuShell .stack-row .stack-icon, DrnMenuShell .stack-row .stack-count,
			DrnMenuShell .item-summary .item-id, DrnMenuShell .stack-back { color: {{p.Accent}}; }
			DrnMenuShell .tile-arrow, DrnMenuShell .staff-info iconpanel, DrnMenuShell .stack-row .stack-arrow { color: {{muted}}; }

			DrnMenuShell .shop-list .offer-review { background-color: {{p.Background}}; color: {{p.Text}}; border: 1px solid {{line}}; }
			DrnMenuShell .shop-list .offer-review .changed-price { color: {{p.Warning}}; }
			DrnMenuShell .shop-list .private-quote { background-color: {{p.Background}}; }
			DrnMenuShell .shop-list .private-quote:hover, DrnMenuShell .shop-list .private-quote:focus { background-color: {{line}}; }

			DrnMenuShell .held-results:focus { box-shadow: 0 0 0 2px {{p.Accent}} inset; }
			DrnMenuShell .tile-state { background-color: {{p.Raised}}; color: {{p.Text}}; border: 1px solid {{line}}; border-left: 3px solid {{p.Accent}}; }
			DrnMenuShell .held-cell button.stack-row { border: 2px solid {{line}}; }
			DrnMenuShell .held-cell button.stack-row:hover, DrnMenuShell .held-cell.draft-cell button.stack-row { border-color: {{p.Accent}}; }
			DrnMenuShell .held-cell button.stack-row .tile-summary { border-bottom: 1px solid {{line}}; }
			DrnMenuShell .item-summary { border-left: 3px solid {{p.Accent}}; }
			DrnMenuShell .item-summary .item-action { background-color: {{p.Raised}}; }

			DrnMenuShell .body button.item-summary:focus, DrnMenuShell .body button.stack-row:focus,
			DrnMenuShell .body button.stack-back:focus, DrnMenuShell .body button.give-preview:focus {
				background-color: {{p.Accent}}; color: {{p.AccentInk}}; border-color: {{p.AccentInk}};
			}
			DrnMenuShell .body button.item-summary:focus label, DrnMenuShell .body button.item-summary:focus .item-id,
			DrnMenuShell .body button.stack-row:focus label, DrnMenuShell .body button.stack-row:focus .stack-count,
			DrnMenuShell .body button.stack-row:focus .stack-icon, DrnMenuShell .body button.stack-row:focus .stack-arrow,
			DrnMenuShell .body button.stack-back:focus label, DrnMenuShell .body button.give-preview:focus label { color: {{p.AccentInk}}; }
			DrnMenuShell .body button.discard-open:focus { background-color: {{p.Warning}}; color: {{p.WarningInk}}; border-color: {{p.WarningInk}}; }

			DrnMenuShell .discard-review { border: 2px solid {{p.Danger}}; }
			DrnMenuShell .discard-review .discard-title { color: {{p.Danger}}; }
			DrnMenuShell .discard-review .discard-warning { color: {{p.Warning}}; }
			DrnMenuShell .discard-review .discard-approve { color: {{p.Danger}}; border-color: {{p.Danger}}; }
			DrnMenuShell .discard-review .discard-approve:hover, DrnMenuShell .discard-review .discard-approve:focus {
				background-color: {{p.Danger}}; color: {{p.DangerInk}}; border-color: {{p.DangerInk}};
			}

			DrnMenuShell .guide-frame.home-frame .staff-info { background-color: {{p.Background}}; }
			/* s&box scores a selector list by its first selector, so the strongest one leads: the active rail entry
			   must outrank the shell's transparent button, hover and focus rules. */
			DrnMenuShell .guide-frame.home-frame .home-nav > button.primary.drn-btn:focus,
			DrnMenuShell .guide-frame.home-frame .home-nav > button.primary.drn-btn:hover,
			DrnMenuShell .guide-frame.home-frame .home-nav > button.primary.drn-btn { background-color: {{p.Accent}}; color: {{p.AccentInk}}; }
			DrnMenuShell .guide-frame.home-frame .home-heading .home-brand { background-color: {{p.Background}}; box-shadow: 0 0 0 1px {{p.Accent}} inset; }
			DrnMenuShell .body .clarification-flow .note-review { border-left: 3px solid {{p.Accent}}; }
			DrnMenuShell .body .ride-lookup .ride-target { border-left: 3px solid {{p.Accent}}; }
			""";
	}
}
