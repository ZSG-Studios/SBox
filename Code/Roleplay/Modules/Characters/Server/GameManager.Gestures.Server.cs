using DarkRPNext;
using DarkRPNext.Api;

public sealed partial class GameManager
{
	private readonly GestureConfig gesturePolicy = new();
	private bool gesturePolicyLoaded;

	private static bool GestureModulesEnabled() => Application.IsDedicatedServer && Networking.IsHost
		&& RpConfig.Current is { } settings && settings.Enabled( "Characters" ) && settings.Enabled( "Communication" );

	private bool GestureParticipant( Session session, Player player ) =>
		session.Owner is { IsActive: true } owner && sessions.GetValueOrDefault( owner.Id ) == session
		&& player.IsValid() && player.Health > 0 && !player.GameObject.IsDestroyed
		&& ReferenceEquals( player.Network.Owner, owner ) && IsCurrentPlayerData( player.PlayerData, owner );

	private bool TryGetGestureSession( Connection owner, out Session sender )
	{
		sender = null;
		if ( !GestureModulesEnabled() || !ProfileReady( owner ) || !owner.IsActive ) return false;

		sender = sessions[owner.Id];
		if ( !gesturePolicyLoaded )
		{
			gesturePolicyLoaded = true;
			if ( !gesturePolicy.TryReload( out _ ) ) return false;
		}

		return gesturePolicy.Enabled && GestureModulesEnabled() && ProfileReady( owner )
			&& owner.IsActive && sessions[owner.Id] == sender;
	}

	partial void ReadGestures( Connection owner, ref string message )
	{
		if ( !TryGetGestureSession( owner, out _ ) ) return;

		var allowed = string.Join( ", ", CivilianGestures.GetAll().Where( gesturePolicy.IsAllowed ) );
		if ( allowed.Length > 0 )
			message = $"Gestures: {allowed}. Cooldown: {gesturePolicy.CooldownSeconds}s.";
	}

	partial void PerformGesture( Connection owner, string action, double now, ref string message )
	{
		if ( !CivilianGestures.IsSupported( action ) || !double.IsFinite( now ) || now < 0
			|| !TryGetGestureSession( owner, out var sender ) || !gesturePolicy.IsAllowed( action )
			|| !BeginSocialAction( sender, now, ref message, out var source ) ) return;

		message = "Gesture performed.";
		foreach ( var peer in NearbyParticipants( sender, source ) )
		{
			if ( !gesturePolicy.IsAllowed( action ) ) break;
			SendGesture( peer, owner.Id, action );
		}
	}

	partial void RollDie( Connection owner, double now, ref string message ) =>
		RollSizedDie( owner, 6, now, ref message );

	partial void RollSizedDie( Connection owner, int sides, double now, ref string message )
	{
		if ( !double.IsFinite( now ) || now < 0 || !TryGetGestureSession( owner, out var sender )
			|| !gesturePolicy.AllowsDie( sides )
			|| !BeginSocialAction( sender, now, ref message, out var source ) ) return;

		var face = System.Random.Shared.Next( 1, sides + 1 );
		message = sides == 6 ? $"You rolled {face}." : $"You rolled {face} on a d{sides}.";
		foreach ( var peer in NearbyParticipants( sender, source ) )
		{
			if ( !gesturePolicy.AllowsDie( sides ) ) break;
			SendDieRoll( peer, owner.Id, face, sides );
		}
	}

	private bool BeginSocialAction( Session sender, double now, ref string message, out Player source )
	{
		source = FindLivePlayer( sender.Owner );
		if ( !GestureParticipant( sender, source ) ) return false;
		if ( now < sender.NextGesture )
		{
			message = "Please wait before gesturing again.";
			return false;
		}

		var next = now + gesturePolicy.CooldownSeconds;
		if ( !(next > now) ) return false;
		sender.NextGesture = next;
		return true;
	}

	private IEnumerable<Connection> NearbyParticipants( Session sender, Player source )
	{
		// Snapshot both session and actor before any delivery can change the roster.
		var nearby = new List<(Session Session, Player Player)>();
		foreach ( var peer in sessions.Values )
		{
			if ( peer == sender || peer.Owner is not { IsActive: true } ) continue;
			var player = FindLivePlayer( peer.Owner );
			if ( GestureParticipant( peer, player ) && source.WorldPosition.Distance( player.WorldPosition ) <= gesturePolicy.Range )
				nearby.Add( (peer, player) );
		}

		foreach ( var (peer, player) in nearby )
		{
			if ( !GestureModulesEnabled() || !gesturePolicy.Enabled || !GestureParticipant( sender, source )
				|| FindLivePlayer( sender.Owner ) != source ) yield break;
			if ( !GestureParticipant( peer, player ) || FindLivePlayer( peer.Owner ) != player
				|| !(source.WorldPosition.Distance( player.WorldPosition ) <= gesturePolicy.Range) ) continue;
			yield return peer.Owner;
		}
	}
}
