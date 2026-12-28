#if !SERVER
using System;
using DarkRPNext.Api;
using Sandbox;
using Sandbox.UI;

namespace CityExamples;

/// <summary>
/// Addon UI example (H2-21, Docs/Addons/Api.md "Addon tabs and HUD elements"): the valet pack adds a "Valet stand" page
/// to the city menu's rail and a small card to the HUD's left stack. Both only show text and open the menu; anything a
/// player does from them would still be a request the host checks (ValetDesk.TryPark on the host).
/// </summary>
internal sealed class ValetUi : GameObjectSystem<ValetUi>, ISceneStartup
{
	private IDisposable tab;
	private IDisposable card;

	public ValetUi( Scene scene ) : base( scene ) { }

	void ISceneStartup.OnClientInitialize()
	{
		if ( tab is not null || Game.IsOnMenu || !Scene.IsValid() || Scene.IsEditor || Scene != Game.ActiveScene ) return;

		if ( !Rp.Ui.TryRegisterTab( "quayside", "valet", "Valet stand", "local_parking", BuildPage, out tab, out var error ) )
			Log.Warning( $"[valet] tab not added: {error}" );
		if ( !Rp.Ui.TryRegisterHudElement( "quayside", "valet_card", HudAnchor.Left, BuildCard, out card, out error ) )
			Log.Warning( $"[valet] HUD card not added: {error}" );
	}

	// The shell wraps this in its page frame (title, states), so the body is only the content.
	private static Panel BuildPage()
	{
		var body = new Panel();
		body.AddClass( "drn-card" );
		Text( body, "Hand your keys to a valet at the quayside stand. The fee is set by the stand's business.", "drn-body" );
		Text( body, "Server owners can close the stand in darkrp/settings.json (Addons.quayside.valet_open).", "drn-caption" );
		return body;
	}

	private static Panel BuildCard()
	{
		var card = new Panel();
		card.AddClass( "drn-hud-card" );
		Text( card, "Valet parking at the quayside", "drn-hud-caption" );
		return card;
	}

	private static void Text( Panel parent, string text, string style )
	{
		var label = new Label { Text = text };
		label.AddClass( style );
		parent.AddChild( label );
	}

	public override void Dispose()
	{
		tab?.Dispose();
		card?.Dispose();
		tab = card = null;
		base.Dispose();
	}
}
#endif
