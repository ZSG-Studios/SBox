using System;
using Sandbox;

namespace DarkRPNext;

/// <summary>Host-owned damage and timed repair for a fitted Downtown pane.</summary>
internal sealed partial class DowntownGlass : Component, Component.IDamageable
{
	private TimeSince brokenFor;
	private bool appliedBroken;
	private WindowUpgrade appliedUpgrade;

	[Sync] internal WindowUpgrade Upgrade { get; private set; }

#if !SERVER && SANDBOX
	partial void RefreshFinish();
#endif

	// Keep the break and its cause in one host-authored update. Zero means intact.
	// X carries signed damage along the pane normal, Y/Z the local hit on the 50-unit cube.
	[Sync] internal Vector3 Fracture { get; private set; }
	private bool IsBroken => Fracture.x != 0f;

	// Gameplay validates the caller. Check the entire opening before changing either synced value.
	private bool TryApplyUpgrade( WindowUpgrade kind )
	{
		if ( !Networking.IsHost || !DowntownHost.Active || Game.IsOnMenu || !IsValid || !Active ||
			!Scene.IsValid() || Scene.IsDestroyed || Scene.IsLoading || Scene.IsEditor || Scene != Game.ActiveScene ||
			!GameObject.IsValid() || GameObject.IsDestroyed ) return false;

		var allowed = Upgrade == WindowUpgrade.None && kind == WindowUpgrade.Mesh ||
			(Upgrade == WindowUpgrade.None || Upgrade == WindowUpgrade.Mesh) && kind == WindowUpgrade.Bulletproof;
		if ( !allowed || !HasExpectedCollider() || (IsBroken && !OpeningClear()) ) return false;

		if ( kind == WindowUpgrade.Bulletproof ) Fracture = default;
		Upgrade = kind;
		ApplyState();
		return true;
	}

	partial void LogBroken( in DamageInfo damage );
	void Component.IDamageable.OnDamage( in DamageInfo damage )
	{
		if ( !Networking.IsHost || !DowntownHost.Active || IsBroken || !(damage.Damage > 0f) ) return;
		if ( !float.IsFinite( damage.Damage ) ) return;
		var hit = WorldTransform.PointToLocal( damage.Position );
		if ( !hit.IsFinite || MathF.Abs( hit.x ) > 35 || MathF.Abs( hit.y ) > 27 || MathF.Abs( hit.z ) > 27 )
			hit = Vector3.Zero;
		if ( Upgrade == WindowUpgrade.Bulletproof )
		{
#if SANDBOX
			if ( Time.NowDouble >= nextLaminateImpact )
			{
				nextLaminateImpact = Time.NowDouble + .12;
				LaminateImpact( WorldTransform.PointToWorld( hit ) );
			}
#endif
			return;
		}
		var direction = damage.Impulse ?? Vector3.Zero;
		if ( !direction.IsFinite || direction.LengthSquared < .001f ) direction = -damage.Normal;
		if ( !direction.IsFinite || direction.LengthSquared < .001f ) direction = WorldPosition - damage.Origin;
		var sign = Vector3.Dot( WorldRotation.Forward, direction ) < 0f ? -1f : 1f;
		Fracture = new Vector3( sign * MathF.Min( damage.Damage, 100f ),
			Math.Clamp( hit.y, -24f, 24f ), Math.Clamp( hit.z, -24f, 24f ) );
		brokenFor = 0;
		LogBroken( damage );
		ApplyState();
	}

#if SANDBOX
	// An intact laminate has no break transition. Send only the host-confirmed
	// impact, with a per-pane limit for automatic fire and no late-join replay.
	private double nextLaminateImpact;

	[Rpc.Broadcast( NetFlags.HostOnly | NetFlags.Unreliable )]
	private void LaminateImpact( Vector3 position )
	{
#if !SERVER
		if ( DowntownGlassBreakFeedback.TryCue() ) Sound.Play( "sounds/drn/downtown/glass_laminate.sound", position );
#endif
	}
#endif

	protected override void OnStart()
	{
		base.OnStart();
#if SERVER
		RestoreSaved();
#endif
		ApplyState();
	}

	// The host's city lock refreshes each new pane once. That resets the renderer to the host's plain look.
	protected override void OnRefresh()
	{
		base.OnRefresh();
		ApplyState();
	}

	protected override void OnUpdate()
	{
		base.OnUpdate();
		if ( IsBroken != appliedBroken || Upgrade != appliedUpgrade ) ApplyState();
#if !SERVER && SANDBOX
		else RetryFinish();
#endif
#if !SERVER
		if ( IsBroken && Input.Down( "use" ) && Input.Pressed( "attack2" ) &&
			Player.FindLocalPlayer() is { } local && local.IsValid() && local.Health > 0 &&
			local.GetComponent<PlayerInventory>()?.ActiveWeapon is Toolgun &&
			ReferenceEquals( AimedPane( Scene, local ), this ) ) RequestToolRepair();
#endif
	}

	/// <summary>The scene's repair cycle may restore a pane only after its shards have aged.</summary>
	internal void RepairOnCycle()
	{
		if ( !Networking.IsHost || !DowntownHost.Active || !IsBroken || brokenFor <= 60f ||
			!IsValid || !Active || Scene != Game.ActiveScene ) return;
		Restore();
	}

	// Use the same authored plane for open and mesh-backed breaks on both sides of the RPC.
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
			!HasExpectedCollider() ||
			GameManager.Current?.WindowUpgradePlayer( caller, true ) is not { } pawn || !pawn.IsValid() || pawn.Health <= 0 ||
			pawn.Scene != Scene || !ReferenceEquals( pawn.Network.Owner, caller ) ||
			pawn.GetComponent<PlayerInventory>()?.ActiveWeapon is not Toolgun ) return;

		var eye = pawn.EyeTransform;
		if ( eye.Position.Distance( pawn.WorldPosition ) > 100f || !AimsAtPane( eye, out var point ) ) return;
		var hit = Scene.Trace.Ray( eye.Position, point ).IgnoreGameObjectHierarchy( pawn.GameObject )
			.IgnoreGameObjectHierarchy( GameObject ).Run();
		if ( hit.StartedSolid || hit.Hit && hit.Distance < eye.Position.Distance( point ) - 1f ) return;
		if ( !caller.IsActive || !ReferenceEquals( pawn.Network.Owner, caller ) || !AimsAtPane( pawn.EyeTransform, out _ ) ) return;
		Restore();
#endif
	}

	private bool OpeningClear()
	{
		var size = WorldScale * 50f;
		if ( !size.IsFinite || size.x <= 0 || size.y <= 0 || size.z <= 0 ) return false;
		var box = BBox.FromPositionAndSize( Vector3.Zero, size );
		var hit = Scene.Trace.Box( box, WorldPosition, WorldPosition ).Rotated( WorldRotation )
			.IgnoreGameObjectHierarchy( GameObject ).IgnoreStatic().WithoutTags( "trigger" ).Run();
		return !hit.Hit && !hit.StartedSolid;
	}

	private void Restore()
	{
		// Repairing mesh restores only the glass. Its barrier is already solid.
		if ( Upgrade != WindowUpgrade.Mesh && !OpeningClear() ) return;
		Fracture = default;
		ApplyState();
	}

	private void ApplyState()
	{
		appliedBroken = IsBroken;
		appliedUpgrade = Upgrade;
		// GetComponent excludes disabled components, so look through the complete
		// collection when restoring a shattered pane.
		foreach ( var component in GameObject.Components.GetAll() )
		{
			if ( component is ModelRenderer visual ) visual.Enabled = !IsBroken;
			if ( component is BoxCollider collision ) collision.Enabled = !IsBroken || Upgrade == WindowUpgrade.Mesh;
		}
#if !SERVER && SANDBOX
		RefreshFinish();
#endif
	}

	private bool HasExpectedCollider()
	{
		// A shattered ordinary pane still owns its disabled collider.
		foreach ( var component in GameObject.Components.GetAll() )
			if ( component is BoxCollider collision && !collision.IsTrigger )
				return IsBroken && Upgrade == WindowUpgrade.None ? !collision.Enabled : collision.Active;
		return false;
	}
}
