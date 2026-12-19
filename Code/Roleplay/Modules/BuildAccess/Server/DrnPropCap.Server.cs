namespace DarkRPNext;

/// <summary>
/// Host: enforces the operator's <c>MaxProps</c> (darkrp/settings.json or the selected map file) through Sandbox's own
/// prop limit, without editing Sandbox. Sandbox counts and refuses props per player against
/// <see cref="LimitsSystem.MaxPropsPerPlayer"/> (<c>sandbox.limit.props</c>); this writes the stricter of that native
/// value and <c>MaxProps</c> into it on host start, after every settings load or reload, and when an operator changes the
/// convar. The native value the operator set is remembered and restored when PropProtection is off or the scene ends,
/// so the cap never ratchets down on its own. -1 means unlimited, 0 allows none.
/// </summary>
internal sealed class DrnPropCap : GameObjectSystem<DrnPropCap>
{
	private static int? native;
	private static int? written;
	private RealTimeSince sinceCheck;

	public DrnPropCap( Scene scene ) : base( scene )
	{
		if ( !Networking.IsHost ) return;
		RpConfig.Applied += Apply;
		Listen( Stage.StartUpdate, 0, Tick, "DarkRPNext.PropCap" );
		Apply();
	}

	public override void Dispose()
	{
		RpConfig.Applied -= Apply;
		if ( native is int restore && written is int mine && LimitsSystem.MaxPropsPerPlayer == mine )
			LimitsSystem.MaxPropsPerPlayer = restore;
		native = null;
		written = null;
		base.Dispose();
	}

	// Catches an operator changing sandbox.limit.props between reloads.
	private void Tick()
	{
		if ( sinceCheck < 2 ) return;
		sinceCheck = 0;
		if ( written is not int mine || LimitsSystem.MaxPropsPerPlayer != mine ) Apply();
	}

	private static void Apply()
	{
		if ( !Networking.IsHost ) return;
		var current = LimitsSystem.MaxPropsPerPlayer;
		if ( written is not int mine || current != mine ) native = current;

		var cap = native ?? current;
		if ( PropProtection.Enabled && RpConfig.Current is { } config ) cap = Stricter( cap, config.MaxProps );
		if ( LimitsSystem.MaxPropsPerPlayer != cap ) LimitsSystem.MaxPropsPerPlayer = cap;
		written = cap;
	}

	/// <summary>The tighter of two caps where a negative value means unlimited.</summary>
	internal static int Stricter( int a, int b ) => a < 0 ? b : b < 0 ? a : Math.Min( a, b );
}
