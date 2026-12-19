namespace DarkRPNext;

/// <summary>
/// Host enforcement of <see cref="DrnMaterialPolicy"/> on what players build, without editing Sandbox's tools.
/// Sandbox sends the chosen material inside each tool's own RPC (the Material tool's SetMaterial, the rope, elastic and
/// slider create RPCs), out of reach of the pre-action event, so the host checks the result instead:
/// <list type="bullet">
/// <item>Rope, elastic and slider: a line with a refused material is destroyed right after the action and the
/// player gets <see cref="DrnBuildRefusal.MaterialNotAllowed"/>.</item>
/// <item>Material tool: right after the action, any tracked build wearing a refused override is reset and the
/// player is told.</item>
/// <item>Placement tools and the builder block: DrnPlacementAudit asks <see cref="Disallowed"/> before attributing.</item>
/// <item>Builder blocks from the Q menu: refused in DrnBuildAccess.OnSpawn by their material path.</item>
/// <item>Every second, tracked builds wearing a refused override (Sandbox's inspector material RPCs, pastes) are
/// reset silently: those RPCs carry no player this system can tell.</item>
/// </list>
/// Dedicated host only, like the model policy.
/// </summary>
internal sealed class DrnMaterialGuard : GameObjectSystem<DrnMaterialGuard>, IToolActionEvents
{
	private RealTimeSince sinceSweep;

	public DrnMaterialGuard( Scene scene ) : base( scene )
	{
		Listen( Stage.FinishUpdate, 10, Sweep, "DarkRP material guard" );
	}

	private static bool Applies => Networking.IsHost && Application.IsDedicatedServer;

	/// <summary>True when anything under <paramref name="root"/> wears or is loading a material the policy refuses.</summary>
	internal static bool Disallowed( GameObject root )
	{
		if ( !root.IsValid() ) return false;
		foreach ( var go in root.GetAllObjects( false ) )
		{
			foreach ( var renderer in go.Components.GetAll<ModelRenderer>( FindMode.EverythingInSelf ) )
				if ( !RendererAllowed( renderer ) ) return true;
			foreach ( var line in go.Components.GetAll<LineRenderer>( FindMode.EverythingInSelf ) )
				if ( !DrnMaterialPolicy.Allows( line.Texturing.Material ) ) return true;
			// A workshop line material is fetched by each client: a package ident is never allowed.
			if ( go.Components.Get<LineMaterial>( FindMode.EverythingInSelf ) is { } package && !string.IsNullOrEmpty( package.Ident ) )
				return true;
			if ( go.Components.Get<BuilderProp>( FindMode.EverythingInSelf ) is { } block
				&& !string.IsNullOrEmpty( block.PendingMaterial ) && !DrnMaterialPolicy.Allows( block.PendingMaterial ) ) return true;
		}
		return false;
	}

	private static bool RendererAllowed( ModelRenderer renderer )
	{
		if ( !renderer.IsValid() ) return true;
		if ( !Allowed( renderer.MaterialOverride ) ) return false;
		var count = renderer.Materials.Count;
		for ( var i = 0; i < count; i++ )
			if ( !Allowed( renderer.Materials.GetOverride( i ) ) ) return false;
		return true;
	}

	// The builder's own placeholder while a block's material downloads is not a choice anyone made.
	private static bool Allowed( Material material ) =>
		material is null || material == BuilderMaterials.Downloading || DrnMaterialPolicy.Allows( material );

	/// <summary>Reset every refused override under <paramref name="go"/>. True when anything changed.</summary>
	private static bool Reset( GameObject go )
	{
		var changed = false;
		foreach ( var renderer in go.Components.GetAll<ModelRenderer>( FindMode.EverythingInSelf ) )
		{
			if ( !renderer.IsValid() || renderer.GameObject.FindPlayer().IsValid() ) continue;
			if ( !Allowed( renderer.MaterialOverride ) )
			{
				renderer.MaterialOverride = null;
				changed = true;
			}
			var count = renderer.Materials.Count;
			for ( var i = 0; i < count; i++ )
			{
				if ( Allowed( renderer.Materials.GetOverride( i ) ) ) continue;
				renderer.Materials.SetOverride( i, null );
				changed = true;
			}
		}
		if ( changed ) go.Network?.Refresh();
		return changed;
	}

	void IToolActionEvents.OnPostToolAction( IToolActionEvents.PostActionData e )
	{
		if ( !Applies || e.Player is null || !e.Tool.IsValid() ) return;
		switch ( e.Tool )
		{
			case RopeTool or ElasticTool or SliderTool:
			{
				var created = (e.CreatedObjects ?? new()).Where( go => go.IsValid() && !go.IsDestroyed ).ToList();
				if ( !created.Any( Disallowed ) ) return;
				foreach ( var go in created ) go.Destroy();
				DrnBuildRefusals.Send( e.Player, DrnBuildRefusal.MaterialNotAllowed );
				return;
			}
			case MaterialTool when e.Input != ToolInput.Reload:
				if ( ResetTracked() ) DrnBuildRefusals.Send( e.Player, DrnBuildRefusal.MaterialNotAllowed );
				return;
		}
	}

	private bool ResetTracked()
	{
		if ( PropProtection.Get( Scene ) is not { } protection ) return false;
		var changed = false;
		foreach ( var go in protection.TrackedObjects() )
			changed |= Reset( go );
		return changed;
	}

	private void Sweep()
	{
		if ( !Applies || sinceSweep < 1 ) return;
		sinceSweep = 0;
		ResetTracked();
	}
}
