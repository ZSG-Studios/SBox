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

	/// <summary>Theme a titled panel without replacing an explicit detail or custom callback.</summary>
	public static void Adopt( Panel panel )
	{
		if ( panel == null ) return;
		// The engine treats a callback alone as content and stops looking at ancestors.
		if ( string.IsNullOrWhiteSpace( panel.Tooltip ) )
		{
			if ( panel.Tooltip != null ) panel.Tooltip = null;
			if ( panel.TooltipClass == Class ) Clear( panel );
			return;
		}

		if ( panel.OnTooltip != null ) return;
		panel.TooltipClass = Class;
		panel.OnTooltip = Style;
	}

	private static void Clear( Panel panel )
	{
		panel.OnTooltip = null;
		panel.TooltipClass = null;
	}

	/// <summary>A blank title clears the hint, including its optional detail.</summary>
	public static void Set( Panel panel, string title, string detail = null )
	{
		if ( panel == null ) return;
		if ( string.IsNullOrWhiteSpace( title ) )
		{
			panel.Tooltip = null;
			Clear( panel );
			return;
		}

		panel.Tooltip = title;
		panel.TooltipClass = Class;
		if ( string.IsNullOrWhiteSpace( detail ) )
		{
			panel.OnTooltip = Style;
			return;
		}

		panel.OnTooltip = tip =>
		{
			if ( tip == null || string.IsNullOrWhiteSpace( panel.Tooltip ) ) return;
			Style( tip );
			if ( panel.Tooltip == title ) DrnOverlayHost.AddText( tip, detail, "drn-caption drn-tooltip-detail" );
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
