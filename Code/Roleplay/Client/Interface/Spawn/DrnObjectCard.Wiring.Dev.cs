using System.Linq;
using Sandbox;

#if !SERVER
namespace DarkRPNext.Client;

/// <summary>
/// Editor dev session helpers for the wiring screen checks (Docs/Team/screenchecks/ui-tools.md shots 22–25).
/// Inactive outside the dev session. Everything is placed through the tools' own host requests, so the host's
/// build checks still run.
/// </summary>
internal static class DrnWireLinksDev
{
	[ConCmd( "rp_dev_wiring_setup", Help = "Editor dev session: places a frozen box ahead with a Button (left) and a point Light (right) on it, through the Button and Light tools, ready to wire in C." )]
	public static void DevWiringSetupCommand()
	{
		if ( !DrnDevSession.Active ) { Log.Info( "rp_dev_wiring_setup works only in the editor dev session (rp_dev_session 1)." ); return; }
		var player = Player.FindLocalPlayer();
		var gun = player?.GetWeapon<Toolgun>();
		if ( !player.IsValid() || !gun.IsValid() ) { Log.Info( "rp_dev_wiring_setup: hold the tool gun first (pick any tool in Q)." ); return; }
		var button = gun.GameObject.Components.GetAll<ButtonTool>( FindMode.EverythingInSelfAndDescendants ).FirstOrDefault();
		var light = gun.GameObject.Components.GetAll<LightTool>( FindMode.EverythingInSelfAndDescendants ).FirstOrDefault();
		if ( !button.IsValid() || !light.IsValid() ) { Log.Info( "rp_dev_wiring_setup: the tool gun has no Button or Light tool." ); return; }

		var eye = player.EyeTransform;
		var forward = eye.Rotation.Forward.WithZ( 0 ).Normal;
		var right = eye.Rotation.Right.WithZ( 0 ).Normal;
		var box = new GameObject( true, "dev wiring box" );
		box.WorldPosition = eye.Position + forward * 160 + Vector3.Down * 30;
		box.WorldRotation = Rotation.LookAt( -forward );
		box.AddComponent<ModelRenderer>().Model = Model.Load( "models/dev/box.vmdl" );
		box.AddComponent<BoxCollider>().Scale = 50;
		box.AddComponent<Rigidbody>().MotionEnabled = false;
		Ownable.Set( box, Connection.Local );
		box.NetworkSpawn();

		// Points on the box's face toward the player.
		var face = -forward * 26;
		var left = new Transform( box.WorldTransform.PointToLocal( box.WorldPosition + face - right * 14 ), Rotation.Identity );
		var rightPoint = new Transform( box.WorldTransform.PointToLocal( box.WorldPosition + face + right * 14 ), Rotation.Identity );
		var definition = ResourceLibrary.Get<ButtonDefinition>( button.Definition );
		if ( definition?.Prefab != null )
		{
			var at = new Transform( box.WorldPosition + face - right * 14, Rotation.LookAt( -forward ) );
			button.Spawn( new ToolMode.SelectionPoint { GameObject = box, LocalTransform = left }, definition.Prefab, at, false, "", true );
		}
		light.PlaceOrUpdate( new ToolMode.SelectionPoint { GameObject = box, LocalTransform = rightPoint }, LightTool.LightType.Point, false, 32f, "", true );
		Log.Info( "rp_dev_wiring_setup: box, button and light placed. Open C (rp_dev_tool_wheel is separate) and select the button." );
	}
}
#endif
