using DarkRPNext.Api;
using Sandbox;

namespace CityExamples;

/// <summary>Read the current aggregate for a host display on the dedicated game thread.</summary>
public static class ElmbridgeSeats
{
	public static string Read( Scene scene )
	{
		if ( !Rp.Jobs.TryGetOccupancy( scene, "elmbridge.archivist", out var occupied, out var limit ) )
			return "Unavailable";

		var status = occupied > limit ? "Over capacity" : occupied == limit ? "Full" : "Open";
		return $"{occupied}/{limit} — {status}";
	}
}
