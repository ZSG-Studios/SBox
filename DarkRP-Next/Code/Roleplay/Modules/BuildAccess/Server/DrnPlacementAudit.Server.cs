namespace DarkRPNext;

/// <summary>
/// Dedicated-host building policy for objects that Sandbox's own placement tools create (balloon, button, camera,
/// emitter, hoverball, light, thruster, wheel) and Sign, through the upstream tool events instead of placement code
/// patched into those tools.
/// <list type="bullet">
/// <item>Before a new placement: reserve one root against the burst limit, or cancel the action.</item>
/// <item>After it: the created roots must pass model policy, finite placement and the capability registry;
/// and their client-editable settings must be usable (configuration strings are no longer prechecked in the tools);
/// they are then attributed to the actor (ownership ledger) and the burst is settled. Anything that fails is
/// destroyed and the player gets the reason.</item>
/// </list>
/// Building on/off, approved mode and setting validity are already refused earlier by <see cref="DrnBuildAccess"/>.
/// </summary>
internal sealed class DrnPlacementAudit : GameObjectSystem<DrnPlacementAudit>, IToolActionEvents
{
	/// <summary>
	/// Off while the inherited tools still carry Protection's placement partials (*.Placement.Server.cs), which
	/// reserve, check and attribute on their own. Switch on in the same change that deletes those partials.
	/// </summary>
	internal static bool Armed => true;

	private readonly Dictionary<ToolMode, (BuildingModels.Burst Claim, int Roots)> pending = new();

	public DrnPlacementAudit( Scene scene ) : base( scene ) { }

	// Tools that create a new scene root: placed entities and the builder tool's block (whose optional weld stays under it).
	private static bool Places( ToolMode tool ) => tool is BalloonTool or ButtonTool or CameraTool or EmitterTool
		or HoverballTool or LightTool or ThrusterTool or WheelTool or BuilderTool
		// An addon script's tool: compiled code can only name it. A sign is a root of its own, so it counts as a prop.
		|| tool.GetType().Name == "SignTool";

	private static bool Applies( ToolMode tool, Connection actor ) => Armed && Networking.IsHost
		&& Application.IsDedicatedServer && actor is not null && tool.IsValid() && Places( tool );

	void IToolActionEvents.OnToolAction( IToolActionEvents.ActionData e )
	{
		if ( e.Cancelled || e.UpdatingExisting || !Applies( e.Tool, e.Player ) ) return;
		Release( e.Tool );
		var player = e.Tool.Player;
		if ( !player.IsValid() || player.Network.Owner != e.Player ) { e.Cancelled = true; return; }
		// A builder block is charged after the action (see OnPostToolAction): until Sandbox's BuilderProp is restored, its
		// patched path holds a claim of its own, and holding a second here would cost the player one burst slot.
		if ( e.Tool is BuilderTool ) return;
		// Reserve reports BurstLimit to the player itself when it refuses.
		// One root up front; a rope placement's anchor is settled as a second root after the action (see Resettle).
		const int expected = 1;
		var burst = BuildingModels.Reserve( player, expected );
		if ( burst is null ) { e.Cancelled = true; return; }
		pending[e.Tool] = (burst, expected);
	}

	void IToolActionEvents.OnPostToolAction( IToolActionEvents.PostActionData e )
	{
		if ( !Applies( e.Tool, e.Player ) ) return;
		pending.Remove( e.Tool, out var held );
		var burst = held.Claim;
		try
		{
			var protection = BuildLedger.Get( Scene );
			// Only objects the tool created as scene roots. A tracked object parented under the target would map to the
			// target's own root, which must never be attributed or destroyed here.
			var roots = (e.CreatedObjects ?? new())
				.Where( go => go.IsValid() && !go.IsDestroyed && go.Root == go ).Distinct()
				.Where( root => protection is null || !protection.AttributedTo( root, (long)e.Player.SteamId ) )
				.ToList();
			if ( roots.Count == 0 ) return;
			if ( burst is null && e.Tool is BuilderTool && e.Tool.Player.IsValid() )
			{
				burst = BuildingModels.Reserve( e.Tool.Player, 1 );
				// Reserve already told the player (BurstLimit) when it refuses.
				if ( burst is null ) { foreach ( var root in roots ) root.Destroy(); return; }
				held = (burst, 1);
			}
			// Rope anchors are parented under the target and not tracked by the tool; find them through the body's rope.
			var anchors = roots.Select( RopeAnchor ).Where( a => a is not null ).ToList();

			var reason = BuildingModels.Refusal.None;
			var told = false;
			if ( burst is null || !burst.Current || protection is null ) reason = BuildingModels.Refusal.BurstLimit;
			else if ( !burst.ModelsAllowed( roots ) ) reason = BuildingModels.Refusal.ModelPolicy;
			else if ( !roots.All( r => BuildingModels.ValidPlacement( r.WorldTransform ) ) || !BuildingTools.LiveAllowed( roots ) )
				reason = BuildingModels.Refusal.ProhibitedPart;
			else if ( !roots.All( DrnToolSettings.ValidState ) ) reason = BuildingModels.Refusal.SettingInvalid;

			// A builder block or placed entity wearing a refused material (DrnMaterialPolicy, installed by BuildAccess).
			var badMaterial = reason == BuildingModels.Refusal.None && BuildingTools.DeniesMaterial is { } denies && roots.Any( denies );
			var tooLarge = reason == BuildingModels.Refusal.None && !badMaterial && BuildingTools.TooLarge is { } large && roots.Any( large );

			if ( reason == BuildingModels.Refusal.None && !badMaterial && !tooLarge )
			{
				foreach ( var root in roots ) protection.TrackSpawn( root, e.Player );
				foreach ( var root in roots )
				{
					if ( RopeAnchor( root ) is not { } anchor ) continue;
					if ( anchor.GetComponent<Ownable>( true ) is { } item && item.IsValid() ) protection.Register( item, e.Player );
					protection.TrackRope( root, anchor );
				}
				// A claim commits only its exact count. When the real pieces (bodies plus rope anchors) differ from the
				// pre-event estimate, settle them on a fresh claim instead.
				var pieces = roots.Count + anchors.Count;
				if ( pieces == held.Roots ? burst.Settle( e.Player, pieces ) : Resettle( e.Tool.Player, e.Player, pieces, burst, out told ) )
				{
					// Operator spawn cost (PropSpawnCost) per root, after every check; the charge tells the player when it refuses.
					if ( BuildingTools.Charge is not { } charge || charge( e.Player, roots.Count ) ) return;
					foreach ( var anchor in anchors ) anchor.Destroy();
					foreach ( var root in roots ) root.Destroy();
					return;
				}
				reason = BuildingModels.Refusal.BurstLimit;
			}

			foreach ( var anchor in anchors ) anchor.Destroy();
			foreach ( var root in roots ) root.Destroy();
			if ( badMaterial ) { BuildingTools.MaterialRefused?.Invoke( e.Player ); return; }
			if ( tooLarge ) { BuildingTools.SizeRefused?.Invoke( e.Player ); return; }
			// A fresh claim that Reserve refused has already told the player.
			if ( !told ) BuildingModels.Report( e.Player, reason );
		}
		finally
		{
			burst?.Dispose();
		}
	}

	private static bool Resettle( Player player, Connection actor, int pieces, BuildingModels.Burst first, out bool told )
	{
		told = false;
		first.Dispose();
		if ( !player.IsValid() ) return false;
		using var exact = BuildingModels.Reserve( player, pieces, countRoots: false );
		told = exact is null;
		return exact is not null && exact.Current && exact.Settle( actor, pieces );
	}

	// The anchor a balloon or light rope hangs from: the body's ConstraintCleanup attachment, a bare child of
	// another object (only an Ownable on it), never part of the body itself.
	private static GameObject RopeAnchor( GameObject body )
	{
		var cleanup = body.GetComponent<ConstraintCleanup>( true );
		var anchor = cleanup.IsValid() ? cleanup.Attachment : null;
		if ( !anchor.IsValid() || anchor.IsDestroyed || anchor.Root == body || anchor.Root == anchor
			|| anchor.Children.Count > 0 || !anchor.Components.GetAll().All( c => c is Ownable ) ) return null;
		var joint = body.GetComponent<SpringJoint>( true );
		return joint.IsValid() && joint.Body == anchor ? anchor : null;
	}

	// A pre-event whose action never finished (cancelled later, or the tool went away) frees its reservation.
	private void Release( ToolMode tool )
	{
		if ( pending.Remove( tool, out var stale ) ) stale.Claim?.Dispose();
		foreach ( var gone in pending.Keys.Where( t => !t.IsValid() ).ToList() )
			if ( pending.Remove( gone, out var orphan ) ) orphan.Claim?.Dispose();
	}
}
