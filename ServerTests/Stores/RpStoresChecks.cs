using DarkRPNext;
using DarkRPNext.Api;

// Engine stand-ins only Api/Stores.Server.cs needs.
public static class Application
{
	public static bool IsDedicatedServer { get; set; } = true;
}

public static class Game
{
	public static bool IsOnMenu { get; set; }
}

// R-31: the addon wrapper Rp.Stores is run as it is (Api/Stores.Server.cs).
static class RpStoresChecks
{
	internal static void Run( Action<bool, string> check )
	{
		var at = new Vector3( 100, 200, 0 );
		bool Register( string id, out IDisposable handle, out string error ) =>
			Rp.Stores.TryRegisterSite( "test.addon", id, DrnStoreKind.General, "Kiosk", at, 90, null, out handle, out error );

		check( Register( "test.kiosk", out var first, out var reason ) && reason is null && DrnStoresApi.Sites.Count == 1,
			"Rp.Stores registers a site on the dedicated host" );
		check( !Register( "Not An Id", out var refused, out reason ) && refused is null && reason is not null && DrnStoresApi.Sites.Count == 1,
			"a refused Rp.Stores site gives a reason and no handle" );
		Application.IsDedicatedServer = false;
		check( !Register( "test.client", out refused, out reason ) && refused is null && reason is not null
			&& Rp.Stores.UnregisterAddon( "test.addon" ) == 0 && DrnStoresApi.Sites.Count == 1, "Rp.Stores does nothing off a dedicated host" );
		Application.IsDedicatedServer = true;
		first.Dispose();
		check( DrnStoresApi.Sites.Count == 0, "disposing the handle removes the site" );
		Register( "test.kiosk", out var second, out _ );
		first.Dispose();
		check( DrnStoresApi.Sites.Count == 1, "an old handle disposed again leaves the newer site" );
		check( Rp.Stores.UnregisterAddon( "test.addon" ) == 1 && DrnStoresApi.Sites.Count == 0, "Rp.Stores removes an addon's sites on unload" );
		second.Dispose();
	}
}

// Api/Stores.Server.cs imports the engine namespace.
namespace Sandbox
{
	internal static class StandIn;
}
