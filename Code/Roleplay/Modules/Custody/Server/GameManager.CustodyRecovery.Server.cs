using DarkRPNext;

public sealed partial class GameManager
{
	// Rotate before any map, marker or spawn mutation, including temporary changes.
	// Recovery stays disabled until the host provides this independent evidence.
	private Func<Scene, Guid> CustodyMapGeneration { get; set; }

	// Sends a custody move to the pawn's owning client (set by EnsureCustodyState). Unset = owner moves are off and a
	// client-owned pawn keeps its exit pending, as before.
	private Action<Connection, Transform> CustodyOwnerMove { get; set; }

	// How close the host must see a client-owned pawn to the exit before the exit counts as made (network lag).
	private const float CustodyOwnerArrival = 48f;

	// The exit each account was last sent to, for one pending token and map stamp. The player standing on it blocks that
	// spot for the next lookup, so arrival is checked here before a new exit is looked up.
	private readonly Dictionary<long, (Guid Token, Guid Stamp, Vector3 Position)> custodyExitSent = new();

	// Release or expiry for a client-owned pawn: ask the owner to move to the exit each retry, and complete the exact
	// pending token only once the host observes the pawn there, with the same map, markers and generation stamp.
	private bool TryOwnerCustodyExit( CustodyTransitions state, Connection target, long account, Guid token, Vector3 observed )
	{
		if ( CustodyOwnerMove is not { } move || CustodyMapGeneration is not { } generation ) return false;
		var scene = Scene;
		var stamp = generation( scene );
		if ( stamp == Guid.Empty ) return false;
		bool Complete()
		{
			custodyExitSent.Remove( account );
			return state.TryGetPendingRecovery( account, out var pending ) && pending == token && state.TryCompleteRecovery( account, token );
		}
		if ( custodyExitSent.TryGetValue( account, out var sent ) && sent.Token == token && sent.Stamp == stamp
			&& observed.Distance( sent.Position ) <= CustodyOwnerArrival ) return Complete();
		var unchanged = CaptureCustodyMap();
		if ( unchanged is null || !TryRecoveryDestination( target, out var destination, unchanged ) || !unchanged()
			|| !ReferenceEquals( CustodyMapGeneration, generation ) || generation( scene ) != stamp ) return false;
		if ( observed.Distance( destination.Position ) <= CustodyOwnerArrival ) return Complete();
		custodyExitSent[account] = (token, stamp, destination.Position);
		move( target, destination );
		return false;
	}

	private bool TryRecoverCustodyExit( CustodyTransitions state, Connection target )
	{
		if ( state is null || target is null || !Application.IsDedicatedServer || !Networking.IsHost
			|| Current != this || !sessions.TryGetValue( target.Id, out var session ) ) return false;

		try
		{
			var account = target.SteamId.Value;
			if ( account <= 0 || !state.TryGetPendingRecovery( account, out var token ) || token == Guid.Empty )
				return false;

			var player = FindLivePlayer( target );
			if ( !player.IsValid() || !player.Controller.IsValid() ) return false;
			var data = player.PlayerData;
			var controller = player.Controller;
			var body = controller.Body;
			if ( !body.IsValid() ) return false;
			var physics = body.PhysicsBody;
			var actor = player.GameObject;
			// Only the simulation owner can author movement and propagate an interpolation reset.
			if ( !actor.IsValid() ) return false;
			// Sandbox simulates a client-owned pawn on its owner: the owner makes the move and the host confirms arrival.
			if ( actor.IsProxy )
				return player.Health > 0 && ReferenceEquals( player.Network.Owner, target )
					&& TryOwnerCustodyExit( state, target, account, token, actor.WorldPosition );
			if ( !physics.IsValid() ) return false;
			var map = CurrentCustodyMap();
			if ( map is null ) return false;
			var root = map.GameObject;
			var name = map.MapName;

			bool Ready() => CurrentCustodyMap() == map && map.GameObject == root && map.MapName == name
				&& root.IsValid() && root.Active && !root.IsDestroyed && root.Scene == Scene
				&& ReferenceEquals( Connection.Find( target.Id ), target ) && target.SteamId.Value == account
				&& sessions.TryGetValue( target.Id, out var current ) && current == session && ProfileReady( target )
				&& player.IsValid() && player.Active && player.Health > 0 && FindLivePlayer( target ) == player
				&& ReferenceEquals( player.Network.Owner, target ) && player.PlayerData == data
				&& IsCurrentPlayerData( data, target ) && player.GameObject == actor && actor.IsValid()
				&& actor.Active && !actor.IsDestroyed && actor.Scene == Scene && !actor.IsProxy
				&& controller.IsValid() && controller.Active && player.Controller == controller && controller.GameObject == actor
				&& body.IsValid() && body.Active && controller.Body == body && body.GameObject == actor
				&& physics.IsValid() && ReferenceEquals( body.PhysicsBody, physics )
				&& state.TryGetPendingRecovery( account, out var pending ) && pending == token;

			var generation = CustodyMapGeneration;
			var scene = Scene;
			if ( generation is null ) return false;
			var stamp = generation( scene );
			if ( stamp == Guid.Empty ) return false;
			bool SameSource() => ReferenceEquals( CustodyMapGeneration, generation ) && Scene == scene;
			bool Continuous() => SameSource() && generation( scene ) == stamp && SameSource();

			var unchanged = CaptureCustodyMap();
			if ( unchanged is null || !Ready()
				|| !TryRecoveryDestination( target, out var destination, unchanged ) || !Continuous() || !unchanged() || !Ready() ) return false;

			// A local transform alone does not establish arrival of the simulated body.
			const float tolerance = 0.01f;
			bool Arrived() => Continuous() && unchanged() && Ready() && actor.WorldPosition.Distance( destination.Position ) <= tolerance
				&& physics.Position.Distance( destination.Position ) <= tolerance;

			actor.WorldPosition = destination.Position;
			if ( !Continuous() || !unchanged() || !Ready() ) return false;
			actor.Transform.ClearInterpolation();
			if ( !Arrived() ) return false;

			controller.WishVelocity = Vector3.Zero;
			controller.GroundVelocity = Vector3.Zero;
			body.Velocity = Vector3.Zero;
			body.AngularVelocity = Vector3.Zero;

			return Arrived()
				&& controller.WishVelocity == Vector3.Zero && controller.GroundVelocity == Vector3.Zero
				&& body.Velocity == Vector3.Zero && body.AngularVelocity == Vector3.Zero
				&& state.TryCompleteRecovery( account, token );
		}
		catch ( Exception )
		{
			// A failed move or teardown must never acknowledge an unconfirmed exit.
			return false;
		}
	}
}
