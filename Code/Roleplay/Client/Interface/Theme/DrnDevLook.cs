#if !SERVER
using System;
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>
/// rp_dev_look (editor only): previews a look for screen checks without saving anything: colour preset, interface
/// scale, high contrast and compact layout. The palette is swapped in memory (the saved palette cookie is untouched)
/// and the other three ride an unsaved settings draft, the same preview the Settings page uses. Opening Settings
/// starts its own draft and ends this one; <c>rp_dev_look reset</c> restores the saved look.
/// Interface scale applies to menus when they next open (close and reopen the M menu).
/// </summary>
public static class DrnDevLook
{
	private static DrnSettingsDraft draft;
	private static bool active;

	[ConCmd( "rp_dev_look", Help = "Editor only: preview a look without saving. rp_dev_look <default|gray|dawn> [scale 80-130 in fives] [contrast 0|1] [compact 0|1], or reset." )]
	public static void Set( string palette = "", int scale = 0, int contrast = -1, int compact = -1 )
	{
		if ( !Application.IsEditor ) return;
		if ( string.IsNullOrWhiteSpace( palette ) || palette.Equals( "reset", StringComparison.OrdinalIgnoreCase ) )
		{
			Reset();
			return;
		}

		var chosen = palette.ToLowerInvariant() switch
		{
			"default" => DrnTheme.Default,
			"gray" or "grey" => DrnTheme.Gray,
			"dawn" or "golden" => DrnTheme.Dawn,
			_ => null,
		};
		if ( chosen == null )
		{
			Log.Warning( "rp_dev_look: palette is default, gray or dawn" );
			return;
		}
		DrnTheme.PreviewUnsaved( chosen );

		if ( scale > 0 || contrast >= 0 || compact >= 0 )
		{
			if ( draft == null || !active )
			{
				active = true;
				draft = DrnPlayerSettings.Begin( () => active );
			}
			if ( draft == null )
				Log.Warning( "rp_dev_look: settings preview needs a joined player (press Play first); palette only" );
			else
			{
				if ( scale > 0 && !draft.Set( "appearance.scale", scale.ToString() ) )
					Log.Warning( "rp_dev_look: scale is 80 to 130 in steps of 5" );
				if ( contrast >= 0 ) draft.Set( "appearance.highContrast", contrast > 0 ? "on" : "off" );
				if ( compact >= 0 ) draft.Set( "appearance.compact", compact > 0 ? "on" : "off" );
			}
		}

		Log.Info( $"rp_dev_look: palette {palette.ToLowerInvariant()}, scale {DrnPlayerSettings.Effective( "appearance.scale" )}%, " +
			$"high contrast {DrnPlayerSettings.Effective( "appearance.highContrast" )}, compact {DrnPlayerSettings.Effective( "appearance.compact" )} (not saved; reopen menus for scale)" );
	}

	private static void Reset()
	{
		if ( draft != null ) DrnPlayerSettings.Cancel( draft );
		draft = null;
		active = false;
		DrnTheme.EndPreview();
		Log.Info( "rp_dev_look: saved look restored" );
	}
}
#endif
