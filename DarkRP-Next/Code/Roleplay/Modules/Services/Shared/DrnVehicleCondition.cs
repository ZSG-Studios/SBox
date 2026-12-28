namespace DarkRPNext;

/// <summary>
/// Wear and fuel on one Sandbox <see cref="FourWheelVehicle"/>, added from our side by the Services host system (Sandbox's
/// vehicle stays unedited). Hard impacts lower <see cref="Condition"/>; driving uses <see cref="Fuel"/>. A broken or empty
/// vehicle limps: its top speeds are capped until a mechanic repairs or refuels it. Host-authoritative; clients read the
/// synced gauges (HUD, the garage screen). Settings come from <c>darkrp/services.json</c> (<see cref="Tuning"/>).
/// </summary>
[Title( "DarkRP Next Vehicle Condition" ), Category( "DarkRP Next" ), Icon( "car_repair" )]
public sealed class DrnVehicleCondition : Component
{
	/// <summary>Host settings, replaced by the Services host when its policy loads.</summary>
	public sealed record Settings( bool Enabled, float SafeImpactSpeed, float FatalImpactSpeed, float DamageScale, float BrokenAt,
		bool FuelEnabled, float UnitsPerTank, float LimpSpeed )
	{
		public static Settings Default { get; } = new( true, 400f, 1400f, 0.5f, 15f, true, 120_000f, 12f );
	}

	public static Settings Tuning { get; set; } = Settings.Default;

	/// <summary>0 (wrecked) to 100 (perfect).</summary>
	[Sync( SyncFlags.FromHost )] public float Condition { get; private set; } = 100f;

	/// <summary>0 (empty) to 100 (full).</summary>
	[Sync( SyncFlags.FromHost )] public float Fuel { get; private set; } = 100f;

	/// <summary>True while the cap is on.</summary>
	[Sync( SyncFlags.FromHost )] public bool Limping { get; private set; }

	private FourWheelVehicle vehicle;
	private Vector3? lastPosition;
	private float ownTop = -1, ownBoost = -1;

	public FourWheelVehicle Vehicle => vehicle.IsValid() ? vehicle : vehicle = Components.Get<FourWheelVehicle>();

	protected override void OnStart()
	{
		if ( !Networking.IsHost || Vehicle is not { } v ) return;
		v.Impacted += OnImpact;
	}

	protected override void OnDestroy()
	{
		if ( vehicle.IsValid() ) vehicle.Impacted -= OnImpact;
	}

	private void OnImpact( float speed, Vector3 position )
	{
		if ( !Networking.IsHost || !Tuning.Enabled ) return;
		var t = Tuning;
		var damage = DrnServiceRules.ImpactDamage( speed, t.SafeImpactSpeed, t.FatalImpactSpeed, t.DamageScale );
		if ( damage > 0 ) Condition = Math.Clamp( Condition - damage, 0f, 100f );
	}

	protected override void OnFixedUpdate()
	{
		if ( !Networking.IsHost || Vehicle is not { } v ) return;
		var t = Tuning;
		var here = WorldPosition;
		if ( t.Enabled && t.FuelEnabled && v.IsEngineOn && lastPosition is { } last )
		{
			// Only real driving counts: a teleport or a respawn jump uses no fuel.
			var moved = here.Distance( last );
			if ( moved is > 0.5f and < 400f ) Fuel = Math.Clamp( Fuel - DrnServiceRules.FuelUsed( moved, t.UnitsPerTank ), 0f, 100f );
		}
		lastPosition = here;
		ApplyLimp( v, t.Enabled && DrnServiceRules.Limping( Condition, Fuel, t.BrokenAt, t.FuelEnabled ), t.LimpSpeed );
	}

	// Cap the top speeds while limping; restore the owner's own tuning after. A tuning change made while limping
	// (the C inspector) becomes the value restored later, and the cap is put back on.
	private void ApplyLimp( FourWheelVehicle v, bool limp, float cap )
	{
		cap = Math.Max( 5f, cap );
		if ( limp )
		{
			if ( v.TopSpeed > cap + 0.01f ) { ownTop = v.TopSpeed; v.TopSpeed = cap; }
			if ( v.BoostTopSpeed > cap + 0.01f ) { ownBoost = v.BoostTopSpeed; v.BoostTopSpeed = cap; }
		}
		else if ( Limping )
		{
			if ( ownTop > 0 ) v.TopSpeed = ownTop;
			if ( ownBoost > 0 ) v.BoostTopSpeed = ownBoost;
			ownTop = ownBoost = -1;
		}
		if ( Limping != limp ) Limping = limp;
	}

	/// <summary>Host: set condition back to full. Returns false off the host.</summary>
	public bool Repair()
	{
		if ( !Networking.IsHost ) return false;
		Condition = 100f;
		return true;
	}

	/// <summary>Host: fill the tank. Returns false off the host.</summary>
	public bool Refuel()
	{
		if ( !Networking.IsHost ) return false;
		Fuel = 100f;
		return true;
	}

	/// <summary>Host, dev and tests: set both gauges (clamped 0–100).</summary>
	public void SetGauges( float condition, float fuel )
	{
		if ( !Networking.IsHost ) return;
		Condition = float.IsFinite( condition ) ? Math.Clamp( condition, 0f, 100f ) : Condition;
		Fuel = float.IsFinite( fuel ) ? Math.Clamp( fuel, 0f, 100f ) : Fuel;
	}

	/// <summary>The condition component of a vehicle, from any object in its hierarchy, or null.</summary>
	public static DrnVehicleCondition Of( GameObject go ) =>
		go.IsValid() && go.Root.Components.Get<DrnVehicleCondition>( FindMode.EverythingInSelfAndDescendants ) is { } c ? c : null;
}

/// <summary>Host: gives every Sandbox vehicle in the scene a <see cref="DrnVehicleCondition"/> (no Sandbox edits).</summary>
internal sealed class DrnVehicleConditionSystem : GameObjectSystem<DrnVehicleConditionSystem>
{
	private RealTimeSince sinceScan;

	public DrnVehicleConditionSystem( Scene scene ) : base( scene ) => Listen( Stage.StartUpdate, 4, Scan, "Vehicle condition" );

	private void Scan()
	{
		if ( !Networking.IsHost || Scene.IsEditor || sinceScan < 1f ) return;
		sinceScan = 0;
		try
		{
			foreach ( var v in Scene.GetAllComponents<FourWheelVehicle>() )
			{
				if ( !v.IsValid() || v.IsProxy || v.Components.Get<DrnVehicleCondition>() is not null ) continue;
				v.Components.Create<DrnVehicleCondition>();
				// A component added after spawn reaches clients only with a refresh.
				if ( v.GameObject.Network.Active ) v.GameObject.Network.Refresh();
			}
		}
		catch ( Exception e ) { Log.Warning( $"[drn.services] vehicle condition scan skipped: {e.Message}" ); }
	}
}
