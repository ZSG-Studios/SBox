namespace DarkRPNext;

/// <summary>
/// The one registry of building capabilities the DarkRP Q menu does not expose. Duplicator pastes
/// (serialized and live graphs) and entity prefab spawns (DrnBuildAccess) both use <see cref="Allows"/>.
/// This is deliberately type based: ordinary props that look like wheels remain structural props.
/// Entity spawners, weapons and unreviewed tool modes are added by BuildAccess (DrnBuildRules).
/// </summary>
internal static partial class BuildingTools
{
	// Rules BuildAccess adds (DrnBuildRules.Install, run when DrnBuildAccess starts for a scene): unreviewed tool modes,
	// entity spawners, weapons and prefab links. Hooks rather than partials so PropProtection never depends on BuildAccess;
	// the isolated Protection checks run without them.
	internal static Func<Type, bool> DeniesType { get; set; }
	internal static Func<GameObject, bool> DeniesObject { get; set; }
	// Set by BuildAccess (DrnMaterialGuard.Install): a build wearing a material outside DrnMaterialPolicy, and the
	// refusal sent to the player for it. Unset in the isolated checks, where nothing is refused for its material.
	internal static Func<GameObject, bool> DeniesMaterial { get; set; }
	internal static Action<Connection> MaterialRefused { get; set; }
	// Set by BuildAccess (DrnPropSize): a root larger than the operator's MaxPropSize, and its refusal. Unset in the isolated checks.
	internal static Func<GameObject, bool> TooLarge { get; set; }
	internal static Action<Connection> SizeRefused { get; set; }
	// Set by BuildAccess (DrnPropCost): charges the operator's PropSpawnCost for this many admitted roots; false (and the player
	// told) when they can't pay, so the caller removes them. Unset in the isolated checks, where building is free.
	internal static Func<Connection, int, bool> Charge { get; set; }

	private static readonly Type[] ProhibitedComponents =
	[
		typeof( MotorEntity ),
		typeof( WheelEntity ),
		typeof( LengthConstraintEntity ),
		typeof( ThrusterEntity ),
		typeof( HoverballEntity ),
		typeof( HoverballMorphs ),
		typeof( BalloonEntity ),
		typeof( EmitterEntity ),
		typeof( TrailRenderer )
	];

	internal static bool Allows( Type type )
	{
		if ( type is null ) return false;
		if ( DeniesType?.Invoke( type ) == true ) return false;
		foreach ( var prohibited in ProhibitedComponents )
			if ( prohibited.IsAssignableFrom( type ) ) return false;
		return true;
	}

	internal static bool LiveAllowed( List<GameObject> roots )
	{
		foreach ( var root in roots )
		{
			if ( !root.IsValid() || root.IsDestroyed || root.Scene != Game.ActiveScene ) return false;
			foreach ( var go in root.GetAllObjects( false ) )
			{
				if ( !go.IsValid() || go.IsDestroyed || go.Scene != Game.ActiveScene ) return false;
				if ( DeniesObject?.Invoke( go ) == true ) return false;
				foreach ( var component in go.Components.GetAll() )
					if ( !component.IsValid() || !Allows( component.GetType() ) ) return false;
			}
		}
		return true;
	}
}
