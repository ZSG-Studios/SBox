/// <summary>Copying with Sandbox's Duplicator. It takes along everything joined or wired to what the player aims at
/// and asks only about that one root, on the player's own machine. When the copy would reach a build that is closed
/// to them, their machine stops it and asks the host for a copy without that build.</summary>
public static class SafeguardCopy
{
	// When each player may ask next: on the host for everyone, on a player's own machine for themself.
	static readonly Dictionary<Guid, double> next = new();

	/// <summary>On the player's own machine: whether this click starts a copy that has to go through the host.</summary>
	public static bool Diverts( Connection caller, GameObject root )
	{
		if ( Networking.IsHost || caller is null || caller != Connection.Local || SafeguardProtection.Exempt( caller ) ||
			!Input.Pressed( "attack2" ) || Tool() is null || !Closed( caller, root ) ) return false;
		if ( !Due( caller, 0.5 ) ) return true;
		var eyes = Player.FindLocalPlayer().EyeTransform;
		var ray = InspectCursor.IsOpen ? InspectCursor.Ray : eyes.ForwardRay;
		var hit = root.Scene.Trace.Ray( ray.Position, ray.Project( 4096f ) )
			.IgnoreGameObjectHierarchy( Player.FindLocalPlayer().GameObject ).Run();
		var at = hit.Hit && hit.GameObject.IsValid() && hit.GameObject.Root == root ? hit.HitPosition : root.WorldPosition;
		Ask( root, new Transform( at, eyes.Rotation.Angles().WithPitch( 0 ) ) );
		return true;
	}

	static bool Due( Connection caller, double pause )
	{
		if ( next.TryGetValue( caller.Id, out var until ) && RealTime.Now < until ) return false;
		if ( next.Count >= 256 ) next.Clear();
		next[caller.Id] = RealTime.Now + pause;
		return true;
	}

	static DuplicatorTool Tool() =>
		(Player.FindLocalPlayer()?.GetComponent<PlayerInventory>()?.ActiveWeapon as Toolgun)?.GetCurrentMode() as DuplicatorTool;

	// The host says which builds reach a closed one, once a second. A wire just drawn is seen here.
	static bool Closed( Connection caller, GameObject root )
	{
		if ( SafeguardOpen.Reaches( root.Id ) ) return true;
		var linked = new LinkedGameObjectBuilder { RejectPlayers = true };
		linked.AddConnected( root );
		foreach ( var part in linked.Objects )
			if ( part != root && (SafeguardOpen.Reaches( part.Id ) || part.Components.Get<Ownable>( FindMode.EverythingInSelf )?.Owner is { } owner &&
				owner != caller && !SafeguardOpen.Has( owner.Id ) && !SafeguardOpen.Has( part.Id )) ) return true;
		return false;
	}

	[Rpc.Host]
	static void Ask( GameObject root, Transform at )
	{
		var caller = Rpc.Caller;
		if ( caller is null || !root.IsValid() || !at.Position.IsFinite || !Due( caller, 0.4 ) ) return;
		if ( SafeguardProtection.State().Host?.Copy( caller, root.Root, at ) is not { } json ) return;
		using ( Rpc.FilterInclude( caller ) ) Take( caller.Id, json );
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	static void Take( Guid recipient, string json )
	{
		if ( Networking.IsHost || Connection.Local is null || Connection.Local.Id != recipient ) return;
		Tool()?.Load( json );
	}
}
