#if !SERVER
using System;

namespace DarkRPNext.Client;

/// <summary>Opens the ATM screen when the host accepts Use on an ATM (<c>GameManager.AtmOpened</c>). One per client scene.</summary>
internal sealed class DrnAtmMount : GameObjectSystem
{
	private readonly Action<DrnAtmSnapshot> opened;

	public DrnAtmMount( Scene scene ) : base( scene )
	{
		if ( Application.IsDedicatedServer || !scene.IsValid() || scene.IsEditor ) return;
		opened = Opened;
		GameManager.AtmOpened += opened;
		Listen( Stage.StartUpdate, 0, RefreshSigns, "ATM standby glass" );
	}

	private RealTimeUntil nextRefresh;

	private void RefreshSigns()
	{
		if ( nextRefresh > 0 || !Scene.Camera.IsValid() ) return;
		nextRefresh = 0.35f;
		foreach ( var atm in DrnAtm.In( Scene ) )
		{
			if ( atm.GameObject.Name == "drn_teller_desk" || !atm.GetComponent<ModelRenderer>().IsValid() ) continue;
			var signs = atm.GameObject.Children.Find( x => x.IsValid() && x.Name == "drn_atm_signs" );
			var distance = Scene.Camera.WorldPosition.Distance( atm.WorldPosition );
			if ( signs.IsValid() )
			{
				if ( distance > 720f ) signs.Destroy();
				continue;
			}
			if ( distance > 640f ) continue;
			signs = new GameObject( atm.GameObject, false, "drn_atm_signs" );
			signs.Flags |= GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked;
			signs.LocalTransform = Transform.Zero;
			AddSign( signs, true, 1.25f, 62.57f, 29.8f, 4.32f );
			AddSign( signs, false, 1.54f, 49.6f, 24f, 18f );
			// A small pool of reflected light makes the metal surround readable in deep shade.
			var glow = new GameObject( signs, true, "drn_atm_glow" );
			glow.LocalPosition = new Vector3( 14, 0, 51 );
			var light = glow.Components.Create<PointLight>();
			light.Radius = 32;
			light.LightColor = new Color( 1f, 0.87f, 0.68f ) * 0.24f;
			light.Shadows = false;
			signs.Enabled = true;
		}
	}

	private static void AddSign( GameObject parent, bool fascia, float x, float z, float width, float height )
	{
		var go = new GameObject( parent, false, fascia ? "drn_atm_fascia" : "drn_atm_idle" );
		go.LocalPosition = new Vector3( x, 0, z );
		go.LocalRotation = Rotation.Identity;
		go.LocalScale = Vector3.One * (width / (1200f * Sandbox.UI.WorldPanel.ScreenToWorldScale));
		var surface = go.Components.Create<WorldPanel>();
		surface.PanelSize = new Vector2( 1200, 1200 * height / width );
		surface.RenderScale = 1;
		surface.Billboard = TextRenderer.BillboardMode.None;
		surface.Lighting = false;
		surface.InteractionRange = 0;
		go.Components.Create<DrnAtmStandby>().Fascia = fascia;
		// A fast open can precede the first nearby sign refresh.
		go.Enabled = fascia || !parent.Parent.Children.Exists( x => x.IsValid() && x.Enabled && x.Name == "drn_atm_glass" );
	}

	private void Opened( DrnAtmSnapshot atm )
	{
		// Only the live scene's system answers; others may linger while a scene retires.
		if ( Scene.IsValid() && !Scene.IsDestroyed && ReferenceEquals( Scene, Game.ActiveScene ) ) DrnAtmOverlay.Open( atm );
	}

	public override void Dispose()
	{
		if ( opened != null ) GameManager.AtmOpened -= opened;
		base.Dispose();
	}
}
#endif
