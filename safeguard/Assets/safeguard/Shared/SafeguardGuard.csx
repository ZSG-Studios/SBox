/// <summary>Refuses another player's hands on a build: physgun, tool gun and carry. Added on every peer to each
/// root the host tagged. The host's answer is the one that counts; a player's own machine refuses early.</summary>
public sealed class SafeguardGuard : Component, IPhysgunEvent, IToolgunEvent, ICarryEvent
{
	// Sandbox asks everything under a root. A weapon dropped once keeps its guard in a passenger's hands, and
	// must not answer for the vehicle they sit in: the vehicle's own guard does.
	bool Speaks => GameObject == GameObject.Root;

	public void OnPhysgunGrab( IPhysgunEvent.GrabEvent e )
	{
		if ( !Speaks ) return;
		// A physgun mounted in the world names nobody. The host judges it by who owns the gun.
		if ( e.Grabber is null && Networking.IsHost && GameObject.Tags.Has( SafeguardProtection.Tag ) &&
			SafeguardProtection.State().Host is { } host && !host.AllowsMounted( GameObject ) ) e.Cancelled = true;
		if ( !SafeguardProtection.Allows( e.Grabber, GameObject, SafeguardTouch.Grab ) ) e.Cancelled = true;
	}

	public void OnToolgunSelect( IToolgunEvent.SelectEvent e )
	{
		if ( !Speaks ) return;
		if ( !SafeguardProtection.Allows( e.User, GameObject, SafeguardTouch.Tool ) ) e.Cancelled = true;
	}

	public void OnCarryGrab( PlayerCarryEvent e )
	{
		if ( Speaks && e.Player.IsValid() &&
			!SafeguardProtection.Allows( e.Player.Network.Owner, GameObject, SafeguardTouch.Grab, use: true ) ) e.Cancelled = true;
	}

	/// <summary>Give every tagged root in the scene its guard. Cheap enough to call once a second.</summary>
	public static void Ensure( Scene scene )
	{
		foreach ( var go in scene.FindAllWithTag( SafeguardProtection.Tag ) )
		{
			if ( !go.IsValid() || go.Root != go || go.GetComponent<SafeguardGuard>( true ) is not null ) continue;
			go.AddComponent<SafeguardGuard>().Flags |= ComponentFlags.NotNetworked | ComponentFlags.NotSaved |
				ComponentFlags.NotCloned | ComponentFlags.Hidden;
		}
		if ( Networking.IsHost || SafeguardGhostView.For( scene ) is not { } view ) return;
		view.GameObject.GetOrAddComponent<SafeguardCursor>();
		view.GameObject.GetOrAddComponent<SafeguardCopyClick>().Arm();
	}
}

/// <summary>The host side of the protection. Clients have none.</summary>
public class SafeguardProtectionApi
{
	public virtual bool Allows( Connection caller, GameObject root, SafeguardTouch touch = SafeguardTouch.Join ) => true;

	/// <summary>A Duplicator copy of this root without what is closed to the caller. Empty when Sandbox may make it
	/// itself, null for no copy. With <paramref name="add"/>, together with what is still open to them of
	/// <paramref name="held"/>, the copy they hold.</summary>
	public virtual string Copy( Connection caller, GameObject root, Transform at, bool add, string held ) => "";

	/// <summary>Whether every physgun without a player that has hold of this root may have it.</summary>
	public virtual bool AllowsMounted( GameObject root ) => true;
}

public sealed class SafeguardProtection
{
	/// <summary>Set by the host on each player-made root while protection is on. Tags reach every peer.</summary>
	public const string Tag = "safeguard_guard";
	public const string Refusal = "You do not have permission to change this build.";

	static readonly SafeguardProtection state = new();
	public static SafeguardProtection State() => state;
	public SafeguardProtectionApi Host { get; set; }

	readonly Dictionary<System.Guid, double> told = new();

	/// <summary>The host and admins are exempt.</summary>
	public static bool Exempt( Connection caller ) =>
		caller is null || caller.IsHost || Permissions.Has( caller, Permissions.Admin );

	/// <summary>Whether something is a prop of its own, or holds one, and not just a weld, rope or trail.</summary>
	public static bool Bodied( GameObject go ) =>
		go.Components.Get<Rigidbody>( FindMode.EverythingInSelfAndDescendants ).IsValid() ||
		go.Components.Get<ModelPhysics>( FindMode.EverythingInSelfAndDescendants ).IsValid();

	public static bool Allows( Connection caller, GameObject root, SafeguardTouch touch, bool use = false )
	{
		if ( !root.IsValid() || !root.Tags.Has( Tag ) || Exempt( caller ) ) return true;
		if ( Networking.IsHost )
		{
			var allowed = State().Host is not { } host || host.Allows( caller, root, touch );
			if ( !allowed ) Tell( caller );
			return allowed;
		}
		// A guest's machine sees only who owns what. The host also checks welded and roped builds.
		var holder = root.Components.Get<Ownable>( FindMode.EverythingInSelf )?.Owner;
		var open = holder is not null && (holder == caller ||
			caller == Connection.Local && (SafeguardOpen.Has( holder.Id ) || SafeguardOpen.Has( root.Id )));
		foreach ( var item in root.Components.GetAll<Ownable>( FindMode.EverythingInSelfAndDescendants ) )
		{
			// What a seated player carries is theirs, not part of the build.
			if ( item.Owner is not { } owner || owner == caller ||
				item.GameObject.Components.Get<Player>( FindMode.EverythingInSelfAndAncestors ) is not null ) continue;
			// Someone else's weld, rope or trail on a build that is open to the caller.
			if ( open && item.GameObject != root && !Bodied( item.GameObject ) ) continue;
			if ( caller == Connection.Local && (SafeguardOpen.Has( owner.Id ) || SafeguardOpen.Has( item.GameObject.Root.Id )) ) continue;
			// The tool gun asks while merely aiming, so say it only on a click, or when this is the pick-up itself.
			// Use alone also presses buttons and keypads, which anyone may.
			if ( caller == Connection.Local && (use || Input.Down( "attack1" ) || Input.Down( "attack2" )) ) Tell( caller );
			return false;
		}
		return true;
	}

	/// <summary>At most one notice every two seconds for each player.</summary>
	public static void Tell( Connection caller )
	{
		var told = State().told;
		if ( told.TryGetValue( caller.Id, out var until ) && RealTime.Now < until ) return;
		if ( told.Count >= 256 ) told.Clear();
		told[caller.Id] = RealTime.Now + 2;
		if ( Networking.IsHost ) Notices.SendNotice( caller, "block", Color.Red, Refusal, 4 );
		else Notices.AddNotice( "block", Color.Red, Refusal, 4 );
	}
}
