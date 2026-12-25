using System;
using System.Collections.Generic;
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>
/// "Interface size" for the menu screens that have their own ScreenPanel: the M menu and its overlays, the scoreboard,
/// the staff screens and private replies, live. Only the factor written here is changed, so another part of Scale is
/// kept. The HUD, the Q and C menus and the pre-join screens read DrnThemeSheet.MenuScale themselves.
/// </summary>
internal sealed class DrnInterfaceScale : GameObjectSystem
{
	private readonly Dictionary<ScreenPanel, float> written = new();

	public DrnInterfaceScale( Scene scene ) : base( scene ) => Listen( Stage.StartUpdate, 10, Apply, "DarkRP interface size" );

	private void Apply()
	{
		if ( Application.IsDedicatedServer ) return;
		var want = DrnThemeSheet.MenuScale;
		foreach ( var screen in Scene.GetAllComponents<ScreenPanel>() )
		{
			var owner = screen.GameObject.Components;
			if ( owner.Get<CityOverlay>() is null && owner.Get<DrnScoreboard>() is null && owner.Get<DrnStaffOverlay>() is null &&
				owner.Get<StaffInbox>() is null && owner.Get<PrivateReplies>() is null ) continue;
			var was = written.TryGetValue( screen, out var last ) ? last : 1f;
			if ( MathF.Abs( want - was ) < 0.0001f || screen.Scale <= 0f ) continue;
			screen.Scale = screen.Scale / was * want;
			written[screen] = want;
		}
		foreach ( var gone in new List<ScreenPanel>( written.Keys ) )
			if ( !gone.IsValid() ) written.Remove( gone );
	}
}
