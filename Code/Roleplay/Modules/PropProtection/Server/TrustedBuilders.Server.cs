namespace DarkRPNext;

internal sealed partial class PropProtection
{
	/// <summary>Session-bound grants owned by this scene's host protection system.</summary>
	internal sealed class TrustedBuilders( PropProtection system ) : IDisposable
	{
		private readonly record struct Session( Connection Actor, Guid Id );
		private readonly Dictionary<long, Session> sessions = new();
		private readonly Dictionary<long, PropShares> grants = new();
		private bool disposed;
		private readonly BuildScan scan = new();
		private bool checking;
		private bool invalidated;

		// Host callbacks may withdraw authority while a traversal is in progress.
		internal void InvalidateCheck()
		{
			if ( checking ) invalidated = true;
		}

		private bool Host => !disposed && Networking.IsHost && system.Scene.IsValid() && !system.Scene.IsDestroyed
			&& Game.ActiveScene == system.Scene && Get( system.Scene ) == system;

		private static bool Supported( PropAction action ) =>
			action is PropAction.AxisLocks or PropAction.Collisions;

		private bool Online( Connection actor, long account ) =>
			account > 0 && Active( actor ) && actor.Id != Guid.Empty && (long)actor.SteamId == account
			&& !system.departed.Offline( account ) && Connection.All.Contains( actor )
			&& !Connection.All.Any( other => other != actor && (long)other.SteamId == account );

		// Bind both ends to the live sessions. A replacement cannot inherit either direction.
		private void Bind( Connection actor, long account )
		{
			var current = new Session( actor, actor.Id );
			if ( sessions.TryGetValue( account, out var old ) && old != current ) Forget( account );
			sessions[account] = current;
		}

		/// <summary>The caller can grant only for their own account. No owner override parameter.</summary>
		internal ShareResult Grant( Connection caller, Connection recipient, PropAction action )
		{
			if ( !Host || !Enabled || !Supported( action ) || caller is null || recipient is null ) return ShareResult.Denied;
			var owner = (long)caller.SteamId;
			var builder = (long)recipient.SteamId;
			if ( owner == builder ) return ShareResult.Denied;
			if ( !Online( caller, owner ) || !Online( recipient, builder ) ) return ShareResult.Offline;

			InvalidateCheck();
			Bind( caller, owner );
			Bind( recipient, builder );
			if ( !grants.TryGetValue( owner, out var shares ) ) grants[owner] = shares = new PropShares( owner );
			return shares.Set( owner, builder, action, true, ShareSettings( RealTime.NowDouble ) );
		}

		// Only the original session can manage this owner's entries. Revocation does
		// not depend on current module settings, the recipient or a valid clock.
		private bool OwnsGrants( Connection caller, out long owner )
		{
			owner = caller is null ? 0 : (long)caller.SteamId;
			return Host && Online( caller, owner ) && sessions.TryGetValue( owner, out var saved )
				&& saved == new Session( caller, caller.Id );
		}

		internal ShareResult Revoke( Connection caller, long recipient, PropAction action )
		{
			if ( !Supported( action ) || !OwnsGrants( caller, out var owner )
				|| recipient <= 0 || recipient == owner ) return ShareResult.Denied;
			InvalidateCheck();
			return grants.TryGetValue( owner, out var shares )
				? shares.Set( owner, recipient, action, false, default ) : ShareResult.Inactive;
		}

		internal bool RevokeAll( Connection caller )
		{
			if ( !OwnsGrants( caller, out var owner ) || !grants.Remove( owner ) ) return false;
			InvalidateCheck();
			return true;
		}

		private bool Current( long account )
		{
			if ( !sessions.TryGetValue( account, out var saved ) ) return false;
			if ( saved.Actor.Id == saved.Id && Online( saved.Actor, account ) ) return true;
			Forget( account );
			return false;
		}

		/// <summary>One direct grant must cover the complete operation. Never combine
		/// partial authorization from different owners, grants or admin overrides.</summary>
		internal bool Allows( Connection caller, PropAction action, GameObject target, params GameObject[] related )
		{
			if ( checking ) return false;
			checking = true;
			invalidated = false;
			try
			{
				return CheckGrant( caller, action, target, related ) && !invalidated && Host;
			}
			finally
			{
				scan.Clear();
				checking = false;
			}
		}

		private bool CheckGrant( Connection caller, PropAction action, GameObject target, GameObject[] related )
		{
			if ( !Host || !Enabled || !Supported( action ) || caller is null || related is null
				|| !target.IsValid() || target.IsDestroyed || target.Scene != system.Scene
				|| system.Policy( target ) is not { Paid: false } policy ) return false;

			var owner = policy.Owner;
			var builder = (long)caller.SteamId;
			if ( builder == owner || !Current( owner ) || !Current( builder )
				|| !sessions.TryGetValue( builder, out var recipient ) || !ReferenceEquals( recipient.Actor, caller )
				|| !grants.TryGetValue( owner, out var shares )
				|| !shares.Allows( builder, action, ShareSettings( RealTime.NowDouble ) ) ) return false;

			// Reuse the host's spawn ledger and connected-build veto, including
			// incoming manual links and physics links from outside the selection.
			var eligible = system.EligibleBuilds( id => id == owner, scan );
			bool Covered( GameObject go ) => go.IsValid() && !go.IsDestroyed && go.Scene == system.Scene
				&& go.Root.IsValid() && eligible.ContainsKey( go.Root ) && system.AttributedTo( go, owner );
			return Covered( target ) && related.All( Covered );
		}

		private void Forget( long account )
		{
			InvalidateCheck();
			sessions.Remove( account );
			grants.Remove( account );
			foreach ( var (owner, shares) in grants )
			{
				// PropShares permits revocation even when the clock or settings are unavailable.
				shares.Set( owner, account, PropAction.AxisLocks, false, default );
				shares.Set( owner, account, PropAction.Collisions, false, default );
			}
		}

		internal void Disconnect( Connection actor )
		{
			if ( actor is null ) return;
			// Account metadata can already be gone when the leave notification arrives.
			foreach ( var (account, saved) in sessions )
			{
				if ( !ReferenceEquals( saved.Actor, actor ) || saved.Id != actor.Id ) continue;
				Forget( account );
				return;
			}
		}

		public void Dispose()
		{
			disposed = true;
			sessions.Clear();
			grants.Clear();
		}
	}
}
