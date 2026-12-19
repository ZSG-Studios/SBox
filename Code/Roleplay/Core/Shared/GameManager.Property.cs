public sealed partial class GameManager
{
	/// <summary>Inspect the marked door under the crosshair without changing its title.</summary>
	[ConCmd( "rp_property", Help = "Stand near a marked property door and aim at it to inspect its group and configured price." )]
	public static void InspectProperty() => Current?.RequestPropertyInspection();

	[Rpc.Host]
	private void RequestPropertyInspection()
	{
#if SERVER
		ShowPropertyInspection( Rpc.Caller );
#endif
	}

	/// <summary>Inspect a nearby property using the selected display language.</summary>
	public static void InspectLocalizedProperty( bool french ) => Current?.RequestLocalizedPropertyInspection( french );

	[Rpc.Host]
	private void RequestLocalizedPropertyInspection( bool french )
	{
#if SERVER
		ShowPropertyInspection( Rpc.Caller, french );
#endif
	}

	/// <summary>Request one page of the current map's public property directory.</summary>
	[ConCmd( "rp_properties", Help = "Browse the configured property directory by page and optional French output. Example: rp_properties 1 true" )]
	public static void BrowseProperties( int page = 1, bool french = false ) =>
		Current?.RequestPropertyDirectory( page, french );

	[Rpc.Host]
	private void RequestPropertyDirectory( int page, bool french )
	{
#if SERVER
		ShowPropertyDirectory( Rpc.Caller, page, french );
#endif
	}

	/// <summary>Browse public directory entries at or below a positive maximum price.</summary>
	[ConCmd( "rp_property_budget", Help = "Filter the property directory by maximum price, page and optional French output. Example: rp_property_budget 12500 1 true" )]
	public static void BrowsePropertyBudget( int maximum, int page = 1, bool french = false ) =>
		Current?.RequestPropertyBudget( maximum, page, french );

	[Rpc.Host]
	private void RequestPropertyBudget( int maximum, int page, bool french )
	{
#if SERVER
		ShowPropertyDirectory( Rpc.Caller, page, french, maximum );
#endif
	}
}
