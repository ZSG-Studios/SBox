#if SANDBOX && !SERVER
using System;
using Sandbox;

namespace DarkRPNext;

/// <summary>Local, non-colliding shards from a host-confirmed impact.</summary>
internal sealed class DowntownGlassBreakFeedback : Component
{
	private const float Lifetime = .8f;
	private const int MaxPieces = 36;
	// A blast can break many panes in one frame. All panes on this client share these limits:
	// later panes use fewer shards, then none. The pane itself still opens.
	private const int MaxLivePieces = 288;
	private const int MaxCues = 6;
	private const double CueWindow = .1;
	private static int livePieces;
	private static int cues;
	private static double cueWindowEnds;
	[SkipHotload] private static readonly Model[] Shapes = new Model[17];
	private GameObject[] fragments;
	private Flight[] flights;
	private int count;
	private TimeSince fragmentAge;
	private bool wasVisible;

	private record struct Flight( Vector3 Origin, Vector3 Velocity, Rotation Pose, Vector3 Axis, float Spin );

	/// <summary>Limits glass sounds that start together on this client, for breaks and laminate impacts.</summary>
	internal static bool TryCue()
	{
		var now = RealTime.NowDouble;
		if ( now >= cueWindowEnds || cueWindowEnds > now + CueWindow )
		{
			cueWindowEnds = now + CueWindow;
			cues = 0;
		}
		return ++cues <= MaxCues;
	}

	protected override void OnStart()
	{
		base.OnStart();
		wasVisible = GetComponent<ModelRenderer>() is { Enabled: true };
	}

	protected override void OnUpdate()
	{
		base.OnUpdate();
		var visible = GetComponent<ModelRenderer>() is { Enabled: true };
		if ( wasVisible && !visible && GetComponent<DowntownGlass>() is { } pane && pane.Fracture.x != 0 )
			StartFragments( pane.Fracture, pane.Upgrade );
		wasVisible = visible;
		if ( count == 0 ) return;
		float t = fragmentAge;
		if ( visible || t >= Lifetime ) { ClearFragments(); return; }
		for ( int i = 0; i < count; ++i )
		{
			var piece = fragments[i];
			if ( !piece.IsValid() || piece.IsDestroyed ) continue;
			var flight = flights[i];
			piece.WorldPosition = flight.Origin + flight.Velocity * t + Vector3.Down * (320f * t * t);
			piece.WorldRotation = Rotation.FromAxis( flight.Axis, flight.Spin * t ) * flight.Pose;
		}
	}

	private void StartFragments( Vector3 hit, WindowUpgrade upgrade )
	{
		ClearFragments();
		var origin = new Vector3( 0, hit.y * WorldScale.y, hit.z * WorldScale.z );
		float force = MathF.Sqrt( MathF.Abs( hit.x ) / 100f );
		var cue = upgrade == WindowUpgrade.Mesh ? "sounds/drn/downtown/glass_mesh.sound"
			: force < .35f ? "sounds/drn/downtown/glass_light.sound"
			: force < .75f ? "sounds/drn/downtown/glass_shatter.sound"
			: "sounds/drn/downtown/glass_heavy.sound";
		if ( TryCue() ) Sound.Play( cue, WorldPosition + WorldRotation * origin );
		ModelRenderer source = null;
		foreach ( var component in GameObject.Components.GetAll() )
			if ( component is ModelRenderer renderer ) { source = renderer; break; }
		if ( source?.MaterialOverride is not { IsError: false } glass ) return;

		if ( fragments?.Length != MaxPieces ) fragments = new GameObject[MaxPieces];
		flights ??= new Flight[MaxPieces];

		int divisions = force < .35f ? 1 : force < .75f ? 2 : 3;
		divisions = Math.Min( divisions, (MaxLivePieces - livePieces) / 12 );
		if ( divisions < 1 ) return;
		float w = 25 * WorldScale.y, h = 25 * WorldScale.z;
		Vector3[] corners = { new( 0, -w, -h ), new( 0, w, -h ), new( 0, w, h ), new( 0, -w, h ) };
		var random = new Random( (int)(hit.y * 311 + hit.z * 971 + hit.x * 17) );
		float Jitter() => (float)random.NextDouble();
		var first = corners[0];
		var near = origin + (first - origin) * (.18f + .25f * Jitter());
		var start = near;
		for ( int edge = 0; edge < 4; ++edge )
		for ( int step = 1; step <= divisions; ++step )
		{
			float t = step == divisions ? 1f : (step + .6f * (Jitter() - .5f)) / divisions;
			var next = Vector3.Lerp( corners[edge], corners[(edge + 1) % 4], t );
			var inner = edge == 3 && step == divisions ? start : origin + (next - origin) * (.18f + .25f * Jitter());
			Piece( origin, near, inner, true );
			Piece( near, first, next, false );
			Piece( near, next, inner, false );
			first = next;
			near = inner;
		}
		fragmentAge = 0;

		void Piece( Vector3 a, Vector3 b, Vector3 c, bool core )
		{
			// Put the longest edge on local Y. Only the apex fraction needs a
			// different mesh, so every window shares the same small set of triangles.
			if ( (b-c).LengthSquared > (a-b).LengthSquared ) (a,b,c) = (b,c,a);
			if ( (a-c).LengthSquared > (a-b).LengthSquared ) (a,b,c) = (c,a,b);
			float width = (b-a).Length;
			if ( width < .25f ) return;
			var along = (b-a) / width;
			var up = Vector3.Cross( Vector3.Forward, along );
			float height = Vector3.Dot( c-a, up );
			if ( height < .15f ) return;
			int slot = Math.Clamp( (int)MathF.Round( Vector3.Dot( c-a, along ) / width * 16 ), 0, 16 );
			var centre = (a+b+c) / 3f;
			var piece = Scene.CreateObject( false );
			piece.Name = "Downtown glass fragment";
			piece.Flags |= GameObjectFlags.NotSaved | GameObjectFlags.NotNetworked;
			var pos = WorldPosition + WorldRotation * centre;
			var pose = WorldRotation * Rotation.LookAt( Vector3.Forward, up );
			piece.WorldTransform = new Transform( pos, pose, new Vector3( 1, width * .985f, height * .985f ) );
			var visual = piece.AddComponent<ModelRenderer>();
			visual.Model = Triangle( slot, glass );
			visual.MaterialOverride = glass;
			visual.RenderType = ModelRenderer.ShadowRenderType.Off;
			float speed = (24 + 170 * force) * (.55f + .65f * Jitter()) * (core ? 1.25f : .65f);
			var velocity = WorldRotation * (Vector3.Forward * MathF.Sign( hit.x ) + (centre - origin).Normal * .65f) * speed;
			var axis = WorldRotation * (along + up * (Jitter() - .5f)).Normal;
			flights[count] = new Flight( pos, velocity, pose, axis, (Jitter() - .5f) * (240 + 720 * force) );
			fragments[count++] = piece;
			++livePieces;
			piece.Enabled = true;
		}
	}

	private static Model Triangle( int slot, Material glass )
	{
		if ( Shapes[slot].IsValid() && !Shapes[slot].IsError ) return Shapes[slot];
		float apex = slot / 16f;
		var centre = new Vector3( 0, (1 + apex) / 3, 1f / 3 );
		var a = -centre;
		var b = Vector3.Left - centre;
		var c = new Vector3( 0, apex, 1 ) - centre;
		var vertices = new Vertex[6];
		for ( int i = 0; i < 6; ++i )
		{
			var point = i % 3 == 0 ? a : i % 3 == 1 ? b : c;
			var normal = i < 3 ? Vector3.Forward : Vector3.Backward;
			vertices[i] = new Vertex( point + normal * .025f, normal, Vector3.Left,
				new Vector4( point.y + centre.y, point.z + centre.z, 0, 0 ) );
		}
		int[] indices = { 0, 1, 2, 5, 4, 3, 0, 3, 4, 0, 4, 1, 1, 4, 5, 1, 5, 2, 2, 5, 3, 2, 3, 0 };
		var mesh = new Mesh( glass );
		mesh.CreateVertexBuffer<Vertex>( vertices.Length, vertices );
		mesh.CreateIndexBuffer( indices.Length, indices.AsSpan() );
		var bounds = new BBox( new Vector3( -.025f, a.y, a.z ), new Vector3( .025f, b.y, c.z ) );
		mesh.Bounds = bounds;
		return Shapes[slot] = Model.Builder.AddMesh( mesh ).WithViewBounds( bounds ).WithName( $"downtown/glass_shard_{slot}" ).Create();
	}

	private void ClearFragments()
	{
		for ( int i = 0; i < count; i++ )
		{
			if ( fragments[i].IsValid() && !fragments[i].IsDestroyed ) fragments[i].Destroy();
			fragments[i] = null;
		}
		livePieces = Math.Max( 0, livePieces - count );
		count = 0;
	}

	protected override void OnDestroy()
	{
		ClearFragments();
		base.OnDestroy();
	}
}
#endif
