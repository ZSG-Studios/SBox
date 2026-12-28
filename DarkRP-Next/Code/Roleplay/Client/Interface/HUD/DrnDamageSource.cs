#if !SERVER
using System;
using System.Collections.Generic;
using Sandbox;

namespace DarkRPNext.Client;

/// <summary>
/// Feeds DrnDamageCue with the local pawn's own damage events. Added locally (never networked or saved) to the
/// local pawn by DrnHudMount, which also turns Sandbox's PlayerDamageIndicators off on that pawn, so only the
/// DarkRP Next cue shows. Hits are queued and raised from the mount's frame, after the cue has its ticket.
/// </summary>
internal sealed class DrnDamageSource : Component, Local.IPlayerEvents, DrnHudMount.IDamageSource
{
	private readonly Queue<(double Time, PlayerDamageParams Args)> pending = new();

	/// <summary>This pawn's life: a respawn is a new pawn object.</summary>
	internal Guid Life => GameObject.IsValid() ? GameObject.Id : Guid.Empty;

	public event Action<Player, Guid, ulong, double, PlayerDamageParams> Hit;

	bool DrnHudMount.IDamageSource.Exclusive( Player victim, Guid life ) =>
		Active && victim.IsValid() && ReferenceEquals( victim.GameObject, GameObject ) && life == Life;

	void Local.IPlayerEvents.OnDamage( PlayerDamageParams args )
	{
		if ( pending.Count < 16 ) pending.Enqueue( (Time.NowDouble, args) );
	}

	/// <summary>Raise the queued hits for this frame. Called by DrnHudMount right after the cue's frame begins.</summary>
	internal void Flush()
	{
		var victim = GetComponent<Player>();
		var frame = Application.FrameCount;
		while ( pending.Count > 0 )
		{
			var (time, args) = pending.Dequeue();
			if ( victim.IsValid() ) Hit?.Invoke( victim, Life, frame, time, args );
		}
	}

	protected override void OnDisabled() => pending.Clear();
}
#endif
