using Sandbox.UI;

namespace DarkRPNext.Client
{

// DrnGaragePage is a Razor component the suite does not compile. Client.csproj compiles its real opener
// (DrnGaragePage.Open.cs, which Api/VehicleActions.cs calls); this supplies the page state that file touches.
public partial class DrnGaragePage : Panel
{
	private const string Find = "find";
	private const string Borrowed = "borrowed";
	private sealed record Vehicle( string Id, string ModelId, bool Parked );
	private string tab = "fleet";
	private string query = "";
	private List<Vehicle> vehicles = new();
	private string selectedId;

	public DrnGaragePage() => TakePrefill();
	internal (string Tab, string Query, string Wanted) PrefillForChecks() => (tab, query, wantedId);
	internal void PickForChecks( params string[] ids )
	{
		vehicles = ids.Select( id => new Vehicle( id, "drn.car", false ) ).ToList();
		PickWanted();
	}
	internal string SelectedForChecks => selectedId;
}

// GarageVehicleThumb.cs reads mounted vehicle resources; the opener only needs the readable name.
internal static class GarageVehicleArt
{
	public static string NameOf( string modelId )
	{
		var id = modelId ?? "";
		var tail = id[(id.LastIndexOf( '.' ) + 1)..].Replace( '_', ' ' ).Trim();
		return tail.Length == 0 ? "Vehicle" : char.ToUpperInvariant( tail[0] ) + tail[1..];
	}
}
}

namespace Sandbox
{
	// The one RealTimeSince double, in Sandbox like the engine type (d559c09; DowntownServices, which first needed it, is deleted).
	public readonly record struct RealTimeSince( double Start )
	{
		public static implicit operator RealTimeSince( float elapsed ) => new( RealTime.NowDouble - elapsed );
		public static implicit operator float( RealTimeSince timer ) => (float)(RealTime.NowDouble - timer.Start);
	}
}
