#if !SERVER
namespace DarkRPNext.Api;

public static partial class CourierActions
{
	/// <summary>Request the current Courier seat count without joining or starting a route.</summary>
	public static void RequestSeats() => GameManager.BrowseCourierSeats();
}
#endif
