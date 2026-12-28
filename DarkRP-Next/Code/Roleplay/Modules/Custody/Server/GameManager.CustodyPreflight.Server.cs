using DarkRPNext;

public sealed partial class GameManager
{
	private readonly CustodyConfig custodyConfig = new();

	// Admission only. Do not keep a decision across a callback, frame or scene change.
	private bool TryPrepareCustody( Connection actor, Connection target, out Transform destination, out int seconds )
	{
		destination = default;
		seconds = 0;
		var settings = RpConfig.Current;
		if ( !CustodyParticipantsReady( actor, target, "drn.custody.detain" )
			|| !custodyConfig.TryReload( out _ ) ) return false;

		var policy = custodyConfig.Current;
		var source = sessions[actor.Id];
		var recipient = sessions[target.Id];
		if ( !CanStartCustody( actor, target, policy ) ) return false;

		// Rules and placement callbacks can change admission policy. A rejected settings
		// reload retains its snapshot, but an unreadable duration must stop this attempt.
		bool PolicyCurrent() => custodyConfig.TryReload( out _ )
			&& custodyConfig.Current.DurationSeconds == policy.DurationSeconds
			&& ReferenceEquals( settings, RpConfig.Current );

		if ( !PolicyCurrent() || !TryCustodyPlacements( out var pose ) || !PolicyCurrent()
			|| !CustodyParticipantsReady( actor, target, "drn.custody.detain" )
			|| sessions[actor.Id] != source || sessions[target.Id] != recipient ) return false;

		destination = pose;
		seconds = policy.DurationSeconds;
		return true;
	}

	private Func<bool> CaptureCustodyMap()
	{
		var scene = Scene;
		var map = CurrentCustodyMap();
		if ( map is null ) return null;
		var root = map.GameObject;
		var name = map.MapName;

		// Each individual lookup validates detached poses. Also pin component and owner
		// identities across lookups, including the public spawns outside the custody catalog.
		bool OnMap( GameObject owner ) => owner.IsValid() && !owner.IsDestroyed && owner.Active
			&& owner != root && owner.IsAncestor( root );

		IEnumerable<(CustodyPointMarker Marker, GameObject Owner, string Id, CustodyPointPurpose Purpose, Transform Pose)> Markers() =>
			scene.GetAllComponents<CustodyPointMarker>()
				.Where( m => m.IsValid() && m.Active && m.Scene == scene && OnMap( m.GameObject ) )
				.OrderBy( m => m.PointId, StringComparer.Ordinal )
				.Select( m => (m, m.GameObject, m.PointId, m.Purpose, m.GameObject.WorldTransform) );

		IEnumerable<(SpawnPoint Spawn, GameObject Owner, Transform Pose)> Spawns() =>
			scene.GetAllComponents<SpawnPoint>()
				.Where( s => s.IsValid() && s.Active && s.Scene == scene && OnMap( s.GameObject ) )
				.Select( s => (s, s.GameObject, s.GameObject.WorldTransform) );

		var markers = Markers().ToArray();
		var spawns = Spawns().ToArray();
		// A disabled owner can return at the same pose within a single callback.
		// This tracks object lifetimes, not component-only changes or map reloads.
		var nodes = new Dictionary<GameObject, (GameObject Parent, System.Threading.CancellationToken Token)>();
		bool CapturePath( GameObject node )
		{
			while ( node.IsValid() && !node.IsDestroyed && node.Active && node.Scene == scene )
			{
				if ( nodes.ContainsKey( node ) ) return true;
				var token = node.EnabledToken;
				if ( !token.CanBeCanceled || token.IsCancellationRequested ) return false;
				nodes.Add( node, (node.Parent, token) );
				if ( node == root ) return true;
				node = node.Parent;
			}
			return false;
		}

		if ( !CapturePath( root ) || !markers.All( m => CapturePath( m.Owner ) )
			|| !spawns.All( s => CapturePath( s.Owner ) ) ) return null;

		bool PathsCurrent()
		{
			foreach ( var (node, (parent, token)) in nodes )
				if ( token.IsCancellationRequested || !node.IsValid() || node.IsDestroyed || !node.Active
					|| node.Scene != scene || node.Parent != parent || node.EnabledToken != token ) return false;
			return true;
		}

		return () => markers.SequenceEqual( Markers() ) && spawns.SequenceEqual( Spawns() ) && PathsCurrent()
			&& Scene == scene && CurrentCustodyMap() == map && map.GameObject == root && map.MapName == name;
	}

	private bool TryCustodyPlacements( out Transform destination, Connection reconnecting = null )
	{
		destination = default;
		try
		{
			var unchanged = CaptureCustodyMap();
			if ( unchanged is null ) return false;

			// New admissions need both exits. Existing timers can use either exit,
			// but the same markers and owners must survive the entire selection.
			Transform exit;
			Transform fallback = default;
			if ( reconnecting is null )
			{
				if ( !TryCustodyLocation( CustodyPointPurpose.Release, out exit ) || !unchanged()
					|| !TryCustodyFallback( out fallback ) || !unchanged() || fallback.Position == exit.Position )
					return false;
			}
			else if ( !TryRecoveryDestination( reconnecting, out exit, unchanged ) ) return false;

			if ( !TryCustodyLocation( CustodyPointPurpose.Detention, out var pose ) || !unchanged() ) return false;
			bool Separated( Transform other )
			{
				var distance = pose.Position.Distance( other.Position );
				return float.IsFinite( distance ) && distance > 128f;
			}
			if ( !Separated( exit ) || (reconnecting is null && !Separated( fallback )) ) return false;

			destination = pose;
			return true;
		}
		catch ( Exception )
		{
			// Discovery can fail during scene teardown. Discard all three selections together.
			return false;
		}
	}
}
