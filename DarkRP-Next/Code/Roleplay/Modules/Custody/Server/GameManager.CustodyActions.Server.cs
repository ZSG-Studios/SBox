#if SERVER
using System;
using System.Collections.Generic;
using System.Linq;
using DarkRPNext;

// Custody entry points for city government (police arrests, staff holds): create the scene's custody state, detain into
// a Detention point, release early, keep detained players in their cell (also after a respawn or reconnect) and read
// time left. Timers, exits and recovery stay in the existing custody files; this only drives them.
public sealed partial class GameManager
{
	private readonly Dictionary<long, (string Reason, Guid Token, Transform Cell)> custodyHeld = new();
	private (MapInstance Map, Guid Stamp) custodyMapStamp;

	/// <summary>Largest distance (world units) a detained player may stray from their cell before being put back.</summary>
	private const float CustodyLeash = 256f;

	private CustodyTransitions EnsureCustodyState()
	{
		if ( custodyState is not null ) return custodyState;
		if ( !CustodyHostReady() ) return null;
		custodyState = new CustodyTransitions( Scene );
		CustodyDeputy ??= actor => IsPoliceOnDuty( actor );
		// Release exits for client-owned pawns: the owner moves itself (Shared/GameManager.CustodyMove.cs).
		CustodyOwnerMove ??= ( owner, to ) =>
		{
			using ( Rpc.FilterInclude( owner ) ) ReceiveCustodyMove( owner.Id, to.Position, to.Rotation );
		};
		// Recovery needs evidence the map is unchanged: one stamp per loaded launch-map instance.
		CustodyMapGeneration = scene =>
		{
			var map = scene == Scene ? CurrentCustodyMap() : null;
			if ( map is null ) return Guid.Empty;
			if ( !ReferenceEquals( custodyMapStamp.Map, map ) ) custodyMapStamp = (map, Guid.NewGuid());
			return custodyMapStamp.Stamp;
		};
		return custodyState;
	}

	private bool ReadCustodyTimer( long account, out CustodyTimer? timer, out double now )
	{
		timer = null;
		now = RealTime.NowDouble;
		return custodyState is { } state && double.IsFinite( now ) && state.TryAdvance( now, out _ ) && state.TryRead( account, now, out timer );
	}

	/// <summary>The reader's own time left in custody and the reason, or (0, "") when free.</summary>
	private (int Seconds, string Reason) ReadCustody( Connection reader )
	{
		if ( reader is null || !ReadCustodyTimer( reader.SteamId.Value, out var timer, out var now ) || timer is not { } t ) return (0, "");
		var reason = custodyHeld.TryGetValue( reader.SteamId.Value, out var held ) && held.Token == t.Token ? held.Reason : "";
		return ((int)Math.Max( 1, Math.Ceiling( t.ExpiresAt - now ) ), reason);
	}

	/// <summary>Seconds <paramref name="account"/> has left in custody, 0 when free (Rp.Government.CustodySecondsLeft).</summary>
	internal int CustodySecondsLeft( long account ) =>
		ReadCustodyTimer( account, out var timer, out var now ) && timer is { } t ? (int)Math.Max( 1, Math.Ceiling( t.ExpiresAt - now ) ) : 0;

	private DrnGovernmentRefusal TryDetainPlayer( Connection actor, Connection target, string reason, out int seconds )
	{
		seconds = 0;
		if ( EnsureCustodyState() is not { } state ) return DrnGovernmentRefusal.Unavailable;
		if ( RpConfig.Current is not { } settings || !settings.Enabled( "Custody" ) || !settings.Enabled( "Characters" ) ) return DrnGovernmentRefusal.Disabled;
		var account = target.SteamId.Value;
		if ( !ReadCustodyTimer( account, out var existing, out _ ) ) return DrnGovernmentRefusal.Unavailable;
		if ( existing is not null || state.TryGetPendingRecovery( account, out _ ) ) return DrnGovernmentRefusal.InCustody;

		// Cell capacity (darkrp/government.json CellCapacity, default two per cell): a full jail refuses; when every cell has
		// someone standing in it, the next arrest shares the emptiest cell that still has room.
		var capacity = Math.Clamp( governmentConfig.Current.CellCapacity, 1, 4 );
		var cells = DetentionPoints();
		if ( cells.Length > 0 && custodyHeld.Count >= cells.Length * capacity ) return DrnGovernmentRefusal.NoJail;
		if ( !TryPrepareCustody( actor, target, out var cell, out seconds )
			&& !TrySharedCell( actor, target, cells, capacity, out cell, out seconds ) )
			return TryCustodyPlacements( out _ ) ? DrnGovernmentRefusal.NotAuthorized : DrnGovernmentRefusal.NoJail;

		var now = RealTime.NowDouble;
		if ( !state.TryAdvance( now, out _ ) || !ReferenceEquals( state, custodyState )
			|| !state.TryCommitDetention( account, seconds, now, out var timer ) ) return DrnGovernmentRefusal.Unavailable;

		custodyHeld[account] = (DrnGovernmentWire.Clean( reason, 120 ), timer.Token, cell);
		if ( FindLivePlayer( target ) is { } pawn && pawn.IsValid() ) MoveCustodyPawn( pawn, cell );
		PushGovernmentStatus( target );
		return DrnGovernmentRefusal.None;
	}

	private DrnGovernmentRefusal TryReleasePlayer( Connection actor, Connection target )
	{
		if ( EnsureCustodyState() is null ) return DrnGovernmentRefusal.Unavailable;
		var account = target.SteamId.Value;
		if ( !ReadCustodyTimer( account, out var timer, out _ ) ) return DrnGovernmentRefusal.Unavailable;
		if ( timer is not { } t ) return DrnGovernmentRefusal.NotInCustody;
		if ( !TryReleaseCustody( actor, target, t.Token ) ) return DrnGovernmentRefusal.NotAuthorized;
		custodyHeld.Remove( account );
		PushGovernmentStatus( target );
		// The exit itself happens in AdvanceCustody through the recovery queue.
		return DrnGovernmentRefusal.None;
	}

	/// <summary>Each government tick: expire timers and run exits, then put detained players back in their cell.</summary>
	private void AdvanceCustodyHold()
	{
		if ( custodyState is null ) return;
		AdvanceCustody();
		foreach ( var (account, held) in custodyHeld.ToArray() )
		{
			if ( !ReadCustodyTimer( account, out var timer, out _ ) ) return;
			if ( timer is not { } t || t.Token != held.Token )
			{
				custodyHeld.Remove( account );
				PushGovernmentStatus( Connection.All.FirstOrDefault( c => c.IsActive && c.SteamId.Value == account ) );
				continue;
			}
			var owner = Connection.All.FirstOrDefault( c => c.IsActive && c.SteamId.Value == account && ProfileReady( c ) );
			if ( owner is null || FindLivePlayer( owner ) is not { } pawn || !pawn.IsValid() || pawn.Health <= 0 ) continue;
			if ( pawn.WorldPosition.Distance( held.Cell.Position ) <= CustodyLeash ) continue;
			// The cell may be occupied now: look for a free Detention point, else reuse the original cell.
			var cell = TryCustodyLocation( CustodyPointPurpose.Detention, out var free ) ? free : held.Cell;
			custodyHeld[account] = held with { Cell = cell };
			MoveCustodyPawn( pawn, cell );
		}
	}

	private CustodyPoint[] DetentionPoints()
	{
		try
		{
			return CurrentCustodyMap() is { } map && CustodyPointCatalog.TryDiscover( Scene, map.GameObject, out var points )
				? points.Where( p => p.Purpose == CustodyPointPurpose.Detention ).ToArray()
				: Array.Empty<CustodyPoint>();
		}
		catch ( Exception ) { return Array.Empty<CustodyPoint>(); }
	}

	// Same admission checks as TryPrepareCustody (authority, policy, both exits), but the standing spot is beside a
	// detained player in the emptiest cell below capacity, because every cell's own spot is taken.
	private bool TrySharedCell( Connection actor, Connection target, CustodyPoint[] cells, int capacity, out Transform cell, out int seconds )
	{
		cell = default;
		seconds = 0;
		if ( capacity < 2 || cells.Length == 0 || !custodyConfig.TryReload( out _ ) ) return false;
		var policy = custodyConfig.Current;
		if ( !CustodyParticipantsReady( actor, target, "drn.custody.detain" ) || !CanStartCustody( actor, target, policy )
			|| !TryCustodyLocation( CustodyPointPurpose.Release, out _ ) || !TryCustodyFallback( out _ ) ) return false;

		int Occupants( CustodyPoint p ) => custodyHeld.Values.Count( h => h.Cell.Position.Distance( p.Position ) <= 96f );
		var offsets = new[] { Vector3.Left * 40f, Vector3.Right * 40f, Vector3.Forward * 40f, Vector3.Backward * 40f };
		foreach ( var point in cells.Select( p => (Point: p, Count: Occupants( p )) ).Where( x => x.Count < capacity ).OrderBy( x => x.Count ) )
		{
			foreach ( var offset in offsets )
			{
				if ( !TryStandingLocation( Scene, point.Point.Position + point.Point.Rotation * offset, point.Point.Rotation, out var spot ) ) continue;
				cell = spot;
				seconds = policy.DurationSeconds;
				return true;
			}
		}
		return false;
	}

	private void MoveCustodyPawn( Player player, Transform destination )
	{
		try
		{
			var actor = player.GameObject;
			if ( !actor.IsValid() ) return;
			if ( actor.IsProxy )
			{
				// The owner simulates its own movement: it makes the move (Shared/GameManager.CustodyMove.cs).
				if ( player.Network.Owner is { } owner )
					using ( Rpc.FilterInclude( owner ) ) ReceiveCustodyMove( owner.Id, destination.Position, destination.Rotation );
				return;
			}
			actor.WorldPosition = destination.Position;
			actor.WorldRotation = destination.Rotation;
			actor.Transform.ClearInterpolation();
			if ( player.Controller is { } controller && controller.IsValid() )
			{
				controller.WishVelocity = Vector3.Zero;
				controller.GroundVelocity = Vector3.Zero;
				if ( controller.Body is { } body && body.IsValid() )
				{
					body.Velocity = Vector3.Zero;
					body.AngularVelocity = Vector3.Zero;
				}
			}
		}
		catch ( Exception e ) { Log.Warning( $"[drn.custody] Move failed: {e.Message}" ); }
	}
}
#endif
