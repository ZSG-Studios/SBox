using System;
using System.Linq;
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>
/// Staff camera: spectate a player (orbit around them) or fly a free camera. It runs only after the host granted
/// the mode (<c>DrnStaffAdmin.Grant</c>, sent only to staff holding <c>drn.spectate</c> / <c>drn.freecam</c>), and the
/// host ends it the moment access changes or the target leaves. Players can never start it: there is no key or
/// command for it, only the staff admin page. While it runs your own player stands still, doesn't turn and can't fire, use or reload.
/// Mouse looks around, WASD flies (free cam), Run flies faster. Created on demand, never networked.
/// </summary>
public sealed class DrnStaffCamera : Component, ICameraModifier, Local.IPlayerEvents
{
	private static DrnStaffCamera instance;
	private static bool hooked;

	/// <summary>The mode the host granted, None when off.</summary>
	public static DrnStaffView Mode { get; private set; }
	/// <summary>The spectated connection, empty for free cam.</summary>
	public static Guid Target { get; private set; }
	/// <summary>Display name of the spectated player, empty when none.</summary>
	public static string TargetName { get; private set; } = "";

	private Vector3 position;
	private Angles angles;
	private float distance = 160f;

	internal static void Hook()
	{
		if ( hooked ) return;
		hooked = true;
#if !SERVER
		DrnStaffAdmin.ViewGranted += Apply;
#endif
	}

	/// <summary>Turn the camera off locally (access lost, or the host already ended it).</summary>
	internal static void End() => Apply( DrnStaffView.None, Guid.Empty );

	private static void Apply( DrnStaffView mode, Guid target )
	{
		Mode = mode;
		Target = mode == DrnStaffView.Spectate ? target : Guid.Empty;
		TargetName = Connection.Find( Target )?.DisplayName ?? "";
		// Ended or changed: hear from your own place again until the camera finds the new target.
		DrnCommsVoice.ListenFrom = null;
		var scene = Game.ActiveScene;
		if ( mode == DrnStaffView.None || scene is null || !scene.IsValid() )
		{
			if ( instance.IsValid() ) instance.GameObject.Destroy();
			instance = null;
			return;
		}
		if ( !instance.IsValid() || instance.Scene != scene )
		{
			var go = scene.CreateObject();
			go.Name = "drn_staff_camera";
			go.NetworkMode = NetworkMode.Never;
			instance = go.Components.Create<DrnStaffCamera>();
		}
		if ( scene.Camera is { } cam )
		{
			instance.position = cam.WorldPosition;
			instance.angles = cam.WorldRotation.Angles();
		}
		DrnStaffOverlay.Ensure();
	}

	int ICameraModifier.CameraOrder => 10_000;

	void ICameraModifier.ModifyCamera( CameraComponent camera, ref CameraView view )
	{
		if ( camera != Scene.Camera || Mode == DrnStaffView.None ) return;
		// Never your own first-person arms or held weapon over another view. Your player's camera pass puts the tag
		// back as it wants it once the staff camera is gone.
		camera.RenderExcludeTags.Add( "firstperson" );
		// Watching your own body (only the one-player dev session can): the engine hides it as the first-person viewer's.
		if ( Target == Connection.Local?.Id ) camera.RenderExcludeTags.Remove( "viewer" );
		if ( Mode == DrnStaffView.Spectate )
		{
			var body = TargetObject();
			if ( body is null ) return;
			var focus = body.WorldPosition + Vector3.Up * 64f;
			var rotation = angles.ToRotation();
			var tr = Scene.Trace.Ray( focus, focus - rotation.Forward * distance ).IgnoreGameObjectHierarchy( body ).Radius( 6f ).Run();
			view.Position = tr.EndPosition;
			view.Rotation = rotation;
			return;
		}
		view.Position = position;
		view.Rotation = angles.ToRotation();
	}

	protected override void OnUpdate()
	{
		if ( Mode == DrnStaffView.None ) { GameObject.Destroy(); return; }
		var look = Input.AnalogLook;
		angles = new Angles( Math.Clamp( angles.pitch + look.pitch, -89f, 89f ), angles.yaw + look.yaw, 0f );
		if ( Mode == DrnStaffView.Spectate )
		{
			var body = TargetObject();
			if ( body is null ) TargetName = "";
			ListenAt( body );
			return;
		}
		var speed = Input.Down( "run" ) ? 1200f : 400f;
		var move = Input.AnalogMove;
		position += angles.ToRotation() * new Vector3( move.x, move.y, 0f ) * speed * Time.Delta;
		if ( Input.Down( "jump" ) ) position += Vector3.Up * speed * Time.Delta;
		if ( Input.Down( "duck" ) ) position -= Vector3.Up * speed * Time.Delta;
	}

	// Ears on the watched player, facing where you look: their surroundings sound as they do to them.
	private void ListenAt( GameObject body )
	{
		var ears = GameObject.Components.GetOrCreate<AudioListener>();
		ears.Enabled = body is not null;
		if ( body is null ) { DrnCommsVoice.ListenFrom = null; return; }
		WorldPosition = body.WorldPosition + Vector3.Up * 64f;
		// Turning alone must move the listener too: it takes the camera's direction when this transform changes.
		WorldRotation = angles.ToRotation();
		DrnCommsVoice.ListenFrom = body.WorldPosition;
	}

	private GameObject TargetObject() =>
		Scene.GetAllComponents<Player>().FirstOrDefault( p => p.IsValid() && p.Network.Owner?.Id == Target )?.GameObject;

	/// <summary>Player actions that stay off while the staff camera runs: no firing, reloading, using, dropping, flying or undoing.</summary>
	internal static readonly string[] BlockedActions = ["attack1", "attack2", "reload", "use", "drop", "noclip", "undo", "die", "flashlight"];

	// Your own player stays put, doesn't turn and can't act while the staff camera runs. Sandbox posts OnMove at the
	// start of the player's input pass (Player.OnControl), before carry, weapons, use and noclip read input.
	void Local.IPlayerEvents.OnMove( ref bool allowMovement )
	{
		allowMovement = false;
		if ( Mode == DrnStaffView.None ) return;
		foreach ( var action in BlockedActions ) Input.Clear( action );
	}
	void Local.IPlayerEvents.OnCameraMove( ref Angles angles ) => angles = default;

	protected override void OnDestroy()
	{
		if ( instance == this || !instance.IsValid() ) DrnCommsVoice.ListenFrom = null;
		if ( instance == this ) instance = null;
	}
}
