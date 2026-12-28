public sealed partial class GameManager
{
	/// <summary>Read approved vehicle listings at or below a chosen price.</summary>
	[ConCmd( "rp_vehicle_budget", Help = "Browse vehicles within a price limit, e.g. rp_vehicle_budget 5000 1." )]
	public static void BrowseVehicleBudget( int maximumPrice, int page = 1 ) =>
		Current?.RequestVehicleBudget( maximumPrice, page );

	[Rpc.Host]
	private void RequestVehicleBudget( int maximumPrice, int page )
	{
#if SERVER
		ShowVehicleBudget( Rpc.Caller, maximumPrice, page );
#endif
	}

	/// <summary>Request a private page using the selected vehicle display language.</summary>
	public static void BrowseLocalizedVehicleBudget( int maximumPrice, int page, bool french ) =>
		Current?.RequestLocalizedVehicleBudget( maximumPrice, page, french );

	[Rpc.Host]
	private void RequestLocalizedVehicleBudget( int maximumPrice, int page, bool french )
	{
#if SERVER
		ReadVehiclePage( Rpc.Caller, page, maximumPrice, french );
#endif
	}
}
