new SafeguardForce().Publish();

/// <summary>Asked by Circuit before a part pushes, pulls or catches a prop. A part asks many times a second and nobody
/// clicked anything, so an answer changes nothing and nobody is told.</summary>
public sealed class SafeguardForce
{
	const string Changed = "buildkit.safeguard.v1.sharing";

	public void Publish()
	{
		// Moving counts as a grab by hand. Joining is stricter: it makes the two one build.
		System.Func<Connection, GameObject, bool> force = ( Connection owner, GameObject target ) => Allows( owner, target, SafeguardTouch.Grab );
		Game.Scripting.Globals.Set( "buildkit.safeguard.v1.force", force );
		System.Func<Connection, GameObject, bool> join = ( Connection owner, GameObject target ) => Allows( owner, target, SafeguardTouch.Join );
		Game.Scripting.Globals.Set( "buildkit.safeguard.v1.join", join );
	}

	/// <summary>Answers from before may be wrong now.</summary>
	public static void Change() => Game.Scripting.Globals.Set( Changed, Game.Scripting.Globals.Get<int>( Changed, 0 ) + 1 );

	/// <summary>Whether a part of this player's may do that to the target. A part whose owner left, or that never had
	/// one, may not touch a protected build.</summary>
	public static bool Allows( Connection owner, GameObject target, SafeguardTouch touch )
	{
		if ( !Networking.IsHost || !target.IsValid() || target.IsDestroyed ) return false;
		var root = target.Root;
		var ledger = SafeguardHost.For( root.Scene );
		if ( !ledger.IsValid() || !ledger.Protection || !root.Tags.Has( SafeguardProtection.Tag ) ) return true;
		return owner is not null && (SafeguardProtection.Exempt( owner ) || SafeguardProtectionHost.Judge( owner, root, touch, false ));
	}
}
