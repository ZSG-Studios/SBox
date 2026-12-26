/// <summary>Local on every peer. The host alone controls the replicated ghost tag.</summary>
public sealed class SafeguardGhostView : Component
{
	HashSet<ModelRenderer> tinted = new();
	HashSet<ModelRenderer> visible = new();
	double nextCheck;

	public static SafeguardGhostView For( Scene scene )
	{
		if ( !scene.IsValid() || scene.IsDestroyed || scene.IsEditor || scene != Game.ActiveScene ) return null;
		var current = scene.GetAllComponents<SafeguardGhostView>().FirstOrDefault( x => x.IsValid() && !x.GameObject.IsDestroyed );
		if ( current != null ) return current;
		var go = scene.CreateObject( true );
		go.Name = "Safeguard Ghost View";
		go.Flags |= GameObjectFlags.NotNetworked | GameObjectFlags.NotSaved;
		go.NetworkMode = NetworkMode.Never;
		return go.AddComponent<SafeguardGhostView>();
	}

	protected override void OnStart()
	{
		SafeguardCollisionRules.Ensure( Scene );
		nextCheck = RealTime.Now + 1;
	}

	BaseChair sat;

	/// <summary>The velocity at a point of a moving body; nothing for one that can't move or hardly does.</summary>
	public static Vector3 SeatVelocity( Rigidbody under, Vector3 at )
	{
		if ( !under.IsValid() || !under.MotionEnabled ) return Vector3.Zero;
		var velocity = under.Velocity + Vector3.Cross( under.AngularVelocity, at - under.WorldPosition );
		// Out of a dive, no faster down than a landing can take.
		if ( velocity.z < -500 ) velocity = velocity.WithZ( -500 );
		return velocity.Length > 5 ? velocity : Vector3.Zero;
	}

	// Standing up gives a player no speed of their own, so a moving craft would fly into them. Their own machine
	// moves them, so it gives them the seat's.
	protected override void OnFixedUpdate()
	{
		var player = Player.FindLocalPlayer();
		if ( !player.IsValid() || player.Health <= 0 )
		{
			sat = null;
			return;
		}
		var chair = player.GameObject.Components.Get<BaseChair>( FindMode.EverythingInSelfAndAncestors );
		if ( chair.IsValid() )
		{
			sat = chair;
			return;
		}
		if ( !sat.IsValid() ) return;
		var left = sat;
		sat = null;
		// Further off, something took them elsewhere.
		if ( player.WorldPosition.Distance( left.WorldPosition ) > 200 || player.Controller?.Body is not { } body ) return;
		var velocity = SeatVelocity( left.GameObject.Components.Get<Rigidbody>( FindMode.EverythingInSelfAndAncestors ), player.WorldPosition );
		if ( velocity != Vector3.Zero ) body.Velocity = velocity;
	}

	protected override void OnUpdate()
	{
		Scene.GetSystem<SafeguardViewStartup>()?.Rest();
		if ( RealTime.Now >= nextCheck )
		{
			SafeguardCollisionRules.Ensure( Scene );
			SafeguardGuard.Ensure( Scene );
			SafeguardRemember.Tick();
			nextCheck = RealTime.Now + 1;
		}
		RefreshTint();
	}

	public void RefreshTint()
	{
		var settings = SafeguardGhostSettings.Current();
		foreach ( var go in Scene.FindAllWithTag( settings.Ghost ) )
		{
			if ( !go.IsValid() || go.IsDestroyed ) continue;
			foreach ( var renderer in go.Components.GetAll<ModelRenderer>( FindMode.EnabledInSelfAndDescendants ) )
			{
				if ( renderer.SceneObject == null || !visible.Add( renderer ) ) continue;
				var tint = renderer.Tint;
				renderer.SceneObject.ColorTint = tint.WithAlpha( tint.a * settings.Opacity );
			}
		}
		foreach ( var renderer in tinted )
			if ( !visible.Contains( renderer ) ) Restore( renderer );
		tinted.Clear();
		var spare = tinted;
		tinted = visible;
		visible = spare;
	}

	static void Restore( ModelRenderer renderer )
	{
		if ( renderer.IsValid() && renderer.SceneObject != null ) renderer.SceneObject.ColorTint = renderer.Tint;
	}

	protected override void OnDestroy()
	{
		SafeguardMenu.Release( Scene );
		if ( Scene.IsValid() ) Scene.GetSystem<SafeguardViewStartup>()?.Arm();
	}

	protected override void OnDisabled()
	{
		foreach ( var renderer in tinted ) Restore( renderer );
		tinted.Clear();
		visible.Clear();
	}
}
