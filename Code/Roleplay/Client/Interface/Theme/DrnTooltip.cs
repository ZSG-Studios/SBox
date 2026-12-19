using System;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// DarkRP Next tooltips. The engine shows a tooltip for any panel with <c>Tooltip</c> set; this styles it as ours
/// (palette, type, radius, no Sandbox look) and can add a second, muted line. Every <see cref="DrnThemedPanel"/>
/// (every Drn component) does this already, so <c>Tooltip="Previous page"</c> on a DrnButton just works.
/// For other panels, or a title plus a detail line:
/// <code>
/// DrnTooltip.Set( panel, "Locked", "Unlocks at level 5." );
/// </code>
/// Keep tooltips to a few words; they're for icon-only buttons and short hints, never the only place information lives.
/// </summary>
public static class DrnTooltip
{
	public const string Class = "drn-tooltip";

	/// <summary>Use DarkRP Next styling for <paramref name="panel"/>'s tooltip (keeps its text).</summary>
	public static void Adopt( Panel panel )
	{
		if ( panel == null ) return;
		panel.TooltipClass = Class;
		panel.OnTooltip = Style;
	}

	/// <summary>Set a tooltip: a title line and an optional muted detail line.</summary>
	public static void Set( Panel panel, string title, string detail = null )
	{
		if ( panel == null ) return;
		panel.Tooltip = title;
		panel.TooltipClass = Class;
		panel.OnTooltip = tip =>
		{
			Style( tip );
			if ( !string.IsNullOrEmpty( detail ) ) DrnOverlayHost.AddText( tip, detail, "drn-caption drn-tooltip-detail" );
		};
	}

	/// <summary>Called by the engine with the tooltip panel as it opens: give it the theme.</summary>
	public static void Style( Panel tip )
	{
		if ( tip == null ) return;
		tip.AddClass( Class );
		tip.StyleSheet.Load( DrnThemedPanel.ComponentSheet );
		StyleSheet palette = null;
		DrnThemeSheet.Bind( tip, ref palette );
	}
}
