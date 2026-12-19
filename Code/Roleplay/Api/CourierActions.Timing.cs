#if !SERVER
namespace DarkRPNext.Api;

public static partial class CourierActions
{
	/// <summary>Ask for the private travel minimum or time left on the current parcel.
	/// Elapsed time alone does not establish delivery or payment eligibility.</summary>
	public static void RequestTiming( bool french ) => GameManager.ReadCourierTiming( french );
}
#endif
