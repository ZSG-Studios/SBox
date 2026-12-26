using System.Text.Json.Nodes;

new SafeguardProtectionHost().Bind();

/// <summary>Decides on the host who may move, tool or carry a build.</summary>
public sealed class SafeguardProtectionHost : SafeguardProtectionApi
{
	// Builds a mounted physgun was just stopped from pulling, and until when no such gun gets hold of them.
	readonly Dictionary<GameObject, double> pulled = new();

	public void Bind() => SafeguardProtection.State().Host = this;

	/// <summary>A gun has no hold yet when it first asks, but Sandbox asks again before a grabbed prop moves.</summary>
	public override bool AllowsMounted( GameObject root )
	{
		if ( pulled.TryGetValue( root, out var until ) && RealTime.Now < until ) return false;
		foreach ( var gun in root.Scene.GetAllComponents<Physgun>() )
			if ( Mounted( gun ) && gun.IsGrabbing( root ) && !MayHold( gun, root ) ) return false;
		return true;
	}

	/// <summary>Stop mounted physguns from pulling what their owner may not touch. Sandbox asks only once about a
	/// pull, before the gun shows what it pulls. Call it every tick.</summary>
	public void StopPulls( Scene scene )
	{
		if ( pulled.Count > 0 )
			foreach ( var root in pulled.Where( x => !x.Key.IsValid() || RealTime.Now >= x.Value ).Select( x => x.Key ).ToArray() )
				pulled.Remove( root );
		foreach ( var gun in scene.GetAllComponents<Physgun>() )
		{
			if ( !gun.IsValid() ) continue;
			var pull = gun._stateHovered;
			if ( !pull.Pulling || !pull.IsValid() || !Mounted( gun ) || MayHold( gun, pull.GameObject.Root ) ) continue;
			pulled[pull.GameObject.Root] = RealTime.Now + 2;
			gun._stateHovered = default;
			gun._state = default;
		}
	}

	/// <summary>Sandbox's own copy asks only about the root it starts from, so this makes one without what is closed.</summary>
	public override string Copy( Connection caller, GameObject root, Transform at, bool add, string held )
	{
		var ledger = SafeguardHost.For( root.Scene );
		if ( !ledger.IsValid() || !ledger.Protection || SafeguardProtection.Exempt( caller ) ) return "";
		if ( root.Tags.Has( SafeguardProtection.Tag ) && !MayCopy( ledger, caller, root ) )
		{
			SafeguardProtection.Tell( caller );
			return null;
		}
		var closed = new List<GameObject>();
		var json = Made( ledger, caller, root, at, add, held, closed );
		if ( !string.IsNullOrEmpty( json ) && closed.Count > 0 )
			Notices.SendLocalizedNotice( caller, "block", Color.Red, "#safeguard.page.copy_part", new Dictionary<string, string>(), 6 );
		return json;
	}

	/// <summary>Whether a copy may start here. The caller's own prop always, also when their own weld ties it to
	/// something closed since: that is left out.</summary>
	public static bool MayCopy( SafeguardHost ledger, Connection caller, GameObject root ) =>
		root.Components.Get<Ownable>( FindMode.EverythingInSelf )?.Owner == caller && Owns( ledger, caller, root ) ||
		Judge( caller, root, SafeguardTouch.Tool, false );

	/// <summary>The copy itself, for a root the caller may use. What it leaves out is added to <paramref name="closed"/>.</summary>
	public static string Made( SafeguardHost ledger, Connection caller, GameObject root, Transform at, bool add, string held, List<GameObject> closed )
	{
		var parts = Copied( ledger, caller, root, closed );
		if ( !add && closed.Count == 0 ) return "";
		if ( add )
			foreach ( var go in Held( root.Scene, held ) )
				if ( !parts.Contains( go ) && !closed.Contains( go ) )
					(Owns( ledger, caller, go ) || Judge( caller, go, SafeguardTouch.Tool, false ) ? parts : closed).Add( go );
		return parts.Count == 0 ? null : Json.Serialize( DuplicationData.CreateFromObjects( parts, at ) );
	}

	// What a copy was made from, as far as it is still there. Sandbox's tool does not say what it has selected.
	static List<GameObject> Held( Scene scene, string json )
	{
		var found = new List<GameObject>();
		if ( string.IsNullOrEmpty( json ) || JsonNode.Parse( json )?["Objects"] is not JsonArray objects ) return found;
		var ids = new HashSet<Guid>();
		foreach ( var item in objects )
			if ( Guid.TryParse( item?["__guid"]?.ToString(), out var id ) ) ids.Add( id );
		foreach ( var go in scene.Children )
			if ( go.IsValid() && ids.Contains( go.Id ) && !go.Tags.Has( "world" ) && go.GetComponentInChildren<Player>( true ) is null ) found.Add( go );
		return found;
	}

	/// <summary>What the caller may copy with this root. Never something a player sits in. What is joined to it and
	/// closed to them is added to <paramref name="closed"/>.</summary>
	public static List<GameObject> Copied( SafeguardHost ledger, Connection caller, GameObject root, List<GameObject> closed )
	{
		var joins = ledger.Physics.Groups.Joins;
		ledger.Physics.Groups.Read( root.Scene );
		return joins.Copied( root, x => Owns( ledger, caller, x ), closed )
			.Where( x => x.GetComponentInChildren<Player>( true ) is null ).ToList();
	}

	static bool Mounted( Physgun gun ) => gun.IsValid() && !gun.HasOwner && gun.Network.Owner is null;

	// Someone has to answer for the gun, or it would open every build. It finishes no move: a part it lets go of
	// counts as put down by the part's own owner, who may weld it to any of their builds.
	static bool MayHold( Physgun gun, GameObject root )
	{
		if ( !root.Tags.Has( SafeguardProtection.Tag ) ) return true;
		if ( gun.Components.Get<Ownable>( FindMode.EverythingInSelfAndAncestors )?.Owner is not { } owner ) return false;
		if ( SafeguardProtection.Exempt( owner ) || Judge( owner, root, SafeguardTouch.Grab, false ) ) return true;
		SafeguardProtection.Tell( owner );
		return false;
	}

	/// <summary>The root must be the caller's or open to them, and so must what they or its owner joined to it.
	/// What others joined to a build never locks its owner out, and the owner may handle it.</summary>
	public override bool Allows( Connection caller, GameObject root, SafeguardTouch touch = SafeguardTouch.Join ) =>
		Judge( caller, root, touch, touch == SafeguardTouch.Grab );

	/// <summary>The answer without a notice. With <paramref name="move"/>, whoever grabs a part of a build shared on
	/// its own may finish moving it.</summary>
	public static bool Judge( Connection caller, GameObject root, SafeguardTouch touch, bool move )
	{
		var ledger = SafeguardHost.For( root.Scene );
		if ( !ledger.IsValid() || !ledger.Protection ) return true;
		// By hand, anything its own owner joined to the caller's build, since it moves and holds that build. With a
		// tool, only what is joined to it directly. To join more to it, its owner has to share.
		List<GameObject> lent = null;
		if ( !Owns( ledger, caller, root ) )
		{
			if ( touch != SafeguardTouch.Join && ledger.Attached( caller, root, far: touch == SafeguardTouch.Grab ) ) return true;
			lent = move ? ledger.Lent( caller, root ) : null;
			if ( lent is null ) return false;
		}
		// The way out when a weld of the caller's own reaches a build that is no longer shared with them.
		if ( touch == SafeguardTouch.Undo && root.Components.Get<Ownable>( FindMode.EverythingInSelf )?.Owner == caller ) return true;
		foreach ( var part in ledger.Counted( caller, root ) )
			if ( part != root && !(lent is not null && lent.Contains( part )) && !Owns( ledger, caller, part ) &&
				!ledger.Attached( caller, part, far: true ) ) return false;
		if ( move && lent is null ) ledger.Lend( caller, root );
		return true;
	}

	/// <summary>One root without its joints: the caller's, ownerless, or vouched for by the ledger. Others' welds,
	/// ropes and trails on a build that is the caller's or shared with them do not count, others' bodies do.</summary>
	public static bool Owns( SafeguardHost ledger, Connection caller, GameObject root )
	{
		var owner = root.Components.Get<Ownable>( FindMode.EverythingInSelf )?.Owner;
		var open = owner is not null && (owner == caller || ledger.Shared( owner, caller, root ));
		foreach ( var item in root.Components.GetAll<Ownable>( FindMode.EverythingInSelfAndDescendants ) )
			if ( item.Owner is { } other && other != caller && item.GameObject.Components.Get<Player>( FindMode.EverythingInSelfAndAncestors ) is null &&
				!(open && item.GameObject != root && !SafeguardProtection.Bodied( item.GameObject )) &&
				!ledger.Shared( other, caller, item.GameObject.Root ) )
				return false;
		if ( ledger.AllowsExisting( caller, root, SafeguardAction.Edit ) ) return true;
		// The ledger cannot vouch for a build whose parts changed, such as a seat with someone in it. Its owner keeps it.
		var mine = root.Components.Get<Ownable>( FindMode.EverythingInSelf );
		return ledger.Owner( root ) is null && mine.IsValid() && mine.Owner == caller;
	}

	/// <summary>Tag every owned root while protection is on, and untag them when it is off.</summary>
	public static void Mark( Scene scene, bool on )
	{
		if ( on )
		{
			foreach ( var item in scene.GetAllComponents<Ownable>() )
			{
				var root = item.GameObject.Root;
				if ( item.Owner is null || root.Tags.Has( SafeguardProtection.Tag ) || root.GetComponent<Player>( true ).IsValid() ) continue;
				SafeguardPhysicsTags.SetTag( root, SafeguardProtection.Tag, true );
			}
		}
		else
		{
			foreach ( var go in scene.FindAllWithTag( SafeguardProtection.Tag ).ToArray() )
				SafeguardPhysicsTags.SetTag( go, SafeguardProtection.Tag, false );
		}
		SafeguardGuard.Ensure( scene );
	}

	/// <summary>How far Sandbox's tool gun selects.</summary>
	const float Reach = 4096;

	/// <summary>Sandbox's tools that only make something of the caller's own. Unjoin undoes whatever reaches into
	/// another's build, so where they aim does not matter. Not the weld tool, whose easy weld moves a prop first,
	/// nor the trail tool, which first takes away the trail that is there.</summary>
	public static bool Creates( ToolMode tool, ToolInput input, bool updating ) =>
		!updating && input != ToolInput.Reload && (tool is BuilderTool || tool is CameraTool || tool is HoverballTool ||
			tool is BalloonTool || tool is ButtonTool || tool is EmitterTool || tool is LightTool || tool is ThrusterTool || tool is WheelTool ||
			tool is BallSocketTool || tool is ElasticTool || tool is HydraulicTool || tool is MotorTool || tool is MuscleTool ||
			tool is NoCollideTool || tool is RopeTool || tool is SliderTool || tool is WinchTool);

	/// <summary>A tool action on what the player aims at. Sandbox names no target, so the host looks for itself.</summary>
	public static bool Aimed( Connection caller, ToolMode tool, ToolInput input, bool updating )
	{
		var player = tool.Player;
		if ( SafeguardProtection.Exempt( caller ) || !player.IsValid() || Creates( tool, input, updating ) ) return true;
		var from = player.EyeTransform.Position;
		var forward = player.EyeTransform.Forward;
		if ( SafeguardPointer.Of( caller, from ) is { } aim )
		{
			from = aim.From;
			forward = aim.Forward;
		}
		var hit = tool.Scene.Trace.Ray( from, from + forward * Reach ).IgnoreGameObjectHierarchy( player.GameObject )
			.WithoutTags( "trigger" ).Run();
		if ( !hit.Hit || !hit.GameObject.IsValid() ) return true;
		var undo = tool is RemoverTool || input == ToolInput.Reload && tool is BaseConstraintToolMode;
		return SafeguardProtection.Allows( caller, hit.GameObject.Root, undo ? SafeguardTouch.Undo : SafeguardTouch.Tool );
	}

	/// <summary>Undo a weld, rope or attachment that reaches into another player's build. Judged by the rights from
	/// before it was made, or joining a shared build to another one would vouch for itself.</summary>
	public static void Unjoin( Connection caller, List<GameObject> created )
	{
		if ( SafeguardProtection.Exempt( caller ) || created is null ) return;
		var reached = new List<GameObject>();
		foreach ( var go in created )
		{
			if ( !go.IsValid() ) continue;
			reached.Add( go.Root );
			foreach ( var part in go.Components.GetAll( FindMode.EverythingInSelfAndDescendants ) )
			{
				if ( part is ManualLink link ) reached.Add( link.Body?.Root );
				if ( part is VerletRope rope ) reached.Add( rope.Attachment?.Root );
				if ( part is PhysicsFilter filter ) reached.Add( filter.Body?.Root );
				if ( part is Joint joint )
				{
					reached.Add( joint.Body?.Root );
					reached.Add( joint.AnchorBody?.Root );
				}
			}
		}
		var ledger = SafeguardHost.For( Game.ActiveScene );
		if ( reached.Count > 0 && ledger.IsValid() ) ledger.ReadBefore( created );
		foreach ( var root in reached )
		{
			if ( !root.IsValid() || SafeguardProtection.Allows( caller, root, SafeguardTouch.Join ) ) continue;
			foreach ( var go in created )
				if ( go.IsValid() ) go.Destroy();
			return;
		}
	}
}
