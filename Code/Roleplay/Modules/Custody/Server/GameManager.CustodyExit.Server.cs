using DarkRPNext;

public sealed partial class GameManager
{
	// Placement only. The transition owner separately verifies the pending token and confirms egress.
	private bool TryRecoveryDestination( Connection target, out Transform destination, Func<bool> unchanged = null )
	{
		destination = default;
		try
		{
			if ( target is null || !sessions.TryGetValue( target.Id, out var session ) ) return false;
			var account = target.SteamId.Value;
			bool Ready() => account > 0 && target.SteamId.Value == account
				&& ReferenceEquals( Connection.Find( target.Id ), target ) && Connection.All.Contains( target )
				&& sessions.TryGetValue( target.Id, out var current ) && current == session && ProfileReady( target );

			if ( !Ready() ) return false;
			unchanged ??= CaptureCustodyMap();
			if ( unchanged is null ) return false;
			var map = CurrentCustodyMap();
			if ( map is null ) return false;
			var root = map.GameObject;
			var name = map.MapName;
			bool CurrentRequest() => CurrentCustodyMap() == map && map.GameObject == root && map.MapName == name
				&& root.IsValid() && !root.IsDestroyed && root.Active && root.Scene == Scene && Ready();

			if ( !CustodyPointCatalog.TryDiscover( Scene, root, out var points ) || points.Count == 0
				|| !CurrentRequest() ) return false;

			bool Unchanged() => CustodyPointCatalog.TryDiscover( Scene, root, out var fresh )
				&& points.SequenceEqual( fresh ) && unchanged() && CurrentRequest();

			// Apply the public fallback's detention clearance to both raw and grounded release poses.
			bool ClearOfDetention( Vector3 position )
			{
				foreach ( var point in points )
				{
					if ( point.Purpose != CustodyPointPurpose.Detention ) continue;
					var distance = position.Distance( point.Position );
					if ( !float.IsFinite( distance ) || distance <= 128f ) return false;
				}
				return true;
			}

			foreach ( var point in points )
			{
				if ( point.Purpose != CustodyPointPurpose.Release || !ClearOfDetention( point.Position ) ) continue;
				var clear = TryStandingLocation( Scene, point.Position, point.Rotation, out var candidate );
				if ( !CurrentRequest() ) return false;
				if ( !clear || !candidate.IsValid || !candidate.Position.IsFinite || !candidate.Rotation.IsFinite
					|| !ClearOfDetention( candidate.Position ) ) continue;
				if ( !Unchanged() ) return false;
				destination = candidate;
				return true;
			}

			if ( !Unchanged() || !TryCustodyFallback( out var fallback ) || !Unchanged() ) return false;
			destination = fallback;
			return true;
		}
		catch ( Exception )
		{
			// Teardown leaves recovery pending for a fresh lookup.
			return false;
		}
	}
}
