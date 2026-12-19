namespace DarkRPNext;

/// <summary>Build a fresh selection so a denied additive request cannot change the previous copy.</summary>
internal static class PropCopy
{
	internal static LinkedGameObjectBuilder Select( Scene scene, Connection actor, GameObject target, LinkedGameObjectBuilder previous )
	{
		if ( !scene.IsValid() || scene.IsDestroyed || scene != Game.ActiveScene || !target.IsValid()
			|| target.IsDestroyed || target.Scene != scene || !Api.Rp.Props.Can( actor, target, PropAction.Duplicate ) ) return null;

		var candidate = new LinkedGameObjectBuilder { RejectPlayers = true };
		if ( previous is not null )
		{
			// Rewalk old connections too. Membership and permissions can change between clicks.
			foreach ( var root in previous.Objects )
			{
				if ( !root.IsValid() || root.IsDestroyed ) continue;
				if ( root.Scene != scene || root.Root != root ) return null;
				candidate.AddConnected( root );
			}

			var included = candidate.Objects.ToHashSet();
			if ( previous.Objects.Any( root => root.IsValid() && !root.IsDestroyed && !included.Contains( root ) ) ) return null;
		}
		candidate.AddConnected( target );
		if ( !candidate.Objects.Contains( target.Root ) || !Allowed( scene, actor, candidate ) ) return null;
		return candidate;
	}

	internal static bool Allowed( Scene scene, Connection actor, LinkedGameObjectBuilder selection ) =>
		scene.IsValid() && !scene.IsDestroyed && scene == Game.ActiveScene && selection.Objects.Count > 0
		&& selection.Objects.All( root => root.IsValid() && !root.IsDestroyed && root.Scene == scene && root.Root == root
			&& Api.Rp.Props.Can( actor, root, PropAction.Duplicate ) );
}
