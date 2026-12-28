using Sandbox.Movement;

namespace DarkRPNext;

/// <summary>One pair of host physics samples. No movement, scheduling or recovery authority.</summary>
internal sealed class CustodyObservation
{
	// A trusted host must advance Step only after a completed 3D step and retire Interval
	// on any ownership or session transition, even when the previous owner returns.
	internal readonly record struct Stamp( Guid Interval, long Step );
	internal readonly record struct Sample( Stamp Stamp, double Time, Vector3 Root, Vector3 Body,
		Vector3 Velocity, Vector3 AngularVelocity, bool Grounded );

	private sealed record Binding( GameManager Manager, Scene Scene, PhysicsWorld World, Connection Host, Guid HostId,
		Connection Target, Guid TargetId, long Account, PlayerData Data, Player Player, GameObject Actor,
		PlayerController Controller, MoveModeWalk Walk, Rigidbody Body, PhysicsBody Physics, Vector3 Destination );

	private Binding binding;
	private Func<Stamp> readStamp;
	private Sample first;
	private bool started;
	private bool armed;

	// Game thread only. Each attempt has exactly one capture and one subsequent observation.
	internal bool TryCapture( Player player, Connection target, Vector3 destination,
		Func<Stamp> hostStamp, out Sample baseline )
	{
		baseline = default;
		if ( started ) return Reject();
		started = true;
		try
		{
			if ( !Application.IsDedicatedServer || !Networking.IsActive || !Networking.IsHost || target is null || hostStamp is null ||
				!destination.IsFinite || !player.IsValid() || !player.Controller.IsValid() ||
				player.Controller.Mode is not MoveModeWalk walk || !player.Controller.Body.IsValid() ) return false;

			var scene = player.Scene;
			var controller = player.Controller;
			var body = controller.Body;
			binding = new( GameManager.Current, scene, scene.PhysicsWorld, Connection.Local, Connection.Local.Id,
				target, target.Id,
				target.SteamId.Value, player.PlayerData, player, player.GameObject, controller, walk, body,
				body.PhysicsBody, destination );
			readStamp = hostStamp;
			if ( !TrySample( out first ) ) return Reject();
			baseline = first;
			armed = true;
			return true;
		}
		catch ( Exception ) { return Reject(); }
	}

	internal bool TryObserve( out Sample later )
	{
		later = default;
		if ( !armed ) return Reject();
		armed = false;
		try
		{
			if ( !TrySample( out var next ) || next.Stamp.Interval != first.Stamp.Interval ||
				next.Stamp.Step != first.Stamp.Step + 1 || next.Time <= first.Time || !next.Grounded ) return false;
			later = next;
			return true;
		}
		catch ( Exception ) { return false; }
		finally { Release(); }
	}

	private bool TrySample( out Sample sample )
	{
		sample = default;
		var b = binding;
		if ( !Current( b ) ) return false;
		var stamp = readStamp();
		var time = Time.NowDouble;
		if ( stamp.Interval == Guid.Empty || stamp.Step < 0 || stamp.Step == long.MaxValue || !double.IsFinite( time ) ||
			!ReferenceEquals( binding, b ) || !Current( b ) ) return false;

		var value = new Sample( stamp, time, b.Actor.WorldPosition, b.Physics.Position,
			b.Physics.Velocity, b.Physics.AngularVelocity, b.Controller.IsOnGround );
		if ( !AtRest( b, value ) || readStamp() != stamp || !ReferenceEquals( binding, b ) ||
			Time.NowDouble != time || !Current( b ) || !AtRest( b, value ) ) return false;
		sample = value;
		return true;
	}

	// The stamp provider may run game code. Verify the sample still describes the same pose afterwards.
	private static bool AtRest( Binding b, Sample value ) =>
		value.Root.Distance( b.Destination ) <= 0.01f && value.Body.Distance( b.Destination ) <= 0.01f &&
		value.Root.Equals( b.Actor.WorldPosition ) && value.Body.Equals( b.Physics.Position ) &&
		value.Velocity.Equals( Vector3.Zero ) && value.AngularVelocity.Equals( Vector3.Zero ) &&
		b.Physics.Velocity.Equals( Vector3.Zero ) && b.Physics.AngularVelocity.Equals( Vector3.Zero ) &&
		b.Body.Velocity.Equals( Vector3.Zero ) && b.Body.AngularVelocity.Equals( Vector3.Zero ) &&
		b.Controller.WishVelocity.Equals( Vector3.Zero ) && b.Controller.GroundVelocity.Equals( Vector3.Zero ) &&
		value.Grounded == b.Controller.IsOnGround;

	private static bool Current( Binding b ) =>
		Application.IsDedicatedServer && Networking.IsActive && Networking.IsHost && !Game.IsOnMenu &&
		b.Manager != null && GameManager.Current == b.Manager && b.Manager.Scene == b.Scene &&
		b.Scene.IsValid() && b.Scene == Game.ActiveScene && !b.Scene.IsDestroyed && !b.Scene.IsEditor &&
		b.Scene.IsFixedUpdate && b.World.IsValid() && ReferenceEquals( b.Scene.PhysicsWorld, b.World ) &&
		b.Host != null && b.Host.Id == b.HostId && b.HostId != Guid.Empty &&
		ReferenceEquals( Connection.Local, b.Host ) && ReferenceEquals( Connection.Host, b.Host ) &&
		b.Account > 0 && b.TargetId != Guid.Empty && b.TargetId != b.HostId &&
		b.Target.Id == b.TargetId && b.Target.SteamId.Value == b.Account &&
		ReferenceEquals( Connection.Find( b.TargetId ), b.Target ) && Connection.All.Contains( b.Target ) &&
		b.Data.IsValid() && b.Data.Active && b.Data.Network.Active && b.Data.Scene == b.Scene && !b.Data.GameObject.IsDestroyed &&
		ReferenceEquals( b.Data.Network.Owner, b.Target ) &&
		CurrentActor( b );

	private static bool CurrentActor( Binding b ) =>
		b.Player.IsValid() && b.Player.Active && !b.Player.IsNoclipping && b.Player.Health > 0 && b.Player.PlayerData == b.Data &&
		b.Actor.IsValid() && b.Player.GameObject == b.Actor && b.Actor.Active && !b.Actor.IsDestroyed &&
		b.Actor.Scene == b.Scene && (b.Actor.Parent == null || b.Actor.Parent == b.Scene) &&
		b.Actor.Network.Active && b.Actor.Network.RootGameObject == b.Actor &&
		b.Actor.Network.IsOwner && ReferenceEquals( b.Actor.Network.Owner, b.Host ) &&
		!b.Actor.IsProxy && UniquePlayer( b ) &&
		b.Controller.IsValid() && b.Controller.Active && b.Controller.GameObject == b.Actor &&
		b.Player.Controller == b.Controller && b.Controller.Mode == b.Walk &&
		b.Walk.IsValid() && b.Walk.Active && b.Walk.GameObject == b.Actor &&
		b.Body.IsValid() && b.Body.Active && b.Body.GameObject == b.Actor && b.Body.MotionEnabled &&
		b.Controller.Body == b.Body && b.Physics.IsValid() && ReferenceEquals( b.Body.PhysicsBody, b.Physics ) &&
		ReferenceEquals( b.Physics.World, b.World ) && b.Physics.Enabled && b.Physics.MotionEnabled &&
		b.Physics.BodyType == PhysicsBodyType.Dynamic;

	private static bool UniquePlayer( Binding b )
	{
		var found = false;
		foreach ( var player in b.Scene.GetAll<Player>() )
		{
			if ( !player.IsValid() || player.GameObject.IsDestroyed ) continue;
			if ( player == b.Player ) found = true;
			else if ( player.PlayerData == b.Data || player.Network.Owner == b.Target ) return false;
		}
		return found;
	}

	private bool Reject()
	{
		Release();
		return false;
	}

	private void Release()
	{
		armed = false;
		binding = null;
		readStamp = null;
		first = default;
	}
}
