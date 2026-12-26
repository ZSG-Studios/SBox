/// <summary>Copying with Sandbox's Duplicator. It takes along everything joined or wired to what the player aims at
/// and asks only about that one root, on the player's own machine, which does not see every wire. So a guest's click
/// on a protected build goes to the host first. With nothing closed on it, Sandbox makes its own copy as always.
/// Otherwise the host sends one without the closed parts.</summary>
public static class SafeguardCopy
{
	// When each player may ask next: on the host for everyone, on a player's own machine for themself.
	static readonly Dictionary<Guid, double> next = new();
	// On a player's own machine: the last copy that had parts left out.
	static readonly List<string> partial = new();

	/// <summary>On the player's own machine: whether this click starts a copy that goes through the host. The click
	/// ends here, or the Duplicator would take it for one at nothing and drop the copy it holds.</summary>
	public static bool Diverts( Connection caller, GameObject root )
	{
		if ( Networking.IsHost || caller is null || caller != Connection.Local || SafeguardProtection.Exempt( caller ) ||
			!root.Tags.Has( SafeguardProtection.Tag ) || !Input.Pressed( "attack2" ) || Tool() is not { } tool ) return false;
		var add = Input.Down( "run" );
		Input.ReleaseAction( "attack2" );
		Input.Clear( "attack2" );
		if ( !Due( caller, 0.3 ) ) return true;
		var aim = tool.TraceSelect();
		if ( !aim.IsValid() ) return true;
		tool.ShootEffects( aim );
		var held = tool.CopiedJson;
		Ask( aim.GameObject, new Transform( aim.WorldPosition(), Player.FindLocalPlayer().EyeTransform.Rotation.Angles().WithPitch( 0 ) ),
			add, held is not null && partial.Contains( held ) );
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

	[Rpc.Host]
	static void Ask( GameObject target, Transform at, bool add, bool part )
	{
		var caller = Rpc.Caller;
		if ( caller is null || !target.IsValid() || !at.Position.IsFinite || !Due( caller, 0.2 ) ) return;
		var json = SafeguardProtection.State().Host is { } host ? host.Copy( caller, target.Root, at, add, part ) : "";
		if ( json is null ) return;
		using ( Rpc.FilterInclude( caller ) ) Take( caller.Id, target, at, add, json );
	}

	[Rpc.Broadcast( NetFlags.HostOnly )]
	static void Take( Guid recipient, GameObject target, Transform at, bool add, string json )
	{
		if ( Networking.IsHost || Connection.Local is null || Connection.Local.Id != recipient || Tool() is not { } tool ) return;
		if ( json == "" )
		{
			if ( target.IsValid() ) tool.Copy( target, at, add );
			return;
		}
		partial.Clear();
		partial.Add( json );
		tool.Load( json );
	}
}
