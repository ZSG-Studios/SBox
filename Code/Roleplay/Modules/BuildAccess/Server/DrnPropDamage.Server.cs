namespace DarkRPNext;

/// <summary>
/// Host: players' builds can't be broken by damage unless the operator sets <c>PropsTakeDamage</c> (default false).
/// Prop damage is handled inside the engine (Prop.OnDamage) and can't be vetoed per attacker, so every tracked
/// player prop is made unbreakable the way Sandbox's inspector toggle does it (<c>Prop.Health = 0</c>), owner included.
/// Props tagged <c>drn_breakable</c> (a job or feature that means them to break, such as glass) are left alone. Turning
/// the setting on restores each prop's own health. Checked once a second.
/// </summary>
internal sealed class DrnPropDamage : GameObjectSystem<DrnPropDamage>
{
	internal const string BreakableTag = "drn_breakable";
	private readonly Dictionary<Prop, float> held = new();
	private RealTimeSince sinceSweep;

	public DrnPropDamage( Scene scene ) : base( scene )
	{
		Listen( Stage.FinishUpdate, 30, Sweep, "DarkRP prop damage" );
	}

	private void Sweep()
	{
		if ( !Networking.IsHost || sinceSweep < 1 || Scene is null || Scene.IsDestroyed || Scene.IsLoading ) return;
		sinceSweep = 0;
		var breakable = !PropProtection.Enabled || RpConfig.Current.PropsTakeDamage;

		foreach ( var (prop, health) in held.ToArray() )
		{
			if ( !prop.IsValid() ) { held.Remove( prop ); continue; }
			if ( !breakable && !prop.GameObject.Root.Tags.Has( BreakableTag ) ) continue;
			if ( prop.Health <= 0 ) prop.Health = health;
			held.Remove( prop );
		}
		if ( breakable || PropProtection.Get( Scene ) is not { } protection ) return;

		foreach ( var go in protection.TrackedObjects() )
		{
			if ( go.Root.Tags.Has( BreakableTag ) || go.Root.Tags.Has( DrnCityLock.CityTag ) ) continue;
			foreach ( var prop in go.Components.GetAll<Prop>( FindMode.EverythingInSelf ) )
			{
				if ( !prop.IsValid() || prop.IsProxy || prop.Health <= 0 ) continue;
				held.TryAdd( prop, prop.Health );
				prop.Health = 0;
			}
		}
	}
}
