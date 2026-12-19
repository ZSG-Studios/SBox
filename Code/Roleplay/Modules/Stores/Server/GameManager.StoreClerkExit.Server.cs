using DarkRPNext;

// When staff go on duty the clerk walks out the back of the store (Business-Plan section 2), or despawns if it can't.
public sealed partial class GameManager
{
	/// <summary>How far behind the counter the clerk walks before it disappears.</summary>
	private const float StoreClerkExitDistance = 320f;
	/// <summary>Longest walk before it despawns anyway.</summary>
	private const double StoreClerkExitSeconds = 10;
	/// <summary>A clerk that moves less than this in <see cref="StoreClerkStuckSeconds"/> is blocked and despawns.</summary>
	private const float StoreClerkStuckDistance = 12f;
	private const double StoreClerkStuckSeconds = 2;

	private sealed class LeavingClerk
	{
		internal GameObject Npc;
		internal Vector3 Exit;
		internal double Until;
		internal Vector3 LastPosition;
		internal double LastMoved;
	}

	private readonly List<LeavingClerk> storeLeaving = new();

	// The clerk stops serving at once (its Use point goes), then walks to a point behind the counter on the nav mesh.
	private void StoreClerkLeave( StoreSpawn spawn )
	{
		var go = spawn.Clerk;
		if ( !go.IsValid() ) return;
		try
		{
			foreach ( var use in go.Components.GetAll<DrnStoreUse>( FindMode.EverythingInSelfAndDescendants ).ToList() ) use.Destroy();
			var agent = go.Components.Get<NavMeshAgent>( FindMode.EverythingInSelfAndDescendants );
			if ( agent is null || Scene.NavMesh is not { IsEnabled: true } ) { go.Destroy(); return; }
			// The NPC's own schedule keeps it at its post: switch it off so the walk isn't undone.
			if ( go.Components.Get<DrnBusinessNpc>( FindMode.EverythingInSelfAndDescendants ) is { } npc ) npc.Enabled = false;
			var back = Rotation.FromYaw( spawn.Spec.Yaw ).Backward;
			var exit = Scene.NavMesh.GetClosestPoint( spawn.Spec.Position + back * StoreClerkExitDistance ) ?? go.WorldPosition;
			if ( exit.Distance( go.WorldPosition ) < StoreClerkStuckDistance ) { go.Destroy(); return; }
			agent.MoveTo( exit );
			var now = RealTime.NowDouble;
			storeLeaving.Add( new LeavingClerk { Npc = go, Exit = exit, Until = now + StoreClerkExitSeconds, LastPosition = go.WorldPosition, LastMoved = now } );
		}
		catch ( Exception error )
		{
			Log.Warning( $"[drn.stores] clerk for {spawn.Spec.Id} despawned instead of walking out: {error.Message}" );
			if ( go.IsValid() ) go.Destroy();
		}
	}

	// Each store tick: a clerk that reached the exit, ran out of time or stopped moving (blocked) despawns.
	private void AdvanceLeavingClerks()
	{
		var now = RealTime.NowDouble;
		for ( var i = storeLeaving.Count - 1; i >= 0; i-- )
		{
			var leaving = storeLeaving[i];
			if ( !leaving.Npc.IsValid() ) { storeLeaving.RemoveAt( i ); continue; }
			var at = leaving.Npc.WorldPosition;
			if ( at.Distance( leaving.LastPosition ) >= StoreClerkStuckDistance ) { leaving.LastPosition = at; leaving.LastMoved = now; }
			var arrived = at.WithZ( 0 ).Distance( leaving.Exit.WithZ( 0 ) ) <= 40f;
			if ( arrived || now >= leaving.Until || now - leaving.LastMoved >= StoreClerkStuckSeconds )
			{
				leaving.Npc.Destroy();
				storeLeaving.RemoveAt( i );
			}
		}
	}
}
