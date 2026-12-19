namespace DarkRPNext.Api;

/// <summary>Roleplay module entry points.</summary>
public static partial class Rp
{
	/// <summary>Host-only decisions. Client calls return false.</summary>
	public static class Props
	{
		/// <summary>Check the target and every supplied endpoint immediately before a mutation.</summary>
		public static bool Can( Connection actor, GameObject target, PropAction action, params GameObject[] related )
		{
#if SERVER
			if ( !target.IsValid() || related is null ) return false;
			var system = PropProtection.Get( target.Scene );
			if ( system is null ) return false;
			if ( system.Can( actor, target, action ) && related.All( go => system.Can( actor, go, action ) ) )
				return true;

			// Never combine a partial direct decision with a grant for the rest.
			return action is PropAction.AxisLocks or PropAction.Collisions
				&& system.Builders.Allows( actor, action, target, related );
#else
			return false;
#endif
		}

		/// <summary>Host: what kind of object <paramref name="target"/> is to prop protection (its root decides). <see cref="PropClass.Unowned"/> off the host.</summary>
		public static PropClass Classify( GameObject target )
		{
#if SERVER
			return Networking.IsHost && target.IsValid() && PropProtection.Get( target.Scene ) is { } protection
				? protection.Classify( target ) : PropClass.Unowned;
#else
			return PropClass.Unowned;
#endif
		}

		/// <summary>
		/// True when <paramref name="actor"/> may undo (remove) <paramref name="target"/> as their own: this scene's ledger
		/// records them as its creator and owner and it was not bought or handed over. Shares and trusted-builder grants
		/// never count. Check it on the host right before removing, for every object a per-prop undo would remove.
		/// </summary>
		public static bool CanUndo( Connection actor, GameObject target )
		{
#if SERVER
			return target.IsValid() && PropProtection.Get( target.Scene )?.CanUndo( actor, target ) == true;
#else
			return false;
#endif
		}

		/// <summary>
		/// Host: install Business's store-interior rule. When an actor is neither a prop's owner nor holds a share for the
		/// action, <c>rule( ownerAccount, actor, propPosition, action )</c> may still allow it (for example staff with a
		/// build permission inside their business's site). Paid props never delete or duplicate. One rule at a time;
		/// dispose the result to remove it. Returns null off the host.
		/// </summary>
		public static IDisposable SetBusinessRule( Func<long, Connection, Vector3, PropAction, bool> rule )
		{
#if SERVER
			return Networking.IsHost && rule is not null ? PropProtection.SetBusinessRule( rule ) : null;
#else
			return null;
#endif
		}

		/// <summary>
		/// Host: install account-level build grants kept by another module (Parties: direct grants, friends, party).
		/// When an actor is neither a prop's owner nor holds a per-prop share, <c>rule( ownerAccount, actorAccount, action, viaTool )</c>
		/// may still allow it. <c>viaTool</c> is true for a tool, context-menu or wiring action that Sandbox refused, false for the physgun (Edit). AxisLocks and Collisions are the sharable settings;
		/// Delete and Duplicate never pass for paid props. Either side being in the disconnect grace period still refuses.
		/// One rule at a time; dispose the result to
		/// remove it. Returns null off the host.
		/// </summary>
		public static IDisposable SetGrantRule( Func<long, long, PropAction, bool, bool> rule )
		{
#if SERVER
			return Networking.IsHost && rule is not null ? PropProtection.SetGrantRule( rule ) : null;
#else
			return null;
#endif
		}

		/// <summary>
		/// Owners may grant, renew or revoke axis locks or collisions on this object for a connected account.
		/// Each action expires separately. Renewing restarts its duration. Reconnecting never resets the clock.
		/// Both actions share one recipient slot until the last permission expires or is revoked.
		/// </summary>
		public static bool SetGrant( Connection actor, GameObject target, Connection recipient, PropAction action, bool allow )
		{
#if SERVER
			return target.IsValid() && PropProtection.Get( target.Scene )?.SetGrant( actor, target, recipient, action, allow ) == true;
#else
			return false;
#endif
		}

#if SERVER
		private static PropProtection.TrustedBuilders Builders =>
			Networking.IsHost && Game.ActiveScene is { } scene && scene.IsValid() && !scene.IsDestroyed
				? PropProtection.Get( scene )?.Builders : null;
#endif

		/// <summary>Grant or renew one action on the authenticated caller's eligible builds in the active scene.</summary>
		public static bool GrantTrustedBuilder( Connection caller, Connection recipient, PropAction action )
		{
#if SERVER
			return Builders?.Grant( caller, recipient, action ) is ShareResult.Granted or ShareResult.Renewed;
#else
			return false;
#endif
		}

		/// <summary>Remove one stored action granted by this caller. The recipient need not be online.</summary>
		public static bool RevokeTrustedBuilder( Connection caller, long recipientAccount, PropAction action )
		{
#if SERVER
			return Builders?.Revoke( caller, recipientAccount, action ) == ShareResult.Revoked;
#else
			return false;
#endif
		}

		/// <summary>Remove this caller's outgoing trusted-builder ledger. Individual object shares remain intact.</summary>
		public static bool RevokeAllTrustedBuilders( Connection caller )
		{
#if SERVER
			return Builders?.RevokeAll( caller ) == true;
#else
			return false;
#endif
		}

		/// <summary>Trusted purchase code calls this after payment to exempt an owned object from disconnect cleanup.</summary>
		public static bool MarkPaid( GameObject target )
		{
#if SERVER
			return target.IsValid() && PropProtection.Get( target.Scene )?.MarkPaid( target ) == true;
#else
			return false;
#endif
		}
	}
}

/// <summary>What kind of object something is to prop protection (<see cref="Rp.Props.Classify"/>).</summary>
public enum PropClass
{
	/// <summary>No owner record: anyone may act on it where Sandbox allows (rare once the city lock runs).</summary>
	Unowned = 0,
	/// <summary>Map geometry or terrain (world tag): never building material.</summary>
	World = 1,
	/// <summary>A player pawn or something a player carries.</summary>
	Player = 2,
	/// <summary>A property record object: a door marker or a map instance. Never cleaned up with a player's builds.</summary>
	Property = 3,
	/// <summary>A city fixture or map object locked to the server (DrnCityLock): staff only.</summary>
	Server = 4,
	/// <summary>A player's build, not shared.</summary>
	Individual = 5,
	/// <summary>A player's build with active per-prop shares.</summary>
	Shared = 6,
	/// <summary>A player's build whose owner left and is inside the disconnect grace period (frozen, then cleaned up).</summary>
	Disconnected = 7,
	/// <summary>Owned by a connection the ledger does not track (for example a host-spawned object): Sandbox rules only.</summary>
	Untracked = 8
}
