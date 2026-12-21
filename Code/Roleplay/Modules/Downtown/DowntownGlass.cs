using System;
using Sandbox;

namespace DarkRPNext;

/// <summary>Host-owned damage and timed repair for a fitted Downtown pane.</summary>
internal sealed class DowntownGlass : Component, Component.IDamageable
{
	private TimeSince brokenFor;
	private bool appliedBroken;

	[Sync] private bool IsBroken { get; set; }

	void Component.IDamageable.OnDamage( in DamageInfo damage )
	{
		if ( !Networking.IsHost || !DowntownHost.Active || IsBroken || damage.Damage <= 0f ) return;
		IsBroken = true;
		brokenFor = 0;
		ApplyState();
	}

	protected override void OnStart()
	{
		base.OnStart();
		ApplyState();
	}

	protected override void OnUpdate()
	{
		base.OnUpdate();
		if ( IsBroken != appliedBroken ) ApplyState();
#if !SERVER
		if ( IsBroken && Input.Down( "use" ) && Input.Pressed( "attack2" ) &&
			Player.FindLocalPlayer() is { } local && local.IsValid() && local.Health > 0 &&
			local.GetComponent<PlayerInventory>()?.ActiveWeapon is Toolgun &&
			AimsAtPane( local.EyeTransform, out _ ) ) RequestToolRepair();
#endif
	}

	/// <summary>The scene's repair cycle may restore a pane only after its shards have aged.</summary>
	internal void RepairOnCycle()
	{
		if ( !Networking.IsHost || !DowntownHost.Active || !IsBroken || brokenFor <= 60f ||
			!IsValid || !Active || Scene != Game.ActiveScene ) return;
		Restore();
	}

	// A broken pane has no collider. Intersect its authored plane directly, on both sides of the RPC.
	private bool AimsAtPane( Transform eye, out Vector3 point )
	{
		point = default;
		if ( !eye.Position.IsFinite || !eye.Forward.IsFinite || !GameObject.IsValid() ) return false;
		var normal = WorldRotation.Forward;
		var dot = Vector3.Dot( eye.Forward, normal );
		if ( MathF.Abs( dot ) < .02f ) return false;
		var distance = Vector3.Dot( WorldPosition - eye.Position, normal ) / dot;
		if ( distance < 0f || distance > 110f ) return false;
		point = eye.Position + eye.Forward * distance;
		var local = WorldTransform.PointToLocal( point );
		return MathF.Abs( local.y ) <= 25f && MathF.Abs( local.z ) <= 25f;
	}

	[Rpc.Host]
	private void RequestToolRepair()
	{
#if SERVER
		var caller = Rpc.Caller;
		if ( !Networking.IsHost || !DowntownHost.Active || !IsBroken || caller is null || !caller.IsActive ||
			Game.IsOnMenu || Scene != Game.ActiveScene || !GameObject.IsValid() || GameObject.IsDestroyed ||
			!HasDisabledCollider() ||
			Player.FindForConnection( caller ) is not { } pawn || !pawn.IsValid() || pawn.Health <= 0 ||
			pawn.Scene != Scene || !ReferenceEquals( pawn.Network.Owner, caller ) ||
			pawn.GetComponent<PlayerInventory>()?.ActiveWeapon is not Toolgun ) return;

		var eye = pawn.EyeTransform;
		if ( eye.Position.Distance( pawn.WorldPosition ) > 100f || !AimsAtPane( eye, out var point ) ) return;
		var hit = Scene.Trace.Ray( eye.Position, point ).IgnoreGameObjectHierarchy( pawn.GameObject ).Run();
		if ( hit.StartedSolid || hit.Hit && hit.Distance < eye.Position.Distance( point ) - 1f ) return;
		if ( !caller.IsActive || !ReferenceEquals( pawn.Network.Owner, caller ) || !AimsAtPane( pawn.EyeTransform, out _ ) ) return;
		Restore();
#endif
	}

	private void Restore()
	{
		IsBroken = false;
		ApplyState();
	}

	private void ApplyState()
	{
		appliedBroken = IsBroken;
		// GetComponent excludes disabled components, so look through the complete
		// collection when restoring a shattered pane.
		foreach ( var component in GameObject.Components.GetAll() )
		{
			if ( component is ModelRenderer visual ) visual.Enabled = !IsBroken;
			if ( component is BoxCollider collision ) collision.Enabled = !IsBroken;
		}
	}

	private bool HasDisabledCollider()
	{
		foreach ( var component in GameObject.Components.GetAll() )
			if ( component is BoxCollider collision ) return !collision.Enabled;
		return false;
	}
}
