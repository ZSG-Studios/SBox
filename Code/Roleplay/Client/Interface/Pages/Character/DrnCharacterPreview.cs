using System;
using System.Collections.Generic;
using Sandbox;
using Sandbox.UI;

namespace DarkRPNext.Client;

/// <summary>
/// Character page preview: a private copy of the local player's body and clothing in its own render scene,
/// tinted with the colour being picked. The real pawn is never changed; only Apply (and the host) do that.
/// Drag left or right to turn the model.
/// </summary>
public sealed class DrnCharacterPreview : ScenePanel
{
	/// <summary>The preset to show (an <see cref="Appearance"/> id). Below zero shows the worn tint.</summary>
	[Parameter] public int Tint { get; set; } = -1;

	private SkinnedModelRenderer source;
	private SkinnedModelRenderer body;
	private readonly List<(SkinnedModelRenderer Copy, Color Base)> clothing = new();
	private CameraComponent camera;
	private int shownTint = int.MinValue;
	private int shownWorn = int.MinValue;
	private int clothingCount = -1;
#if !SERVER
	private string shownBackground;
#endif
	private Vector3 center;
	private float yaw;
	private bool turning;
	private float turnStart;
	private float turnYaw;

	public DrnCharacterPreview()
	{
		AddClass( "drn-character-preview" );
		RenderOnce = true;
	}

	/// <summary>True once a model is on show; false while the local player has no body (dead, joining).</summary>
	public bool HasModel => body.IsValid();

	public override void Tick()
	{
		// The base tick makes the render target and draws it. Without a camera it would show an undrawn one.
		if ( camera.IsValid() ) base.Tick();
#if !SERVER
		var size = Box.Rect.Size;
		if ( !IsVisible || size.x <= 0f || size.y <= 0f ) return;
		var pawn = Player.FindLocalPlayer();
		var renderer = pawn.IsValid() && pawn.Controller.IsValid() ? pawn.Controller.Renderer : null;
		var worn = pawn.IsValid() && pawn.PlayerData.IsValid() ? pawn.PlayerData.ClothingPreset : Appearance.Original;
		if ( !renderer.IsValid() || !renderer.Model.IsValid() )
		{
			Clear();
			return;
		}
		var count = CountClothing( renderer );
		if ( renderer != source || renderer.Model != body?.Model || count != clothingCount || worn != shownWorn )
		{
			var first = !camera.IsValid();
			Build( renderer, worn, count );
			// Building the model and drawing it the first time are both slow, so they get a frame each: the camera
			// follows on the next tick, and nothing is drawn before it exists.
			if ( first ) return;
		}
		if ( !camera.IsValid() ) AddCamera( renderer );
		if ( camera.IsValid() ) camera.CustomSize = size;
		var background = DrnTheme.Current.Raised;
		if ( background != shownBackground && camera.IsValid() )
		{
			shownBackground = background;
			camera.BackgroundColor = Color.Parse( background ) ?? Color.Black;
			RenderNextFrame();
		}
		var tint = Tint >= 0 && Appearance.Valid( Tint ) ? Tint : worn;
		if ( tint != shownTint ) Paint( tint );
		if ( turning ) TurnTo( MousePosition.x );
#endif
	}

	private void Build( SkinnedModelRenderer renderer, int worn, int count )
	{
		Clear();
		source = renderer;
		shownWorn = worn;
		clothingCount = count;
		using var scope = RenderScene.Push();
		body = new GameObject( true, "Character" ).AddComponent<SkinnedModelRenderer>();
		Copy( renderer, body, renderer.Tint );
		// The worn tint is a multiplier on each item's own colour: divide it out to get the base colour.
		var wornSwatch = Appearance.Swatch( worn );
		foreach ( var item in renderer.GameObject.GetComponentsInChildren<SkinnedModelRenderer>() )
		{
			if ( item == renderer || !item.Active || !item.GameObject.Tags.Has( "clothing" ) ) continue;
			var copy = new GameObject( body.GameObject, true, item.GameObject.Name ).AddComponent<SkinnedModelRenderer>();
			var baseTint = Divide( item.Tint, wornSwatch );
			Copy( item, copy, baseTint );
			copy.BoneMergeTarget = body;
			clothing.Add( (copy, baseTint) );
		}

		shownTint = int.MinValue;
		if ( camera.IsValid() ) Frame( renderer );
	}

	private void AddCamera( SkinnedModelRenderer renderer )
	{
		using var scope = RenderScene.Push();
		new GameObject( true, "Fill" ).AddComponent<AmbientLight>().Color = Color.White * 0.7f;
		var key = new GameObject( true, "Key" ).AddComponent<DirectionalLight>();
		key.WorldRotation = Rotation.LookAt( new Vector3( -1f, 0.45f, -0.5f ) );
		key.LightColor = Color.White * 1.3f;
		key.Shadows = false;
		camera = new GameObject( true, "Character preview camera" ).AddComponent<CameraComponent>();
		camera.Orthographic = true;
#if !SERVER
		shownBackground = null;
#endif
		Frame( renderer );
	}

	private void Frame( SkinnedModelRenderer renderer )
	{
		var bounds = renderer.Model.Bounds;
		center = bounds.Center;
		camera.OrthographicHeight = MathF.Max( bounds.Size.z * 1.08f, 1f );
		camera.ZNear = 0.1f;
		camera.ZFar = MathF.Max( bounds.Size.Length, 1f ) * 6f;
		View();
	}

	private void Paint( int tint )
	{
		shownTint = tint;
		var swatch = Appearance.Swatch( tint );
		foreach ( var (copy, baseTint) in clothing )
			if ( copy.IsValid() ) copy.Tint = baseTint * swatch;
		RenderNextFrame();
	}

	private void View()
	{
		if ( !camera.IsValid() ) return;
		var forward = Rotation.FromYaw( 180f + yaw ) * Vector3.Forward;
		camera.WorldRotation = Rotation.LookAt( forward );
		camera.WorldPosition = center - forward * camera.OrthographicHeight * 2f;
		RenderNextFrame();
	}

	private void Clear()
	{
		foreach ( var (copy, _) in clothing ) copy?.GameObject?.Destroy();
		clothing.Clear();
		body?.GameObject?.Destroy();
		body = null;
		source = null;
		clothingCount = -1;
		shownWorn = int.MinValue;
		shownTint = int.MinValue;
	}

	private static int CountClothing( SkinnedModelRenderer renderer )
	{
		var count = 0;
		foreach ( var item in renderer.GameObject.GetComponentsInChildren<SkinnedModelRenderer>() )
			if ( item != renderer && item.Active && item.GameObject.Tags.Has( "clothing" ) ) count++;
		return count;
	}

	private static Color Divide( Color tint, Color swatch ) => new(
		swatch.r > 0.01f ? Math.Clamp( tint.r / swatch.r, 0f, 1f ) : tint.r,
		swatch.g > 0.01f ? Math.Clamp( tint.g / swatch.g, 0f, 1f ) : tint.g,
		swatch.b > 0.01f ? Math.Clamp( tint.b / swatch.b, 0f, 1f ) : tint.b,
		tint.a );

	private static void Copy( SkinnedModelRenderer from, SkinnedModelRenderer to, Color tint )
	{
		to.UseAnimGraph = false;
		to.Model = from.Model;
		to.BodyGroups = from.BodyGroups;
		to.Tint = tint;
		to.MaterialGroup = from.MaterialGroup;
		to.MaterialOverride = from.MaterialOverride;
		for ( var i = 0; i < from.Materials.Count; i++ )
			if ( from.Materials.GetOverride( i ) is { } material ) to.Materials.SetOverride( i, material );
	}

	private void TurnTo( float x )
	{
		var width = MathF.Max( Box.Rect.Width, 1f );
		var next = turnYaw + (x - turnStart) * 360f / width;
		if ( MathF.Abs( next - yaw ) < 0.5f ) return;
		yaw = next % 360f;
		View();
	}

	protected override void OnMouseDown( MousePanelEvent e )
	{
		base.OnMouseDown( e );
		if ( e.MouseButton != MouseButtons.Left ) return;
		turning = true;
		turnStart = MousePosition.x;
		turnYaw = yaw;
		e.StopPropagation();
	}

	protected override void OnMouseUp( MousePanelEvent e )
	{
		base.OnMouseUp( e );
		if ( e.MouseButton != MouseButtons.Left || !turning ) return;
		turning = false;
		e.StopPropagation();
	}

	public override void OnDeleted()
	{
		Clear();
		base.OnDeleted();
	}
}
