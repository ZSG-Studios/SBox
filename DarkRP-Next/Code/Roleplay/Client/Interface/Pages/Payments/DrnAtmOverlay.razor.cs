using System;
using System.Linq;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// Attaches the local screen to the machine's glass. Only the model-less teller uses a screen overlay.
/// (see DrnAtmMount); closes on Escape, the Close button, death, or once the player is clearly out of
/// the ATM's reach. The host checks range again on every request (TooFar).
/// </summary>
public sealed partial class DrnAtmOverlay : ICameraModifier
{
	private float fittedScale;
	private Panel fittedPanel;
	private GameObject inputSource;
	private Sandbox.WorldInput pointer;
	private Panel pressed;

	// CityOverlay suppresses gameplay actions after this hook. Native WorldInput updates
	// later, so use its world hover but capture the button edges here, before suppression.
	private protected override bool HandleShortcut()
	{
		if ( !Terminal || !pointer.IsValid() ) return false;
		var hit = pointer.Hovered;
		var button = hit.IsValid() && hit.AncestorsAndSelf.Contains( Panel )
			? hit.AncestorsAndSelf.FirstOrDefault( x => x.ElementName == "button" ) : null;
		if ( Input.Pressed( "attack1" ) ) pressed = button;
		if ( Input.Released( "attack1" ) )
		{
			var down = pressed;
			pressed = null;
			if ( button.IsValid() && ReferenceEquals( down, button ) && !button.IsDeleting &&
				button.IsVisible && !button.HasClass( "disabled" ) )
				button.CreateEvent( "onclick" );
		}
		else if ( !Input.Down( "attack1" ) ) pressed = null;
		return true;
	}

	int ICameraModifier.CameraOrder => 900;

	void ICameraModifier.ModifyCamera( CameraComponent camera, ref CameraView view )
	{
		if ( !Terminal || camera != Scene.Camera || !previousCursor.HasValue || !SessionValid() ) return;

		// Look squarely at the actual glass. Leave the pawn, eye angles and banking range alone.
		var normal = machine.WorldRotation.Forward;
		var centre = WorldPosition;
		var scale = machine.WorldScale.x;
		var distance = 23f * scale;
		var eye = centre + normal * distance;
		var pawn = Player.FindLocalPlayer();
		var obstruction = Scene.Trace.Ray( centre + normal, eye ).Radius( 0.5f )
			.IgnoreGameObjectHierarchy( machine.GameObject ).IgnoreGameObjectHierarchy( pawn.GameObject )
			.WithoutTags( "trigger" ).Run();
		if ( obstruction.Hit || obstruction.StartedSolid ) { Close(); return; }

		view.Position = eye;
		view.Rotation = Rotation.LookAt( -normal, Vector3.Up );
		view.FieldOfView = 2f * MathF.Atan( Math.Max( 11.5f, 15f / Math.Max( Screen.Aspect, 0.1f ) ) / 23f ) * 180f / MathF.PI;
		camera.RenderExcludeTags.Add( "firstperson" );

		// A world root may have a different logical size from its texture. Fit once per scale change.
		if ( Panel is not { IsValid: true } root ) return;
		foreach ( var child in root.Children )
		{
			if ( child is not DrnAtmScreen screen ) continue;
			var size = root.Box.Rect.Size * root.ScaleFromScreen;
			var fit = Math.Min( size.x / 800f, size.y / 600f );
			if ( fit <= 0 || (ReferenceEquals( screen, fittedPanel ) && fit == fittedScale) ) return;
			var transform = new PanelTransform();
			transform.AddMatrix3D( Matrix.CreateScale( fit ) );
			screen.Style.Transform = transform;
			fittedScale = fit;
			fittedPanel = screen;
			return;
		}
	}
	private const string SheetPath = "/Roleplay/Client/Interface/Pages/Payments/DrnAtmOverlay.razor.scss";
	// Slack over the host's use distance, so a small step never closes it; the host's TooFar is the real rule.
	private const float WalkAwaySlack = 48;
	private const float MinimumReach = 128;

	private DrnAtmSnapshot? snapshot;
	private float reach = MinimumReach;
	private DrnAtm machine;
	private Connection viewer;
	private MouseVisibility? previousCursor;
	private bool Terminal => machine is not null;

	/// <summary>Show the screen for this ATM, or refresh it when it is already open.</summary>
	internal static void Open( DrnAtmSnapshot atm )
	{
		var scene = Game.ActiveScene;
		if ( !scene.IsValid() || atm.Atm == Guid.Empty ) return;
		var target = DrnAtm.Find( scene, atm.Atm );
		if ( !target.IsValid() || !DrnFocus.Has || scene.IsEditor || Application.IsDedicatedServer ) return;
		var current = Current( scene );
		if ( current != null && current.snapshot?.Atm == atm.Atm &&
			ReferenceEquals( current.viewer, Connection.Local ) && current.SessionValid() )
		{
			current.Show( atm );
			return;
		}
		current?.Close();

		// A teller desk is an invisible ATM with no renderer or glass.
		if ( target.GameObject.Name == "drn_teller_desk" )
		{
			Switch<DrnAtmOverlay>( "ATM" )?.Show( atm );
			return;
		}
		if ( !scene.Camera.IsValid() || !target.GetComponent<ModelRenderer>().IsValid() || !PrepareTerminal( scene ) ) return;

		// The local child inherits the wall's orientation. Its pixel grid never replicates.
		var glass = new GameObject( target.GameObject, false, "drn_atm_glass" );
		glass.Flags |= GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked;
		glass.LocalPosition = new Vector3( 1.61f, 0, 49.6f );
		glass.LocalRotation = Rotation.Identity;
		glass.LocalScale = Vector3.One * (24f / (800f * Sandbox.UI.WorldPanel.ScreenToWorldScale));
		var surface = glass.Components.Create<Sandbox.WorldPanel>();
		surface.PanelSize = new Vector2( 800, 600 );
		surface.RenderScale = 1f;
		surface.Billboard = TextRenderer.BillboardMode.None;
		surface.Lighting = false;
		surface.InteractionRange = atm.UseDistance > 0 ? atm.UseDistance + WalkAwaySlack : MinimumReach;
		var terminal = glass.Components.Create<DrnAtmOverlay>();
		terminal.machine = target;
		// World panels need a cursor ray router. Own only the router created for this visit.
		if ( !scene.GetAllComponents<Sandbox.WorldInput>().Any( x => x.Active ) )
		{
			var source = new GameObject( scene.Camera.GameObject, false, "drn_atm_pointer" );
			source.Flags |= GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked;
			source.LocalPosition = Vector3.Zero;
			source.LocalRotation = Rotation.Identity;
			terminal.pointer = source.Components.Create<Sandbox.WorldInput>();
			terminal.pointer.LeftMouseAction = "";
			terminal.pointer.RightMouseAction = "";
			terminal.inputSource = source;
			source.Enabled = true;
		}
		terminal.previousCursor = Mouse.Visibility;
		Mouse.Visibility = MouseVisibility.Visible;
		terminal.SetStandby( false );
		glass.Enabled = true;
		terminal.Show( atm );
		Sound.Play( "sounds/drn/atm/open.sound" );
	}

	/// <summary>The open ATM overlay in this scene, if any.</summary>
	internal static DrnAtmOverlay Current( Scene scene ) => scene.IsValid() ? ActiveOverlay( scene ) as DrnAtmOverlay : null;

	private void Show( DrnAtmSnapshot atm )
	{
		viewer = Connection.Local;
		snapshot = atm;
		// The host's use distance plus slack, or where the player stood if that was further (a lagging position).
		reach = Math.Max( atm.UseDistance > 0 ? atm.UseDistance + WalkAwaySlack : MinimumReach,
			(DistanceTo( atm.Atm ) ?? 0) + WalkAwaySlack );
		StateHasChanged();
	}

	private float? DistanceTo( Guid atm )
	{
		var found = DrnAtm.Find( Scene, atm );
		var pawn = Player.FindLocalPlayer();
		return found.IsValid() && pawn.IsValid() ? pawn.WorldPosition.Distance( found.WorldPosition ) : null;
	}

	private protected override bool SessionValid()
	{
		if ( snapshot is not { } atm || viewer == null || !ReferenceEquals( viewer, Connection.Local ) ) return false;
		if ( Terminal && (!machine.IsValid() || !machine.Active || machine.AtmId != atm.Atm) ) return false;
		var pawn = Player.FindLocalPlayer();
		return pawn.IsValid() && pawn.Health > 0 && DistanceTo( atm.Atm ) is { } distance && distance <= reach;
	}

#if !SERVER
	private Panel sheetRoot;

	protected override void OnTreeFirstBuilt()
	{
		base.OnTreeFirstBuilt();
		// Overlay roots can be replaced without a new visit; load the sheet once per root.
		if ( Panel.IsValid() && !ReferenceEquals( sheetRoot, Panel ) )
		{
			sheetRoot = Panel;
			Panel.StyleSheet.Load( SheetPath );
		}
	}
#endif

	// The two world panels are translucent. Depth alone cannot guarantee draw order.
	private void SetStandby( bool show )
	{
		if ( !machine.IsValid() ) return;
		var signs = machine.GameObject.Children.Find( x => x.IsValid() && x.Name == "drn_atm_signs" );
		if ( !signs.IsValid() ) return;
		var idle = signs.Children.Find( x => x.IsValid() && x.Name == "drn_atm_idle" );
		if ( idle.IsValid() ) idle.Enabled = show;
	}

	private void ReleaseCursor()
	{
		if ( previousCursor is not { } saved ) return;
		previousCursor = null;
		SetStandby( true );
		if ( inputSource.IsValid() ) inputSource.Destroy();
		inputSource = null;
		pressed = null;
		pointer = null;
		if ( Mouse.Visibility == MouseVisibility.Visible ) Mouse.Visibility = saved;
	}

	private protected override void Close()
	{
		if ( previousCursor.HasValue && DrnFocus.Has && SessionValid() )
			Sound.Play( "sounds/drn/atm/close.sound" );
		ReleaseCursor();
		base.Close();
	}

	protected override void OnDestroy()
	{
		ReleaseCursor();
		base.OnDestroy();
	}

	protected override int BuildHash() => HashCode.Combine( snapshot, Terminal );
}

// Reuse the normal navigation veto without creating a full-screen ScreenPanel.
public abstract partial class CityOverlay
{
	private protected static bool PrepareTerminal( Scene scene ) =>
		ActiveOverlay( scene ) is not { } active || active.CloseForNavigation();
}
