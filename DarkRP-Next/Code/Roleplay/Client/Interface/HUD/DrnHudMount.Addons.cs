#if !SERVER
using System.Collections.Generic;
using DarkRPNext.Api;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

// Addon HUD elements (H2-21, Addons b694d30d): each registered element (Rp.Ui.HudElements, at most 8) gets one
// DrnAddonSlot at the end of its anchor's column (Top: DrnTopStack, Left: DrnLeftStack), after the game's own cards,
// which are mounted first and always present. Rebuilt when Rp.Ui.Changed fires or a column is replaced. A factory that
// throws or returns nothing (AddonUiRegistry.TryCreate) is skipped until the registry changes, never retried each frame.
internal sealed partial class DrnHudMount
{
	private readonly Dictionary<string, DrnAddonSlot> addonSlots = new();
	private readonly HashSet<string> addonFailed = new();
	private static int addonRevision = 1;
	private int addonBuilt;
	private static bool addonsHeard;

	private static void AddonsChanged() => addonRevision++;

	private void UpdateAddons()
	{
		if ( !addonsHeard )
		{
			addonsHeard = true;
			Rp.Ui.Changed -= AddonsChanged;
			Rp.Ui.Changed += AddonsChanged;
		}
		if ( !topStack.IsValid() || !leftStack.IsValid() ) return;

		var stale = addonBuilt != addonRevision;
		foreach ( var slot in addonSlots.Values )
			if ( !slot.IsValid() || slot.IsDeleting || !ReferenceEquals( slot.Parent, slot.HasClass( "left" ) ? (Panel)leftStack : topStack ) )
				stale = true;
		if ( !stale ) return;

		if ( addonBuilt != addonRevision ) addonFailed.Clear();
		addonBuilt = addonRevision;
		ReleaseAddons();
		foreach ( var element in Rp.Ui.HudElements )
		{
			if ( element is null || addonFailed.Contains( element.Key ) ) continue;
			var left = element.Anchor == HudAnchor.Left;
			var slot = (left ? (Panel)leftStack : topStack).AddChild<DrnAddonSlot>();
			slot.Key = element.Key;
			slot.SetClass( "left", left );
			var panel = AddonUiRegistry.TryCreate( element.Key, element.Create );
			if ( panel is null || !panel.IsValid() )
			{
				addonFailed.Add( element.Key );
				slot.Delete( true );
				continue;
			}
			panel.Parent = slot;
			addonSlots[element.Key] = slot;
		}
	}

	// Editor dev session only: rp_dev_hud_addon on registers one sample element in each column (a "drn.dev" pack would be
	// reserved, so it uses "devsample"); off removes them. DrnDevSession.Active is false on servers and outside the editor.
	private static readonly List<System.IDisposable> devAddons = new();

	[Sandbox.ConCmd( "rp_dev_hud_addon", Help = "Editor dev session: on adds a sample addon HUD element to the top and left columns; off removes them." )]
	public static void DevAddons( string state )
	{
		if ( !DrnDevSession.Active ) return;
		foreach ( var r in devAddons ) r?.Dispose();
		devAddons.Clear();
		if ( state is not ("on" or "1") ) { Log.Info( "Dev addon HUD samples: off." ); return; }
		foreach ( var (id, anchor) in new[] { ( "top", HudAnchor.Top ), ( "left", HudAnchor.Left ) } )
		{
			if ( Rp.Ui.TryRegisterHudElement( "devsample", id, anchor, () => DevSample( anchor ), out var registration, out var error ) )
				devAddons.Add( registration );
			else Log.Warning( $"Dev addon HUD sample {id}: {error}" );
		}
		Log.Info( "Dev addon HUD samples: on." );
	}

	private static Panel DevSample( HudAnchor anchor )
	{
		var colors = DrnTheme.Current;
		var card = new Panel();
		card.AddClass( "dev-sample" );
		card.Style.Set( $"background-color:{colors.Panel};color:{colors.Text};border-color:{colors.Accent};" );
		card.AddChild( new Label( anchor == HudAnchor.Top ? "Addon sample \u00B7 top column" : "Addon sample \u00B7 left column" ) );
		return card;
	}

	private void ReleaseAddons()
	{
		foreach ( var slot in addonSlots.Values )
			if ( slot.IsValid() && !slot.IsDeleting ) slot.Delete( true );
		addonSlots.Clear();
	}
}
#endif
