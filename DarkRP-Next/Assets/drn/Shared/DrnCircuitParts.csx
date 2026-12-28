// Apply at script startup and when a new scene gets its own script state.
DrnCircuitParts.Configure();

public sealed class DrnCircuitParts : GameObjectSystem
{
	public DrnCircuitParts( Scene scene ) : base( scene )
	{
		Configure();
	}

	public static void Configure()
	{
		var ids = Excluded();
		// A shared script reload can replace both catalogs without rerunning host startup.
		var circuit = CircuitCatalog.ExcludePhysicsParts( ids );
		var blueprint = BlueprintGameItems.Exclude( ids );
		if ( !circuit || !blueprint )
			Log.Warning( "DarkRP Next could not apply its Circuit physics exclusions." );
	}

	public static string[] Excluded() => new string[] { "physics.hydraulic", "physics.servo", "physics.magnet",
		"physics.vector_thruster", "physics.hoverball", "physics.weight", "physics.latch" };
}
