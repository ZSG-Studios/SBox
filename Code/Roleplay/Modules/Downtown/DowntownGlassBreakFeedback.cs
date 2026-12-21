#if SANDBOX && !SERVER
using Sandbox;

namespace DarkRPNext;

/// <summary>Short-lived local glass fragments when the host disables a fitted pane.</summary>
internal sealed class DowntownGlassBreakFeedback : Component
{
	private const int FragmentCount = 6;
	private const float Lifetime = .8f;
	private readonly GameObject[] fragments = new GameObject[FragmentCount];
	private readonly Vector3[] origins = new Vector3[FragmentCount];
	private TimeSince fragmentAge;
	private bool wasVisible;
	private bool active;

	protected override void OnStart()
	{
		base.OnStart();
		wasVisible = GetComponent<ModelRenderer>() is { Enabled: true };
	}

	protected override void OnUpdate()
	{
		base.OnUpdate();
		var visible = GetComponent<ModelRenderer>() is { Enabled: true };
		if ( wasVisible && !visible ) StartFragments();
		wasVisible = visible;
		if ( !active ) return;
		if ( fragmentAge >= Lifetime ) { ClearFragments(); return; }
		for ( var i = 0; i < FragmentCount; i++ )
			if ( fragments[i].IsValid() && !fragments[i].IsDestroyed )
				fragments[i].WorldPosition = origins[i] + Vector3.Down * (fragmentAge * fragmentAge * 90f);
	}

	private void StartFragments()
	{
		ClearFragments();
		Sound.Play( "sounds/drn/downtown/glass_shatter.sound", WorldPosition );
		ModelRenderer source = null;
		foreach ( var component in GameObject.Components.GetAll() )
			if ( component is ModelRenderer renderer ) { source = renderer; break; }
		if ( source?.MaterialOverride is not { IsError: false } glass || Model.Cube is not { IsError: false } cube ) return;
		var size = WorldScale * 50f;
		var pose = new Transform( WorldPosition, WorldRotation );
		for ( var i = 0; i < FragmentCount; i++ )
		{
			// Two rows of three fragments, all within the original pane footprint.
			var y = ((i % 3) - 1) * size.y * .28f;
			var z = (i / 3 == 0 ? -.24f : .24f) * size.z;
			var shard = Scene.CreateObject( false );
			shard.Name = "Downtown glass fragment";
			shard.Flags |= GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked;
			shard.WorldPosition = pose.PointToWorld( new Vector3( 0, y, z ) );
			shard.WorldRotation = WorldRotation;
			shard.WorldScale = new Vector3( .2f, size.y * .18f, size.z * .24f ) / 50f;
			var visual = shard.AddComponent<ModelRenderer>();
			visual.Model = cube;
			visual.MaterialOverride = glass;
			visual.RenderType = ModelRenderer.ShadowRenderType.Off;
			fragments[i] = shard;
			origins[i] = shard.WorldPosition;
		}
		fragmentAge = 0;
		active = true;
	}

	private void ClearFragments()
	{
		active = false;
		for ( var i = 0; i < FragmentCount; i++ )
		{
			if ( fragments[i].IsValid() && !fragments[i].IsDestroyed ) fragments[i].Destroy();
			fragments[i] = null;
		}
	}

	protected override void OnDestroy()
	{
		ClearFragments();
		base.OnDestroy();
	}
}
#endif
